using UnityEngine;

/// <summary>
/// Враг ближнего боя с простой тактикой.
///
/// Вне боя: стоит (оглядывается), бродит вокруг своей точки (patrolRadius).
/// Замечает игрока глазами (конус sightAngle, дальность sightRange, проверка прямой видимости)
/// или «слышит» вплотную (hearRange), либо когда получает урон.
/// В бою: подходит шагом (бег — только если далеко и есть runSpeed), кружит вокруг игрока,
/// атакует по очереди с другими (одновременно замахивается только один враг),
/// после удара/при попадании/при низком здоровье отходит назад.
/// Теряет игрока, если не видит его loseSightTime секунд: идёт к последней известной точке,
/// оглядывается, возвращается домой.
///
/// Атакует только когда игрок в бою (взял оружие) — безоружного игнорирует.
///
/// Цель — любой враждебный Actor (см. Actor.Hostile): монстры бьют игрока, селян и рыцарей;
/// рыцари (faction = Guard) — монстров, а игрока только если он вне закона (TownLaw).
/// Рыцари слышат тревогу (TownLaw.OnFight) и бегут к ближайшему бою; бой монстров видят вокруг себя.
/// SetHome — переносит «дом» (так ходят стаи монстров и патрули рыцарей).
///
/// Вид: с Animator — параметры Speed (0 стоит, 1 шаг, 2 бег), MoveDir (1 вперёд, −1 назад — скорость
/// состояния Locomotion), Attack (trigger), AttackIndex (int). Без Animator — капсула с подсветкой.
/// Настраивает Tools ▸ Combat ▸ Setup Enemies.
/// </summary>
[RequireComponent(typeof(CharacterController), typeof(Health), typeof(StatusController))]
public class SimpleMeleeEnemy : MonoBehaviour, IKnockbackReceiver
{
    enum State { Idle, Patrol, Alert, Approach, Circle, Windup, Strike, Recover, BackOff, Search, Return, Stunned, Dead, Respond }

    [Header("Side")]
    public Faction faction = Faction.Monster;
    [Tooltip("Guards: run to fights within this distance")]
    public float respondRange = 75f;

    [Header("Movement")]
    public float walkSpeed = 1.4f;
    [Tooltip("0 = never runs. Runs only toward a distant player")]
    public float runSpeed = 0f;
    [Tooltip("Runs only when the player is farther than this")]
    public float runDistance = 8f;
    public float turnSpeed = 300f;
    public float gravity = -20f;

    [Header("Patrol")]
    public float patrolRadius = 6f;
    public Vector2 idleTime = new Vector2(2.5f, 6f);

    [Header("Senses")]
    public float sightRange = 13f;
    [Tooltip("Full view cone angle, degrees")]
    public float sightAngle = 130f;
    [Tooltip("Notices the player at any angle within this distance")]
    public float hearRange = 2.5f;
    [Tooltip("Loses the player after not seeing them for this long (s)")]
    public float loseSightTime = 3.5f;
    [Tooltip("Gives up the chase beyond this distance")]
    public float loseRange = 24f;
    public float eyeHeight = 1.6f;

    [Header("Attack")]
    public float damage = 5f;
    public float attackRange = 1.9f;
    [Tooltip("Windup: the window in which the player sees the tell and can parry or dodge")]
    public float windupTime = 0.75f;
    public float recoverTime = 1.1f;
    public float hitAngle = 70f;
    [Tooltip("Pause between attacks (s), random in range")]
    public Vector2 attackCooldown = new Vector2(1.2f, 2.6f);

    [Header("Tactics")]
    [Tooltip("Chance to back off after own attack")]
    [Range(0f, 1f)] public float backOffAfterAttack = 0.45f;
    [Tooltip("Chance to back off when hit")]
    [Range(0f, 1f)] public float backOffWhenHit = 0.3f;
    [Tooltip("Below this health share the enemy keeps its distance more often")]
    [Range(0f, 1f)] public float cautiousHealth = 0.35f;
    [Tooltip("Distance kept while circling, on top of attackRange")]
    public float circleDistance = 1.6f;

    [Header("Visuals")]
    public Renderer bodyRenderer;
    public Color baseColor = new Color(0.18f, 0.16f, 0.15f);
    public Color windupColor = new Color(1f, 0.3f, 0.05f);
    public Color stunColor = new Color(0.9f, 0.85f, 0.4f);

    [Header("Animated model (optional)")]
    public Animator animator;
    [Tooltip("Number of attacks in the controller (AttackIndex is random)")]
    public int attackVariants = 1;
    [Tooltip("Hips bone: its XZ motion is cancelled so walk clips do not pull the model off the capsule")]
    public Transform hipsBone;
    [Tooltip("Move speed at which the walk clip plays at normal speed")]
    public float animWalkSpeed = 1.4f;
    [Tooltip("Move speed at which the run clip plays at normal speed")]
    public float animRunSpeed = 3.4f;
    public Color modelWindupTint = new Color(1f, 0.55f, 0.35f);
    public Color modelHurtTint = new Color(1f, 0.35f, 0.3f);

