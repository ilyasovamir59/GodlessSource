using UnityEngine;
using UnityEngine.InputSystem;

/// <summary>
/// Контроллер от первого лица (новый Input System).
/// Мягкий разгон/торможение, бег, прыжок (coyote time + буфер прыжка),
/// присед с проверкой потолка, прилипание к земле на спусках,
/// покачивание камеры, наклон при стрейфе, просадка при приземлении, FOV при беге.
///
/// Иерархия:
///   Player (CharacterController + этот скрипт, пивот на уровне ног)
///     └─ CameraHolder (высота глаз + наклон вверх/вниз)
///          └─ Main Camera (покачивание и крен; руки/свет — дочерние камеры)
///
/// Управление: WASD — ходьба, Shift — бег, Space — прыжок,
/// Ctrl или C — присед, Esc — отпустить курсор, ЛКМ — захватить снова.
/// Геймпад: левый стик, правый стик, A — прыжок, L3 — бег, B — присед.
/// </summary>
[RequireComponent(typeof(CharacterController))]
public class FirstPersonController : MonoBehaviour
{
    [Header("References")]
    public Transform cameraHolder;
    public Camera playerCamera;

    [Header("Movement")]
    public float walkSpeed = 4f;
    public float sprintSpeed = 7f;
    public float crouchSpeed = 2f;
    [Tooltip("How fast speed builds up")]
    public float acceleration = 10f;
    [Tooltip("How fast the character stops")]
    public float deceleration = 12f;
    [Range(0f, 1f)] public float airControl = 0.3f;

    [Header("Jump and gravity")]
    public float jumpHeight = 1.1f;
    public float gravity = -22f;
    [Tooltip("Seconds after leaving a ledge during which you can still jump")]
    public float coyoteTime = 0.12f;
    [Tooltip("Seconds a jump press is buffered before landing")]
    public float jumpBuffer = 0.12f;
    [Tooltip("Ground snapping on slopes and steps")]
    public float groundSnapDistance = 0.5f;

    [Header("Look")]
    [Tooltip("Degrees per pixel of mouse movement")]
    public float mouseSensitivity = 0.1f;
    [Tooltip("Degrees per second at full stick deflection")]
    public float gamepadSensitivity = 160f;
    [Tooltip("0 = no smoothing. 20-30 = soft without noticeable lag")]
    public float lookSmoothing = 25f;
    public float maxPitch = 85f;
    public bool invertY = false;

    [Header("Crouch")]
    [Tooltip("true = toggle on press, false = hold")]
    public bool crouchToggle = false;
    public float standHeight = 1.8f;
    public float crouchHeight = 1.0f;
    public float crouchTransitionSpeed = 10f;
    [Tooltip("Distance from the top of the head to the eyes")]
    public float eyeOffsetFromTop = 0.15f;
    public LayerMask ceilingMask = ~0;

    [Header("Camera bob")]
    public bool enableHeadBob = true;
    [Tooltip("Stride length in meters: larger = fewer steps")]
    public float bobStride = 2.4f;
    public float bobVerticalAmount = 0.05f;
    public float bobHorizontalAmount = 0.03f;
    public float bobRollAmount = 0.6f;
    [Range(0f, 1f)] public float crouchBobMultiplier = 0.5f;
    public float bobSmoothing = 8f;

    [Header("Idle breathing")]
    public float idleBreathAmount = 0.012f;
    public float idleBreathSpeed = 1.6f;

    [Header("Strafe tilt")]
    public float strafeTilt = 1.5f;
    public float tiltSmoothing = 8f;

    [Header("Landing")]
    public float landingMinSpeed = 4f;
    public float landingStrength = 0.015f;
    public float maxLandingDip = 0.25f;
    public float landingRecover = 8f;

    [Header("FOV")]
    [Tooltip("<= 0 = use the FOV set on the camera")]
    public float baseFov = 0f;
    public float sprintFovBoost = 8f;
    public float fovSmoothing = 6f;

    [Header("Footsteps (optional)")]
    public AudioSource footstepSource;
    public AudioClip[] footstepClips;
    public float footstepVolume = 0.6f;

