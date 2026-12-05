using System.Collections;
using System.Collections.Generic;
using UnityEngine;

/// <summary>
/// Акт II: малая деревня у ручья сожжена людьми Аббата — за то, что видела лицо ходячего мертвеца.
/// Как только выдано задание (quest), жители деревни исчезают (и больше не появляются), над домами
/// встают огонь и дым, проявляются тела, выжившая и тело мальчика (всё в ruin, до этого скрыто).
/// Огонь — зацикленные копии эффектов WarFX (Prefabs/FX, их делает Tools ▸ World ▸ Apply New Content) + мерцающий свет;
/// без префабов — процедурные частицы.
/// </summary>
public class VillageBurn : MonoBehaviour
{
    public Settlement village;
    public string quest = "ashes";
    [Tooltip("Hidden until the village burns: bodies, the survivor, the boy")]
    public GameObject ruin;
    public Transform[] firePoints = new Transform[0];
    [Tooltip("Smouldering points: smoke only, a weak glow")]
    public Transform[] smokePoints = new Transform[0];
    public Material particleMaterial;
    [Tooltip("Looped WarFX fire for the burning roofs (optional)")]
    public GameObject firePrefab;
    [Tooltip("Small looped fire with smoke for the smouldering houses (optional)")]
    public GameObject smoulderPrefab;
    public float fireScale = 2.2f, smoulderScale = 1.4f;
    [Tooltip("Bodies: the Animator gives them a pose for a moment, then freezes")]
    public Animator[] corpseAnimators = new Animator[0];

    public bool Burned { get; private set; }
    readonly List<(Light light, float baseIntensity, float seed)> lights = new List<(Light, float, float)>();
    float next;

    void Awake()
    {
        if (ruin != null) ruin.SetActive(false);
    }

    void Update()
    {
        if (!Burned)
        {
            if (Time.time < next) return;
            next = Time.time + 0.5f;
            var qm = QuestManager.Instance;
            if (qm != null && qm.State(quest) != QuestState.NotStarted) Burn();
            return;
        }
        // Мерцание огня
        float t = Time.time;
        foreach (var l in lights)
            if (l.light != null) l.light.intensity = l.baseIntensity * (0.75f + 0.25f * Mathf.PerlinNoise(t * 6f, l.seed) + 0.1f * Mathf.Sin(t * 23f + l.seed));
        // Селяне деревни больше не возвращаются
        if (Time.time >= next)
        {
            next = Time.time + 2f;
            ClearPeople();
        }
    }

    public void Burn()
    {
        if (Burned) return;
        Burned = true;
        // После пожара Церковь шлёт больше рыцарей: по поселениям ходят патрули гуще обычного
        WorldPopulation.KnightBonus = 2;
        if (village != null) { village.villagers = 0; village.knights = 0; }
        ClearPeople();
        foreach (var g in FindObjectsByType<GuardPatrol>(FindObjectsSortMode.None))
            if (g != null && (g.home == village || (village != null && village.Contains(g.transform.position, 8f)))) g.gameObject.SetActive(false);
        if (ruin != null) ruin.SetActive(true);
        foreach (var p in firePoints) if (p != null) MakeFire(p, true);
        foreach (var p in smokePoints) if (p != null) MakeFire(p, false);
        StartCoroutine(FreezeCorpses());
        Debug.Log($"[Story] The village {(village != null ? village.displayName : "")} burns.");
    }

    void ClearPeople()
    {
        if (village == null) return;
        var list = new List<Villager>(Villager.All);
        foreach (var v in list)
            if (v != null && (v.home == village || village.Contains(v.transform.position, 4f))) v.gameObject.SetActive(false);
    }

    IEnumerator FreezeCorpses()
    {
        foreach (var a in corpseAnimators) if (a != null) { a.enabled = true; a.SetFloat("Speed", 0f); }
        yield return new WaitForSeconds(0.3f);
        foreach (var a in corpseAnimators) if (a != null) a.enabled = false;
    }

