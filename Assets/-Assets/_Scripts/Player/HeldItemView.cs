using UnityEngine;

/// <summary>
/// Предмет в левой руке от первого лица (фонарь). Выбран в инвентаре — левая рука поднимается в кадр (IK плеча и локтя),
/// пальцы сжимаются в кулак, фонарь висит ручкой в кулаке и качается маятником от движений руки; свет мерцает.
/// Достал оружие (Q) — рука опускается, фонарь уходит в сумку. Ставит себя PlayerCombat.
/// Выполняется после PlayerArms: рука двигается поверх анимации и покачивания рук.
/// </summary>
[DefaultExecutionOrder(1000)]
[DisallowMultipleComponent]
public class HeldItemView : MonoBehaviour
{
    [Header("Left hand (camera space)")]
    [Tooltip("Where the fist is held, relative to the camera")]
    public Vector3 fistOffset = new Vector3(-0.3f, 0.03f, 0.6f);
    [Tooltip("Elbow hint direction, camera space")]
    public Vector3 elbowHint = new Vector3(-0.7f, -1f, -0.3f);
    [Tooltip("Extra hand turn in the fist pose (local euler)")]
    public Vector3 handEuler = Vector3.zero;
    public float fingerCurl = 80f;
    public float thumbCurl = 35f;
    public float raiseSpeed = 2.6f;
    [Tooltip("Size of the held item relative to its prefab (the lantern is big this close to the eye)")]
    public float heldScale = 0.62f;
    [Tooltip("Lantern handle shift down from the fist center, m")]
    public float gripDepth = 0f;

    [Header("Swing")]
    public float swingStiffness = 40f;
    public float swingDamping = 3.5f;
    [Tooltip("Degrees per s2 of swing for 1 m per s2 of hand acceleration")]
    public float swingFromMotion = 9f;
    public float maxSwing = 30f;

    PlayerCombat pc;
    FirstPersonController fpc;
    CharacterController cc;
    GameObject inst;
    ItemDefinition shown;
    Light lamp;
    float lampBase, raise, bobPhase;

    Transform upper, fore, hand;
    Transform[][] fingers;
    Transform[] thumb;
    Quaternion[][] fingerRest;
    Quaternion[] thumbRest;
    bool rigReady;

    Vector2 swing, swingVel;
    Vector3 lastGrip, lastGripVel;
    bool hasLastGrip;

    void Start()
    {
        pc = GetComponent<PlayerCombat>();
        fpc = GetComponent<FirstPersonController>();
        cc = GetComponent<CharacterController>();
    }

    void FindRig()
    {
        rigReady = true;
        if (pc.Arms == null || pc.Arms.armsRoot == null) return;
        hand = FindChild(pc.Arms.armsRoot, "hand.L");
        if (hand == null || hand.parent == null || hand.parent.parent == null) { hand = null; return; }
        fore = hand.parent;
        upper = fore.parent;
        string[] names = { "f_index", "f_middle", "f_ring", "f_pinky" };
        fingers = new Transform[names.Length][];
        for (int i = 0; i < names.Length; i++)
        {
            fingers[i] = new Transform[3];
            for (int j = 0; j < 3; j++) fingers[i][j] = FindChild(hand, $"{names[i]}.0{j + 1}.L");
        }
        thumb = new Transform[3];
        for (int j = 0; j < 3; j++) thumb[j] = FindChild(hand, $"thumb.0{j + 1}.L");
        // Исходный поворот пальцев: кулак задаётся от него, а не накапливается каждый кадр
        fingerRest = new Quaternion[fingers.Length][];
        for (int i = 0; i < fingers.Length; i++)
        {
            fingerRest[i] = new Quaternion[3];
            for (int j = 0; j < 3; j++) if (fingers[i][j] != null) fingerRest[i][j] = fingers[i][j].localRotation;
        }
        thumbRest = new Quaternion[3];
        for (int j = 0; j < 3; j++) if (thumb[j] != null) thumbRest[j] = thumb[j].localRotation;
    }

    static Transform FindChild(Transform root, string n)
    {
        foreach (var t in root.GetComponentsInChildren<Transform>(true)) if (t.name == n) return t;
        return null;
    }