    /// <summary>Заметил игрока / начал замах / нанёс удар (true — попал) — для звука.</summary>
    public event System.Action OnAlert, OnWindup;
    public event System.Action<bool> OnStrike;
    public bool IsMoving => cc != null && cc.enabled && new Vector2(cc.velocity.x, cc.velocity.z).sqrMagnitude > 0.04f;
    public float CurrentSpeed => cc != null && cc.enabled ? new Vector2(cc.velocity.x, cc.velocity.z).magnitude : 0f;

    public Actor Target => target;
    public bool InCombat => engaged;
    public bool IsDead => state == State.Dead;

    // На игрока одновременно замахивается только один — остальные кружат
    static readonly System.Collections.Generic.Dictionary<Actor, SimpleMeleeEnemy> tokens = new System.Collections.Generic.Dictionary<Actor, SimpleMeleeEnemy>();
    Actor tokenTarget;

    State state = State.Idle;
    float stateTime, stateDuration;
    CharacterController cc;
    Health health;
    StatusController status;
    Actor actor, target;
    PlayerCombat player;
    float nextRetarget;
    Vector3 knockVelocity;
    float verticalVel;
    MaterialPropertyBlock mpb;
    Vector3 visualBaseScale;
    Renderer[] modelRenderers;
    Color[] modelBaseColors;
    Vector3 hipsBindPos;
    float animSpeed, animDir = 1f;

    Vector3 home, moveTarget, lastKnownPos;
    float lastSeenTime = -999f, nextSenseTime, nextAttackTime;
    bool canSee, engaged, wantsAttack, provoked;
    float circleSign = 1f, lookYaw;
    Vector3 stuckCheckPos; float stuckTimer;
    float hurtFlash;

    static readonly int SpeedHash = Animator.StringToHash("Speed");
    static readonly int MoveDirHash = Animator.StringToHash("MoveDir");
    static readonly int CalmHash = Animator.StringToHash("Calm");
    bool hasCalmParam;
    static readonly int AttackHash = Animator.StringToHash("Attack");
    static readonly int AttackIndexHash = Animator.StringToHash("AttackIndex");
    bool hasMoveDirParam;

    void Awake()
    {
        cc = GetComponent<CharacterController>();
        health = GetComponent<Health>();
        status = GetComponent<StatusController>();
        health.team = faction == Faction.Monster ? Team.Enemy : Team.Neutral;
        actor = GetComponent<Actor>();
        if (actor == null) actor = gameObject.AddComponent<Actor>();
        actor.faction = faction;
        actor.eyeHeight = eyeHeight;
        mpb = new MaterialPropertyBlock();
        home = transform.position;
        if (animator != null)
        {
            animator.applyRootMotion = false;
            animator.cullingMode = AnimatorCullingMode.AlwaysAnimate;
            foreach (var p in animator.parameters) { if (p.nameHash == MoveDirHash) hasMoveDirParam = true; if (p.nameHash == CalmHash) hasCalmParam = true; }
            modelRenderers = animator.GetComponentsInChildren<Renderer>();
            modelBaseColors = new Color[modelRenderers.Length];
            for (int i = 0; i < modelRenderers.Length; i++)
            {
                var m = modelRenderers[i].sharedMaterial;
                modelBaseColors[i] = m != null && m.HasProperty("_BaseColor") ? m.GetColor("_BaseColor")
                                   : m != null && m.HasProperty("_Color") ? m.GetColor("_Color") : Color.white;
            }
            if (hipsBone != null) hipsBindPos = hipsBone.localPosition;
            return;
        }
        if (bodyRenderer == null) bodyRenderer = GetComponentInChildren<Renderer>();
        if (bodyRenderer != null) visualBaseScale = bodyRenderer.transform.localScale;
    }

    void OnEnable()
    {
        health.OnDeath += HandleDeath; health.OnDamaged += HandleDamaged;
        if (faction == Faction.Guard) TownLaw.OnFight += HandleFight;
    }

    void OnDisable()
    {
        health.OnDeath -= HandleDeath; health.OnDamaged -= HandleDamaged; ReleaseToken();
        TownLaw.OnFight -= HandleFight;
    }

    void Start()
    {
        player = FindFirstObjectByType<PlayerCombat>();
        if (player != null && player.GetComponent<Actor>() == null) player.gameObject.AddComponent<Actor>().faction = Faction.Player;
        nextSenseTime = Time.time + Random.value * 0.2f;
        EnterIdle();
    }

    /// <summary>Новый «дом»: вокруг него бродит; если далеко — идёт туда (стаи, патрули).</summary>
    public void SetHome(Vector3 newHome, float radius)
    {
        home = newHome;
        patrolRadius = radius;
        if (!engaged && (state == State.Idle || state == State.Patrol) && Flat(home - transform.position).magnitude > radius * 1.2f)
            EnterReturn();
    }

