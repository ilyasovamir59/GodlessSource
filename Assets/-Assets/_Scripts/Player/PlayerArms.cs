using UnityEngine;

/// <summary>
/// Руки от первого лица: анимации (rest ↔ ходьба, скорость ходьбы растёт при беге)
/// и процедурный sway (от обзора, движения, прыжка/приземления, бега).
///
/// Sway двигает корень рук (arms_rig_sleeves_gloves), анимации — кости внутри,
/// поэтому они не мешают друг другу.
///
/// Параметры Animator рук (контроллер создаёт Tools ▸ Player ▸ Setup Player):
///   Speed (float)       — 0 = rest, 1 = ходьба
///   AnimSpeed (float)   — множитель скорости анимации ходьбы
///   AttackSpeed (float) — скорость ударов ножом
/// Слои: Base (ходьба), Knife (правая рука: нож), LeftHand (левая рука: розыгрыш карт).
/// </summary>
[DisallowMultipleComponent]
public class PlayerArms : MonoBehaviour
{
    [Header("References")]
    public FirstPersonController controller;
    public Animator armsAnimator;
    [Tooltip("Arms root (the object with the arms Animator). Sway moves it.")]
    public Transform armsRoot;
    [Tooltip("rest clip from the arms FBX, used to pose the arms during wake-up")]
    public AnimationClip restPoseClip;

    [Header("Animations")]
    public string speedParam = "Speed";
    public string animSpeedParam = "AnimSpeed";
    [Tooltip("Speed parameter smoothing (s)")]
    public float speedDamp = 0.15f;
    [Tooltip("Walk clip speed multiplier at normal walking")]
    public float walkAnimSpeed = 1f;
    [Tooltip("Extra multiplier when running (on top of speed scaling)")]
    public float sprintAnimSpeedMultiplier = 1.1f;
    public float minAnimSpeed = 0.6f;
    public float maxAnimSpeed = 2.2f;

    [Header("Knife and cards (Animator layers)")]
    public string knifeLayer = "Knife";
    public string leftHandLayer = "LeftHand";
    public string attackSpeedParam = "AttackSpeed";
    [Tooltip("Attack clip lengths (filled by Setup Player)")]
    public float[] attackClipLengths = { 0.67f, 0.70f };
    public float drawClipLength = 0.4f;
    public float castClipLength = 0.77f;
    public float layerFadeSpeed = 10f;
    [Tooltip("Arms offset in combat stance (armed)")]
    // Значения подобраны замером Tools ▸ Combat ▸ Measure Sleeve Coverage:
    // рукава в покое ~3% экрана, в ударах ~1–4% (вперёд руки двигать нельзя — рукава только растут в кадре)
    public Vector3 armedPositionOffset = new Vector3(-0.02f, -0.01f, 0.12f);
    public Vector3 armedRotationOffset = new Vector3(1f, 0f, 0f);
    [Tooltip("Extra arms offset during a swing: down, so sleeves do not cover the view")]
    public Vector3 attackPositionOffset = new Vector3(0f, -0.06f, 0f);
    public Vector3 attackRotationOffset = new Vector3(0f, 0f, 0f);
    [Tooltip("Extra for the finisher (knife_hit_02 sweeps the forearm across the view)")]
    public Vector3 finisherExtraOffset = new Vector3(0f, -0.03f, 0f);
    public float attackPoseIn = 22f;
    public float attackPoseOut = 7f;
    [Tooltip("Knife holster speed (KnifeHolster clip)")]
    public float holsterSpeed = 1.3f;

    [Header("Look sway")]
    [Tooltip("Degrees of arm tilt per degree/s of camera turn")]
    public float lookSwayRotation = 0.015f;
    [Tooltip("Arm offset (m) per degree/s of camera turn")]
    public float lookSwayPosition = 0.00008f;
    public float maxLookSwayAngle = 6f;
    public float maxLookSwayOffset = 0.03f;