    void LateUpdate()
    {
        if (pc == null || pc.Inventory == null) return;
        if (!rigReady) FindRig();
        float dt = Time.deltaTime;
        var want = pc.Health.IsDead ? null : pc.Inventory.Held;

        // Сменился предмет: сначала опустить руку со старым
        if (shown != want)
        {
            raise = Mathf.MoveTowards(raise, 0f, dt * raiseSpeed * 1.6f);
            if (raise <= 0.001f || inst == null)
            {
                if (inst != null) Destroy(inst);
                inst = null; lamp = null;
                shown = want;
                if (shown != null && shown.heldPrefab != null) Spawn();
            }
        }
        else raise = Mathf.MoveTowards(raise, shown != null ? 1f : 0f, dt * raiseSpeed);

        // Катсцена (пробуждение, сюжетные сцены): камера не наша — ни руки, ни фонаря
        bool cutscene = pc.Controller != null && pc.Controller.InCutscene;
        if (inst != null && inst.activeSelf == cutscene) { inst.SetActive(!cutscene); hasLastGrip = false; }
        if (cutscene) return;

        float k = raise * raise * (3f - 2f * raise);
        Transform view = pc.View;

        // Поднять руку и сжать кулак
        if (hand != null && k > 0f)
        {
            Vector3 v = cc != null ? cc.velocity : Vector3.zero; v.y = 0f;
            float amp = Mathf.Clamp01(v.magnitude / 4f);
            bobPhase += dt * (2f + v.magnitude * 2.2f);
            Vector3 bob = new Vector3(Mathf.Sin(bobPhase) * 0.012f, Mathf.Abs(Mathf.Cos(bobPhase)) * 0.01f, 0f) * amp;
            Vector3 lookLag = Vector3.zero;
            if (fpc != null) lookLag = Vector3.ClampMagnitude(new Vector3(-fpc.LookVelocity.x * 0.0002f, -fpc.LookVelocity.y * 0.00015f, 0f), 0.03f);

            Vector3 target = Vector3.Lerp(hand.position, view.TransformPoint(fistOffset + bob + lookLag), k);
            Vector3 pole = upper.position + view.TransformDirection(elbowHint.normalized) * 0.5f;
            SolveArm(target, pole);
            if (handEuler != Vector3.zero) hand.localRotation *= Quaternion.Euler(handEuler * k);
            CurlFingers(k);
        }

        if (inst == null) return;

        // Ручка фонаря — в кулаке
        Vector3 grip = hand != null ? GripPoint() : view.TransformPoint(fistOffset + Vector3.down * (1f - k) * 0.4f);
        inst.transform.position = grip;

        // Маятник: раскачивается от ускорения руки
        if (dt > 1e-5f)
        {
            Vector3 vel = hasLastGrip ? (grip - lastGrip) / dt : Vector3.zero;
            Vector3 acc = hasLastGrip ? Vector3.ClampMagnitude((vel - lastGripVel) / dt, 30f) : Vector3.zero;
            lastGrip = grip; lastGripVel = vel; hasLastGrip = true;
            Vector3 a = Quaternion.Inverse(Quaternion.Euler(0f, view.eulerAngles.y, 0f)) * acc;
            // x — наклон вперёд-назад (вокруг правой оси), y — вбок (вокруг оси взгляда)
            Vector2 force = new Vector2(-a.z, a.x) * swingFromMotion;
            swingVel += (force - swing * swingStiffness - swingVel * swingDamping) * dt;
            swing = Vector2.ClampMagnitude(swing + swingVel * dt, maxSwing);
        }
        // Висит отвесно по миру, чуть повернут к камере
        inst.transform.rotation = Quaternion.Euler(0f, view.eulerAngles.y + 25f, 0f) * Quaternion.Euler(swing.x, 0f, swing.y);

        if (lamp != null) lamp.intensity = lampBase * k * (0.88f + Mathf.PerlinNoise(Time.time * 7f, 0.3f) * 0.24f);
    }

    Vector3 GripPoint()
    {
        // Середина средних фаланг сжатых пальцев, чуть ближе к ладони — внутри кулака
        Vector3 sum = Vector3.zero; int n = 0;
        if (fingers != null)
            foreach (var f in fingers)
                if (f[1] != null) { sum += f[1].position; n++; }
        if (n == 0) return hand.position;
        return Vector3.Lerp(sum / n, hand.position, 0.25f) + Vector3.down * gripDepth;
    }

    void SolveArm(Vector3 target, Vector3 pole)
    {
        Vector3 a = upper.position, b = fore.position, c = hand.position;
        float la = (b - a).magnitude, lb = (c - b).magnitude;
        if (la < 1e-4f || lb < 1e-4f) return;
        Vector3 dir = target - a;
        float d = Mathf.Clamp(dir.magnitude, 0.01f, (la + lb) * 0.999f);
        Vector3 n = dir.normalized;
        float cosA = Mathf.Clamp((la * la + d * d - lb * lb) / (2f * la * d), -1f, 1f);
        Vector3 m = Vector3.ProjectOnPlane(pole - a, n);
        if (m.sqrMagnitude < 1e-8f) m = Vector3.ProjectOnPlane(Vector3.down, n);
        m.Normalize();
        Vector3 elbow = a + n * (cosA * la) + m * (Mathf.Sqrt(1f - cosA * cosA) * la);
        upper.rotation = Quaternion.FromToRotation(b - a, elbow - a) * upper.rotation;
        b = fore.position; c = hand.position;
        fore.rotation = Quaternion.FromToRotation(c - b, a + n * d - b) * fore.rotation;
    }

    void CurlFingers(float k)
    {
        if (fingers != null)
            for (int i = 0; i < fingers.Length; i++)
                for (int j = 0; j < 3; j++)
                    if (fingers[i][j] != null)
                        fingers[i][j].localRotation = fingerRest[i][j] * Quaternion.AngleAxis(fingerCurl * k * (j == 0 ? 0.9f : 1f), Vector3.right);
        if (thumb != null)
            for (int j = 1; j < 3; j++)
                if (thumb[j] != null) thumb[j].localRotation = thumbRest[j] * Quaternion.AngleAxis(thumbCurl * k, Vector3.right);
    }

    void Spawn()
    {
        inst = Instantiate(shown.heldPrefab);
        inst.name = "Held " + shown.displayName;
        inst.transform.localScale = shown.heldPrefab.transform.localScale * heldScale;
        inst.SetActive(true);
        foreach (var c in inst.GetComponentsInChildren<Collider>()) Destroy(c);
        foreach (var r in inst.GetComponentsInChildren<Renderer>())
            r.shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.Off;
        lamp = inst.GetComponentInChildren<Light>();
        lampBase = lamp != null ? lamp.intensity : 0f;
        raise = 0f;
        swing = swingVel = Vector2.zero;
        hasLastGrip = false;
    }

    void OnDestroy() { if (inst != null) Destroy(inst); }
}