    public Vector3 Home => home;

    /// <summary>Тревога: рыцарь бежит к бою, если свободен и бой недалеко.</summary>
    void HandleFight(Vector3 pos, Actor attacker)
    {
        if (state == State.Dead || engaged || IsBusy()) return;
        if (Flat(pos - transform.position).magnitude > respondRange) return;
        // Нападающий рядом — сразу в бой
        if (attacker != null && attacker.IsAlive && CanTarget(attacker)
            && Flat(attacker.transform.position - transform.position).magnitude < sightRange)
        {
            Engage(attacker);
            return;
        }
        moveTarget = pos;
        SetState(State.Respond);
        OnAlert?.Invoke();
    }

    /// <summary>Помочь своим: атаковать указанного врага, если свободен (стая, отряд).</summary>
    public void Assist(Actor enemy)
    {
        if (state == State.Dead || engaged || IsBusy() || !CanTarget(enemy)) return;
        Engage(enemy);
    }

    bool CanTarget(Actor a)
    {
        if (a == null || a == actor || !a.IsAlive || !actor.HostileTo(a)) return false;
        // Монстры не трогают безоружного игрока; рыцари бьют преступника в любом случае
        if (a.IsPlayer && faction == Faction.Monster && !a.IsArmedPlayer) return false;
        return true;
    }

    void Engage(Actor a)
    {
        target = a;
        actor.currentTarget = a;
        lastKnownPos = a.transform.position; lastSeenTime = Time.time;
        if (!engaged) { engaged = true; SetState(State.Alert, 0.35f); }
    }

    Vector3 TargetEye => target == null ? transform.position
        : target.IsPlayer && player != null && target.transform == player.transform ? player.View.position : target.Eye;

    void HandleDamaged(DamageInfo info, DamageResult r)
    {
        if (r.dealt > 0f) hurtFlash = 1f;
        if (state == State.Dead) return;
        // Ударили рыцаря — это преступление (сначала закон, потом ответ)
        if (info.sourceTeam == Team.Player && faction == Faction.Guard) TownLaw.ReportAssault(actor);
        var attacker = info.source != null ? info.source.GetComponentInParent<Actor>() : null;
        if (attacker != null && CanTarget(attacker) && (target == null || !engaged || Random.value < 0.5f))
            target = attacker;
        if (target == null) return;
        provoked = true;
        lastKnownPos = target.transform.position; lastSeenTime = Time.time;
        if (!engaged) { Engage(target); SetState(State.Alert, 0.25f); return; }
        // Не прерываем замах — иначе спам ударов отменял бы любую атаку
        if (state != State.Windup && state != State.Strike && state != State.Stunned
            && Random.value < (IsCautious ? backOffWhenHit * 2f : backOffWhenHit))
            StartBackOff();
    }

    bool IsCautious => health.maxHealth > 0f && health.Current / health.maxHealth < cautiousHealth;

    void SetState(State s, float duration = 0f)
    {
        if (state == State.Windup && s != State.Strike) ReleaseToken();
        if (state == State.Strike) ReleaseToken();
        if (s != State.Patrol) detouring = false;
        state = s; stateTime = 0f; stateDuration = duration;
        if (s == State.Alert) OnAlert?.Invoke();
        else if (s == State.Windup) OnWindup?.Invoke();
        stuckTimer = 0f; stuckCheckPos = transform.position;
    }

    // Токен атаки нужен только против игрока (честный бой); NPC бьют без очереди, но с кулдауном
    bool TokenFree => target == null || !target.IsPlayer
        || !tokens.TryGetValue(target, out var h) || h == null || h == this || h.state == State.Dead;

    void TakeToken()
    {
        if (target == null || !target.IsPlayer) return;
        ReleaseToken();
        tokens[target] = this; tokenTarget = target;
    }

    void ReleaseToken()
    {
        if (tokenTarget != null && tokens.TryGetValue(tokenTarget, out var h) && h == this) tokens.Remove(tokenTarget);
        tokenTarget = null;
    }

