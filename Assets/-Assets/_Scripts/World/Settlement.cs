using System.Collections.Generic;
using UnityEngine;

/// <summary>
/// Зона мира, размеченная коробкой в сцене: поселение (рыцари и люди), деревня (людей мало) или логово монстров.
/// Ставится Tools ▸ World ▸ Setup Living World на объекты «Где обычно обитают …».
/// Хранит размер зоны и точки продавцов. Ищет случайные точки на земле внутри зоны.
/// </summary>
public class Settlement : MonoBehaviour
{
    public enum Kind { Town, Village, MonsterLair }

    public Kind kind = Kind.Town;
    public string displayName = "Settlement";
    [Tooltip("Zone size in world units (XZ), center = transform.position")]
    public Vector3 size = new Vector3(60f, 20f, 60f);
    public float yaw;
    public Transform[] merchantPoints = new Transform[0];

    [Header("Population")]
    public int villagers = 5;
    public int knights = 3;
    [Tooltip("Monster lairs: number of packs")]
    public int packs = 2;

    public static readonly List<Settlement> All = new List<Settlement>();

    public bool IsLair => kind == Kind.MonsterLair;
    public bool IsHome => kind != Kind.MonsterLair;
    public Vector3 Center => transform.position;
    public float Radius => Mathf.Min(size.x, size.z) * 0.5f;

    void OnEnable() { if (!All.Contains(this)) All.Add(this); }
    void OnDisable() { All.Remove(this); }

    Quaternion Rot => Quaternion.Euler(0f, yaw, 0f);

    public bool Contains(Vector3 p, float margin = 0f)
    {
        Vector3 l = Quaternion.Inverse(Rot) * (p - transform.position);
        return Mathf.Abs(l.x) <= size.x * 0.5f + margin && Mathf.Abs(l.z) <= size.z * 0.5f + margin;
    }

    static readonly RaycastHit[] hits = new RaycastHit[8];

    /// <summary>Случайная точка на земле внутри зоны (не в доме и не на крыше). fill — доля размера (0..1).</summary>
    public bool RandomPoint(out Vector3 point, float fill = 0.9f, int tries = 16)
    {
        for (int i = 0; i < tries; i++)
        {
            Vector3 l = new Vector3(Random.Range(-0.5f, 0.5f) * size.x * fill, 0f, Random.Range(-0.5f, 0.5f) * size.z * fill);
            if (GroundAt(transform.position + Rot * l, out point)) return true;
        }
        point = transform.position;
        return false;
    }

    static readonly RaycastHit[] groundHits = new RaycastHit[16];

    /// <summary>Земля под точкой: террейн (под навесами и крышами — тоже он), рядом не должно быть стен.</summary>
    public static bool GroundAt(Vector3 p, out Vector3 ground)
    {
        ground = p;
        int n = Physics.RaycastNonAlloc(new Vector3(p.x, p.y + 60f, p.z), Vector3.down, groundHits, 200f, ~0, QueryTriggerInteraction.Ignore);
        if (n == 0) return false;
        // Террейн, а если его нет — самая нижняя поверхность (крыши, навесы, кроны выше неё)
        int best = -1;
        for (int i = 0; i < n; i++)
        {
            var c = groundHits[i].collider;
            if (c.GetComponentInParent<Actor>() != null) continue;
            if (c is TerrainCollider) { best = i; break; }
            if (best < 0 || groundHits[i].distance > groundHits[best].distance) best = i;
        }
        if (best < 0) return false;
        var hit = groundHits[best];
        if (hit.normal.y < 0.75f) return false;                    // крутой склон
        // Под водой не стоим
        for (int i = 0; i < n; i++)
            if (groundHits[i].distance <= hit.distance && groundHits[i].collider.name.ToLowerInvariant().Contains("water")) return false;
        ground = hit.point;
        // Свободно ли место для человека
        Vector3 a = ground + Vector3.up * 0.75f, b = ground + Vector3.up * 1.6f;
        if (Physics.CheckCapsule(a, b, 0.45f, ~0, QueryTriggerInteraction.Ignore)) return false;
        return true;
    }

    public static Settlement NearestHome(Vector3 p, Settlement exclude = null)
    {
        Settlement best = null; float bd = float.MaxValue;
        foreach (var s in All)
        {
            if (!s.IsHome || s == exclude) continue;
            float d = (s.Center - p).sqrMagnitude;
            if (d < bd) { bd = d; best = s; }
        }
        return best;
    }

    public static Settlement At(Vector3 p)
    {
        foreach (var s in All) if (s.Contains(p)) return s;
        return null;
    }

    void OnDrawGizmos()
    {
        Gizmos.color = kind == Kind.MonsterLair ? new Color(1f, 0.2f, 0.2f, 0.5f) : kind == Kind.Town ? new Color(0.3f, 0.6f, 1f, 0.5f) : new Color(0.4f, 1f, 0.4f, 0.5f);
        Gizmos.matrix = Matrix4x4.TRS(transform.position, Rot, Vector3.one);
        Gizmos.DrawWireCube(Vector3.zero, new Vector3(size.x, 4f, size.z));
        Gizmos.matrix = Matrix4x4.identity;
        if (merchantPoints != null)
            foreach (var m in merchantPoints) if (m != null) Gizmos.DrawWireSphere(m.position, 0.6f);
    }
}
