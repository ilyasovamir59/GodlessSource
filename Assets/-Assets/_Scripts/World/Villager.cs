using System.Collections.Generic;
using UnityEngine;

/// <summary>
/// Мирный житель. Живёт своей жизнью:
///   • бродит по поселению, ходит к продавцам, болтает с другими, путешествует в другое поселение,
///     иногда уходит за добычей в места монстров, заходит в дома (двери открывает сам);
///   • продавец (role = Merchant) стоит на своей точке, к нему подходят покупатели;
///   • от монстров убегает и поднимает тревогу (рыцари бегут на помощь);
///   • к игроку относится по-разному: стеснительные отходят в сторону, остальные поглядывают;
///     если игрок вне закона — шарахаются от него.
/// Аниматор: параметр Speed (0 стоит, 1 шаг, 2 бег).
/// </summary>
[RequireComponent(typeof(CharacterController), typeof(Health))]
public class Villager : MonoBehaviour, IKnockbackReceiver
{
    public enum Role { Commoner, Merchant }
    enum State { Idle, Walk, Visit, Chat, Forage, Flee, Avoid, Dead, Inside, Wary, Escort }
    enum Purpose { Wander, Shop, ChatGo, Travel, Forage, Home, Post, HouseDoor, HouseIn, HouseOut, NightHouse }

    public Role role = Role.Commoner;
    public Settlement home;
    [Tooltip("Merchants: where they stand")]
    public Transform post;

    [Header("Movement")]
    public float walkSpeed = 1.25f;
    public float runSpeed = 3.6f;
    public float turnSpeed = 240f;
    public float gravity = -20f;

    [Header("Behaviour")]
    [Tooltip("Shy villagers step aside when the player comes close")]
    public bool shy;
    public float threatRange = 13f;
    [Tooltip("Commoners who see the player this close for fearDelay seconds take him for a monster and run")]
    public float fearRange = 7f;
    public float fearDelay = 2f;
    [Tooltip("Chance a frightened commoner runs away; otherwise steps back a few metres and stares")]
    [Range(0f, 1f)] public float fleeChance = 0.25f;
    [Tooltip("Same, when the hero has a weapon out")]
    [Range(0f, 1f)] public float fleeChanceArmed = 0.6f;
    [Tooltip("Activity weights: wander, shop, chat, travel, forage, visit a house")]
    public float[] activityWeights = { 0.28f, 0.22f, 0.14f, 0.12f, 0.08f, 0.16f };

    [Header("Women")]
    [Tooltip("Woman: weaker, keeps to her own village")]
    public bool female;
    [Tooltip("Chance that she agrees to leave the village (travel or forage) when she thinks of it")]
    [Range(0f, 1f)] public float leaveHomeChance = 1f;
    [Tooltip("Her man: in a big town she walks at his side")]
    public Villager escort;
    public float escortSide = 1.0f;

    [Header("Animation")]
    public Animator animator;
    public float animWalkSpeed = 1.25f;
    public float animRunSpeed = 3.5f;

    public static readonly List<Villager> All = new List<Villager>();

    public bool IsDead => state == State.Dead;
    public bool IsFleeing => state == State.Flee;
    public bool IsMoving => cc != null && cc.enabled && new Vector2(cc.velocity.x, cc.velocity.z).sqrMagnitude > 0.04f;
    public bool IsRunning => state == State.Flee;
    public Vector3 Facing => post != null ? FacingDir() : transform.forward;

    State state = State.Idle;
    Purpose purpose;
    float stateTime, stateDuration;
    CharacterController cc;
    Health health;
    Actor actor;
    Vector3 goal, knock;
    float verticalVel, animSpeed;
    Villager partner, merchant;
    Actor threat;
    float threatGoneTime, nextSense, lookYaw, walkTimeout;
    int detours;
    Vector3 stuckPos; float stuckTimer;
    State avoidResume; float avoidUntil;
    Transform playerT;
    PlayerCombat playerCombat;
    float playerSeen;   // сколько секунд подряд видит игрока вблизи
    Vector3 waryGoal; bool waryBacking; int waryBackoffs; float waryFar, waryStep;
    // Ночь: прячутся по домам до утра
    bool nightIn, hidden;
    float wakeAt = -1f;
    Renderer[] hideRenderers; Collider[] hideColliders; bool[] rendererWasOn, colliderWasOn;

    static bool NightNow => DayNightCycle.Instance != null && DayNightCycle.Instance.NightAmount > 0.6f;
    static bool DayNow => DayNightCycle.Instance == null || DayNightCycle.Instance.NightAmount < 0.3f;
    /// <summary>Спит в доме (не виден, не участвует в мире до утра).</summary>
    public bool IsHidden => hidden;

    static readonly int SpeedHash = Animator.StringToHash("Speed");

    void Awake()
    {
        cc = GetComponent<CharacterController>();
        health = GetComponent<Health>();
        health.team = Team.Neutral;
        health.grantsEmber = false;
        actor = GetComponent<Actor>();
        if (actor == null) actor = gameObject.AddComponent<Actor>();
        actor.faction = Faction.Villager;
        if (animator == null) animator = GetComponentInChildren<Animator>();
        if (animator != null) { animator.applyRootMotion = false; animator.cullingMode = AnimatorCullingMode.CullUpdateTransforms; }
    }

