using System.Collections.Generic;
using UnityEngine;

/// <summary>
/// Культист — притворяется священником. Бродит где угодно (города, деревни, заброшки, логова), база — церковь на холме.
///   • Подозрительно проходит мимо игрока ему за спину и стоит, смотрит, пока игрок не уйдёт далеко; потом спокойно уходит.
///   • Монстры и рыцари его не трогают (Faction.Cultist), удар по нему — не преступление.
///   • Если игрок ударит: либо бежит к церкви и зовёт остальных (всего культистов на карте до 3),
///     либо дерётся таким же кинжалом, как у игрока, либо колдует: сгусток медленно отталкивает, оглушает
///     (картинка плывёт и запаздывает) и отбирает Огонёк — и так, пока игрок не умрёт или не убежит.
/// Аниматор: Speed (0 стоит, 1 шаг, 2 бег), Attack + AttackIndex (0 — удар кинжалом, 1 — заклинание).
/// </summary>
[RequireComponent(typeof(CharacterController), typeof(Health))]
public class Cultist : MonoBehaviour, IKnockbackReceiver
{
    public enum Response { Random, Flee, Dagger, Magic }
    enum Mode { Calm, Stalk, Watch, Flee, Dagger, Magic, Dead, Gather, Pray }

    [Header("Movement")]
    public float walkSpeed = 1.25f;
    public float runSpeed = 3.7f;
    public float turnSpeed = 280f;
    public float gravity = -20f;

    [Header("Stalking")]
    public float noticeRange = 20f;
    public Vector2 stalkCooldown = new Vector2(35f, 100f);
    [Range(0f, 1f)] public float stalkChance = 0.65f;
    public float behindDistance = 2.3f;
    [Tooltip("Stops watching when the player is this far")]
    public float leaveDistance = 18f;
    public float maxWatchTime = 120f;

    [Header("When hit")]
    [Tooltip("Random: flee to the church and call the others, fight with a dagger, or cast")]
    public Response response = Response.Random;
    public float calmDownDistance = 45f;

    [Header("Dagger")]
    public float daggerDamage = 6f;
    public float daggerRange = 1.7f;
    public float daggerWindup = 0.38f;
    public Vector2 daggerCooldown = new Vector2(1.1f, 1.9f);
    [Tooltip("Copy of the player's dagger in the hand, shown when fighting")]
    public GameObject daggerVisual;

    [Header("Magic")]
    public float spellDamage = 3f;
    public int spellEmberDrain = 1;
    public float spellStun = 1.5f;
    public float spellPushSpeed = 2.4f;
    public float spellPushTime = 1.3f;
    public float castRange = 15f;
    public float preferredRange = 8f;
    public float castWindup = 0.55f;
    public Vector2 castCooldown = new Vector2(2.6f, 4f);
    public Transform castHand;

    [Header("Animation")]
    public Animator animator;
    public float animWalkSpeed = 1.3f;
    public float animRunSpeed = 3.5f;

    public static readonly List<Cultist> All = new List<Cultist>();
    /// <summary>Церковь на холме — база культистов (ставит WorldPopulation).</summary>
    public static Transform Church;

    public bool IsDead => mode == Mode.Dead;
    public bool IsHostile => mode == Mode.Flee || mode == Mode.Dagger || mode == Mode.Magic;
    /// <summary>Стоит на своём месте в церкви (собрание).</summary>
    public bool IsGathered => mode == Mode.Pray;
    public bool IsGathering => mode == Mode.Gather || mode == Mode.Pray;
    /// <summary>Вышел только на собрание (из глубины церкви): не в счёт maxCultists, исчезает, когда никто не видит.</summary>
    [System.NonSerialized] public bool transient;
    /// <summary>Главный — в чёрном, выше остальных, крепче (MakeLeader).</summary>
    public bool IsLeader { get; private set; }
    float returnAt = -1f;
    bool soughtHelp;

    Vector3 gatherYard, gatherSlot, gatherFacing;
    bool gatherInside, gatherVanish, hiddenInside;
    Renderer[] hideR; Collider[] hideC; bool[] hideROn, hideCOn;
    /// <summary>Ушёл в глубину церкви (не виден, вне мира до конца собрания).</summary>
    public bool IsInsideChurch => hiddenInside;