    // Для других систем (меню, диалоги, катсцены, стамина)
    [HideInInspector] public bool canMove = true;
    [HideInInspector] public bool canLook = true;
    [HideInInspector] public bool canSprint = true;
    [HideInInspector] public bool canJump = true;
    /// <summary>Открыто окно (инвентарь, торговля): курсор свободен, клик не захватывает его, обзор стоит.</summary>
    [HideInInspector] public bool uiOpen;

    [Header("Cutscene exit")]
    [Tooltip("Layers the player stands on after a cutscene (ground search under the camera)")]
    public LayerMask groundMask = ~0;

    /// <summary>Множитель скорости от боевой системы (баффы/проклятия). 1 = без изменений.</summary>
    [HideInInspector] public float externalSpeedMultiplier = 1f;

    public bool IsGrounded { get; private set; }
    /// <summary>Идёт рывок (карты «Выпад», «Шаг в тень»).</summary>
    public bool IsDashing => dashTimeLeft > 0f;
    public bool IsSprinting { get; private set; }
    public bool IsCrouching { get; private set; }
    /// <summary>Пока true — контроллер не трогает трансформы (их ведёт анимация).</summary>
    public bool InCutscene { get; private set; }
    /// <summary>0..1 — насколько управление вернулось игроку после катсцены.</summary>
    public float ControlWeight { get; private set; } = 1f;
    /// <summary>Скорость поворота взгляда, градусов/сек (x — рысканье, y — тангаж). Для sway рук.</summary>
    public Vector2 LookVelocity { get; private set; }
    public Vector3 HorizontalVelocity => horizontalVelocity;
    public Vector3 Velocity => horizontalVelocity + Vector3.up * verticalVelocity;
    /// <summary>Горизонтальная скорость, 0..1 от бега — удобно для аниматора рук.</summary>
    public float NormalizedSpeed => horizontalVelocity.magnitude / Mathf.Max(0.01f, sprintSpeed);

    /// <summary>Вызывается на каждом шаге — для звуков и шума, который слышат враги.</summary>
    public event System.Action OnFootstep;
    /// <summary>Вызывается при приземлении, параметр — скорость падения.</summary>
    public event System.Action<float> OnLand;
    /// <summary>Вызывается в момент прыжка.</summary>
    public event System.Action OnJump;

    CharacterController controller;
    Vector3 horizontalVelocity;
    float verticalVelocity;
    Vector2 moveInput;

    float targetYaw, targetPitch, yaw, pitch;
    float currentHeight;

    float lastGroundedTime = -10f;
    float lastJumpPressedTime = -10f;
    bool crouchToggled;

    float bobPhase, bobWeight;
    int lastStep;
    float tilt, landOffset, breathTime;
    // Головокружение (оглушение магией): картинка запаздывает за мышью и плывёт
    float dizzyUntil, dizzyDuration, dizzyWeight, dizzyTime;
    // Медленное отталкивание (магия): скорость, которая плавно гаснет
    Vector3 pushVelocity; float pushTimeLeft, pushDuration;
    // Падение камеры при смерти
    float deathFallTime = -1f, deathRollSign = 1f; bool deathImpact;

    // Бленд камеры из позы катсцены в позу игрока
    float handoffTime, handoffDuration;
    Vector3 handoffCamPos;
    Quaternion handoffCamRot;

    int lookSuppressFrames;

    // Рывок и тряска камеры (боевая система)
    Vector3 dashVelocity;
    float dashTimeLeft;
    float shakeAmount, shakeTime;
    Vector2 kickOffset;

    InputAction moveAction, lookMouseAction, lookStickAction, jumpAction, sprintAction, crouchAction;

    // ---------- Жизненный цикл ----------
    void Awake()
    {
        controller = GetComponent<CharacterController>();
        if (playerCamera == null) playerCamera = GetComponentInChildren<Camera>();
        if (cameraHolder == null && playerCamera != null) cameraHolder = playerCamera.transform.parent;

        currentHeight = standHeight;
        ApplyHeight();

        yaw = targetYaw = transform.eulerAngles.y;
        if (playerCamera != null)
        {
            if (baseFov <= 0f) baseFov = playerCamera.fieldOfView;
            playerCamera.fieldOfView = baseFov;
        }

        CreateInput();
    }

