using UnityEngine;

/// <summary>
/// Тело рядом с местом пробуждения: E — обыскать. Что найдётся, решает BattlefieldLoot
/// по порядку обыска (еда, пусто, монеты... последним — кинжал).
/// Пока тело не обыскано, над ним тлеет слабый огонёк (свет и искра) — чтобы его было легко найти среди прочих.
/// </summary>
public class LootBody : Interactable
{
    public BattlefieldLoot group;
    public bool Searched { get; private set; }

    [Header("Marker")]
    public Color glowColor = new Color(1f, 0.62f, 0.3f);
    public float glowIntensity = 3f;
    public float glowRange = 3.5f;

    Light glow;
    Transform spark;
    float seed;

    public override string Prompt => Searched || group == null ? "" : "(E) Search the body";

    /// <summary>Центр тела (по коллайдеру), для маркера и подсказок.</summary>
    public Vector3 Center
    {
        get
        {
            var c = GetComponent<Collider>();
            return c != null ? c.bounds.center : transform.position;
        }
    }

    void Start()
    {
        if (Searched || group == null) return;
        seed = Random.value * 10f;
        var go = new GameObject("Search glow");
        go.transform.SetParent(transform, false);
        go.transform.position = Center + Vector3.up * 0.55f;
        glow = go.AddComponent<Light>();
        glow.type = LightType.Point;
        glow.color = glowColor;
        glow.range = glowRange;
        glow.intensity = glowIntensity;
        glow.shadows = LightShadows.None;

        // Маленькая тлеющая искра над телом
        spark = GameObject.CreatePrimitive(PrimitiveType.Sphere).transform;
        spark.name = "Spark";
        Destroy(spark.GetComponent<Collider>());
        spark.SetParent(go.transform, false);
        spark.localScale = Vector3.one * 0.09f;
        var shader = Shader.Find("Universal Render Pipeline/Unlit");
        if (shader == null) shader = Shader.Find("Unlit/Color");
        var mat = new Material(shader);
        if (mat.HasProperty("_BaseColor")) mat.SetColor("_BaseColor", glowColor * 1.4f);
        if (mat.HasProperty("_Color")) mat.SetColor("_Color", glowColor * 1.4f);
        var r = spark.GetComponent<Renderer>();
        r.sharedMaterial = mat;
        r.shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.Off;
    }

    void Update()
    {
        if (glow == null) return;
        float t = Time.time + seed;
        // Тлеет: медленная пульсация и лёгкое дрожание
        glow.intensity = glowIntensity * (0.65f + 0.35f * Mathf.Sin(t * 2.2f)) * (0.9f + 0.1f * Mathf.PerlinNoise(t * 6f, seed));
        if (spark != null) spark.localPosition = new Vector3(Mathf.Sin(t * 0.9f) * 0.08f, Mathf.Sin(t * 1.7f) * 0.07f, Mathf.Cos(t * 1.1f) * 0.08f);
    }

    public override void Interact(PlayerCombat player)
    {
        if (Searched || player == null || group == null) return;
        Searched = true;
        if (glow != null) Destroy(glow.gameObject);
        if (Sfx.Has(SoundKeys.ChestOpen)) Sfx.Play(SoundKeys.ChestOpen, transform.position, 0.35f, 0.75f, 1f, 8f);
        group.OnSearched(this, player);
    }
}