    Mode mode = Mode.Calm;
    CharacterController cc;
    Health health;
    StatusController status;
    Actor actor;
    PlayerCombat player;
    readonly NavRoute route = new NavRoute();
    Vector3 goal, knock;
    bool hasGoal;
    float verticalVel, animSpeed, modeTime, idleUntil, nextStalk, nextSense, farSince = -1f;
    float nextAttack, attackAt = -1f, actionEnd;
    int attackKind;
    float stuckTimer; Vector3 stuckPos;

    static readonly int SpeedHash = Animator.StringToHash("Speed");
    static readonly int AttackHash = Animator.StringToHash("Attack");
    static readonly int AttackIndexHash = Animator.StringToHash("AttackIndex");
    static readonly RaycastHit[] castHits = new RaycastHit[8];
    static readonly List<Vector3> ruins = new List<Vector3>();
    static bool ruinsScanned;

    void Awake()
    {
        cc = GetComponent<CharacterController>();
        health = GetComponent<Health>();
        health.team = Team.Neutral;
        health.grantsEmber = true;
        status = GetComponent<StatusController>();
        actor = GetComponent<Actor>();
        if (actor == null) actor = gameObject.AddComponent<Actor>();
        actor.faction = Faction.Cultist;
        if (animator == null) animator = GetComponentInChildren<Animator>();
        if (animator != null) { animator.applyRootMotion = false; animator.cullingMode = AnimatorCullingMode.CullUpdateTransforms; }
        if (daggerVisual != null) daggerVisual.SetActive(false);
    }

    void OnEnable() { All.Add(this); health.OnDamaged += HandleDamaged; health.OnDeath += HandleDeath; }
    void OnDisable() { All.Remove(this); health.OnDamaged -= HandleDamaged; health.OnDeath -= HandleDeath; }

    void Start()
    {
        player = FindFirstObjectByType<PlayerCombat>();
        if (player != null && player.GetComponent<Actor>() == null) player.gameObject.AddComponent<Actor>().faction = Faction.Player;
        nextStalk = Time.time + Random.Range(10f, stalkCooldown.y);
        idleUntil = Time.time + Random.Range(1f, 5f);
        ScanRuins();
    }

    // ============================================================
    void Update()
    {
        if (mode == Mode.Dead) return;
        if (hiddenInside)   // в глубине церкви — ждёт конца собрания или зовёт подмогу
        {
            if (returnAt > 0f && Time.time >= returnAt) ReturnWithHelp();
            return;
        }
        float dt = Time.deltaTime;
        // Пришедший из глубины церкви, отпущенный с собрания, исчезает вдали от героя
        if (transient && mode == Mode.Calm && (player == null || Flat(player.transform.position - transform.position).magnitude > 45f))
        { Destroy(gameObject); return; }
        modeTime += dt;
        bool stunned = status != null && status.HasFlag(StatusFlag.Stunned);
        Vector3 move = Vector3.zero;

        if (Time.time >= nextSense) { nextSense = Time.time + 0.3f; Sense(); }

        if (!stunned)
        {
            switch (mode)
            {
                case Mode.Calm: move = UpdateCalm(dt); break;
                case Mode.Stalk: move = UpdateStalk(dt); break;
                case Mode.Watch: move = UpdateWatch(dt); break;
                case Mode.Flee: move = UpdateFlee(dt); break;
                case Mode.Dagger: move = UpdateDagger(dt); break;
                case Mode.Magic: move = UpdateMagic(dt); break;
                case Mode.Gather: move = UpdateGather(dt); break;
                case Mode.Pray: UpdatePray(dt); break;
            }
        }
        UpdateAttack();

        knock = Vector3.Lerp(knock, Vector3.zero, 1f - Mathf.Exp(-6f * dt));
        if (cc.isGrounded && verticalVel < 0f) verticalVel = -2f;
        verticalVel += gravity * dt;
        if (cc.enabled) cc.Move((move + knock + Vector3.up * verticalVel) * dt);

        // Анимация
        float sp = Flat(move).magnitude;
        float target = sp < 0.05f ? 0f : sp <= walkSpeed + 0.05f ? sp / Mathf.Max(0.1f, walkSpeed) : 1f + Mathf.Clamp01((sp - walkSpeed) / Mathf.Max(0.1f, runSpeed - walkSpeed));
        animSpeed = Mathf.Lerp(animSpeed, target, 1f - Mathf.Exp(-8f * dt));
        if (animator != null)
        {
            animator.SetFloat(SpeedHash, animSpeed);
            // Темп шага под реальную скорость (атаки и стойка — обычный темп)
            animator.speed = Time.time < actionEnd || sp < 0.05f ? 1f
                : Mathf.Clamp(sp <= walkSpeed + 0.05f ? sp / animWalkSpeed : sp / animRunSpeed, 0.6f, 1.6f);
        }
    }