    void OnEnable() => SetInputEnabled(true);
    void OnDisable() => SetInputEnabled(false);

    void OnDestroy()
    {
        moveAction?.Dispose(); lookMouseAction?.Dispose(); lookStickAction?.Dispose();
        jumpAction?.Dispose(); sprintAction?.Dispose(); crouchAction?.Dispose();
    }

    void Start() => LockCursor(true);

    void Update()
    {
        float dt = Time.deltaTime;
        HandleCursor();
        if (InCutscene) { LookVelocity = Vector2.zero; return; }

        UpdateHandoff(dt);
        HandleLook(dt);
        HandleCrouch(dt);
        HandleMovement(dt);
        HandleCameraEffects(dt);
        ApplyHandoffBlend();
    }

    // ---------- Катсцены ----------
    /// <summary>Отдать трансформы анимации (пробуждение, катсцены).</summary>
    public void EnterCutscene()
    {
        InCutscene = true;
        ControlWeight = 0f;
        horizontalVelocity = Vector3.zero;
        verticalVelocity = 0f;
        handoffDuration = 0f;
    }

    /// <summary>
    /// Вернуть управление игроку. Берёт текущую позу камеры (какой её оставила анимация),
    /// ставит игрока на землю под камерой (или в standPoint) и плавно ведёт камеру
    /// в обычную позицию за blendTime секунд. Взгляд продолжается туда, куда смотрела камера.
    /// </summary>
    public void ExitCutscene(float blendTime, Transform standPoint = null)
    {
        if (playerCamera == null) { InCutscene = false; ControlWeight = 1f; return; }

        Transform cam = playerCamera.transform;
        Vector3 camPos = cam.position;
        Quaternion camRot = cam.rotation;

        Vector3 pivot;
        float newYaw, newPitch;
        if (standPoint != null)
        {
            pivot = standPoint.position;
            newYaw = standPoint.eulerAngles.y;
            newPitch = 0f;
        }
        else
        {
            Vector3 f = camRot * Vector3.forward;
            newYaw = Mathf.Atan2(f.x, f.z) * Mathf.Rad2Deg;
            newPitch = -Mathf.Asin(Mathf.Clamp(f.y, -1f, 1f)) * Mathf.Rad2Deg;
            pivot = new Vector3(camPos.x, transform.position.y, camPos.z);
        }

        controller.enabled = false; // чтобы луч не попал в собственную капсулу и телепорт сработал
        if (Physics.Raycast(pivot + Vector3.up * 0.5f, Vector3.down, out RaycastHit hit, 4f, groundMask,
                QueryTriggerInteraction.Ignore))
            pivot.y = hit.point.y;
        transform.SetPositionAndRotation(pivot, Quaternion.Euler(0f, newYaw, 0f));
        controller.enabled = true;
        // Камера в этом кадре остаётся ровно там, где её оставила анимация (без скачка)
        cam.SetPositionAndRotation(camPos, camRot);

        yaw = targetYaw = newYaw;
        pitch = targetPitch = Mathf.Clamp(newPitch, -maxPitch, maxPitch);
        currentHeight = standHeight;
        horizontalVelocity = Vector3.zero;
        verticalVelocity = 0f;
        tilt = landOffset = bobWeight = 0f;
        lastGroundedTime = Time.time;

        handoffCamPos = camPos;
        handoffCamRot = camRot;
        handoffDuration = Mathf.Max(0f, blendTime);
        handoffTime = 0f;
        InCutscene = false;
        ControlWeight = handoffDuration > 0f ? 0f : 1f;
    }

    void UpdateHandoff(float dt)
    {
        if (handoffDuration <= 0f) { ControlWeight = 1f; return; }
        handoffTime += dt;
        float t = Mathf.Clamp01(handoffTime / handoffDuration);
        // Управление возвращается во второй половине подъёма
        ControlWeight = Mathf.SmoothStep(0f, 1f, Mathf.InverseLerp(0.4f, 1f, t));
    }