    void OnEnable()
    {
        All.Add(this);
        health.OnDamaged += HandleDamaged;
        health.OnDeath += HandleDeath;
    }

    void OnDisable()
    {
        All.Remove(this);
        health.OnDamaged -= HandleDamaged;
        health.OnDeath -= HandleDeath;
    }

    void Start()
    {
        playerCombat = FindFirstObjectByType<PlayerCombat>();
        if (playerCombat != null) playerT = playerCombat.transform;
        if (home == null) home = Settlement.NearestHome(transform.position);
        lookYaw = transform.eulerAngles.y;
        nextSense = Time.time + Random.value * 0.3f;
        // Все начинают не одновременно
        SetState(State.Idle, escort != null ? 0.2f : Random.Range(0.5f, 6f));
        if (role == Role.Merchant && post != null) { transform.rotation = Quaternion.LookRotation(FacingDir()); lookYaw = transform.eulerAngles.y; }
    }

    // ------------------------------------------------------------
    void Update()
    {
        if (state == State.Dead) return;
        float dt = Time.deltaTime;
        stateTime += dt;
        if (hidden) { UpdateHidden(); return; }
        if (nightIn && DayNow) nightIn = false;   // рассвело, а до дома так и не дошёл

        if (Time.time >= nextSense) { nextSense = Time.time + 0.25f; Sense(); }

        Vector3 move = Vector3.zero;
        switch (state)
        {
            case State.Idle: UpdateIdle(dt); break;
            case State.Walk: move = UpdateWalk(dt); break;
            case State.Visit:
                if (merchant == null || merchant.IsDead || merchant.IsFleeing) { EnterIdle(); break; }
                Face(merchant.transform.position - transform.position, dt);
                if (stateTime >= stateDuration) EnterIdle();
                break;
            case State.Chat:
                if (partner == null || partner.IsDead || (partner.state != State.Chat && partner.state != State.Walk)) { partner = null; EnterIdle(); break; }
                if (Flat(partner.transform.position - transform.position).magnitude < 4f) Face(partner.transform.position - transform.position, dt);
                if (stateTime >= stateDuration) { partner = null; EnterIdle(); }
                break;
            case State.Forage:
                // «Собирает»: стоит, медленно поворачивается
                RotateToYaw(lookYaw, dt, 50f);
                if (Random.value < dt * 0.25f) lookYaw += Random.Range(-90f, 90f);
                if (stateTime >= stateDuration) GoHome();
                break;
            case State.Inside:
                RotateToYaw(lookYaw, dt, 40f);
                if (Random.value < dt * 0.2f) lookYaw += Random.Range(-120f, 120f);
                if (stateTime >= stateDuration) LeaveHouse();
                break;
            case State.Escort: move = UpdateEscort(dt); break;
            case State.Flee: move = UpdateFlee(dt); break;
            case State.Wary: move = UpdateWary(dt); break;
            case State.Avoid:
                if (playerT != null)
                {
                    Vector3 away = Flat(transform.position - playerT.position);
                    Vector3 side = Vector3.Cross(Vector3.up, away.normalized);
                    if (Vector3.Dot(side, transform.forward) < 0f) side = -side;
                    Vector3 dir = (away.normalized * 0.6f + side * 0.8f).normalized;
                    move = Steer(dir, walkSpeed, dt);
                }
                if (Time.time >= avoidUntil) Resume();
                break;
        }

        move += Separation() * walkSpeed;
        knock = Vector3.Lerp(knock, Vector3.zero, 1f - Mathf.Exp(-6f * dt));
        if (cc.isGrounded && verticalVel < 0f) verticalVel = -2f;
        verticalVel += gravity * dt;
        if (cc.enabled) cc.Move((move + knock + Vector3.up * verticalVel) * dt);
        UpdateAnimator(move, dt);
    }

    void SetState(State s, float duration = 0f)
    {
        state = s; stateTime = 0f; stateDuration = duration;
        stuckTimer = 0f; stuckPos = transform.position;
    }