    void MakeFire(Transform p, bool flames)
    {
        var prefab = flames ? firePrefab : smoulderPrefab;
        if (prefab != null)
        {
            var fx = Instantiate(prefab, p.position, Quaternion.identity, p);
            fx.transform.localScale = Vector3.one * (flames ? fireScale : smoulderScale);
            foreach (var ps in fx.GetComponentsInChildren<ParticleSystem>(true))
            {
                var m = ps.main; m.loop = true; m.scalingMode = ParticleSystemScalingMode.Hierarchy;
                ps.Play(false);
            }
            AddLight(p, flames);
            return;
        }
        if (flames)
        {
            var f = NewSystem(p, "Flames");
            var main = f.main;
            main.startLifetime = new ParticleSystem.MinMaxCurve(0.6f, 1.2f);
            main.startSpeed = new ParticleSystem.MinMaxCurve(1.2f, 2.6f);
            main.startSize = new ParticleSystem.MinMaxCurve(0.6f, 1.5f);
            main.startColor = new ParticleSystem.MinMaxGradient(new Color(2.2f, 0.9f, 0.25f, 0.85f), new Color(1.6f, 0.35f, 0.08f, 0.7f));
            main.gravityModifier = -0.15f;
            main.maxParticles = 300;
            var em = f.emission; em.rateOverTime = 45f;
            var sh = f.shape; sh.shapeType = ParticleSystemShapeType.Cone; sh.angle = 12f; sh.radius = 1.1f;
            var col = f.colorOverLifetime; col.enabled = true;
            var g = new Gradient();
            g.SetKeys(new[] { new GradientColorKey(new Color(1f, 0.85f, 0.5f), 0f), new GradientColorKey(new Color(1f, 0.4f, 0.1f), 0.5f), new GradientColorKey(new Color(0.3f, 0.1f, 0.05f), 1f) },
                      new[] { new GradientAlphaKey(0f, 0f), new GradientAlphaKey(1f, 0.15f), new GradientAlphaKey(0f, 1f) });
            col.color = g;
            var size = f.sizeOverLifetime; size.enabled = true;
            size.size = new ParticleSystem.MinMaxCurve(1f, new AnimationCurve(new Keyframe(0f, 0.6f), new Keyframe(0.4f, 1f), new Keyframe(1f, 0.2f)));
            f.Play();
        }

        var s = NewSystem(p, "Smoke");
        var sm = s.main;
        sm.startLifetime = new ParticleSystem.MinMaxCurve(5f, 8f);
        sm.startSpeed = new ParticleSystem.MinMaxCurve(0.8f, 1.6f);
        sm.startSize = new ParticleSystem.MinMaxCurve(1.5f, 3f);
        sm.startColor = new ParticleSystem.MinMaxGradient(new Color(0.12f, 0.11f, 0.1f, 0.55f), new Color(0.22f, 0.2f, 0.18f, 0.4f));
        sm.gravityModifier = -0.03f;
        sm.startRotation = new ParticleSystem.MinMaxCurve(0f, Mathf.PI * 2f);
        sm.maxParticles = 120;
        var sem = s.emission; sem.rateOverTime = flames ? 6f : 3f;
        var ssh = s.shape; ssh.shapeType = ParticleSystemShapeType.Cone; ssh.angle = 8f; ssh.radius = 0.8f;
        var sc = s.colorOverLifetime; sc.enabled = true;
        var sg = new Gradient();
        sg.SetKeys(new[] { new GradientColorKey(Color.white, 0f), new GradientColorKey(Color.white, 1f) },
                   new[] { new GradientAlphaKey(0f, 0f), new GradientAlphaKey(1f, 0.15f), new GradientAlphaKey(0f, 1f) });
        sc.color = sg;
        var ss = s.sizeOverLifetime; ss.enabled = true;
        ss.size = new ParticleSystem.MinMaxCurve(1f, new AnimationCurve(new Keyframe(0f, 0.5f), new Keyframe(1f, 2.6f)));
        var vel = s.velocityOverLifetime; vel.enabled = true; vel.space = ParticleSystemSimulationSpace.World;
        vel.x = new ParticleSystem.MinMaxCurve(0.3f, 0.9f); vel.y = new ParticleSystem.MinMaxCurve(0f, 0f); vel.z = new ParticleSystem.MinMaxCurve(0.1f, 0.4f);
        s.Play();
        AddLight(p, flames);
    }

    void AddLight(Transform p, bool flames)
    {
        var lg = new GameObject("FireLight").AddComponent<Light>();
        lg.transform.SetParent(p, false);
        lg.transform.localPosition = Vector3.up * 1.2f;
        lg.type = LightType.Point;
        lg.color = new Color(1f, 0.5f, 0.18f);
        lg.range = flames ? 11f : 5f;
        float baseI = flames ? 3.2f : 0.8f;
        lg.intensity = baseI;
        lg.shadows = LightShadows.None;
        lights.Add((lg, baseI, Random.value * 100f));
    }

    ParticleSystem NewSystem(Transform parent, string name)
    {
        var go = new GameObject(name);
        go.transform.SetParent(parent, false);
        go.transform.localRotation = Quaternion.Euler(-90f, 0f, 0f);   // конус вверх
        var ps = go.AddComponent<ParticleSystem>();
        ps.Stop(true, ParticleSystemStopBehavior.StopEmittingAndClear);
        var main = ps.main;
        main.simulationSpace = ParticleSystemSimulationSpace.World;
        main.playOnAwake = false;
        var r = go.GetComponent<ParticleSystemRenderer>();
        if (particleMaterial != null) r.sharedMaterial = particleMaterial;
        r.renderMode = ParticleSystemRenderMode.Billboard;
        return ps;
    }
}