    void SetMode(Mode m) { mode = m; modeTime = 0f; route.Clear(); hasGoal = false; stuckTimer = 0f; stuckPos = transform.position; }

    void Sense()
    {
        if (player == null) return;
        bool playerDead = player.Health.IsDead;
        float d = Flat(player.transform.position - transform.position).magnitude;

        if (IsHostile)
        {
            if (playerDead) { CalmDown(); return; }
            if (mode != Mode.Flee)
            {
                if (d > calmDownDistance) { if (farSince < 0f) farSince = Time.time; else if (Time.time - farSince > 8f) CalmDown(); }
                else farSince = -1f;
            }
            return;
        }

        if (mode == Mode.Calm && !playerDead && Time.time >= nextStalk && d < noticeRange && SeesPlayer())
        {
            nextStalk = Time.time + Random.Range(stalkCooldown.x, stalkCooldown.y);
            if (Random.value < stalkChance) SetMode(Mode.Stalk);
        }
    }

    // ---------------- Собрание в церкви ----------------
    /// <summary>Колокол: идти на собрание — к воротам (yard), затем внутрь на своё место.</summary>
    /// <param name="vanish">Дойдя до места (дверь в глубину), скрыться в церкви.</param>
    public void Gather(Vector3 yard, Vector3 slot, Vector3 facing, bool vanish = false)
    {
        if (mode == Mode.Dead || IsHostile) return;
        gatherYard = yard; gatherSlot = slot; gatherFacing = facing;
        gatherInside = false;
        gatherVanish = vanish;
        SetMode(Mode.Gather);
    }

    /// <summary>Сразу стоит на месте (вышедшие из глубины церкви).</summary>
    public void PlaceAtSlot(Vector3 slot, Vector3 facing)
    {
        gatherSlot = slot; gatherFacing = facing;
        if (cc != null) cc.enabled = false;
        transform.SetPositionAndRotation(slot, Quaternion.LookRotation(facing));
        if (cc != null) cc.enabled = true;
        SetMode(Mode.Pray);
    }

    /// <summary>Собрание кончилось — расходятся по своим делам.</summary>
    public void Dismiss()
    {
        if (!IsGathering) return;
        if (hiddenInside) ShowFromChurch();
        Leave();
        idleUntil = Time.time + Random.Range(0f, 6f);
    }

    Vector3 UpdateGather(float dt)
    {
        if (modeTime > 300f) { PlaceAtSlotSoft(); return Vector3.zero; }
        if (!gatherInside)
        {
            if (Flat(gatherYard - transform.position).magnitude < 2.5f) { gatherInside = true; stuckTimer = 0f; stuckPos = transform.position; }
            else { if (Stuck(dt)) route.Clear(); return Steer(route.Direction(transform.position, gatherYard), walkSpeed, dt); }
        }
        // Внутри — напрямую на своё место
        Vector3 to = Flat(gatherSlot - transform.position);
        if (to.magnitude < 0.45f || Stuck(dt)) { SetMode(Mode.Pray); if (gatherVanish) HideInChurch(); return Vector3.zero; }
        return Steer(to, walkSpeed * 0.85f, dt);
    }