    // ---------------- Восприятие ----------------
    void Sense()
    {
        // Угроза: монстр рядом (или бьёт меня), игрок-преступник рядом
        Actor t = null; float best = float.MaxValue;
        var all = Actor.All;
        for (int i = 0; i < all.Count; i++)
        {
            var a = all[i];
            if (!a.IsAlive) continue;
            float d = Flat(a.transform.position - transform.position).magnitude;
            bool danger = false;
            if (a.faction == Faction.Monster)
                danger = d < threatRange * 0.6f || (d < threatRange && Actor.LineOfSight(actor.Eye, a.Eye, transform, a.transform))
                         || (a.currentTarget == actor && d < threatRange * 2f);
            else if (a.faction == Faction.Player && TownLaw.PlayerOutlaw)
                danger = d < 10f;
            if (danger && d < best) { best = d; t = a; }
        }
        if (t != null)
        {
            threat = t;
            threatGoneTime = Time.time;
            if (state != State.Flee) StartFlee();
            if (t.faction == Faction.Monster) TownLaw.ReportFight(transform.position, t); // крик о помощи
            return;
        }

        // Ночь — по домам
        if (!nightIn && NightNow && state != State.Flee) { GoIndoorsForNight(); return; }

        if (playerT == null || state == State.Flee) { playerSeen = 0f; return; }
        float pd = Flat(playerT.position - transform.position).magnitude;

        // Герой страшен: кто разглядывает его вблизи около fearDelay секунд, принимает за чудовище и убегает.
        // Продавцы привыкли к чужакам — стоят (с ними торгуют).
        if (role == Role.Commoner && state != State.Inside && state != State.Wary && !playerCombat.Health.IsDead)
        {
            bool sees = pd < fearRange
                        && (pd < 2.5f || Vector3.Angle(transform.forward, Flat(playerT.position - transform.position)) < 80f)
                        && Actor.LineOfSight(actor.Eye, playerT.position + Vector3.up * 1.5f, transform, playerT);
            // Сюжет: лицо под капюшоном пугает меньше — разглядывают дольше
            float seeRate = PlayerDisguise.Active && PlayerDisguise.FaceHidden ? 0.1f : 0.25f;
            playerSeen = sees ? playerSeen + seeRate : Mathf.Max(0f, playerSeen - 0.5f);
            if (playerSeen >= fearDelay)
            {
                var pa = Actor.Player;
                if (pa == null) { pa = playerT.gameObject.AddComponent<Actor>(); pa.faction = Faction.Player; }
                playerSeen = 0f;
                bool armedNow = playerCombat != null && playerCombat.InCombat;
                float flee = armedNow ? fleeChanceArmed : fleeChance;
                // Сюжет: открытое лицо нежити — бегут чаще, под капюшоном — реже
                if (PlayerDisguise.Active) flee = PlayerDisguise.FaceHidden ? flee * 0.5f : Mathf.Max(flee, 0.65f);
                if (Random.value < flee)
                {
                    threat = pa;
                    threatGoneTime = Time.time;
                    StartFlee();
                }
                else StartWary();   // чаще — отходит на пару шагов и настороженно смотрит
                return;
            }
        }

        // Игрок рядом: стеснительные отходят, остальные поглядывают
        if (state == State.Avoid || state == State.Wary) return;
        bool armed = playerCombat != null && playerCombat.InCombat;
        if (shy && role == Role.Commoner && pd < (armed ? 3.6f : 2.6f) && (state == State.Idle || state == State.Walk || state == State.Visit))
        {
            avoidResume = state;
            avoidUntil = Time.time + Random.Range(1.1f, 2f);
            SetState(State.Avoid);
        }
    }

    // ---------------- Состояния ----------------
    void UpdateIdle(float dt)
    {
        // Не стеснительный — поглядывает на игрока рядом
        if (playerT != null && !shy && Flat(playerT.position - transform.position).magnitude < 4.5f)
            Face(playerT.position - transform.position, dt * 0.6f);
        else
        {
            RotateToYaw(lookYaw, dt, 60f);
            if (Random.value < dt * 0.15f) lookYaw = (role == Role.Merchant && post != null ? Quaternion.LookRotation(FacingDir()).eulerAngles.y : transform.eulerAngles.y) + Random.Range(-50f, 50f);
        }
        if (stateTime < stateDuration) return;
        if (nightIn) { GoIndoorsForNight(); return; }   // не дошёл до двери — ещё раз

        if (role == Role.Merchant)
        {
            if (post != null && Flat(post.position - transform.position).magnitude > 1.2f) { WalkTo(post.position, Purpose.Post); return; }
            SetState(State.Idle, Random.Range(4f, 10f));
            return;
        }
        // Со своим мужчиной — снова к нему
        if (EscortValid) { SetState(State.Escort); return; }
        // Оказался вне дома (после бегства) — домой
        if (home != null && !home.Contains(transform.position, 6f) && purpose != Purpose.Forage) { GoHome(); return; }
        ChooseActivity();
    }

    void ChooseActivity()
    {
        float sum = 0f; foreach (var w in activityWeights) sum += w;
        float r = Random.value * sum;
        int pick = 0;
        for (; pick < activityWeights.Length - 1; pick++) { r -= activityWeights[pick]; if (r <= 0f) break; }

        switch (pick)
        {
            case 1: if (TryShop()) return; break;
            case 2: if (TryChat()) return; break;
            case 3: if (MayLeaveHome() && TryTravel()) return; break;
            case 4: if (MayLeaveHome() && TryForage()) return; break;
            case 5: if (TryVisitHouse()) return; break;
        }
        // Побродить
        if (home != null && home.RandomPoint(out Vector3 p, 0.8f)) WalkTo(p, Purpose.Wander);
        else EnterIdle();
    }

    /// <summary>Женщины чаще всего за границы деревни не выходят.</summary>
    bool MayLeaveHome() => !female || Random.value < leaveHomeChance;

    bool EscortValid => escort != null && escort != this && !escort.IsDead && !escort.IsHidden && escort.isActiveAndEnabled;