    // ---------------- Главный цикл ----------------
    void Update()
    {
        if (state == State.Dead) return;
        float dt = Time.deltaTime;
        stateTime += dt;

        if (status.HasFlag(StatusFlag.Stunned) && state != State.Stunned) SetState(State.Stunned);

        if (Time.time >= nextSenseTime) { Sense(); nextSenseTime = Time.time + 0.15f; }
        bool targetable = target != null && CanTarget(target);

        Vector3 toPlayer = Vector3.zero; float dist = float.MaxValue;
        if (targetable)
        {
            toPlayer = target.transform.position - transform.position; toPlayer.y = 0f;
            dist = toPlayer.magnitude;
        }

        // Потеря цели
        if (engaged && !IsBusy())
        {
            bool lost = !targetable || dist > loseRange || Time.time - lastSeenTime > loseSightTime;
            if (lost)
            {
                bool targetDied = target != null && !target.IsAlive;
                engaged = false; provoked = false;
                canSee = false; // иначе устаревший результат зрения тут же снова «замечает» цель
                nextSenseTime = Time.time + 0.5f;
                target = null; actor.currentTarget = null;
                if (!targetDied) { moveTarget = lastKnownPos; SetState(State.Search, 0f); }
                else { nextSenseTime = Time.time + 0.1f; EnterIdle(); stateDuration = 1.5f; }
            }
        }
        // Обнаружение
        if (!engaged && targetable && (canSee || provoked) && state != State.Stunned)
        {
            Engage(target);
            SetState(State.Alert, 0.45f);
        }

        Vector3 move = Vector3.zero;
        float speedMul = status.GetMultiplier(StatType.MoveSpeed);
        switch (state)
        {
            case State.Idle:
                // Изредка медленно оглядывается
                RotateTowardsYaw(lookYaw, dt, 60f);
                if (stateTime > stateDuration * 0.5f && Mathf.Abs(Mathf.DeltaAngle(transform.eulerAngles.y, lookYaw)) < 2f && Random.value < dt * 0.3f)
                    lookYaw = transform.eulerAngles.y + Random.Range(-70f, 70f);
                if (stateTime >= stateDuration)
                {
                    // Дом переехал (стая/патруль) — идём к нему
                    if (Flat(home - transform.position).magnitude > patrolRadius * 1.5f) EnterReturn();
                    else EnterPatrol();
                }
                break;

            case State.Patrol:
            case State.Return:
                move = MoveTo(moveTarget, walkSpeed * (state == State.Patrol ? 0.8f : 1f), dt, faceMove: true);
                if (Flat(moveTarget - transform.position).magnitude < 0.6f) { if (detouring) EndDetour(); else EnterIdle(); }
                else if (IsStuck(dt))
                {
                    // Застрял по дороге домой — шаг в сторону и снова
                    if (state == State.Return) Detour();
                    else if (detouring) EndDetour();
                    else EnterIdle();
                }
                break;

            case State.Respond:
            {
                // Тревога: бежит к месту боя
                float spd = (runSpeed > 0f ? runSpeed : walkSpeed * 1.3f) * speedMul;
                move = MoveTo(moveTarget, spd, dt, faceMove: true);
                if (Flat(moveTarget - transform.position).magnitude < 3f) SetState(State.Search, 0f);
                else if (IsStuck(dt)) Detour(State.Respond);
                break;
            }

            case State.Alert:
                // Заметил: замирает и поворачивается к игроку — видимый «сигнал»
                if (targetable) Face(toPlayer, dt);
                if (stateTime >= stateDuration) SetState(State.Approach);
                break;

            case State.Search:
                if (Flat(moveTarget - transform.position).magnitude > 0.8f && stateDuration <= 0f && !IsStuck(dt))
                    move = MoveTo(moveTarget, walkSpeed, dt, faceMove: true);
                else
                {
                    // На месте: оглядывается 4 секунды
                    if (stateDuration <= 0f) { stateDuration = stateTime + 4f; lookYaw = transform.eulerAngles.y + 90f; }
                    RotateTowardsYaw(lookYaw, dt, 120f);
                    if (Mathf.Abs(Mathf.DeltaAngle(transform.eulerAngles.y, lookYaw)) < 3f) lookYaw += Random.Range(120f, 200f) * (Random.value < 0.5f ? -1f : 1f);
                    if (stateTime >= stateDuration) EnterReturn();
                }
                break;

            case State.Approach:
            {
                if (!targetable) break;
                if (!wantsAttack && Time.time >= nextAttackTime && TokenFree)
                {
                    wantsAttack = true; TakeToken();
                }
                float keep = wantsAttack ? attackRange * 0.85f : attackRange + circleDistance;
                if (dist > keep)
                {
                    float spd = runSpeed > 0f && dist > runDistance && !wantsAttack ? runSpeed : walkSpeed;
                    if (runSpeed > 0f && wantsAttack && dist > runDistance) spd = runSpeed;
                    move = MoveTo(target.transform.position, spd * speedMul, dt, faceMove: true, stopDistance: keep);
                    if (IsStuck(dt)) StartCircle();
                }
                else if (wantsAttack) { wantsAttack = false; SetState(State.Windup); TriggerAttackAnim(); }
                else StartCircle();
                break;
            }

            case State.Circle:
            {
                if (!targetable) break;
                Face(toPlayer, dt);
                float want = attackRange + circleDistance;
                Vector3 radial = toPlayer.normalized;
                Vector3 tangent = Vector3.Cross(Vector3.up, radial) * circleSign;
                float radialFix = Mathf.Clamp(dist - want, -1f, 1f);
                move = (tangent * 0.65f + radial * radialFix * 0.8f).normalized * walkSpeed * 0.7f * speedMul;
                if (Blocked(move)) { circleSign = -circleSign; move = Vector3.zero; }
                if (stateTime >= stateDuration || (Time.time >= nextAttackTime && TokenFree && Random.value < dt * 1.5f))
                    SetState(State.Approach);
                break;
            }

            case State.Windup:
                if (targetable) Face(toPlayer, dt * 0.5f); // поворачивается медленно — можно обойти
                if (stateTime >= windupTime) { SetState(State.Strike); DoStrike(); }
                break;

            case State.Strike:
                if (stateTime >= 0.15f) SetState(State.Recover);
                break;

            case State.Recover:
                if (stateTime >= recoverTime)
                {
                    nextAttackTime = Time.time + Random.Range(attackCooldown.x, attackCooldown.y) * (IsCautious ? 1.6f : 1f);
                    float backChance = IsCautious ? 0.75f : backOffAfterAttack;
                    float r = Random.value;
                    if (!targetable) EnterReturn();
                    else if (r < backChance) StartBackOff();
                    else if (r < backChance + 0.35f) StartCircle();
                    else SetState(State.Approach);
                }
                break;

            case State.BackOff:
                if (targetable)
                {
                    Face(toPlayer, dt);
                    Vector3 away = -toPlayer.normalized;
                    move = away * walkSpeed * 0.75f * speedMul;
                    if (Blocked(move)) { move = Vector3.Cross(Vector3.up, away) * circleSign * walkSpeed * 0.6f; }
                }
                if (stateTime >= stateDuration) { if (IsCautious) StartCircle(); else SetState(State.Approach); }
                break;

            case State.Stunned:
                if (!status.HasFlag(StatusFlag.Stunned)) SetState(engaged && targetable ? State.Approach : State.Idle, 2f);
                break;
        }

        if (state != State.Approach && wantsAttack) { wantsAttack = false; if (state != State.Windup) ReleaseToken(); }

        move += Separation() * walkSpeed;

        // Отбрасывание затухает
        knockVelocity = Vector3.Lerp(knockVelocity, Vector3.zero, 1f - Mathf.Exp(-6f * dt));
        if (cc.isGrounded && verticalVel < 0f) verticalVel = -2f;
        verticalVel += gravity * dt;
        if (cc.enabled) cc.Move((move + knockVelocity + Vector3.up * verticalVel) * dt);

        UpdateAnimator(move, dt);
        UpdateVisual();
    }