    void ApplyHandoffBlend()
    {
        if (handoffDuration <= 0f || playerCamera == null) return;
        float t = Mathf.Clamp01(handoffTime / handoffDuration);
        float w = t * t * t * (t * (t * 6f - 15f) + 10f); // smootherstep
        Transform cam = playerCamera.transform;
        cam.SetPositionAndRotation(
            Vector3.Lerp(handoffCamPos, cam.position, w),
            Quaternion.Slerp(handoffCamRot, cam.rotation, w));
        if (t >= 1f) handoffDuration = 0f;
    }

    // ---------- Ввод ----------
    void CreateInput()
    {
        moveAction = new InputAction("Move", InputActionType.Value);
        moveAction.AddCompositeBinding("2DVector")
            .With("Up", "<Keyboard>/w").With("Down", "<Keyboard>/s")
            .With("Left", "<Keyboard>/a").With("Right", "<Keyboard>/d");
        moveAction.AddCompositeBinding("2DVector")
            .With("Up", "<Keyboard>/upArrow").With("Down", "<Keyboard>/downArrow")
            .With("Left", "<Keyboard>/leftArrow").With("Right", "<Keyboard>/rightArrow");
        moveAction.AddBinding("<Gamepad>/leftStick");

        lookMouseAction = new InputAction("LookMouse", InputActionType.Value, "<Mouse>/delta");
        lookStickAction = new InputAction("LookStick", InputActionType.Value, "<Gamepad>/rightStick");

        jumpAction = new InputAction("Jump", InputActionType.Button, "<Keyboard>/space");
        jumpAction.AddBinding("<Gamepad>/buttonSouth");

        sprintAction = new InputAction("Sprint", InputActionType.Button, "<Keyboard>/leftShift");
        sprintAction.AddBinding("<Gamepad>/leftStickPress");

        crouchAction = new InputAction("Crouch", InputActionType.Button, "<Keyboard>/leftCtrl");
        crouchAction.AddBinding("<Keyboard>/c");
        crouchAction.AddBinding("<Gamepad>/buttonEast");
    }

    void SetInputEnabled(bool on)
    {
        foreach (var a in new[] { moveAction, lookMouseAction, lookStickAction, jumpAction, sprintAction, crouchAction })
        {
            if (a == null) continue;
            if (on) a.Enable(); else a.Disable();
        }
    }

    // ---------- Курсор ----------
    void HandleCursor()
    {
        var kb = Keyboard.current;
        var mouse = Mouse.current;
        if (uiOpen) { if (Cursor.lockState == CursorLockMode.Locked) LockCursor(false); return; }
        if (kb != null && kb.escapeKey.wasPressedThisFrame) LockCursor(false);
        else if (mouse != null && mouse.leftButton.wasPressedThisFrame && Cursor.lockState != CursorLockMode.Locked)
            LockCursor(true);
    }

    public void LockCursor(bool locked)
    {
        Cursor.lockState = locked ? CursorLockMode.Locked : CursorLockMode.None;
        Cursor.visible = !locked;
        // В момент захвата курсора мышь даёт огромный скачок — пропускаем пару кадров
        if (locked) lookSuppressFrames = 3;
    }

    void OnApplicationFocus(bool focus)
    {
        if (focus) lookSuppressFrames = 3;
    }