    /// <summary>Идёт рядом со своим мужчиной: сбоку, его шагом; отстала — догоняет бегом.</summary>
    Vector3 UpdateEscort(float dt)
    {
        if (!EscortValid) { if (escort != null && escort.IsDead) escort = null; EnterIdle(); return Vector3.zero; }
        if (nightIn) { EnterIdle(); return Vector3.zero; }
        Transform m = escort.transform;
        Vector3 spot = m.position + m.right * escortSide - m.forward * 0.25f;
        Vector3 to = Flat(spot - transform.position);
        float d = to.magnitude;
        if (d > 25f) { transform.position = Settlement.GroundAt(spot, out Vector3 g) ? g : spot; return Vector3.zero; }   // потерялась далеко — не бежать через полкарты
        if (d < 0.45f)
        {
            if (escort.IsMoving) Face(m.forward, dt);
            else Face(Flat(m.position - transform.position), dt * 0.5f);   // стоят — смотрит на него
            return Vector3.zero;
        }
        float speed = d > 5f ? runSpeed * 0.8f : Mathf.Lerp(walkSpeed * 0.6f, walkSpeed * 1.35f, Mathf.InverseLerp(0.45f, 3f, d));
        return Steer(to, speed, dt);
    }

    bool TryShop()
    {
        Villager bestM = null; float bd = float.MaxValue;
        foreach (var v in All)
        {
            if (v.role != Role.Merchant || v.IsDead || v.IsFleeing || v.home != home) continue;
            float d = (v.transform.position - transform.position).sqrMagnitude * Random.Range(0.6f, 1.4f);
            if (d < bd) { bd = d; bestM = v; }
        }
        if (bestM == null) return false;
        merchant = bestM;
        Vector3 f = bestM.Facing; f.y = 0f; f.Normalize();
        Vector3 spot = bestM.transform.position + f * 1.7f + Vector3.Cross(Vector3.up, f) * Random.Range(-0.9f, 0.9f);
        WalkTo(spot, Purpose.Shop);
        return true;
    }

    bool TryChat()
    {
        Villager bestP = null; float bd = 30f * 30f;
        foreach (var v in All)
        {
            if (v == this || v.role != Role.Commoner || v.IsDead || v.state != State.Idle || v.partner != null || v.escort != null) continue;
            float d = (v.transform.position - transform.position).sqrMagnitude;
            if (d < bd) { bd = d; bestP = v; }
        }
        if (bestP == null) return false;
        partner = bestP;
        bestP.partner = this;
        bestP.SetState(State.Chat, 25f); // ждёт, пока подойдут
        Vector3 to = Flat(bestP.transform.position - transform.position);
        WalkTo(bestP.transform.position - to.normalized * 1.4f, Purpose.ChatGo);
        return true;
    }

    bool TryTravel()
    {
        var options = new List<Settlement>();
        foreach (var s in Settlement.All) if (s.IsHome && s != home) options.Add(s);
        if (options.Count == 0) return false;
        var dest = options[Random.Range(0, options.Count)];
        if (!dest.RandomPoint(out Vector3 p, 0.6f)) return false;
        travelDest = dest;
        WalkTo(p, Purpose.Travel);
        return true;
    }
    Settlement travelDest;

    bool TryForage()
    {
        Settlement lair = null; float bd = float.MaxValue;
        foreach (var s in Settlement.All)
        {
            if (!s.IsLair) continue;
            float d = (s.Center - transform.position).sqrMagnitude;
            if (d < bd) { bd = d; lair = s; }
        }
        if (lair == null) return false;
        // Окраина логова со стороны дома
        for (int i = 0; i < 10; i++)
        {
            if (!lair.RandomPoint(out Vector3 p, 0.9f)) continue;
            if (Flat(p - transform.position).magnitude > 160f) continue;
            WalkTo(p, Purpose.Forage);
            return true;
        }
        return false;
    }

    // ---------------- В гости / домой в избу ----------------
    Door houseDoor;

    bool TryVisitHouse()
    {
        Door best = null; float bd = 45f * 45f;
        foreach (var d in Door.All)
        {
            if (d == null || d.reservedBy != null || (home != null && !home.Contains(d.Center, 10f))) continue;
            float dist = (d.Center - transform.position).sqrMagnitude * Random.Range(0.7f, 1.3f);
            if (dist < bd) { bd = dist; best = d; }
        }
        if (best == null) return false;
        // Внутри должен быть пол и место
        if (!InsidePoint(best, out _)) return false;
        houseDoor = best;
        best.reservedBy = this;
        WalkTo(best.Center - best.InsideDir * 1.3f, Purpose.HouseDoor);
        return true;
    }

    static bool InsidePoint(Door d, out Vector3 p)
    {
        p = d.Center + d.InsideDir * 2f;
        if (!Physics.Raycast(p + Vector3.up * 0.8f, Vector3.down, out RaycastHit hit, 3f, ~0, QueryTriggerInteraction.Ignore)) return false;
        p = hit.point;
        return !Physics.CheckCapsule(p + Vector3.up * 0.6f, p + Vector3.up * 1.5f, 0.3f, ~0, QueryTriggerInteraction.Ignore);
    }

    void LeaveHouse()
    {
        if (houseDoor == null) { GoHome(); return; }
        WalkTo(houseDoor.Center - houseDoor.InsideDir * 2.2f, Purpose.HouseOut);
    }

    void ReleaseDoor()
    {
        if (houseDoor != null && houseDoor.reservedBy == this) houseDoor.reservedBy = null;
        houseDoor = null;
    }

    void GoHome()
    {
        if (home != null && home.RandomPoint(out Vector3 p, 0.7f)) WalkTo(p, Purpose.Home);
        else EnterIdle();
    }