    [Header("Movement sway")]
    [Tooltip("Arm offset against movement (m per m/s)")]
    public float moveSwayPosition = 0.004f;
    [Tooltip("Arm roll when strafing (degrees per m/s)")]
    public float moveSwayRoll = 0.8f;
    public float maxMoveSwayOffset = 0.03f;

    [Header("Jump and landing")]
    [Tooltip("Up/down offset from vertical speed (m per m/s)")]
    public float airSway = 0.004f;
    public float maxAirSway = 0.05f;
    public float landKick = 0.006f;
    public float maxLandKick = 0.07f;
    public float landRecover = 7f;

    [Header("Running pose")]
    public Vector3 sprintPositionOffset = new Vector3(0.01f, -0.025f, -0.01f);
    public Vector3 sprintRotationOffset = new Vector3(6f, -4f, 3f);
    public float sprintPoseSpeed = 6f;

    [Header("Smoothing")]
    public float swaySmoothing = 10f;

    public bool InCutscene { get; private set; }
    public bool IsArmed { get; private set; }
    /// <summary>Нож убирается (анимация ещё идёт).</summary>
    public bool IsHolstering => holsterEndTime > 0f;
    /// <summary>Длительность анимации убирания ножа.</summary>
    public float HolsterDuration => drawClipLength / Mathf.Max(0.1f, holsterSpeed);

    int knifeLayerIndex = -1, leftLayerIndex = -1, attackSpeedHash;
    float knifeWeight, leftWeight, leftTarget, castEndTime;
    float attackWeight, attackPoseUntil, holsterEndTime;
    Vector3 currentAttackOffset;
    bool hasHolsterState;

    int speedHash, animSpeedHash;
    bool hasSpeedParam, hasAnimSpeedParam;
    RuntimeAnimatorController checkedController;
    Vector3 basePos;
    Quaternion baseRot;
    Vector3 swayPos, swayRot;
    float sprintWeight, landOffset;

    // Бленд позы костей после катсцены
    Transform[] bones;
    Vector3[] snapPos;
    Quaternion[] snapRot;
    float blendTime, blendDuration;

    void Reset()
    {
        controller = GetComponent<FirstPersonController>();
    }

    void Awake()
    {
        if (controller == null) controller = GetComponent<FirstPersonController>();
        if (armsAnimator == null && controller != null && controller.playerCamera != null)
            armsAnimator = controller.playerCamera.GetComponentInChildren<Animator>(true);
        if (armsRoot == null && armsAnimator != null) armsRoot = armsAnimator.transform;

        attackSpeedHash = Animator.StringToHash(attackSpeedParam);
        speedHash = Animator.StringToHash(speedParam);
        animSpeedHash = Animator.StringToHash(animSpeedParam);

        if (armsRoot != null)
        {
            basePos = armsRoot.localPosition;
            baseRot = armsRoot.localRotation;
        }
    }

    void OnEnable() { if (controller != null) controller.OnLand += HandleLand; }
    void OnDisable() { if (controller != null) controller.OnLand -= HandleLand; }

    // ---------- Катсцены ----------
    /// <summary>Выключает Animator рук и ставит руки в rest — костями управляет анимация катсцены.</summary>
    public void EnterCutscene()
    {
        InCutscene = true;
        blendDuration = 0f;
        if (armsAnimator != null)
        {
            armsAnimator.enabled = false;
            if (restPoseClip != null) restPoseClip.SampleAnimation(armsAnimator.gameObject, 0f);
        }
        swayPos = swayRot = Vector3.zero;
        sprintWeight = landOffset = 0f;
        ApplySway();
    }