    // ---------- Обзор ----------
    void HandleLook(float dt)
    {
        if (canLook && Cursor.lockState == CursorLockMode.Locked)
        {
            Vector2 mouse = lookMouseAction.ReadValue<Vector2>();
            if (lookSuppressFrames > 0) { lookSuppressFrames--; mouse = Vector2.zero; }
            Vector2 look = mouse * mouseSensitivity
                         + lookStickAction.ReadValue<Vector2>() * (gamepadSensitivity * dt);
            look *= ControlWeight;
            targetYaw += look.x;
            targetPitch += invertY ? look.y : -look.y;
            targetPitch = Mathf.Clamp(targetPitch, -maxPitch, maxPitch);
        }

        float prevYaw = yaw, prevPitch = pitch;
        // При головокружении обзор догоняет мышь очень медленно — «картинка опаздывает»
        float smoothing = dizzyWeight > 0.01f ? Mathf.Lerp(lookSmoothing > 0f ? lookSmoothing : 40f, 2.2f, dizzyWeight) : lookSmoothing;
        if (smoothing > 0f)
        {
            float t = 1f - Mathf.Exp(-smoothing * dt);
            yaw = Mathf.Lerp(yaw, targetYaw, t);
            pitch = Mathf.Lerp(pitch, targetPitch, t);
        }
        else
        {
            yaw = targetYaw;
            pitch = targetPitch;
        }
        LookVelocity = dt > 0f ? new Vector2(yaw - prevYaw, pitch - prevPitch) / dt : Vector2.zero;

        transform.rotation = Quaternion.Euler(0f, yaw, 0f);
        if (cameraHolder != null) cameraHolder.localRotation = Quaternion.Euler(pitch, 0f, 0f);
    }

    // ---------- Присед ----------
    void HandleCrouch(float dt)
    {
        bool wantCrouch;
        if (crouchToggle)
        {
            if (canMove && crouchAction.WasPressedThisFrame()) crouchToggled = !crouchToggled;
            wantCrouch = crouchToggled;
        }
        else wantCrouch = canMove && crouchAction.IsPressed();

        // Не даём встать, если над головой потолок
        if (!wantCrouch && IsCrouching && CeilingBlocked()) wantCrouch = true;
        IsCrouching = wantCrouch;
        if (crouchToggle) crouchToggled = wantCrouch;

        float targetHeight = IsCrouching ? crouchHeight : standHeight;
        currentHeight = Mathf.Lerp(currentHeight, targetHeight, 1f - Mathf.Exp(-crouchTransitionSpeed * dt));
        ApplyHeight();
    }

    void ApplyHeight()
    {
        controller.height = currentHeight;
        controller.center = new Vector3(0f, currentHeight * 0.5f, 0f);
        if (cameraHolder != null)
            cameraHolder.localPosition = new Vector3(0f, currentHeight - eyeOffsetFromTop, 0f);
    }

    bool CeilingBlocked()
    {
        // Учитываем масштаб игрока: размеры CharacterController заданы в локальных единицах
        float s = Mathf.Abs(transform.lossyScale.y);
        float r = controller.radius * s * 0.95f;
        Vector3 origin = transform.position + Vector3.up * (currentHeight * s - r);
        float dist = (standHeight - currentHeight) * s + 0.05f;
        return Physics.SphereCast(origin, r, Vector3.up, out _, dist, ceilingMask, QueryTriggerInteraction.Ignore);
    }