    bool IsBusy() => state == State.Windup || state == State.Strike || state == State.Stunned;

    // ---------------- Восприятие ----------------
    void Sense()
    {
        canSee = false;
        bool engagedNow = engaged && target != null && CanTarget(target);
        if (engagedNow)
        {
            float range = sightRange * 1.5f;
            Vector3 to = TargetEye - (transform.position + Vector3.up * eyeHeight);
            if (to.magnitude <= range && Actor.LineOfSight(transform.position + Vector3.up * eyeHeight, TargetEye, transform, target.transform))
            {
                canSee = true; lastSeenTime = Time.time; lastKnownPos = target.transform.position;
            }
            // Изредка переключается на гораздо более близкого врага (кто-то влез между)
            if (Time.time < nextRetarget || IsBusy()) return;
            nextRetarget = Time.time + 1f;
            var closer = FindTarget(Flat(to).magnitude * 0.5f);
            if (closer != null && closer != target) { ReleaseToken(); target = closer; actor.currentTarget = closer; lastSeenTime = Time.time; lastKnownPos = closer.transform.position; }
            return;
        }
        if (engaged) return; // цель пропала — ждём потери в Update
        var found = FindTarget(sightRange);
        if (found == null) return;
        target = found;
        canSee = true;
        lastSeenTime = Time.time;
        lastKnownPos = found.transform.position;
    }

    /// <summary>Ближайший видимый враг: в конусе зрения или вплотную; рыцари бой с монстрами замечают вокруг себя.</summary>
    Actor FindTarget(float range)
    {
        Vector3 eye = transform.position + Vector3.up * eyeHeight;
        Actor best = null; float bestD = float.MaxValue;
        var all = Actor.All;
        for (int i = 0; i < all.Count; i++)
        {
            var a = all[i];
            if (!CanTarget(a)) continue;
            Vector3 aEye = a.IsPlayer && player != null && a.transform == player.transform ? player.View.position : a.Eye;
            Vector3 to = aEye - eye;
            float d = to.magnitude;
            if (d > range) continue;
            // Дерущийся монстр заметен издалека, игрок — только в конусе
            bool fighting = a.currentTarget != null || Time.time - a.LastHurtTime < 3f;
            bool wide = d <= hearRange || (faction == Faction.Guard && a.faction == Faction.Monster && (fighting || d < sightRange * 0.6f))
                        || (faction == Faction.Monster && fighting && d < sightRange * 0.7f);
            if (!wide && Vector3.Angle(transform.forward, Flat(to)) > sightAngle * 0.5f) continue;
            // Чуть предпочитаем того, кто уже дерётся с нашими
            float score = d;
            if (a.currentTarget != null && a.currentTarget != actor && !Actor.Hostile(faction, a.currentTarget.faction)) score -= 3f;
            if (score >= bestD) continue;
            if (!Actor.LineOfSight(eye, aEye, transform, a.transform)) continue;
            bestD = score; best = a;
        }
        return best;
    }

