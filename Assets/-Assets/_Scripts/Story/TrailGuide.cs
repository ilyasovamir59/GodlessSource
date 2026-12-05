using System.Collections;
using UnityEngine;

/// <summary>
/// Тропа с поля боя мимо церкви к реке (Акт I). Сама тропа — протоптанная земля (меш, строит StorySetupTool).
/// Пока герой не нашёл воду (quest/objective) и обучение на поле уже пройдено:
///   • по тропе впереди героя бегут слабые огоньки — показывают, куда идти;
///   • ушёл далеко от тропы — короткое напоминание внизу экрана (не чаще раза в 40 с).
/// </summary>
public class TrailGuide : MonoBehaviour
{
    public Vector3[] points = new Vector3[0];
    public TutorialDirector tutorial;
    public string quest = "reflection", objective = "find_water";
    [Tooltip("Motes stop when the hero is this close to the end of the path")]
    public float endRadius = 10f;
    public float moteEvery = 1.6f, moteRun = 12f, moteHeight = 0.8f;
    public Color moteColor = new Color(1f, 0.62f, 0.28f);
    public float strayDistance = 22f;
    [TextArea] public string strayHint = "The trodden path to the river is behind you - follow it past the church.";
    [TextArea] public string startHint = "A trodden path leads away from the field, past the church, down to the river.";

    Transform player;
    float[] dist;
    float total, nextMote, strayNext, straySince = -1f;
    bool announced;
    Material mat;

    void Start()
    {
        var pc = FindFirstObjectByType<PlayerCombat>();
        player = pc != null ? pc.transform : null;
        if (tutorial == null) tutorial = FindFirstObjectByType<TutorialDirector>();
        dist = new float[points.Length];
        for (int i = 1; i < points.Length; i++) dist[i] = dist[i - 1] + Vector3.Distance(points[i - 1], points[i]);
        total = points.Length > 0 ? dist[points.Length - 1] : 0f;
        var sh = Shader.Find("Universal Render Pipeline/Unlit");
        if (sh != null) { mat = new Material(sh); mat.SetColor("_BaseColor", moteColor * 1.6f); }
    }

    bool Active
    {
        get
        {
            if (player == null || points.Length < 2) return false;
            if (tutorial != null && !tutorial.FieldDone) return false;
            var qm = QuestManager.Instance;
            if (qm != null && qm.IsObjectiveDone(quest, objective)) return false;
            return true;
        }
    }

    void Update()
    {
        if (!Active) return;
        if (TutorialUI.Showing) return;
        if (!announced) { announced = true; TownLaw.Notice(startHint); strayNext = Time.time + 30f; }

        float along = Nearest(player.position, out float off);
        Vector3 end = points[points.Length - 1];
        Vector3 de = player.position - end; de.y = 0f;
        if (de.magnitude < endRadius) return;

        if (Time.time >= nextMote)
        {
            nextMote = Time.time + moteEvery;
            float start = off > 8f ? along : along + 1.5f;
            if (start < total - 1f) StartCoroutine(Mote(start, Mathf.Min(total, start + moteRun)));
        }

        // Ушёл с тропы
        if (off > strayDistance) { if (straySince < 0f) straySince = Time.time; }
        else straySince = -1f;
        if (straySince > 0f && Time.time - straySince > 6f && Time.time > strayNext)
        {
            strayNext = Time.time + 40f;
            TownLaw.Notice(strayHint);
        }
    }

    /// <summary>Расстояние вдоль тропы до ближайшей к p точки; off — насколько p в стороне.</summary>
    float Nearest(Vector3 p, out float off)
    {
        float best = float.MaxValue, at = 0f;
        p.y = 0f;
        for (int i = 1; i < points.Length; i++)
        {
            Vector3 a = points[i - 1], b = points[i]; a.y = 0f; b.y = 0f;
            Vector3 ab = b - a;
            float t = ab.sqrMagnitude > 1e-4f ? Mathf.Clamp01(Vector3.Dot(p - a, ab) / ab.sqrMagnitude) : 0f;
            float d = (a + ab * t - p).sqrMagnitude;
            if (d < best) { best = d; at = Mathf.Lerp(dist[i - 1], dist[i], t); }
        }
        off = Mathf.Sqrt(best);
        return at;
    }

    Vector3 At(float s)
    {
        s = Mathf.Clamp(s, 0f, total);
        for (int i = 1; i < points.Length; i++)
            if (dist[i] >= s)
            {
                float seg = dist[i] - dist[i - 1];
                return Vector3.Lerp(points[i - 1], points[i], seg > 1e-4f ? (s - dist[i - 1]) / seg : 0f);
            }
        return points[points.Length - 1];
    }

    IEnumerator Mote(float from, float to)
    {
        var go = GameObject.CreatePrimitive(PrimitiveType.Sphere);
        go.name = "Trail mote";
        Destroy(go.GetComponent<Collider>());
        var r = go.GetComponent<Renderer>();
        if (mat != null) r.sharedMaterial = mat;
        r.shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.Off;
        r.receiveShadows = false;
        float time = (to - from) / 4.5f, seed = Random.value * 10f;
        for (float k = 0f; k < 1f; k += Time.deltaTime / Mathf.Max(0.3f, time))
        {
            Vector3 p = At(Mathf.Lerp(from, to, k));
            p.y += moteHeight + Mathf.Sin((k * 6f + seed) * Mathf.PI) * 0.08f;
            go.transform.position = p;
            float size = 0.14f * Mathf.Sin(k * Mathf.PI);
            go.transform.localScale = Vector3.one * size;
            yield return null;
        }
        Destroy(go);
    }
}