    void HideInChurch()
    {
        if (hideR == null)
        {
            hideR = GetComponentsInChildren<Renderer>(true); hideC = GetComponentsInChildren<Collider>(true);
            hideROn = new bool[hideR.Length]; hideCOn = new bool[hideC.Length];
        }
        for (int i = 0; i < hideR.Length; i++) { hideROn[i] = hideR[i] != null && hideR[i].enabled; if (hideR[i] != null) hideR[i].enabled = false; }
        for (int i = 0; i < hideC.Length; i++) { hideCOn[i] = hideC[i] != null && hideC[i].enabled; if (hideC[i] != null) hideC[i].enabled = false; }
        if (animator != null) animator.enabled = false;
        actor.enabled = false;
        hiddenInside = true;
    }

    void ShowFromChurch()
    {
        hiddenInside = false;
        if (hideR != null)
        {
            for (int i = 0; i < hideR.Length; i++) if (hideR[i] != null && hideROn[i]) hideR[i].enabled = true;
            for (int i = 0; i < hideC.Length; i++) if (hideC[i] != null && hideCOn[i]) hideC[i].enabled = true;
        }
        if (animator != null) animator.enabled = true;
        actor.enabled = true;
        verticalVel = 0f;
        transform.rotation = Quaternion.LookRotation(-gatherFacing);   // выходит лицом к воротам
    }

    void PlaceAtSlotSoft() => SetMode(Mode.Pray);

    void UpdatePray(float dt)
    {
        // Стоят лицом к алтарю; подошедшего героя молча провожают взглядом
        if (player != null && !player.Health.IsDead)
        {
            Vector3 to = Flat(player.transform.position - transform.position);
            if (to.magnitude < 7f && SeesPlayer()) { Face(to, dt * 0.7f); return; }
        }
        Face(gatherFacing, dt * 0.5f);
    }

    bool SeesPlayer() => player != null && Actor.LineOfSight(actor.Eye, player.View.position, transform, player.transform);

    // ---------------- Мирная жизнь ----------------
    Vector3 UpdateCalm(float dt)
    {
        if (!hasGoal)
        {
            if (Time.time < idleUntil) { if (Random.value < dt * 0.2f) transform.Rotate(0f, Random.Range(-60f, 60f), 0f); return Vector3.zero; }
            if (PickWanderGoal(out goal)) { hasGoal = true; route.Clear(); }
            else { idleUntil = Time.time + 3f; return Vector3.zero; }
        }
        if (Flat(goal - transform.position).magnitude < 1.2f || Stuck(dt))
        {
            hasGoal = false;
            idleUntil = Time.time + Random.Range(4f, 14f);
            return Vector3.zero;
        }
        return Steer(route.Direction(transform.position, goal), walkSpeed, dt);
    }

    /// <summary>Куда пойти: город, деревня, логово, заброшка или церковь.</summary>
    bool PickWanderGoal(out Vector3 p)
    {
        float r = Random.value;
        if (r < 0.25f && Church != null && Settlement.GroundAt(Church.position + Random.insideUnitSphere.Flat() * 12f, out p)) return true;
        if (r < 0.45f && ruins.Count > 0)
        {
            Vector3 c = ruins[Random.Range(0, ruins.Count)];
            if (Settlement.GroundAt(c + Random.insideUnitSphere.Flat() * 6f, out p)) return true;
        }
        var zones = Settlement.All;
        if (zones.Count > 0 && zones[Random.Range(0, zones.Count)].RandomPoint(out p, 0.85f)) return true;
        return Settlement.GroundAt(transform.position + Random.insideUnitSphere.Flat() * 25f, out p);
    }

    /// <summary>Случайное место по всему миру (не церковь): город, деревня, логово или заброшка.</summary>
    public static bool RandomPlace(out Vector3 p)
    {
        ScanRuins();
        for (int i = 0; i < 6; i++)
        {
            if (ruins.Count > 0 && Random.value < 0.35f)
            {
                Vector3 c = ruins[Random.Range(0, ruins.Count)];
                if (Settlement.GroundAt(c + Random.insideUnitSphere.Flat() * 8f, out p)) return true;
                continue;
            }
            var zones = Settlement.All;
            if (zones.Count > 0 && zones[Random.Range(0, zones.Count)].RandomPoint(out p, 0.9f)) return true;
        }
        p = Vector3.zero;
        return false;
    }