    // ---------- Движение ----------
    void HandleMovement(float dt)
    {
        moveInput = canMove ? moveAction.ReadValue<Vector2>() : Vector2.zero;
        if (moveInput.sqrMagnitude > 1f) moveInput.Normalize();
        moveInput *= ControlWeight;

        IsSprinting = canMove && canSprint && sprintAction.IsPressed()
                      && moveInput.y > 0.1f && !IsCrouching && IsGrounded;

        float targetSpeed = (IsCrouching ? crouchSpeed : IsSprinting ? sprintSpeed : walkSpeed)
                            * Mathf.Max(0f, externalSpeedMultiplier);
        Vector3 wish = (transform.right * moveInput.x + transform.forward * moveInput.y) * targetSpeed;

        // Мягкий разгон и торможение (экспоненциальное сглаживание, не зависит от FPS)
        float rate = wish.sqrMagnitude > horizontalVelocity.sqrMagnitude ? acceleration : deceleration;
        if (!IsGrounded) rate *= airControl;
        horizontalVelocity = Vector3.Lerp(horizontalVelocity, wish, 1f - Mathf.Exp(-rate * dt));

        // Прыжок: буфер нажатия + coyote time
        if (canMove && canJump && ControlWeight > 0.95f && jumpAction.WasPressedThisFrame())
            lastJumpPressedTime = Time.time;

        bool jumped = false;
        bool jumpQueued = Time.time - lastJumpPressedTime <= jumpBuffer;
        bool canCoyote = Time.time - lastGroundedTime <= coyoteTime;
        if (jumpQueued && canCoyote && verticalVelocity <= 0.01f)
        {
            if (IsCrouching)
            {
                // Прыжок из приседа — просто встаём (если есть куда)
                if (!CeilingBlocked() && crouchToggle) crouchToggled = false;
                lastJumpPressedTime = -10f;
            }
            else
            {
                verticalVelocity = Mathf.Sqrt(jumpHeight * -2f * gravity);
                lastJumpPressedTime = -10f;
                lastGroundedTime = -10f;
                jumped = true;
                OnJump?.Invoke();
            }
        }

        // Гравитация
        if (IsGrounded && !jumped && verticalVelocity < 0f) verticalVelocity = -2f;
        verticalVelocity += gravity * dt;

        float fallSpeed = verticalVelocity;
        bool wasGrounded = IsGrounded;
        Vector3 motion = horizontalVelocity + Vector3.up * verticalVelocity;
        if (pushTimeLeft > 0f)
        {
            pushTimeLeft -= dt;
            motion += pushVelocity * Mathf.Clamp01(pushTimeLeft / Mathf.Max(0.01f, pushDuration));
        }
        if (dashTimeLeft > 0f)
        {
            dashTimeLeft -= dt;
            motion = dashVelocity + Vector3.up * Mathf.Min(0f, verticalVelocity);
            if (dashTimeLeft <= 0f) horizontalVelocity = dashVelocity * 0.35f; // мягкий выход из рывка
        }
        CollisionFlags flags = controller.Move(motion * dt);

        // Удар головой о потолок
        if ((flags & CollisionFlags.Above) != 0 && verticalVelocity > 0f) verticalVelocity = 0f;

        // Прилипание к земле: не «подпрыгиваем» на спусках и ступеньках вниз
        if (wasGrounded && !controller.isGrounded && !jumped && verticalVelocity <= 0f)
            SnapToGround();

        bool groundedNow = controller.isGrounded;
        if (groundedNow && !wasGrounded && fallSpeed < -landingMinSpeed)
            Land(-fallSpeed);

        IsGrounded = groundedNow;
        if (IsGrounded) lastGroundedTime = Time.time;
    }

    void SnapToGround()
    {
        float r = controller.radius * Mathf.Abs(transform.lossyScale.y) * 0.9f;
        Vector3 origin = transform.position + Vector3.up * (r + 0.05f);
        if (Physics.SphereCast(origin, r, Vector3.down, out RaycastHit hit, groundSnapDistance + 0.05f,
                ~0, QueryTriggerInteraction.Ignore)
            && Vector3.Angle(hit.normal, Vector3.up) <= controller.slopeLimit)
        {
            controller.Move(Vector3.down * (hit.distance + controller.skinWidth));
        }
    }

    void Land(float speed)
    {
        landOffset = -Mathf.Min(speed * landingStrength, maxLandingDip);
        PlayFootstep(1.2f);
        OnLand?.Invoke(speed);
    }

