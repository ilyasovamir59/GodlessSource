using System.Collections;
using UnityEngine;

/// <summary>
/// Простые процедурные эффекты без ассетов: вспышки, дуги ударов, волны.
/// Заглушка под будущие VFX: замени вызовы на свои префабы/Visual Effect Graph.
/// </summary>
public static class CombatVfx
{
    public static readonly Color EmberColor = new Color(1f, 0.55f, 0.15f);
    public static readonly Color HolyColor = new Color(1f, 0.92f, 0.6f);
    public static readonly Color CurseColor = new Color(0.55f, 0.2f, 0.75f);
    public static readonly Color BloodColor = new Color(0.8f, 0.08f, 0.08f);

    static Runner runner;
    static Shader unlitShader;
    static Mesh sphereMesh;

    class Runner : MonoBehaviour { }

    static Runner Host
    {
        get
        {
            if (runner == null)
            {
                var go = new GameObject("[CombatVfx]") { hideFlags = HideFlags.HideAndDontSave };
                Object.DontDestroyOnLoad(go);
                runner = go.AddComponent<Runner>();
            }
            return runner;
        }
    }

    public static Coroutine Run(IEnumerator routine) => Host.StartCoroutine(routine);

    /// <summary>Прозрачный неосвещённый материал URP (аддитивный или обычный).</summary>
    public static Material CreateTransparentMaterial(Color color, Texture tex = null, bool additive = true)
    {
        if (unlitShader == null)
            unlitShader = Shader.Find("Universal Render Pipeline/Unlit") ?? Shader.Find("Unlit/Transparent");
        var m = new Material(unlitShader);
        m.SetFloat("_Surface", 1f);
        m.SetFloat("_Blend", additive ? 2f : 0f);
        m.SetFloat("_Cull", 0f);
        m.SetFloat("_ZWrite", 0f);
        m.SetInt("_SrcBlend", (int)UnityEngine.Rendering.BlendMode.SrcAlpha);
        m.SetInt("_DstBlend", (int)(additive ? UnityEngine.Rendering.BlendMode.One : UnityEngine.Rendering.BlendMode.OneMinusSrcAlpha));
        m.EnableKeyword("_SURFACE_TYPE_TRANSPARENT");
        m.renderQueue = (int)UnityEngine.Rendering.RenderQueue.Transparent;
        if (m.HasProperty("_BaseColor")) m.SetColor("_BaseColor", color);
        if (m.HasProperty("_Color")) m.SetColor("_Color", color);
        if (tex != null)
        {
            if (m.HasProperty("_BaseMap")) m.SetTexture("_BaseMap", tex);
            m.mainTexture = tex;
        }
        return m;
    }

    public static void SetColor(Material m, Color c)
    {
        if (m.HasProperty("_BaseColor")) m.SetColor("_BaseColor", c);
        if (m.HasProperty("_Color")) m.SetColor("_Color", c);
    }

    /// <summary>Расширяющаяся и гаснущая сфера.</summary>
    public static void Flash(Vector3 position, float radius, Color color, float duration = 0.3f)
    {
        if (sphereMesh == null)
        {
            var tmp = GameObject.CreatePrimitive(PrimitiveType.Sphere);
            sphereMesh = tmp.GetComponent<MeshFilter>().sharedMesh;
            Object.Destroy(tmp);
        }
        var go = new GameObject("VFX_Flash");
        go.transform.position = position;
        go.AddComponent<MeshFilter>().sharedMesh = sphereMesh;
        var mat = CreateTransparentMaterial(color);
        go.AddComponent<MeshRenderer>().sharedMaterial = mat;
        Run(Animate(go, mat, color, duration, t =>
            go.transform.localScale = Vector3.one * Mathf.Lerp(radius * 0.3f, radius * 2f, t)));
    }

