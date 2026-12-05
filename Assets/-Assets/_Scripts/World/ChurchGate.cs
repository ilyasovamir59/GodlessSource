using UnityEngine;

/// <summary>
/// Ворота церкви на холме. Обычно закрыты; на собрание культистов (ChurchGathering) створка
/// медленно распахивается наружу (за ними неглубокий притвор) на петле у края и потом закрывается.
/// Петлю, ширину и сторону «внутрь» считает сама — по сетке створки и центру здания (buildingCenter).
/// </summary>
public class ChurchGate : MonoBehaviour
{
    public Vector3 buildingCenter;
    public float openAngle = 95f;
    [Tooltip("Swing out of the church (the porch behind the gate is shallow)")]
    public bool swingOutward = true;
    public float openTime = 3.2f;
    public AudioClip openSound, closeSound;
    [Range(0f, 1f)] public float volume = 0.9f;

    public bool IsOpen => target > 0.5f;
    /// <summary>Середина проёма (по закрытой створке).</summary>
    public Vector3 Center { get; private set; }
    /// <summary>Горизонтальное направление внутрь церкви.</summary>
    public Vector3 Inward { get; private set; }
    /// <summary>Вдоль створки.</summary>
    public Vector3 Across { get; private set; }
    public float Width { get; private set; }
    /// <summary>Высота порога (низ створки).</summary>
    public float Floor { get; private set; }

    Vector3 hinge, closedPos;
    Quaternion closedRot;
    float sign = 1f, angle, target, from, t = 1f;
    AudioSource src;
    bool measured;

    void Awake() => EnsureMeasured();

    public void EnsureMeasured()
    {
        if (measured) return;
        measured = true;
        closedPos = transform.position;
        closedRot = transform.rotation;
        if (!Measure(transform, buildingCenter, out Vector3 c, out Vector3 across, out float width, out Vector3 inward, out float floor))
        {
            c = transform.position; across = transform.right; width = 3f; inward = transform.forward; floor = transform.position.y;
        }
        Center = c; Across = across; Width = width; Inward = inward; Floor = floor;
        hinge = c - across * width * 0.5f;
        // Сторона поворота — наружу (или внутрь)
        Vector3 swung = hinge + Quaternion.AngleAxis(60f, Vector3.up) * (c - hinge);
        sign = Vector3.Dot(swung - c, swingOutward ? -inward : inward) >= 0f ? 1f : -1f;

        src = gameObject.AddComponent<AudioSource>();
        src.playOnAwake = false;
        src.spatialBlend = 1f;
        src.minDistance = 4f;
        src.maxDistance = 70f;
        src.rolloffMode = AudioRolloffMode.Linear;
    }

    /// <summary>Середина, направление вдоль створки, ширина, «внутрь» и высота низа — по сетке.</summary>
    public static bool Measure(Transform gate, Vector3 building, out Vector3 center, out Vector3 across, out float width, out Vector3 inward, out float floor)
    {
        center = gate.position; across = gate.right; width = 3f; inward = gate.forward; floor = gate.position.y;
        var mf = gate.GetComponentInChildren<MeshFilter>();
        if (mf == null || mf.sharedMesh == null) return false;
        var b = mf.sharedMesh.bounds;
        var tr = mf.transform;
        center = tr.TransformPoint(b.center);
        Vector3 best = Vector3.zero; float bestLen = 0f;
        for (int i = 0; i < 3; i++)
        {
            Vector3 axis = Vector3.zero; axis[i] = b.size[i];
            Vector3 w = tr.TransformVector(axis);
            float len = w.magnitude;
            if (len < 1e-4f) continue;
            Vector3 flat = new Vector3(w.x, 0f, w.z);
            if (flat.magnitude < len * 0.6f) continue;   // почти вертикальная ось — высота
            if (len > bestLen) { bestLen = len; best = flat.normalized; }
        }
        if (bestLen <= 0f) return false;
        across = best;
        width = bestLen;
        // Нормаль створки (горизонтальная, поперёк ширины)
        Vector3 n = Vector3.Cross(Vector3.up, across).normalized;
        Vector3 toB = building - center; toB.y = 0f;
        inward = Vector3.Dot(n, toB) >= 0f ? n : -n;
        // Низ створки — самая нижняя точка повёрнутого бокса
        float h = 0f;
        for (int i = 0; i < 3; i++) { Vector3 axis = Vector3.zero; axis[i] = b.size[i]; h += Mathf.Abs(tr.TransformVector(axis).y); }
        floor = center.y - h * 0.5f;
        return true;
    }

    public void Open() => SetTarget(1f, openSound);
    public void Close() => SetTarget(0f, closeSound);

    void SetTarget(float v, AudioClip clip)
    {
        EnsureMeasured();
        if (Mathf.Approximately(target, v)) return;
        target = v;
        from = angle;
        t = 0f;
        if (clip != null) { src.pitch = Random.Range(0.85f, 0.95f); src.PlayOneShot(clip, volume); }
    }

    void Update()
    {
        if (t >= 1f) return;
        t = Mathf.Min(1f, t + Time.deltaTime / Mathf.Max(0.1f, openTime));
        float k = t * t * (3f - 2f * t);
        angle = Mathf.Lerp(from, target, k);
        Quaternion r = Quaternion.AngleAxis(sign * openAngle * angle, Vector3.up);
        transform.SetPositionAndRotation(hinge + r * (closedPos - hinge), r * closedRot);
    }
}