    // ---------------- Переходы ----------------
    void EnterIdle()
    {
        SetState(State.Idle, Random.Range(idleTime.x, idleTime.y));
        lookYaw = transform.eulerAngles.y;
    }

    void EnterPatrol()
    {
        // Случайная точка вокруг дома, до которой нет препятствий и под которой есть земля
        for (int i = 0; i < 8; i++)
        {
            Vector2 r = Random.insideUnitCircle * patrolRadius;
            Vector3 p = home + new Vector3(r.x, 0f, r.y);
            Vector3 dir = Flat(p - transform.position);
            if (dir.magnitude < 1.5f) continue;
            if (Physics.SphereCast(transform.position + Vector3.up * 1f, cc.radius * 0.9f, dir.normalized, out _, dir.magnitude, ~0, QueryTriggerInteraction.Ignore)) continue;
            if (!Physics.Raycast(p + Vector3.up * 2f, Vector3.down, 5f, ~0, QueryTriggerInteraction.Ignore)) continue;
            moveTarget = p;
            SetState(State.Patrol);
            return;
        }
        EnterIdle();
    }

    void EnterReturn()
    {
        moveTarget = home;
        SetState(State.Return);
    }

    // Обход препятствия: шаг в сторону, потом продолжаем путь
    bool detouring; Vector3 detourGoal; State detourResume;
    void Detour(State resume = State.Return)
    {
        Vector3 dir = Flat(moveTarget - transform.position);
        dir = dir.sqrMagnitude > 0.01f ? dir.normalized : transform.forward;
        Vector3 side = Vector3.Cross(Vector3.up, dir) * (Random.value < 0.5f ? -1f : 1f);
        detourGoal = moveTarget; detourResume = resume;
        moveTarget = transform.position + side * Random.Range(3f, 5.5f) - dir;
        SetState(State.Patrol);
        detouring = true;
    }

    void EndDetour()
    {
        detouring = false;
        moveTarget = detourGoal;
        SetState(detourResume);
    }

    void StartCircle()
    {
        circleSign = Random.value < 0.5f ? -1f : 1f;
        SetState(State.Circle, Random.Range(1.2f, 2.8f));
    }

    void StartBackOff() => SetState(State.BackOff, Random.Range(0.9f, 1.6f));

    void TriggerAttackAnim()
    {
        if (animator == null) return;
        animator.SetInteger(AttackIndexHash, Random.Range(0, Mathf.Max(1, attackVariants)));
        animator.SetTrigger(AttackHash);
    }

    // ---------------- Движение ----------------
    readonly NavRoute route = new NavRoute();

    Vector3 MoveTo(Vector3 target, float speed, float dt, bool faceMove, float stopDistance = 0f)
    {
        Vector3 to = Flat(target - transform.position);
        float d = to.magnitude;
        if (d <= Mathf.Max(0.05f, stopDistance)) return Vector3.zero;
        // По NavMesh: в обход домов и стен, в город — через ворота. Вблизи цели — напрямую.
        Vector3 dir = d > 3f ? route.Direction(transform.position, target) : to / d;
        if (dir.sqrMagnitude < 0.01f) dir = to / d;
        // Обход: если впереди стена — пробуем отклониться влево/вправо
        if (Blocked(dir * speed))
        {
            Vector3 l = Quaternion.Euler(0f, -50f, 0f) * dir, r = Quaternion.Euler(0f, 50f, 0f) * dir;
            if (!Blocked(l * speed)) dir = l; else if (!Blocked(r * speed)) dir = r;
        }
        // Не шагаем с обрыва / в воду без земли
        if (!Physics.Raycast(transform.position + dir * 0.8f + Vector3.up * 1f, Vector3.down, 2.2f, ~0, QueryTriggerInteraction.Ignore))
            return Vector3.zero;
        if (faceMove) Face(dir, dt);
        // Пока сильно развёрнут — идёт медленнее, а не боком
        float align = Mathf.Clamp01(Vector3.Dot(transform.forward, dir) * 0.5f + 0.5f);
        return dir * speed * Mathf.Lerp(0.25f, 1f, align);
    }

    bool Blocked(Vector3 move)
    {
        if (move.sqrMagnitude < 0.0001f) return false;
        Vector3 dir = move.normalized;
        Vector3 p1 = transform.position + Vector3.up * (cc.radius + cc.stepOffset + 0.05f);
        Vector3 p2 = transform.position + Vector3.up * (cc.height - cc.radius);
        foreach (var h in Physics.CapsuleCastAll(p1, p2, cc.radius * 0.9f, dir, 0.6f, ~0, QueryTriggerInteraction.Ignore))
        {
            if (h.collider.transform.IsChildOf(transform)) continue;
            if (h.collider.GetComponentInParent<Actor>() != null) continue; // живые расступятся / растолкаются
            if (h.distance <= 0f) continue; // уже внутри (земля под ногами и т.п.)
            return true;
        }
        return false;
    }