    // ---------- Эффекты камеры ----------
    void HandleCameraEffects(float dt)
    {
        if (playerCamera == null) return;
        if (deathFallTime >= 0f) { UpdateDeathFall(dt); return; }

        // Головокружение: плавно нарастает и спадает
        float dizzyTarget = Time.time < dizzyUntil ? Mathf.Clamp01((dizzyUntil - Time.time) / Mathf.Max(0.3f, dizzyDuration * 0.4f)) : 0f;
        dizzyWeight = Mathf.MoveTowards(dizzyWeight, dizzyTarget, dt * (dizzyTarget > dizzyWeight ? 4f : 0.8f));
        dizzyTime += dt * (0.6f + dizzyWeight);

        float speed = horizontalVelocity.magnitude;
        bool moving = IsGrounded && speed > 0.1f;

        // Сила покачивания зависит от скорости
        float targetWeight = moving ? Mathf.Clamp(speed / walkSpeed, 0f, 1.4f) : 0f;
        if (IsCrouching) targetWeight *= crouchBobMultiplier;
        if (!enableHeadBob) targetWeight = 0f;
        bobWeight = Mathf.Lerp(bobWeight, targetWeight, 1f - Mathf.Exp(-bobSmoothing * dt));

        if (moving)
        {
            // Одна «пи» фазы = один шаг
            bobPhase += Mathf.PI * (speed / bobStride) * dt;
            int step = Mathf.FloorToInt(bobPhase / Mathf.PI);
            if (step != lastStep)
            {
                lastStep = step;
                PlayFootstep(IsCrouching ? 0.4f : IsSprinting ? 1.1f : 1f);
            }
        }

        // Восьмёрка: низ камеры совпадает с моментом шага
        float bobY = -Mathf.Cos(bobPhase * 2f) * bobVerticalAmount * bobWeight;
        float bobX = Mathf.Sin(bobPhase) * bobHorizontalAmount * bobWeight;
        float bobRoll = Mathf.Sin(bobPhase) * bobRollAmount * bobWeight;

        // Лёгкое дыхание, когда стоим
        breathTime += dt;
        float idle = 1f - Mathf.Clamp01(bobWeight);
        float breath = Mathf.Sin(breathTime * idleBreathSpeed) * idleBreathAmount * idle;

        // Наклон при стрейфе
        float targetTilt = -moveInput.x * strafeTilt;
        tilt = Mathf.Lerp(tilt, targetTilt, 1f - Mathf.Exp(-tiltSmoothing * dt));

        // Возврат после приземления
        landOffset = Mathf.Lerp(landOffset, 0f, 1f - Mathf.Exp(-landingRecover * dt));

        // Тряска и «отдача» камеры от ударов
        Vector3 shake = Vector3.zero;
        if (shakeTime > 0f)
        {
            shakeTime -= dt;
            float a = shakeAmount * Mathf.Clamp01(shakeTime * 6f);
            shake = new Vector3(
                (Mathf.PerlinNoise(Time.time * 35f, 0f) - 0.5f) * 2f * a,
                (Mathf.PerlinNoise(0f, Time.time * 35f) - 0.5f) * 2f * a, 0f);
        }
        kickOffset = Vector2.Lerp(kickOffset, Vector2.zero, 1f - Mathf.Exp(-14f * dt));

        // Плывущая картинка при головокружении
        Vector3 dizzyRot = dizzyWeight > 0.001f
            ? new Vector3(Mathf.Sin(dizzyTime * 1.1f) * 3f, Mathf.Sin(dizzyTime * 0.7f + 1f) * 4f, Mathf.Sin(dizzyTime * 0.9f) * 9f) * dizzyWeight
            : Vector3.zero;
        Vector3 dizzyPos = new Vector3(Mathf.Sin(dizzyTime * 0.8f) * 0.04f, Mathf.Sin(dizzyTime * 1.3f) * 0.03f, 0f) * dizzyWeight;

        playerCamera.transform.localPosition = new Vector3(bobX, bobY + breath + landOffset, 0f) + shake * 0.02f + dizzyPos;
        playerCamera.transform.localRotation = Quaternion.Euler(kickOffset.y + shake.y + dizzyRot.x, kickOffset.x + shake.x + dizzyRot.y, tilt + bobRoll + dizzyRot.z);

        // FOV при беге (и «дыхание» обзора при головокружении)
        float targetFov = baseFov + (IsSprinting && speed > walkSpeed * 0.9f ? sprintFovBoost : 0f) + Mathf.Sin(dizzyTime * 1.7f) * 5f * dizzyWeight;
        playerCamera.fieldOfView = Mathf.Lerp(playerCamera.fieldOfView, targetFov, 1f - Mathf.Exp(-fovSmoothing * dt));
    }

