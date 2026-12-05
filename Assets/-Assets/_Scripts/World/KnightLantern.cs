using UnityEngine;

/// <summary>
/// Ночью у рыцаря на поясе слева висит зажжённый фонарь, днём его нет.
///   • сам фонарь появляется и исчезает только когда рыцарь вне поля зрения игрока (вне кадра или за стеной);
///   • свет разгорается и гаснет плавно (в сумерках, на рассвете) — пятно света на земле не вспыхивает;
///   • висит на поясе (кость Hips, не бедро — не проходит сквозь ногу), отвесно, и качается маятником на ходу.
/// Ставит WorldPopulation (поле knightLanternPrefab).
/// </summary>
public class KnightLantern : MonoBehaviour
{
    public GameObject lanternPrefab;
    [Range(0f, 1f)] public float nightThreshold = 0.55f;
    [Tooltip("Hang point from the hips: x - to the knight's left, y - up, z - forward, m")]
    public Vector3 beltOffset = new Vector3(0.24f, -0.04f, 0.06f);
    public float scale = 0.75f;
    public float lightIntensity = 1.6f;
    public float lightRange = 7f;
    [Tooltip("Seconds for the light to kindle or die out")]
    public float fadeTime = 2.5f;

    [Header("Swing")]
    public float swingStiffness = 45f;
    public float swingDamping = 3f;
    public float swingFromMotion = 10f;
    public float maxSwing = 28f;

    GameObject inst;
    Light lamp;
    Renderer body;
    Transform hips;
    float glow, nextCheck;
    bool want;
    Vector2 swing, swingVel;
    Vector3 lastAnchor, lastVel;
    bool hasLast;

    static Plane[] planes = new Plane[6];
    static int planesFrame = -1;

    void Start()
    {
        if (lanternPrefab == null) { enabled = false; return; }
        body = GetComponentInChildren<SkinnedMeshRenderer>();
        hips = FindBone("Hips") ?? FindBone("pelvis") ?? FindBone("Pelvis");
        inst = Instantiate(lanternPrefab);
        inst.name = "KnightLantern";
        inst.transform.localScale = lanternPrefab.transform.localScale * scale;
        foreach (var c in inst.GetComponentsInChildren<Collider>()) Destroy(c);
        foreach (var r in inst.GetComponentsInChildren<Renderer>()) r.shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.Off;
        lamp = inst.GetComponentInChildren<Light>();
        if (lamp != null) { lamp.range = lightRange; lamp.intensity = 0f; }
        inst.SetActive(false);
        // Уже ночь при появлении — горит сразу (рыцари появляются вне поля зрения)
        var cycle = DayNightCycle.Instance;
        if (cycle != null && cycle.NightAmount > nightThreshold) { want = true; glow = 1f; inst.SetActive(true); }
    }

    Transform FindBone(string part)
    {
        foreach (var t in GetComponentsInChildren<Transform>(true))
            if (t.name.EndsWith(part)) return t;
        return null;
    }

    void LateUpdate()
    {
        if (inst == null) return;
        float dt = Time.deltaTime;
        if (Time.time >= nextCheck)
        {
            nextCheck = Time.time + 0.4f;
            var cycle = DayNightCycle.Instance;
            want = cycle != null && cycle.NightAmount > nightThreshold;
            // Фонарь появляется/исчезает только вне поля зрения; гаснущий — когда уже потух
            if (want && !inst.activeSelf && !SeenByPlayer()) { inst.SetActive(true); glow = 0f; hasLast = false; }
            else if (!want && inst.activeSelf && glow <= 0.01f && !SeenByPlayer()) inst.SetActive(false);
        }
        if (!inst.activeSelf) return;
        glow = Mathf.MoveTowards(glow, want ? 1f : 0f, dt / Mathf.Max(0.1f, fadeTime));

        // Точка подвеса — на поясе слева, по ориентации самого рыцаря (кость таза крутится при шаге)
        Vector3 basePos = hips != null ? hips.position : transform.position + Vector3.up * (body != null ? body.bounds.size.y * 0.5f : 0.95f);
        Vector3 anchor = basePos + transform.rotation * new Vector3(-beltOffset.x, beltOffset.y, beltOffset.z);
        inst.transform.position = anchor;

        // Маятник от ускорения точки подвеса
        if (dt > 1e-5f)
        {
            Vector3 vel = hasLast ? (anchor - lastAnchor) / dt : Vector3.zero;
            Vector3 acc = hasLast ? Vector3.ClampMagnitude((vel - lastVel) / dt, 25f) : Vector3.zero;
            lastAnchor = anchor; lastVel = vel; hasLast = true;
            Vector3 a = Quaternion.Inverse(Quaternion.Euler(0f, transform.eulerAngles.y, 0f)) * acc;
            Vector2 force = new Vector2(-a.z, a.x) * swingFromMotion;
            // Немного живого покачивания от шага
            float speed = new Vector2(vel.x, vel.z).magnitude;
            force += new Vector2(Mathf.Sin(Time.time * 7.5f + transform.position.x), Mathf.Sin(Time.time * 3.7f)) * speed * 14f;
            swingVel += (force - swing * swingStiffness - swingVel * swingDamping) * dt;
            swing = Vector2.ClampMagnitude(swing + swingVel * dt, maxSwing);
        }
        inst.transform.rotation = Quaternion.Euler(0f, transform.eulerAngles.y, 0f) * Quaternion.Euler(swing.x, 0f, swing.y);

        if (lamp != null)
        {
            float flicker = 0.85f + Mathf.PerlinNoise(Time.time * 6f, transform.position.x) * 0.3f;
            lamp.intensity = lightIntensity * glow * flicker;
            lamp.enabled = glow > 0.001f;
        }
    }

    bool SeenByPlayer()
    {
        var cam = Camera.main;
        if (cam == null) return false;
        if ((cam.transform.position - transform.position).sqrMagnitude > 90f * 90f) return false;   // издалека не заметить
        if (planesFrame != Time.frameCount) { GeometryUtility.CalculateFrustumPlanes(cam, planes); planesFrame = Time.frameCount; }
        Bounds b = body != null ? body.bounds : new Bounds(transform.position + Vector3.up, Vector3.one * 2f);
        b.Expand(1f);
        if (!GeometryUtility.TestPlanesAABB(planes, b)) return false;
        // В кадре, но за стеной — тоже не видит
        return Actor.LineOfSight(cam.transform.position, b.center, null, transform);
    }

    void OnDestroy() { if (inst != null) Destroy(inst); }
}