    bool IsStuck(float dt)
    {
        stuckTimer += dt;
        if (stuckTimer < 1.2f) return false;
        bool stuck = Flat(transform.position - stuckCheckPos).magnitude < 0.25f;
        stuckTimer = 0f; stuckCheckPos = transform.position;
        return stuck;
    }

    // Не толпятся: лёгкое расталкивание соседей
    static readonly Collider[] sepBuf = new Collider[8];
    Vector3 Separation()
    {
        int n = Physics.OverlapSphereNonAlloc(transform.position + Vector3.up, 1.3f, sepBuf, ~0, QueryTriggerInteraction.Ignore);
        Vector3 push = Vector3.zero;
        for (int i = 0; i < n; i++)
        {
            var other = sepBuf[i].GetComponentInParent<Actor>();
            if (other == null || other == actor || other == target) continue;
            Vector3 d = Flat(transform.position - other.transform.position);
            float m = d.magnitude;
            if (m < 0.01f) d = transform.right; else d /= m;
            push += d * (1.3f - Mathf.Min(m, 1.3f));
        }
        return Vector3.ClampMagnitude(push, 1f) * 0.8f;
    }

    void Face(Vector3 dir, float dt)
    {
        dir.y = 0f;
        if (dir.sqrMagnitude < 0.001f) return;
        transform.rotation = Quaternion.RotateTowards(transform.rotation, Quaternion.LookRotation(dir), turnSpeed * dt);
    }

    void RotateTowardsYaw(float yaw, float dt, float speed)
    {
        transform.rotation = Quaternion.RotateTowards(transform.rotation, Quaternion.Euler(0f, yaw, 0f), speed * dt);
    }

    static Vector3 Flat(Vector3 v) { v.y = 0f; return v; }

    void UpdateAnimator(Vector3 move, float dt)
    {
        if (animator == null) return;
        Vector3 v = Flat(move);
        float speed = v.magnitude;
        float target;
        if (speed <= walkSpeed || runSpeed <= walkSpeed) target = speed / Mathf.Max(0.1f, animWalkSpeed);
        else target = 1f + Mathf.Clamp01((speed - walkSpeed) / Mathf.Max(0.1f, runSpeed - walkSpeed));
        if (runSpeed <= 0f) target = Mathf.Min(target, 1.3f);
        animSpeed = Mathf.Lerp(animSpeed, target, 1f - Mathf.Exp(-10f * dt));
        animator.SetFloat(SpeedHash, animSpeed);
        // Отход назад — клип ходьбы проигрывается задом наперёд
        float dir = speed > 0.1f && Vector3.Dot(v, transform.forward) < -0.3f * speed ? -1f : 1f;
        animDir = Mathf.MoveTowards(animDir, dir, dt * 8f);
        if (hasMoveDirParam) animator.SetFloat(MoveDirHash, animDir);
        // Вне опасности ходит как обычный человек; в бою и по тревоге — с поднятым мечом
        if (hasCalmParam) animator.SetBool(CalmHash, !engaged && state != State.Respond && state != State.Alert);
        // Оглушение — анимация замирает
        animator.speed = state == State.Stunned ? 0.15f : 1f;
    }

    // ---------------- Удар ----------------
    void DoStrike()
    {
        if (target == null || !target.IsAlive) { OnStrike?.Invoke(false); return; }
        Vector3 to = Flat(target.transform.position - transform.position);
        if (to.magnitude > attackRange + 0.3f || Vector3.Angle(transform.forward, to) > hitAngle) { OnStrike?.Invoke(false); return; }
        OnStrike?.Invoke(true);

        var info = new DamageInfo
        {
            amount = damage,
            source = gameObject,
            sourceTeam = health.team,
            kind = DamageKind.Melee,
            point = TargetEye,
            direction = to.normalized,
            canBeParried = true,
        };
        target.Health.TakeDamage(info);
        // NPC отлетают немного назад
        if (!target.IsPlayer) { var kb = target.GetComponent<IKnockbackReceiver>(); kb?.ApplyKnockback(to.normalized * 1.5f, 0f); }
    }

    public void ApplyKnockback(Vector3 velocity, float stunSeconds)
    {
        if (state == State.Dead) return;
        knockVelocity += velocity * 1.5f;
        if (stunSeconds > 0f) status.SetFlag(StatusFlag.Stunned, stunSeconds);
        // Сбивает замах
        if (state == State.Windup && velocity.magnitude > 3f) SetState(State.Recover);
    }

    void LateUpdate()
    {
        // Клипы mixamo не «на месте»: таз уезжает вперёд — держим его над капсулой
        if (hipsBone != null && state != State.Dead)
        {
            Vector3 p = hipsBone.localPosition;
            hipsBone.localPosition = new Vector3(hipsBindPos.x, p.y, hipsBindPos.z);
        }
    }

