using System.Collections.Generic;
using UnityEngine;

/// <summary>
/// След клинка для оружия от первого лица. Точки хранятся в пространстве камеры,
/// поэтому след не «размазывается» по миру при ходьбе, рывке и повороте головы.
/// Рисуется лентой между кончиком и серединой лезвия, хвост гаснет за lifetime.
/// </summary>
public class BladeTrail : MonoBehaviour
{
    public Transform tip;
    public Transform root;          // точка ближе к рукояти
    public Transform space;         // камера
    public float lifetime = 0.1f;
    [Tooltip("Points closer to the camera (m) are left out of the trail")]
    public float minDepth = 0.35f;
    public Color color = new Color(1f, 0.6f, 0.3f, 0.5f);

    public bool Emitting { get; set; }

    struct Sample { public Vector3 a, b; public float t; }
    readonly List<Sample> samples = new List<Sample>();
    Mesh mesh;
    Material mat;
    MeshRenderer mr;
    readonly List<Vector3> verts = new List<Vector3>();
    readonly List<Color> cols = new List<Color>();
    readonly List<int> tris = new List<int>();

    public static BladeTrail Create(Transform tip, Transform root, Transform space, Color color, int layer)
    {
        var go = new GameObject("BladeTrail");
        go.layer = layer;
        go.transform.SetParent(space, false);
        var bt = go.AddComponent<BladeTrail>();
        bt.tip = tip; bt.root = root; bt.space = space; bt.color = color;
        return bt;
    }

    void Awake()
    {
        mesh = new Mesh { name = "BladeTrail" };
        mesh.MarkDynamic();
        gameObject.AddComponent<MeshFilter>().sharedMesh = mesh;
        mr = gameObject.AddComponent<MeshRenderer>();
        mr.shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.Off;
        mr.receiveShadows = false;
    }

    void Start()
    {
        // Нужен шейдер с вертексным цветом (URP Unlit его игнорирует)
        var sh = Shader.Find("Sprites/Default");
        mat = sh != null ? new Material(sh) : CombatVfx.CreateTransparentMaterial(Color.white, null, true);
        mat.renderQueue = (int)UnityEngine.Rendering.RenderQueue.Transparent + 10;
        mr.sharedMaterial = mat;
    }

    void OnDestroy()
    {
        if (mesh != null) Destroy(mesh);
        if (mat != null) Destroy(mat);
    }

    public void Clear() { samples.Clear(); mesh.Clear(); }

    void LateUpdate()
    {
        if (tip == null || root == null || space == null) return;
        float now = Time.unscaledTime;
        if (Emitting)
        {
            Vector3 a = space.InverseTransformPoint(tip.position);
            Vector3 b = space.InverseTransformPoint(root.position);
            // Кончик у самой камеры растягивал бы ленту через весь кадр — такие точки рвут след
            if (a.z < minDepth || b.z < minDepth) samples.Clear();
            else samples.Add(new Sample { a = a, b = b, t = now });
        }
        while (samples.Count > 0 && now - samples[0].t > lifetime) samples.RemoveAt(0);

        mesh.Clear();
        if (samples.Count < 2) return;
        verts.Clear(); cols.Clear(); tris.Clear();
        for (int i = 0; i < samples.Count; i++)
        {
            var s = samples[i];
            float age = Mathf.Clamp01((now - s.t) / lifetime);
            float fade = (1f - age) * (1f - age);
            // Хвост сужается к кончику: внутренний край подтягивается к внешнему
            Vector3 inner = Vector3.Lerp(s.b, s.a, age * 0.7f);
            verts.Add(s.a); verts.Add(inner);
            var c = color; c.a *= fade;
            cols.Add(c);
            c.a *= 0.15f;
            cols.Add(c);
            if (i > 0)
            {
                int v = i * 2;
                tris.Add(v - 2); tris.Add(v - 1); tris.Add(v);
                tris.Add(v); tris.Add(v - 1); tris.Add(v + 1);
            }
        }
        mesh.SetVertices(verts);
        mesh.SetColors(cols);
        mesh.SetTriangles(tris, 0);
        mesh.RecalculateBounds();
    }
}
