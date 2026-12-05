using UnityEngine;

/// <summary>
/// Масляная лампа у двери, в доме или на столбе: тёплый свет с лёгким мерцанием, ночью ярче, днём еле тлеет.
/// Ставит Tools ▸ World ▸ Apply New Content (корень World_Lamps).
/// </summary>
public class LampLight : MonoBehaviour
{
    public Light lamp;
    public float intensity = 1.8f;
    [Range(0f, 1f)] public float dayFraction = 0.25f;
    [Tooltip("Lights farther than this from the camera are switched off")]
    public float cullDistance = 70f;
    float seed, next;
    Transform cam;

    void Start()
    {
        if (lamp == null) lamp = GetComponentInChildren<Light>(true);
        seed = Random.value * 100f;
    }

    void Update()
    {
        if (lamp == null) return;
        if (Time.time >= next)
        {
            next = Time.time + 0.5f;
            if (cam == null && Camera.main != null) cam = Camera.main.transform;
            bool near = cam == null || (cam.position - transform.position).sqrMagnitude < cullDistance * cullDistance;
            if (lamp.enabled != near) lamp.enabled = near;
        }
        if (!lamp.enabled) return;
        var dn = DayNightCycle.Instance;
        float night = dn != null ? Mathf.Lerp(dayFraction, 1f, dn.NightAmount) : 1f;
        float t = Time.time;
        lamp.intensity = intensity * night * (0.86f + 0.1f * Mathf.PerlinNoise(t * 4f, seed) + 0.04f * Mathf.Sin(t * 17f + seed));
    }
}