    void WalkTo(Vector3 p, Purpose why)
    {
        goal = p; purpose = why; detours = 0;
        route.Clear();
        float d = Flat(p - transform.position).magnitude;
        walkTimeout = d / Mathf.Max(0.3f, walkSpeed) * 2.5f + 10f;
        SetState(State.Walk);
    }

    void EnterIdle() => SetState(State.Idle, Random.Range(3f, 9f));

    Vector3 UpdateWalk(float dt)
    {
        Vector3 to = Flat(goal - transform.position);
        float arrive = purpose == Purpose.Post ? 0.4f : 0.8f;
        if (to.magnitude < arrive) { Arrive(); return Vector3.zero; }
        // Ночью у дверей толпа — дошёл до порога, значит, уже дома
        if (nightIn && (purpose == Purpose.HouseDoor || purpose == Purpose.HouseIn || purpose == Purpose.NightHouse) && to.magnitude < 2.8f) { Hide(); return Vector3.zero; }
        if (stateTime > walkTimeout) { ReleaseDoor(); EnterIdle(); return Vector3.zero; }
        // Ждёт, пока дверь откроется
        if ((purpose == Purpose.HouseIn || purpose == Purpose.HouseOut) && houseDoor != null && !houseDoor.IsOpen
            && Flat(houseDoor.Center - transform.position).magnitude < 2.4f)
        {
            Face(houseDoor.Center - transform.position, dt);
            stuckTimer = 0f; stuckPos = transform.position;
            return Vector3.zero;
        }
        if (IsStuck(dt))
        {
            if (nightIn && to.magnitude < 7f) { Hide(); return Vector3.zero; }
            if (++detours > 6) { ReleaseDoor(); EnterIdle(); return Vector3.zero; }
            // Шаг в сторону от препятствия
            Vector3 ahead = route.Direction(transform.position, goal);
            if (ahead.sqrMagnitude < 0.01f) ahead = to.normalized;
            Vector3 side = Vector3.Cross(Vector3.up, ahead) * (Random.value < 0.5f ? -1f : 1f);
            detourUntil = Time.time + Random.Range(1.2f, 2.2f);
            detourDir = (side * 0.9f - ahead * 0.3f).normalized;
            route.Clear();
        }
        // По NavMesh (обход домов и стен, вход через ворота); в дом и из дома — напрямую через дверь
        Vector3 pathDir = purpose == Purpose.HouseIn || purpose == Purpose.HouseOut ? to.normalized : route.Direction(transform.position, goal);
        if (pathDir.sqrMagnitude < 0.01f) pathDir = to.normalized;
        Vector3 dir = Time.time < detourUntil ? detourDir : pathDir;
        float spd = walkSpeed * (purpose == Purpose.Travel ? 1.1f : 1f);
        if (nightIn) spd = purpose == Purpose.HouseIn ? walkSpeed : runSpeed * 0.85f;   // ночью спешат домой
        return Steer(dir, spd, dt);
    }
    float detourUntil; Vector3 detourDir;
    readonly NavRoute route = new NavRoute();

    void Arrive()
    {
        switch (purpose)
        {
            case Purpose.Shop:
                if (merchant != null && !merchant.IsDead) { SetState(State.Visit, Random.Range(7f, 18f)); return; }
                break;
            case Purpose.ChatGo:
                if (partner != null && !partner.IsDead && partner.partner == this)
                {
                    float d = Random.Range(6f, 14f);
                    SetState(State.Chat, d);
                    partner.SetState(State.Chat, d);
                    return;
                }
                partner = null;
                break;
            case Purpose.Travel:
                if (travelDest != null) home = travelDest; // переселился
                break;
            case Purpose.Forage:
                lookYaw = transform.eulerAngles.y;
                SetState(State.Forage, Random.Range(10f, 22f));
                return;
            case Purpose.Post:
                if (post != null) lookYaw = Quaternion.LookRotation(FacingDir()).eulerAngles.y;
                break;
            case Purpose.HouseDoor:
                if (houseDoor != null && InsidePoint(houseDoor, out Vector3 inside)) { WalkTo(inside, Purpose.HouseIn); return; }
                // Ночью в дом набиваются все: место занято — проходит на порог
                if (nightIn && houseDoor != null) { WalkTo(houseDoor.Center + houseDoor.InsideDir * 0.7f, Purpose.HouseIn); return; }
                ReleaseDoor();
                break;
            case Purpose.NightHouse:
                if (nightIn) { Hide(); return; }
                break;
            case Purpose.HouseIn:
                if (nightIn) { Hide(); return; }
                lookYaw = transform.eulerAngles.y + 180f;
                SetState(State.Inside, Random.Range(8f, 22f));
                return;
            case Purpose.HouseOut:
                ReleaseDoor();
                break;
        }
        EnterIdle();
    }

    void Resume()
    {
        if (avoidResume == State.Walk) { SetState(State.Walk); return; }
        if (avoidResume == State.Visit && merchant != null) { WalkTo(goal, Purpose.Shop); return; }
        SetState(State.Idle, Random.Range(1.5f, 4f));
    }

    // ---------------- Бегство ----------------
    void StartFlee()
    {
        ReleaseDoor();
        if (partner != null) { if (partner.partner == this) partner.partner = null; partner = null; }
        SetState(State.Flee);
        fleeDir = Vector3.zero;
        nextFleePick = 0f;
    }
    Vector3 fleeDir; float nextFleePick;