    static void ScanRuins()
    {
        if (ruinsScanned) return;
        ruinsScanned = true;
        foreach (var t in FindObjectsByType<Transform>(FindObjectsSortMode.None))
        {
            string n = t.name.ToLowerInvariant();
            if ((n.Contains("ruin") || n.Contains("destroyed") || n.Contains("abandoned")) && t.GetComponentInChildren<Renderer>() != null
                && !(t.parent != null && ruinsHasParent(t)))
                ruins.Add(t.position);
        }
    }
    static bool ruinsHasParent(Transform t)
    {
        for (var p = t.parent; p != null; p = p.parent)
        {
            string n = p.name.ToLowerInvariant();
            if (n.Contains("ruin") || n.Contains("destroyed") || n.Contains("abandoned")) return true;
        }
        return false;
    }

    // ---------------- Слежка ----------------
    Vector3 PlayerForward()
    {
        Vector3 f = player.View.forward; f.y = 0f;
        return f.sqrMagnitude > 0.01f ? f.normalized : player.transform.forward;
    }

    Vector3 UpdateStalk(float dt)
    {
        if (player == null || player.Health.IsDead || modeTime > 45f) { Leave(); return Vector3.zero; }
        Vector3 pp = player.transform.position, f = PlayerForward();
        Vector3 to = Flat(transform.position - pp);
        float d = to.magnitude;
        if (d > noticeRange * 1.6f) { Leave(); return Vector3.zero; }
        Vector3 behind = pp - f * behindDistance;
        Vector3 target = behind;
        // Впереди игрока — обходит сбоку, проходя мимо почти вплотную
        if (Vector3.Dot(f, to) > -0.2f * d && d < 9f)
        {
            Vector3 side = Vector3.Cross(Vector3.up, f);
            if (Vector3.Dot(side, to) < 0f) side = -side;
            target = pp + side * 1.4f - f * 0.6f;
        }
        bool behindHim = Vector3.Dot(f, to) < -0.5f * d;
        if ((behindHim && d < behindDistance + 1.2f) || Flat(behind - transform.position).magnitude < 0.7f) { SetMode(Mode.Watch); return Vector3.zero; }
        return Steer(Flat(target - transform.position).magnitude < 3f ? Flat(target - transform.position) : route.Direction(transform.position, target), walkSpeed, dt);
    }

    Vector3 UpdateWatch(float dt)
    {
        if (player == null || player.Health.IsDead) { Leave(); return Vector3.zero; }
        Vector3 to = Flat(player.transform.position - transform.position);
        float d = to.magnitude;
        if (d > leaveDistance || modeTime > maxWatchTime) { Leave(); return Vector3.zero; }
        Face(to, dt);
        // Слишком близко — медленно отступает, не сводя глаз
        if (d < 1.6f) return -to.normalized * walkSpeed * 0.6f;
        // Игрок отошёл — делает пару шагов следом, чтобы не терять из виду
        if (d > 9f || !SeesPlayer()) return Steer(route.Direction(transform.position, player.transform.position), walkSpeed * 0.8f, dt, false);
        return Vector3.zero;
    }

    void Leave()
    {
        SetMode(Mode.Calm);
        idleUntil = 0f;
        nextStalk = Time.time + Random.Range(stalkCooldown.x, stalkCooldown.y);
    }

    // ---------------- Ответ на удар ----------------
    void HandleDamaged(DamageInfo info, DamageResult r)
    {
        if (mode == Mode.Dead || r.ignored) return;
        if (r.dealt > 0f) CombatVfx.Flash(transform.position + Vector3.up * 1.2f, 0.35f, CombatVfx.BloodColor, 0.25f);
        if (info.sourceTeam != Team.Player || IsHostile) return;
        var choice = response;
        if (choice == Response.Random)
        {
            float v = Random.value;
            choice = v < 0.34f ? Response.Flee : v < 0.67f ? Response.Dagger : Response.Magic;
        }
        BecomeHostile(choice);
    }

