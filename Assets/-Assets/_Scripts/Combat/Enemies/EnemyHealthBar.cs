using System.Collections;
using UnityEngine;

/// <summary>
/// Полоска здоровья над врагом (два квада, повёрнуты к камере) + всплывающие цифры урона.
/// Скрывается, пока враг цел.
/// </summary>
[RequireComponent(typeof(Health))]
public class EnemyHealthBar : MonoBehaviour
{
    public float heightOffset = 0.12f;
    public float width = 0.7f;
    public float height = 0.07f;
    public bool showDamageNumbers = true;

    Health health;
    Transform root, fill;
    Material bgMat, fillMat, blockMat;
    Transform blockFill;
    float shown = 1f;
    static Font font;

    void Awake()
    {
        health = GetComponent<Health>();
        root = new GameObject("HealthBar").transform;
        root.SetParent(transform, false);

        bgMat = CombatVfx.CreateTransparentMaterial(new Color(0f, 0f, 0f, 0.6f), null, false);
        fillMat = CombatVfx.CreateTransparentMaterial(new Color(1f, 0.12f, 0.05f, 1f), null, false);
        blockMat = CombatVfx.CreateTransparentMaterial(new Color(0.6f, 0.75f, 0.9f, 0.9f), null, false);
        Quad("Bg", bgMat, new Vector3(width + 0.03f, height + 0.03f, 1f), 0f);
        fill = Quad("Fill", fillMat, new Vector3(width, height, 1f), -0.001f);
        blockFill = Quad("Block", blockMat, new Vector3(0f, height * 0.4f, 1f), -0.002f);
        root.gameObject.SetActive(false);
    }

    Transform Quad(string n, Material m, Vector3 scale, float z)
    {
        var go = GameObject.CreatePrimitive(PrimitiveType.Quad);
        go.name = n;
        Destroy(go.GetComponent<Collider>());
        go.transform.SetParent(root, false);
        go.transform.localPosition = new Vector3(0f, 0f, z);
        go.transform.localScale = scale;
        var r = go.GetComponent<MeshRenderer>();
        r.sharedMaterial = m;
        r.shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.Off;
        return go.transform;
    }

    void OnEnable() { health.OnDamaged += HandleDamaged; }
    void OnDisable() { health.OnDamaged -= HandleDamaged; }

    void OnDestroy()
    {
        Destroy(bgMat); Destroy(fillMat); Destroy(blockMat);
    }

    void HandleDamaged(DamageInfo info, DamageResult r)
    {
        if (!showDamageNumbers) return;
        float total = r.dealt + r.blocked;
        if (total <= 0f) return;
        Color c = info.isCritical ? CombatVfx.HolyColor : info.kind == DamageKind.Card ? CombatVfx.EmberColor : Color.white;
        Spawn(Mathf.RoundToInt(total).ToString(), info.point != Vector3.zero ? info.point : TopPoint(), c,
            info.isCritical ? 1.4f : 1f);
    }

    Vector3 TopPoint()
    {
        var col = GetComponentInChildren<Collider>();
        return col != null ? new Vector3(col.bounds.center.x, col.bounds.max.y, col.bounds.center.z)
                           : transform.position + Vector3.up * 2f;
    }

    void LateUpdate()
    {
        var cam = Camera.main;
        bool visible = !health.IsDead && (health.Normalized < 0.999f || health.Block > 0f);
        if (root.gameObject.activeSelf != visible) root.gameObject.SetActive(visible);
        if (!visible || cam == null) return;

        root.position = TopPoint() + Vector3.up * heightOffset;
        root.rotation = Quaternion.LookRotation(root.position - cam.transform.position);
        Vector3 ls = transform.lossyScale;
        root.localScale = new Vector3(1f / ls.x, 1f / ls.y, 1f / ls.z);

        shown = Mathf.MoveTowards(shown, health.Normalized, Time.deltaTime * 2f);
        fill.localScale = new Vector3(width * shown, height, 1f);
        fill.localPosition = new Vector3(-width * (1f - shown) * 0.5f, 0f, -0.001f);

        float b = Mathf.Clamp01(health.Block / Mathf.Max(1f, health.maxHealth));
        blockFill.localScale = new Vector3(width * b, height * 0.4f, 1f);
        blockFill.localPosition = new Vector3(-width * (1f - b) * 0.5f, height * 0.75f, -0.002f);
    }

    // ---------- Цифры урона ----------
    public static void Spawn(string text, Vector3 pos, Color color, float scale = 1f)
    {
        if (font == null) font = GameFont.Get();
        var go = new GameObject("DamageNumber");
        go.transform.position = pos + Random.insideUnitSphere * 0.15f;
        var tm = go.AddComponent<TextMesh>();
        tm.font = font;
        tm.text = text;
        tm.fontSize = 64;
        tm.characterSize = 0.012f * scale * GameFont.SizeScale;
        tm.anchor = TextAnchor.MiddleCenter;
        tm.alignment = TextAlignment.Center;
        tm.color = color;
        var mr = go.GetComponent<MeshRenderer>();
        mr.sharedMaterial = font.material;
        mr.shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.Off;
        CombatVfx.Run(FloatUp(go, tm, color));
    }

    static IEnumerator FloatUp(GameObject go, TextMesh tm, Color color)
    {
        float t = 0f;
        Vector3 start = go.transform.position;
        Vector3 drift = new Vector3(Random.Range(-0.3f, 0.3f), 0f, Random.Range(-0.3f, 0.3f));
        while (t < 1f && go != null)
        {
            t += Time.unscaledDeltaTime / 0.8f;
            go.transform.position = start + Vector3.up * (t * 0.8f) + drift * t;
            var cam = Camera.main;
            if (cam != null) go.transform.rotation = Quaternion.LookRotation(go.transform.position - cam.transform.position);
            var c = color; c.a = 1f - t * t;
            tm.color = c;
            yield return null;
        }
        if (go != null) Object.Destroy(go);
    }
}
