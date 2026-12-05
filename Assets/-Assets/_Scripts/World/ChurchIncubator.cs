using System.Collections;
using System.Collections.Generic;
using UnityEngine;

/// <summary>
/// Заброшенная церковь — инкубатор чудовищ.
///   • ночью на земле в церкви и вокруг набухают зелёные опухоли: пульсируют и светятся (днём опадают и гаснут);
///   • ночью, когда герой поблизости, из опухоли вылезает чудовище — поднимается из-под земли;
///   • живых выводков одновременно не больше maxAlive.
/// Точки опухолей ставит Tools ▸ World ▸ Make Church Incubator (в StoryScene_Act1).
/// </summary>
public class ChurchIncubator : MonoBehaviour
{
    public Transform[] growths = new Transform[0];
    public GameObject[] monsterPrefabs = new GameObject[0];
    public float activeRadius = 70f;
    public Vector2 spawnEvery = new Vector2(25f, 45f);
    public int maxAlive = 4;
    public float riseTime = 2.2f;
    public Color glow = new Color(0.35f, 1f, 0.25f);

    readonly List<SimpleMeleeEnemy> alive = new List<SimpleMeleeEnemy>();
    readonly List<Light> lights = new List<Light>();
    readonly List<Vector3> baseScale = new List<Vector3>();
    Transform player;
    float next, swell;
    Material mat;

    void Start()
    {
        var pc = FindFirstObjectByType<PlayerCombat>();
        player = pc != null ? pc.transform : null;
        var sh = Shader.Find("Universal Render Pipeline/Lit");
        mat = new Material(sh);
        mat.SetColor("_BaseColor", new Color(0.18f, 0.32f, 0.1f));
        mat.SetFloat("_Smoothness", 0.75f);
        mat.EnableKeyword("_EMISSION");
        mat.SetColor("_EmissionColor", glow * 1.5f);
        foreach (var g in growths)
        {
            if (g == null) { baseScale.Add(Vector3.one); lights.Add(null); continue; }
            foreach (var r in g.GetComponentsInChildren<Renderer>()) r.sharedMaterial = mat;
            baseScale.Add(g.localScale);
            var l = new GameObject("Glow").AddComponent<Light>();
            l.transform.SetParent(g, false);
            l.transform.localPosition = Vector3.up * 0.6f;
            l.color = glow; l.range = 4.5f; l.intensity = 0f; l.shadows = LightShadows.None;
            lights.Add(l);
        }
        next = Time.time + 10f;
    }

    float Night => DayNightCycle.Instance != null ? DayNightCycle.Instance.NightAmount : 1f;

    void Update()
    {
        float target = Mathf.Clamp01((Night - 0.35f) / 0.4f);
        swell = Mathf.MoveTowards(swell, target, Time.deltaTime * 0.15f);
        float t = Time.time;
        for (int i = 0; i < growths.Length; i++)
        {
            var g = growths[i];
            if (g == null) continue;
            float pulse = 1f + Mathf.Sin(t * 1.7f + i * 1.3f) * 0.12f;
            float k = Mathf.Max(0.05f, swell);
            g.localScale = baseScale[i] * k * pulse;
            g.gameObject.SetActive(swell > 0.02f);
            if (lights[i] != null) lights[i].intensity = swell * (1.4f + Mathf.Sin(t * 2.3f + i) * 0.4f);
        }
        if (mat != null) mat.SetColor("_EmissionColor", glow * (0.6f + swell * 1.6f + Mathf.Sin(t * 1.7f) * 0.3f * swell));

        alive.RemoveAll(e => e == null || e.IsDead);
        if (swell < 0.6f || player == null || monsterPrefabs.Length == 0 || growths.Length == 0) return;
        if (WorldPopulation.Suppressed) return;
        if ((player.position - transform.position).sqrMagnitude > activeRadius * activeRadius) return;
        if (t < next || alive.Count >= maxAlive) return;
        next = t + Random.Range(spawnEvery.x, spawnEvery.y);
        var from = growths[Random.Range(0, growths.Length)];
        if (from != null) StartCoroutine(Rise(from.position));
    }

    IEnumerator Rise(Vector3 at)
    {
        var prefab = monsterPrefabs[Random.Range(0, monsterPrefabs.Length)];
        if (prefab == null) yield break;
        Vector3 dir = player != null ? player.position - at : Vector3.forward; dir.y = 0f;
        var go = Instantiate(prefab, at + Vector3.down * 2.2f, Quaternion.LookRotation(dir.sqrMagnitude > 0.01f ? dir : Vector3.forward));
        go.name = prefab.name + " (brood)";
        var enemy = go.GetComponent<SimpleMeleeEnemy>();
        var agent = go.GetComponent<UnityEngine.AI.NavMeshAgent>();
        var behaviours = new List<MonoBehaviour>();
        foreach (var mb in go.GetComponents<MonoBehaviour>()) if (mb.enabled && !(mb is AnimVariety)) { mb.enabled = false; behaviours.Add(mb); }
        if (agent != null) agent.enabled = false;
        // Земля шевелится: облачко пыли и зелёная вспышка
        var fx = new GameObject("Rise light").AddComponent<Light>();
        fx.transform.position = at + Vector3.up * 0.5f;
        fx.color = glow; fx.range = 7f;
        for (float k = 0f; k < 1f; k += Time.deltaTime / riseTime)
        {
            float e = 1f - (1f - k) * (1f - k);
            go.transform.position = at + Vector3.down * (2.2f * (1f - e)) + Random.insideUnitSphere * 0.03f * (1f - k);
            fx.intensity = Mathf.Sin(k * Mathf.PI) * 4f;
            yield return null;
        }
        go.transform.position = at;
        Destroy(fx.gameObject);
        if (agent != null) { agent.enabled = true; agent.Warp(at); }
        foreach (var mb in behaviours) if (mb != null) mb.enabled = true;
        if (enemy != null) alive.Add(enemy);
    }
}