    void HandleDeath(DamageInfo info)
    {
        SetState(State.Dead);
        ReleaseToken();
        cc.enabled = false;
        CombatVfx.Flash(transform.position + Vector3.up, 1.2f, CombatVfx.BloodColor, 0.5f);
        if (animator != null)
        {
            animator.speed = 1f;
            CombatVfx.Run(FallOver());
            Destroy(gameObject, 4f);
            return;
        }
        if (bodyRenderer != null)
        {
            // Простая «смерть»: заваливается и исчезает
            transform.rotation *= Quaternion.Euler(-80f, 0f, 0f);
            transform.position += Vector3.up * 0.3f;
        }
        Destroy(gameObject, 2.5f);
    }

    System.Collections.IEnumerator FallOver()
    {
        // Падает назад за 0.5 с и проваливается в землю
        Quaternion from = transform.rotation, to = from * Quaternion.Euler(-85f, 0f, 0f);
        float t = 0f;
        while (t < 1f && this != null)
        {
            t += Time.deltaTime / 0.5f;
            transform.rotation = Quaternion.Slerp(from, to, t * t);
            yield return null;
        }
        if (animator != null) animator.enabled = false;
        float sink = 0f;
        yield return new WaitForSeconds(2f);
        while (sink < 1f && this != null)
        {
            sink += Time.deltaTime;
            transform.position += Vector3.down * Time.deltaTime * 0.6f;
            yield return null;
        }
    }

    // ---------------- Вид ----------------
    void UpdateModelTint()
    {
        Color tint = Color.white;
        if (state == State.Windup)
        {
            float t = Mathf.Clamp01(stateTime / windupTime);
            tint = Color.Lerp(Color.white, modelWindupTint, t * (0.6f + 0.4f * Mathf.PingPong(t * 5f, 1f)));
        }
        else if (state == State.Stunned) tint = Color.Lerp(Color.white, stunColor, 0.4f);
        if (status.HasFlag(StatusFlag.Marked)) tint = Color.Lerp(tint, CombatVfx.CurseColor, 0.4f);
        if (hurtFlash > 0f)
        {
            tint = Color.Lerp(tint, modelHurtTint, hurtFlash);
            hurtFlash = Mathf.Max(0f, hurtFlash - Time.unscaledDeltaTime * 6f);
        }
        if (mpb == null) mpb = new MaterialPropertyBlock();
        for (int i = 0; i < modelRenderers.Length; i++)
        {
            var r = modelRenderers[i];
            if (r == null) continue;
            Color c = modelBaseColors[i] * tint;
            r.GetPropertyBlock(mpb);
            mpb.SetColor("_BaseColor", c);
            mpb.SetColor("_Color", c);
            r.SetPropertyBlock(mpb);
        }
    }

    void UpdateVisual()
    {
        if (animator != null && modelRenderers != null) { UpdateModelTint(); return; }
        if (bodyRenderer == null) return;
        Color c = baseColor;
        float squash = 1f;
        if (state == State.Windup)
        {
            float t = stateTime / windupTime;
            c = Color.Lerp(baseColor, windupColor, Mathf.PingPong(t * 4f, 1f) * t + t * 0.5f);
            squash = 1f + t * 0.12f;
        }
        else if (state == State.Strike) { c = windupColor; squash = 0.9f; }
        else if (state == State.Stunned) c = Color.Lerp(baseColor, stunColor, 0.5f + Mathf.Sin(Time.time * 12f) * 0.3f);
        if (status.HasFlag(StatusFlag.Marked)) c = Color.Lerp(c, CombatVfx.CurseColor, 0.45f);
        // Белая вспышка при попадании
        if (hurtFlash > 0f)
        {
            c = Color.Lerp(c, Color.white, hurtFlash);
            squash *= 1f - hurtFlash * 0.08f;
            hurtFlash = Mathf.Max(0f, hurtFlash - Time.unscaledDeltaTime * 7f);
        }

        if (mpb == null) mpb = new MaterialPropertyBlock();
        bodyRenderer.GetPropertyBlock(mpb);
        mpb.SetColor("_BaseColor", c);
        mpb.SetColor("_Color", c);
        bodyRenderer.SetPropertyBlock(mpb);
        bodyRenderer.transform.localScale = new Vector3(visualBaseScale.x / Mathf.Sqrt(squash),
            visualBaseScale.y * squash, visualBaseScale.z / Mathf.Sqrt(squash));
    }

    void OnDrawGizmosSelected()
    {
        Gizmos.color = new Color(0.3f, 0.8f, 0.3f, 0.4f);
        Gizmos.DrawWireSphere(Application.isPlaying ? home : transform.position, patrolRadius);
        Gizmos.color = new Color(1f, 0.8f, 0.2f, 0.4f);
        Gizmos.DrawWireSphere(transform.position, sightRange);
    }
}