    // ---------- Боевая система ----------
    /// <summary>Рывок в мировом направлении (горизонтально) на distance метров за duration секунд.</summary>
    public void Dash(Vector3 direction, float distance, float duration)
    {
        direction.y = 0f;
        if (direction.sqrMagnitude < 0.0001f) direction = transform.forward;
        duration = Mathf.Max(0.05f, duration);
        dashVelocity = direction.normalized * (distance / duration);
        dashTimeLeft = duration;
    }

    public void CancelDash() => dashTimeLeft = 0f;

    /// <summary>Тряска камеры: amount — градусы, duration — секунды.</summary>
    /// <summary>Головокружение на seconds секунд: обзор запаздывает, картинка плывёт.</summary>
    public void AddDizzy(float seconds)
    {
        if (seconds <= 0f) return;
        dizzyUntil = Mathf.Max(dizzyUntil, Time.time + seconds);
        dizzyDuration = Mathf.Max(seconds, dizzyUntil - Time.time);
    }

    /// <summary>Медленный толчок: скорость velocity плавно гаснет за duration.</summary>
    public void Push(Vector3 velocity, float duration)
    {
        velocity.y = 0f;
        pushVelocity = velocity;
        pushDuration = pushTimeLeft = Mathf.Max(0.05f, duration);
    }

    /// <summary>Смерть: камера тяжело падает на землю и заваливается набок.</summary>
    public void PlayDeathFall()
    {
        if (deathFallTime >= 0f) return;
        deathFallTime = 0f;
        deathImpact = false;
        deathRollSign = Random.value < 0.5f ? -1f : 1f;
        dizzyUntil = 0f; dizzyWeight = 0f; pushTimeLeft = 0f;
    }

    void UpdateDeathFall(float dt)
    {
        deathFallTime += dt;
        const float fall = 0.5f;
        float k = Mathf.Clamp01(deathFallTime / fall);
        float drop = currentHeight - eyeOffsetFromTop - 0.18f;   // до самой земли
        float y = -drop * k * k;                                  // ускоряется, как тело
        if (k >= 1f)
        {
            if (!deathImpact) { deathImpact = true; Shake(1.8f, 0.3f); }
            float after = deathFallTime - fall;
            y += Mathf.Abs(Mathf.Sin(after * 14f)) * 0.07f * Mathf.Exp(-after * 7f); // отскок от земли
        }
        float r = 1f - Mathf.Pow(1f - Mathf.Clamp01(deathFallTime / (fall * 1.15f)), 3f);
        Vector3 shake = Vector3.zero;
        if (shakeTime > 0f)
        {
            shakeTime -= dt;
            float a = shakeAmount * Mathf.Clamp01(shakeTime * 6f);
            shake = new Vector3((Mathf.PerlinNoise(Time.time * 35f, 0f) - 0.5f) * 2f * a, (Mathf.PerlinNoise(0f, Time.time * 35f) - 0.5f) * 2f * a, 0f);
        }
        playerCamera.transform.localPosition = new Vector3(deathRollSign * 0.15f * r, y, 0.1f * r);
        playerCamera.transform.localRotation = Quaternion.Euler(-12f * r + shake.y, deathRollSign * 8f * r + shake.x, deathRollSign * 82f * r);
    }

    public void Shake(float amount, float duration)
    {
        if (amount >= shakeAmount * Mathf.Clamp01(shakeTime * 6f))
        {
            shakeAmount = amount;
            shakeTime = duration;
        }
    }

    /// <summary>Резкий толчок камеры (градусы: x — вбок, y — вверх/вниз), сам гаснет.</summary>
    public void Kick(Vector2 degrees) => kickOffset += degrees;

    void PlayFootstep(float volumeScale)
    {
        OnFootstep?.Invoke();
        if (footstepSource == null || footstepClips == null || footstepClips.Length == 0) return;

        AudioClip clip = footstepClips[Random.Range(0, footstepClips.Length)];
        footstepSource.pitch = Random.Range(0.9f, 1.1f);
        footstepSource.PlayOneShot(clip, footstepVolume * volumeScale);
    }
}