    Vector3 UpdateFlee(float dt)
    {
        if (threat == null || !threat.IsAlive || Flat(threat.transform.position - transform.position).magnitude > threatRange * 1.8f)
        {
            if (Time.time - threatGoneTime > 2.5f)
            {
                threat = null;
                SetState(State.Idle, Random.Range(2f, 4f)); // переводит дух
                purpose = Purpose.Wander;
                return Vector3.zero;
            }
        }
        if (Time.time >= nextFleePick || fleeDir == Vector3.zero)
        {
            nextFleePick = Time.time + 0.6f;
            Vector3 away = threat != null ? Flat(transform.position - threat.transform.position).normalized : transform.forward;
            // К ближайшему рыцарю или домой, если это не навстречу угрозе
            Vector3 refuge = Vector3.zero;
            var guard = Actor.Nearest(transform.position, 45f, a => a.faction == Faction.Guard);
            if (guard != null) refuge = Flat(guard.transform.position - transform.position).normalized;
            else if (home != null && !home.Contains(transform.position)) refuge = Flat(home.Center - transform.position).normalized;
            Vector3 dir = away;
            if (refuge != Vector3.zero && Vector3.Dot(refuge, away) > -0.2f) dir = (away + refuge * 1.2f).normalized;
            // Пробуем обойти стену: поворачиваем, пока путь не свободен
            for (int i = 0; i < 6 && Blocked(dir); i++) dir = Quaternion.Euler(0f, (i % 2 == 0 ? 1 : -1) * 40f * (i / 2 + 1), 0f) * dir;
            fleeDir = dir;
        }
        return Steer(fleeDir, runSpeed, dt);
    }

    // ---------------- Настороженность ----------------
    // Испугался, но не убежал: отходит на несколько шагов, оборачивается и смотрит на героя.
    // Подходит снова — опять отступает; на третий раз не выдерживает и убегает. Герой ушёл — успокаивается.
    void StartWary()
    {
        ReleaseDoor();
        if (partner != null) { if (partner.partner == this) partner.partner = null; partner = null; }
        waryBackoffs = 0;
        waryFar = 0f;
        SetState(State.Wary, Random.Range(10f, 18f));
        WaryBackOff();
    }

    void WaryBackOff()
    {
        waryBackoffs++;
        waryBacking = true;
        waryStep = 0f;
        Vector3 away = Flat(transform.position - playerT.position);
        away = away.sqrMagnitude > 0.01f ? away.normalized : -transform.forward;
        Vector3 dir = Quaternion.Euler(0f, Random.Range(-35f, 35f), 0f) * away;
        for (int i = 0; i < 6 && Blocked(dir); i++) dir = Quaternion.Euler(0f, (i % 2 == 0 ? 1 : -1) * 40f * (i / 2 + 1), 0f) * dir;
        waryGoal = transform.position + dir * Random.Range(2.5f, 4.5f);
    }

    Vector3 UpdateWary(float dt)
    {
        if (playerT == null || playerCombat == null || playerCombat.Health.IsDead) { purpose = Purpose.Wander; EnterIdle(); return Vector3.zero; }
        Vector3 to = Flat(playerT.position - transform.position);
        float d = to.magnitude;

        // Герой ушёл — ещё немного смотрит вслед и возвращается к делам
        if (d > fearRange + 5f) waryFar += dt; else waryFar = 0f;
        if (waryFar > 2.5f || (stateTime >= stateDuration && d > fearRange)) { purpose = Purpose.Wander; EnterIdle(); return Vector3.zero; }

        if (waryBacking)
        {
            waryStep += dt;
            Vector3 go = Flat(waryGoal - transform.position);
            if (go.magnitude < 0.5f || waryStep > 4f || IsStuck(dt)) waryBacking = false;
            else return Steer(go, walkSpeed, dt);
        }

        Face(to, dt);   // стоит и смотрит
        if (d < 2.8f)
        {
            if (waryBackoffs >= 3)
            {
                threat = Actor.Player;
                threatGoneTime = Time.time;
                if (threat != null) StartFlee(); else WaryBackOff();
            }
            else WaryBackOff();
        }
        return Vector3.zero;
    }

    // ---------------- Движение ----------------
    Vector3 Steer(Vector3 dir, float speed, float dt)
    {
        dir.y = 0f;
        if (dir.sqrMagnitude < 0.0001f) return Vector3.zero;
        dir.Normalize();
        if (Blocked(dir))
        {
            Vector3 l = Quaternion.Euler(0f, -50f, 0f) * dir, r = Quaternion.Euler(0f, 50f, 0f) * dir;
            if (!Blocked(l)) dir = l; else if (!Blocked(r)) dir = r;
        }
        // Не шагаем с обрыва и в воду
        if (!Physics.Raycast(transform.position + dir * 0.8f + Vector3.up, Vector3.down, out RaycastHit g, 2.4f, ~0, QueryTriggerInteraction.Ignore)
            || g.collider.name.ToLowerInvariant().Contains("water"))
            return Vector3.zero;
        Face(dir, dt);
        float align = Mathf.Clamp01(Vector3.Dot(transform.forward, dir) * 0.5f + 0.5f);
        return dir * speed * Mathf.Lerp(0.2f, 1f, align);
    }