    /// <summary>Запоминает текущую позу костей и плавно переводит её в анимации рук.</summary>
    public void ExitCutscene(float blend)
    {
        InCutscene = false;
        if (armsAnimator == null) return;

        bones = armsAnimator.GetComponentsInChildren<Transform>(true);
        snapPos = new Vector3[bones.Length];
        snapRot = new Quaternion[bones.Length];
        for (int i = 0; i < bones.Length; i++)
        {
            snapPos[i] = bones[i].localPosition;
            snapRot[i] = bones[i].localRotation;
        }

        armsAnimator.enabled = true;
        RefreshParams();
        if (hasSpeedParam) armsAnimator.SetFloat(speedHash, 0f);
        if (hasAnimSpeedParam) armsAnimator.SetFloat(animSpeedHash, walkAnimSpeed);
        blendDuration = Mathf.Max(0f, blend);
        blendTime = 0f;
    }

    void HandleLand(float fallSpeed)
    {
        landOffset = -Mathf.Min(fallSpeed * landKick, maxLandKick);
    }

    // ---------- Кадр ----------
    void Update()
    {
        if (InCutscene || controller == null || armsAnimator == null || !armsAnimator.enabled) return;
        UpdateLayers(Time.deltaTime);
        RefreshParams();
        if (!hasSpeedParam && !hasAnimSpeedParam) return;

        float walk = Mathf.Max(0.01f, controller.walkSpeed);
        float speedNorm = controller.HorizontalVelocity.magnitude / walk;

        if (hasSpeedParam)
            armsAnimator.SetFloat(speedHash, Mathf.Clamp01(speedNorm), speedDamp, Time.deltaTime);

        // Скорость клипа ходьбы пропорциональна скорости игрока: бег = быстрее
        float animSpeed = speedNorm > 0.15f ? speedNorm * walkAnimSpeed : walkAnimSpeed;
        if (controller.IsSprinting) animSpeed *= sprintAnimSpeedMultiplier;
        animSpeed = Mathf.Clamp(animSpeed, minAnimSpeed, maxAnimSpeed);
        if (hasAnimSpeedParam)
            armsAnimator.SetFloat(animSpeedHash, animSpeed, speedDamp, Time.deltaTime);
    }

    // ---------- Нож и карты ----------
    /// <summary>Взять/убрать нож. При взятии играет knife_draw, затем knife_idle.</summary>
    public void SetArmed(bool armed)
    {
        IsArmed = armed;
        attackPoseUntil = 0f;
        holsterEndTime = 0f;
        if (!ResolveLayers() || knifeLayerIndex < 0) return;
        if (armed)
            armsAnimator.CrossFadeInFixedTime("KnifeDraw", 0.08f, knifeLayerIndex, 0f);
        else if (hasHolsterState)
        {
            // knife_draw задом наперёд: рука уносит нож к поясу, затем слой гаснет
            armsAnimator.SetFloat(attackSpeedHash, holsterSpeed);
            armsAnimator.CrossFadeInFixedTime("KnifeHolster", 0.08f, knifeLayerIndex, 0f);
            holsterEndTime = Time.time + HolsterDuration;
        }
        else armsAnimator.CrossFadeInFixedTime("Empty", 0.15f, knifeLayerIndex);
    }

    /// <summary>Удар ножом: index 0 — knife_hit_01, 1 — knife_hit_02. speed — множитель скорости.</summary>
    public void PlayAttack(int index, float speed)
    {
        if (!ResolveLayers() || knifeLayerIndex < 0) return;
        armsAnimator.SetFloat(attackSpeedHash, speed);
        armsAnimator.CrossFadeInFixedTime(index == 0 ? "KnifeHit1" : "KnifeHit2", 0.04f, knifeLayerIndex, 0f);
        currentAttackOffset = attackPositionOffset + (index == 1 ? finisherExtraOffset : Vector3.zero);
        attackPoseUntil = Time.time + GetAttackLength(index) / Mathf.Max(0.1f, speed) * 0.75f;
    }