    /// <summary>Ополчиться на игрока: бегство к церкви, кинжал или магия.</summary>
    public void BecomeHostile(Response how)
    {
        if (mode == Mode.Dead) return;
        if (how == Response.Random) how = Random.value < 0.5f ? Response.Dagger : Response.Magic;
        farSince = -1f;
        nextAttack = Time.time + Random.Range(0.4f, 1f);
        switch (how)
        {
            case Response.Flee: SetMode(Mode.Flee); break;
            case Response.Dagger: SetMode(Mode.Dagger); break;
            default: SetMode(Mode.Magic); break;
        }
        if (daggerVisual != null) daggerVisual.SetActive(mode == Mode.Dagger);
    }

    void CalmDown()
    {
        if (daggerVisual != null) daggerVisual.SetActive(false);
        attackAt = -1f;
        SetMode(Mode.Calm);
        hasGoal = Church != null && Settlement.GroundAt(Church.position, out goal);
        nextStalk = Time.time + stalkCooldown.y;
    }

    Vector3 UpdateFlee(float dt)
    {
        // Бежит в церковь: проходит через ворота внутрь, скрывается и выходит с подмогой
        var cg = ChurchGathering.Instance;
        if (!soughtHelp && cg != null && modeTime < 60f && cg.InsidePoint(out Vector3 inside, out Vector3 outward))
        {
            Vector3 to = Flat(inside - transform.position);
            if (to.magnitude < 9f && cg.gate != null && !cg.gate.IsOpen) cg.gate.Open();
            if (to.magnitude < 0.9f) { EnterForHelp(outward); return Vector3.zero; }
            if (Stuck(dt) && to.magnitude < 4f) { EnterForHelp(outward); return Vector3.zero; }
            return Steer(to.magnitude < 5f ? to : route.Direction(transform.position, inside), runSpeed, dt);
        }
        if (Church == null) { Summon(); return Vector3.zero; }
        Vector3 c = Church.position;
        if (Flat(c - transform.position).magnitude < 9f || modeTime > 90f) { Summon(); return Vector3.zero; }
        return Steer(route.Direction(transform.position, c), runSpeed, dt);
    }

    void EnterForHelp(Vector3 outward)
    {
        soughtHelp = true;
        gatherFacing = -outward;          // ShowFromChurch разворачивает лицом наружу
        HideInChurch();
        returnAt = Time.time + Random.Range(4f, 6.5f);
        TownLaw.Notice("The false priest runs into the church");
    }

    /// <summary>Вышел из церкви с братьями: они идут следом, все ополчаются.</summary>
    void ReturnWithHelp()
    {
        returnAt = -1f;
        ShowFromChurch();
        var pop = FindFirstObjectByType<WorldPopulation>();
        int n = pop != null ? pop.SummonFromChurch(2, false) : 0;
        foreach (var c in All.ToArray())
            if (c != this && !c.IsDead && !c.IsHostile && Flat(c.transform.position - transform.position).magnitude < 40f) c.BecomeHostile(Response.Random);
        TownLaw.Notice(n > 0 ? "He comes back out, and he is not alone" : "He comes back out with a knife");
        BecomeHostile(Random.value < 0.5f ? Response.Dagger : Response.Magic);
    }

    /// <summary>Главный культист: чёрное облачение, выше ростом, крепче и опаснее магией.</summary>
    public void MakeLeader(Material robe, float scale)
    {
        if (IsLeader) return;
        IsLeader = true;
        gameObject.name = "Cultist Leader";
        if (robe != null)
            foreach (var r in GetComponentsInChildren<Renderer>(true))
            {
                if (daggerVisual != null && r.transform.IsChildOf(daggerVisual.transform)) continue;
                var mats = r.sharedMaterials;
                for (int i = 0; i < mats.Length; i++) mats[i] = robe;
                r.sharedMaterials = mats;
            }
        transform.localScale *= Mathf.Max(0.5f, scale);
        if (health != null) { health.maxHealth *= 1.6f; health.Heal(health.maxHealth); }
        response = Response.Magic;
        spellDamage *= 1.2f;
        castCooldown += new Vector2(0.4f, 0.4f);
    }