    bool Blocked(Vector3 dir)
    {
        Vector3 p1 = transform.position + Vector3.up * (cc.radius + cc.stepOffset + 0.05f);
        Vector3 p2 = transform.position + Vector3.up * (cc.height - cc.radius);
        int n = Physics.CapsuleCastNonAlloc(p1, p2, cc.radius * 0.9f, dir, castHits, 0.7f, ~0, QueryTriggerInteraction.Ignore);
        for (int i = 0; i < n; i++)
        {
            var h = castHits[i];
            if (h.distance <= 0f || h.collider.transform.IsChildOf(transform)) continue;
            if (h.collider.GetComponentInParent<Actor>() != null) continue;
            return true;
        }
        return false;
    }
    static readonly RaycastHit[] castHits = new RaycastHit[8];

    bool IsStuck(float dt)
    {
        stuckTimer += dt;
        if (stuckTimer < 1.5f) return false;
        bool stuck = Flat(transform.position - stuckPos).magnitude < 0.35f;
        stuckTimer = 0f; stuckPos = transform.position;
        return stuck;
    }

    static readonly Collider[] sepBuf = new Collider[8];
    Vector3 Separation()
    {
        int n = Physics.OverlapSphereNonAlloc(transform.position + Vector3.up, 1f, sepBuf, ~0, QueryTriggerInteraction.Ignore);
        Vector3 push = Vector3.zero;
        for (int i = 0; i < n; i++)
        {
            var other = sepBuf[i].GetComponentInParent<Actor>();
            if (other == null || other == actor) continue;
            Vector3 d = Flat(transform.position - other.transform.position);
            float m = d.magnitude;
            d = m < 0.01f ? transform.right : d / m;
            push += d * (1f - Mathf.Min(m, 1f));
        }
        return Vector3.ClampMagnitude(push, 1f) * 0.7f;
    }

    Vector3 FacingDir()
    {
        if (post == null) return transform.forward;
        // Лицом к центру поселения (к покупателям)
        Vector3 f = home != null ? Flat(home.Center - post.position) : Flat(post.forward);
        return f.sqrMagnitude > 0.01f ? f.normalized : Vector3.forward;
    }

    void Face(Vector3 dir, float dt)
    {
        dir.y = 0f;
        if (dir.sqrMagnitude < 0.001f) return;
        transform.rotation = Quaternion.RotateTowards(transform.rotation, Quaternion.LookRotation(dir), turnSpeed * dt);
    }

    void RotateToYaw(float yaw, float dt, float speed) =>
        transform.rotation = Quaternion.RotateTowards(transform.rotation, Quaternion.Euler(0f, yaw, 0f), speed * dt);

    static Vector3 Flat(Vector3 v) { v.y = 0f; return v; }

    void UpdateAnimator(Vector3 move, float dt)
    {
        if (animator == null) return;
        float speed = Flat(move).magnitude;
        float target = speed <= walkSpeed * 1.15f ? speed / Mathf.Max(0.1f, animWalkSpeed)
                     : 1f + Mathf.Clamp01((speed - walkSpeed) / Mathf.Max(0.1f, runSpeed - walkSpeed));
        animSpeed = Mathf.Lerp(animSpeed, target, 1f - Mathf.Exp(-8f * dt));
        animator.SetFloat(SpeedHash, animSpeed);
    }

    // ---------------- Ночь: по домам ----------------
    /// <summary>Стемнело: бежит к ближайшей двери своего поселения, заходит и прячется до утра.</summary>
    void GoIndoorsForNight()
    {
        nightIn = true;
        if (partner != null) { if (partner.partner == this) partner.partner = null; partner = null; }
        if (state == State.Inside) { Hide(); return; }   // уже в доме
        ReleaseDoor();
        Door best = null; float bd = 140f * 140f;
        foreach (var d in Door.All)
        {
            if (d == null) continue;
            float dist = (d.Center - transform.position).sqrMagnitude;
            if (home != null && !home.Contains(d.Center, 12f)) dist *= 3f;   // свой дом ближе к сердцу
            if (dist < bd) { bd = dist; best = d; }
        }
        // Дверей рядом нет (в городах дома без дверей) — к стене ближайшего дома, там «заходит»
        if (best == null || bd > 70f * 70f)
        {
            if (NearestHouseWall(out Vector3 wall)) { WalkTo(wall, Purpose.NightHouse); return; }
            if (best == null) { GoHome(); return; }
        }
        houseDoor = best;   // ночью дверь общая — не бронируем
        WalkTo(best.Center - best.InsideDir * 1.3f, Purpose.HouseDoor);
    }

    static readonly List<Collider> houses = new List<Collider>();
    static bool housesScanned;