    public float GetAttackLength(int index)
    {
        if (attackClipLengths == null || attackClipLengths.Length == 0) return 0.65f;
        return attackClipLengths[Mathf.Clamp(index, 0, attackClipLengths.Length - 1)];
    }

    /// <summary>Жест левой рукой (push.L) для розыгрыша карты. duration — сколько держать слой.</summary>
    public void PlayCast(float speed = 1f)
    {
        if (!ResolveLayers() || leftLayerIndex < 0) return;
        armsAnimator.CrossFadeInFixedTime("CastPush", 0.05f, leftLayerIndex, 0f);
        leftTarget = 1f;
        castEndTime = Time.time + castClipLength / Mathf.Max(0.1f, speed) * 0.9f;
    }

    bool ResolveLayers()
    {
        if (armsAnimator == null || !armsAnimator.isInitialized || armsAnimator.runtimeAnimatorController == null)
            return false;
        if (knifeLayerIndex < 0)
        {
            knifeLayerIndex = armsAnimator.GetLayerIndex(knifeLayer);
            hasHolsterState = knifeLayerIndex >= 0 &&
                armsAnimator.HasState(knifeLayerIndex, Animator.StringToHash("KnifeHolster"));
        }
        if (leftLayerIndex < 0) leftLayerIndex = armsAnimator.GetLayerIndex(leftHandLayer);
        return true;
    }

    void UpdateLayers(float dt)
    {
        if (!ResolveLayers()) return;
        float k = 1f - Mathf.Exp(-layerFadeSpeed * dt);
        if (knifeLayerIndex >= 0)
        {
            if (holsterEndTime > 0f && Time.time >= holsterEndTime)
            {
                holsterEndTime = 0f;
                armsAnimator.CrossFadeInFixedTime("Empty", 0.1f, knifeLayerIndex);
            }
            float target = IsArmed || holsterEndTime > 0f ? 1f : 0f;
            // Во время убирания слой не гаснет — иначе анимация убирания не видна; после — гаснет мягче
            knifeWeight = Mathf.Lerp(knifeWeight, target, IsArmed ? k : 1f - Mathf.Exp(-layerFadeSpeed * 0.5f * dt));
            armsAnimator.SetLayerWeight(knifeLayerIndex, knifeWeight);
        }
        if (leftLayerIndex >= 0)
        {
            if (leftTarget > 0f && Time.time >= castEndTime) leftTarget = 0f;
            leftWeight = Mathf.Lerp(leftWeight, leftTarget, k * 1.5f);
            armsAnimator.SetLayerWeight(leftLayerIndex, leftWeight);
        }
    }

    // Проверяем, есть ли параметры в контроллере рук (чтобы не спамить предупреждениями)
    void RefreshParams()
    {
        if (armsAnimator.runtimeAnimatorController == checkedController) return;
        checkedController = armsAnimator.runtimeAnimatorController;
        hasSpeedParam = hasAnimSpeedParam = false;
        if (checkedController == null || !armsAnimator.isInitialized) { checkedController = null; return; }
        foreach (var p in armsAnimator.parameters)
        {
            if (p.nameHash == speedHash) hasSpeedParam = true;
            if (p.nameHash == animSpeedHash) hasAnimSpeedParam = true;
        }
        if (!hasSpeedParam || !hasAnimSpeedParam)
            Debug.LogWarning("[PlayerArms] The arms controller has no Speed/AnimSpeed parameters. " +
                             "Run Tools > Player > Setup Player (Wake + Arms).", this);
    }

    void LateUpdate()
    {
        float dt = Time.deltaTime;
        if (!InCutscene && controller != null) UpdateSway(dt);
        bool attacking = Time.time < attackPoseUntil;
        attackWeight = Mathf.Lerp(attackWeight, attacking ? 1f : 0f,
            1f - Mathf.Exp(-(attacking ? attackPoseIn : attackPoseOut) * dt));
        ApplySway();
        ApplyPoseBlend(dt);
    }