    /// <summary>Слабее и реже бьёт (засада у церкви не должна быть мясорубкой).</summary>
    public void Soften(float damageMul, float stunMul, float cooldownAdd)
    {
        daggerDamage *= damageMul;
        spellDamage *= damageMul;
        spellStun *= stunMul;
        spellPushTime *= stunMul;
        daggerCooldown += new Vector2(cooldownAdd, cooldownAdd);
        castCooldown += new Vector2(cooldownAdd, cooldownAdd);
        nextAttack = Mathf.Max(nextAttack, Time.time + 1.5f);
    }

    /// <summary>Добежал до церкви: зовёт братьев (остальные культисты ополчаются, недостающие выходят из церкви).</summary>
    void Summon()
    {
        foreach (var c in All.ToArray())
            if (c != this && !c.IsDead && !c.IsHostile) c.BecomeHostile(Response.Random);
        var pop = FindFirstObjectByType<WorldPopulation>();
        int spawned = pop != null ? pop.SummonCultists() : 0;
        TownLaw.Notice(spawned > 0 ? "The false priests come out of the church" : "The false priests are hunting you");
        BecomeHostile(Response.Random);
    }

    // ---------------- Кинжал ----------------
    Vector3 UpdateDagger(float dt)
    {
        if (player == null) return Vector3.zero;
        Vector3 to = Flat(player.transform.position - transform.position);
        float d = to.magnitude;
        if (attackAt > 0f || Time.time < actionEnd) { Face(to, dt); return Vector3.zero; }
        if (d <= daggerRange)
        {
            Face(to, dt);
            if (Time.time >= nextAttack && Vector3.Angle(transform.forward, to) < 35f) StartAttack(0, daggerWindup, 0.9f);
            return Vector3.zero;
        }
        return Steer(d > 3f ? route.Direction(transform.position, player.transform.position) : to, d > 4f ? runSpeed : walkSpeed * 1.4f, dt);
    }

    // ---------------- Магия ----------------
    Vector3 UpdateMagic(float dt)
    {
        if (player == null) return Vector3.zero;
        Vector3 to = Flat(player.transform.position - transform.position);
        float d = to.magnitude;
        if (attackAt > 0f || Time.time < actionEnd) { Face(to, dt); return Vector3.zero; }
        bool sees = SeesPlayer();
        if (d <= castRange && sees)
        {
            Face(to, dt);
            if (Time.time >= nextAttack && Vector3.Angle(transform.forward, to) < 30f) { StartAttack(1, castWindup, 1.1f); return Vector3.zero; }
            if (d < preferredRange * 0.6f) return Steer(-to, walkSpeed, dt, false);   // держит дистанцию
            return Vector3.zero;
        }
        return Steer(route.Direction(transform.position, player.transform.position), d > castRange * 1.5f ? runSpeed : walkSpeed * 1.3f, dt);
    }

    void StartAttack(int kind, float windup, float total)
    {
        attackKind = kind;
        attackAt = Time.time + windup;
        actionEnd = Time.time + total;
        if (animator != null) { animator.SetInteger(AttackIndexHash, kind); animator.SetTrigger(AttackHash); }
        if (kind == 0 && Sfx.Has(SoundKeys.DaggerSwing)) Sfx.Play(SoundKeys.DaggerSwing, transform.position + Vector3.up * 1.3f, 0.7f, 0.95f, 1.5f, 18f);
        if (kind == 1) CombatVfx.Flash(HandPos(), 0.25f, CombatVfx.CurseColor, windup);
    }

    Vector3 HandPos() => castHand != null ? castHand.position : transform.position + Vector3.up * 1.4f + transform.forward * 0.5f;

    void UpdateAttack()
    {
        if (attackAt < 0f || Time.time < attackAt) return;
        attackAt = -1f;
        bool stunned = status != null && status.HasFlag(StatusFlag.Stunned);
        if (stunned || player == null || player.Health.IsDead || mode == Mode.Dead) return;
        if (attackKind == 0)
        {
            nextAttack = Time.time + Random.Range(daggerCooldown.x, daggerCooldown.y);
            Vector3 to = Flat(player.transform.position - transform.position);
            if (to.magnitude > daggerRange + 0.5f || Vector3.Angle(transform.forward, to) > 70f) return;
            var info = new DamageInfo
            {
                amount = daggerDamage, source = gameObject, sourceTeam = Team.Enemy, kind = DamageKind.Melee,
                point = player.View.position - Vector3.up * 0.4f, direction = to.normalized, canBeParried = true,
            };
            var r = player.Health.TakeDamage(info);
            if (r.dealt > 0f && Sfx.Has(SoundKeys.DaggerHit)) Sfx.Play(SoundKeys.DaggerHit, info.point, 0.8f, 0.9f, 1.5f, 18f);
        }
        else
        {
            nextAttack = Time.time + Random.Range(castCooldown.x, castCooldown.y);
            CultistSpell.Launch(this, HandPos(), player);
        }
    }