    bool NearestHouseWall(out Vector3 p)
    {
        p = Vector3.zero;
        if (!housesScanned)
        {
            housesScanned = true;
            // Любое крупное строение: не стены, заборы, мосты, деревья и камни
            string[] skip = { "wall", "fence", "bridge", "tree", "rock", "stone", "cliff", "terrain", "water", "road", "path", "invisible", "ground", "plane", "grass", "bush", "church", "tower" };
            foreach (var c in FindObjectsByType<Collider>(FindObjectsSortMode.None))
            {
                if (c.isTrigger || c is TerrainCollider || c.GetComponentInParent<Actor>() != null) continue;
                var b = c.bounds;
                if (b.size.y < 2.5f || b.size.x < 3f || b.size.z < 3f || b.size.x > 40f || b.size.z > 40f) continue;
                bool bad = false;
                for (var t = c.transform; t != null && !bad; t = t.parent)
                {
                    string n = t.name.ToLowerInvariant();
                    foreach (var k in skip) if (n.Contains(k)) { bad = true; break; }
                }
                if (!bad) houses.Add(c);
            }
        }
        float bd = 90f * 90f; Collider best = null;
        foreach (var c in houses)
        {
            if (c == null) continue;
            float d = (c.bounds.ClosestPoint(transform.position) - transform.position).sqrMagnitude;
            if (home != null && !home.Contains(c.bounds.center, 15f)) d *= 2f;
            if (d < bd) { bd = d; best = c; }
        }
        if (best == null) return false;
        Vector3 wall = best.ClosestPoint(transform.position + Vector3.up);
        Vector3 out_ = Flat(transform.position - wall);
        out_ = out_.sqrMagnitude > 0.01f ? out_.normalized : -transform.forward;
        p = wall + out_ * 0.7f;
        if (Physics.Raycast(p + Vector3.up * 3f, Vector3.down, out RaycastHit hit, 8f, ~0, QueryTriggerInteraction.Ignore)) p = hit.point;
        return true;
    }

    void Hide()
    {
        if (hideRenderers == null)
        {
            hideRenderers = GetComponentsInChildren<Renderer>(true);
            hideColliders = GetComponentsInChildren<Collider>(true);
            rendererWasOn = new bool[hideRenderers.Length];
            colliderWasOn = new bool[hideColliders.Length];
        }
        for (int i = 0; i < hideRenderers.Length; i++) { rendererWasOn[i] = hideRenderers[i] != null && hideRenderers[i].enabled; if (hideRenderers[i] != null) hideRenderers[i].enabled = false; }
        for (int i = 0; i < hideColliders.Length; i++) { colliderWasOn[i] = hideColliders[i] != null && hideColliders[i].enabled; if (hideColliders[i] != null) hideColliders[i].enabled = false; }
        if (animator != null) animator.enabled = false;
        actor.enabled = false;   // выпадает из мира: монстры, свидетели и двери его не видят
        hidden = true;
        wakeAt = -1f;
        SetState(State.Inside, 99999f);
    }

    void Show()
    {
        hidden = false;
        if (hideRenderers != null)
        {
            for (int i = 0; i < hideRenderers.Length; i++) if (hideRenderers[i] != null && rendererWasOn[i]) hideRenderers[i].enabled = true;
            for (int i = 0; i < hideColliders.Length; i++) if (hideColliders[i] != null && colliderWasOn[i]) hideColliders[i].enabled = true;
        }
        if (animator != null) animator.enabled = true;
        actor.enabled = true;
        verticalVel = 0f;
    }

    void UpdateHidden()
    {
        if (!DayNow) { wakeAt = -1f; return; }
        if (wakeAt < 0f) wakeAt = Time.time + Random.Range(2f, 30f);   // просыпаются не все разом
        if (Time.time < wakeAt) return;
        Show();
        nightIn = false;
        LeaveHouse();
    }

    /// <summary>Видел, как герой напал на человека: бежит прочь (к рыцарю) — донести.</summary>
    public void WitnessCrime(Actor criminal)
    {
        if (state == State.Dead || hidden || criminal == null) return;
        threat = criminal;
        threatGoneTime = Time.time;
        if (state != State.Flee) StartFlee();
    }

    // ---------------- Урон и смерть ----------------
    void HandleDamaged(DamageInfo info, DamageResult r)
    {
        if (state == State.Dead || r.ignored) return;
        var src = info.source != null ? info.source.GetComponentInParent<Actor>() : null;
        if (src != null) { threat = src; threatGoneTime = Time.time; }
        if (state != State.Flee) StartFlee();
    }

    public void ApplyKnockback(Vector3 velocity, float stunSeconds)
    {
        if (state != State.Dead) knock += velocity;
    }

    void HandleDeath(DamageInfo info)
    {
        SetState(State.Dead);
        ReleaseDoor();
        if (partner != null && partner.partner == this) partner.partner = null;
        cc.enabled = false;
        CombatVfx.Flash(transform.position + Vector3.up, 1f, CombatVfx.BloodColor, 0.5f);
        foreach (var p in GetComponentsInChildren<CarryProp>()) p.Drop();
        if (animator != null) animator.speed = 1f;
        CombatVfx.Run(FallOver());
        Destroy(gameObject, 12f);
    }

    System.Collections.IEnumerator FallOver()
    {
        Quaternion from = transform.rotation, to = from * Quaternion.Euler(Random.value < 0.5f ? -85f : 85f, 0f, 0f);
        float t = 0f;
        while (t < 1f && this != null)
        {
            t += Time.deltaTime / 0.6f;
            transform.rotation = Quaternion.Slerp(from, to, t * t);
            yield return null;
        }
        if (this == null) yield break;
        if (animator != null) animator.enabled = false;
        yield return new WaitForSeconds(8f);
        float sink = 0f;
        while (sink < 1f && this != null)
        {
            sink += Time.deltaTime;
            transform.position += Vector3.down * Time.deltaTime * 0.6f;
            yield return null;
        }
    }
}