    void UpdateSway(float dt)
    {
        // От обзора: руки отстают от камеры
        Vector2 look = controller.LookVelocity;
        Vector3 targetRot = new Vector3(
            Mathf.Clamp(-look.y * lookSwayRotation, -maxLookSwayAngle, maxLookSwayAngle),
            Mathf.Clamp(-look.x * lookSwayRotation, -maxLookSwayAngle, maxLookSwayAngle),
            Mathf.Clamp(-look.x * lookSwayRotation * 0.5f, -maxLookSwayAngle, maxLookSwayAngle));
        Vector3 targetPos = new Vector3(
            Mathf.Clamp(-look.x * lookSwayPosition, -maxLookSwayOffset, maxLookSwayOffset),
            Mathf.Clamp(look.y * lookSwayPosition, -maxLookSwayOffset, maxLookSwayOffset),
            0f);

        // От движения: смещение против скорости + крен при стрейфе
        Vector3 localVel = controller.transform.InverseTransformDirection(controller.HorizontalVelocity);
        targetPos.x += Mathf.Clamp(-localVel.x * moveSwayPosition, -maxMoveSwayOffset, maxMoveSwayOffset);
        targetPos.z += Mathf.Clamp(-localVel.z * moveSwayPosition * 0.5f, -maxMoveSwayOffset, maxMoveSwayOffset);
        targetRot.z += -localVel.x * moveSwayRoll;

        // Прыжок/падение: при взлёте руки отстают вниз, при падении — вверх
        if (!controller.IsGrounded)
            targetPos.y += Mathf.Clamp(-controller.Velocity.y * airSway, -maxAirSway, maxAirSway);
        landOffset = Mathf.Lerp(landOffset, 0f, 1f - Mathf.Exp(-landRecover * dt));
        targetPos.y += landOffset;

        // Поза при беге
        sprintWeight = Mathf.Lerp(sprintWeight, controller.IsSprinting ? 1f : 0f, 1f - Mathf.Exp(-sprintPoseSpeed * dt));
        targetPos += sprintPositionOffset * sprintWeight;
        targetRot += sprintRotationOffset * sprintWeight;

        // После катсцены sway включается вместе с управлением
        float cw = controller.ControlWeight;
        targetPos *= cw;
        targetRot *= cw;

        float k = 1f - Mathf.Exp(-swaySmoothing * dt);
        swayPos = Vector3.Lerp(swayPos, targetPos, k);
        swayRot = Vector3.Lerp(swayRot, targetRot, k);
    }

    void ApplySway()
    {
        if (armsRoot == null) return;
        // Поворачиваем вокруг камеры (родителя), а не вокруг пивота модели:
        // пивот рук может быть далеко (у модели он ~1.4 м ниже камеры), и тогда
        // даже пара градусов уводила бы руки на десятки сантиметров.
        Quaternion q = Quaternion.Euler(swayRot + armedRotationOffset * knifeWeight + attackRotationOffset * attackWeight);
        armsRoot.localPosition = q * basePos + swayPos + armedPositionOffset * knifeWeight + currentAttackOffset * attackWeight;
        armsRoot.localRotation = q * baseRot;
    }

    // Вызывается после Animator: смешиваем запомненную позу с текущей анимацией
    void ApplyPoseBlend(float dt)
    {
        if (blendDuration <= 0f || bones == null) return;
        blendTime += dt;
        float t = Mathf.Clamp01(blendTime / blendDuration);
        float w = t * t * (3f - 2f * t);
        for (int i = 0; i < bones.Length; i++)
        {
            Transform b = bones[i];
            if (b == null || b == armsRoot) continue;
            b.localPosition = Vector3.Lerp(snapPos[i], b.localPosition, w);
            b.localRotation = Quaternion.Slerp(snapRot[i], b.localRotation, w);
        }
        if (t >= 1f) { blendDuration = 0f; bones = null; }
    }
}