    /// <summary>Сгусток попал: урон, медленный толчок, оглушение с головокружением, минус Огонёк.</summary>
    public void ApplySpell(PlayerCombat target, Vector3 from)
    {
        if (target == null || target.Health.IsDead) return;
        Vector3 dir = Flat(target.transform.position - from);
        if (dir.sqrMagnitude < 0.01f) dir = transform.forward;
        dir.Normalize();
        var r = target.Health.TakeDamage(new DamageInfo
        {
            amount = spellDamage, source = gameObject, sourceTeam = Team.Enemy, kind = DamageKind.Environment,
            point = target.View.position, direction = dir, stun = spellStun,
        });
        if (r.ignored || r.parried) return;
        if (target.Controller != null)
        {
            target.Controller.Push(dir * spellPushSpeed, spellPushTime);
            target.Controller.AddDizzy(spellStun + 1.2f);
        }
        if (spellEmberDrain > 0 && target.Ember.CanSpend(1)) target.Ember.Spend(Mathf.Min(spellEmberDrain, target.Ember.Current));
        CombatVfx.Flash(target.View.position + target.View.forward * 0.5f, 0.6f, CombatVfx.CurseColor, 0.4f);
    }

    // ---------------- Движение ----------------
    Vector3 Steer(Vector3 dir, float speed, float dt, bool face = true)
    {
        dir.y = 0f;
        if (dir.sqrMagnitude < 0.0001f) return Vector3.zero;
        dir.Normalize();
        if (Blocked(dir))
        {
            Vector3 l = Quaternion.Euler(0f, -50f, 0f) * dir, r = Quaternion.Euler(0f, 50f, 0f) * dir;
            if (!Blocked(l)) dir = l; else if (!Blocked(r)) dir = r;
        }
        if (face) Face(dir, dt);
        return dir * speed;
    }

    void Face(Vector3 dir, float dt)
    {
        dir.y = 0f;
        if (dir.sqrMagnitude < 0.0001f) return;
        transform.rotation = Quaternion.RotateTowards(transform.rotation, Quaternion.LookRotation(dir), turnSpeed * dt);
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

    bool Stuck(float dt)
    {
        stuckTimer += dt;
        if (stuckTimer < 4f) return false;
        bool stuck = Flat(transform.position - stuckPos).magnitude < 0.8f;
        stuckTimer = 0f; stuckPos = transform.position;
        return stuck;
    }

    public void ApplyKnockback(Vector3 velocity, float stunSeconds)
    {
        if (mode == Mode.Dead) return;
        knock += velocity;
        if (stunSeconds > 0f && status != null) status.SetFlag(StatusFlag.Stunned, stunSeconds);
        attackAt = -1f;
    }

    // ---------------- Смерть ----------------
    void HandleDeath(DamageInfo info)
    {
        SetMode(Mode.Dead);
        cc.enabled = false;
        attackAt = -1f;
        CombatVfx.Flash(transform.position + Vector3.up, 1f, CombatVfx.BloodColor, 0.5f);
        if (animator != null) animator.speed = 1f;
        CombatVfx.Run(FallOver());
        Destroy(gameObject, 14f);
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
        yield return new WaitForSeconds(10f);
        float sink = 0f;
        while (sink < 1f && this != null)
        {
            sink += Time.deltaTime;
            transform.position += Vector3.down * Time.deltaTime * 0.6f;
            yield return null;
        }
    }

    static Vector3 Flat(Vector3 v) { v.y = 0f; return v; }
}

static class CultistVectorExt
{
    public static Vector3 Flat(this Vector3 v) { v.y = 0f; return v; }
}