    /// <summary>Плоская дуга удара (сектор) — для рассечений и конусных карт.</summary>
    public static void Arc(Vector3 origin, Vector3 forward, float range, float angle, Color color, float duration = 0.25f)
    {
        forward.y = 0f;
        if (forward.sqrMagnitude < 0.001f) forward = Vector3.forward;
        var go = new GameObject("VFX_Arc");
        go.transform.SetPositionAndRotation(origin, Quaternion.LookRotation(forward.normalized));
        go.AddComponent<MeshFilter>().sharedMesh = BuildSector(range, angle, 0.35f);
        var mat = CreateTransparentMaterial(color);
        go.AddComponent<MeshRenderer>().sharedMaterial = mat;
        Run(Animate(go, mat, color, duration, t =>
            go.transform.localScale = new Vector3(1f, 1f, Mathf.Lerp(0.5f, 1.05f, t))));
    }

    /// <summary>Летящая «волна» — вытянутая светящаяся дуга, сама движется.</summary>
    public static GameObject Wave(Vector3 position, Vector3 forward, float width, Color color)
    {
        var go = new GameObject("VFX_Wave");
        go.transform.SetPositionAndRotation(position, Quaternion.LookRotation(forward));
        go.AddComponent<MeshFilter>().sharedMesh = BuildSector(width * 0.6f, 70f, 0.8f, inner: width * 0.45f);
        go.AddComponent<MeshRenderer>().sharedMaterial = CreateTransparentMaterial(color);
        return go;
    }

    static IEnumerator Animate(GameObject go, Material mat, Color color, float duration, System.Action<float> step)
    {
        float t = 0f;
        while (t < 1f && go != null)
        {
            t += Time.deltaTime / Mathf.Max(0.01f, duration);
            step(Mathf.Clamp01(t));
            var c = color; c.a = color.a * (1f - t);
            SetColor(mat, c);
            yield return null;
        }
        if (go != null)
        {
            var mf = go.GetComponent<MeshFilter>();
            if (mf != null && mf.sharedMesh != sphereMesh) Object.Destroy(mf.sharedMesh);
            Object.Destroy(go);
        }
        Object.Destroy(mat);
    }

    // Сектор кольца в плоскости XZ, направлен вдоль +Z
    static Mesh BuildSector(float radius, float angle, float height, float inner = -1f)
    {
        int seg = 18;
        if (inner < 0f) inner = radius * 0.25f;
        var verts = new Vector3[(seg + 1) * 2];
        var uvs = new Vector2[verts.Length];
        var tris = new int[seg * 6];
        float half = angle * 0.5f * Mathf.Deg2Rad;
        for (int i = 0; i <= seg; i++)
        {
            float a = Mathf.Lerp(-half, half, i / (float)seg);
            Vector3 dir = new Vector3(Mathf.Sin(a), 0f, Mathf.Cos(a));
            verts[i * 2] = dir * inner + Vector3.up * height * 0.5f;
            verts[i * 2 + 1] = dir * radius;
            uvs[i * 2] = new Vector2(i / (float)seg, 0f);
            uvs[i * 2 + 1] = new Vector2(i / (float)seg, 1f);
            if (i < seg)
            {
                int k = i * 6, v = i * 2;
                tris[k] = v; tris[k + 1] = v + 1; tris[k + 2] = v + 2;
                tris[k + 3] = v + 1; tris[k + 4] = v + 3; tris[k + 5] = v + 2;
            }
        }
        var mesh = new Mesh { vertices = verts, uv = uvs, triangles = tris };
        mesh.RecalculateNormals();
        return mesh;
    }
}

/// <summary>Стоп-кадр при попадании (вес удара). Не накладывается сам на себя.</summary>
public static class HitStop
{
    static bool active;

    public static void Do(float duration, float timeScale = 0.05f)
    {
        if (active || duration <= 0f || Time.timeScale < 0.99f) return;
        CombatVfx.Run(Routine(duration, timeScale));
    }

    static IEnumerator Routine(float duration, float scale)
    {
        active = true;
        Time.timeScale = scale;
        yield return new WaitForSecondsRealtime(duration);
        Time.timeScale = 1f;
        active = false;
    }
}
