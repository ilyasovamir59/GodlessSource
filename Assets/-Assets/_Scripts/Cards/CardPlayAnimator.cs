using System.Collections;
using UnityEngine;

/// <summary>
/// 3D-анимация розыгрыша: плоскость с чистым артом карты (без текста) поднимается
/// из-за левого края экрана к центру вместе с жестом левой руки, в момент срабатывания
/// улетает вперёд, увеличивается и гаснет. Висит на камере игрока.
/// </summary>
public class CardPlayAnimator : MonoBehaviour
{
    [Header("Size and position (camera local space)")]
    public float cardHeight = 0.2f;
    [Tooltip("Art width/height (1000x1600 = 0.625)")]
    public float aspect = 0.625f;
    public Vector3 startPos = new Vector3(-0.32f, -0.34f, 0.5f);
    public Vector3 startEuler = new Vector3(25f, -30f, 35f);
    public Vector3 holdPos = new Vector3(-0.07f, -0.04f, 0.48f);
    public Vector3 holdEuler = new Vector3(-8f, -10f, 6f);

    [Tooltip("Art brightness: an unlit quad near the camera blooms easily, keep below 1")]
    [Range(0.1f, 1f)] public float brightness = 0.6f;

    [Header("Timing")]
    public float flyTime = 0.3f;
    public float flyDistance = 2.5f;

    Mesh quad;

    public void Play(CardInstance card, float riseTime)
    {
        if (card == null || card.definition == null) return;
        StartCoroutine(Animate(card.definition.art, riseTime, ColorFor(card.Type)));
    }

    static Color ColorFor(CardType t)
    {
        switch (t)
        {
            case CardType.Curse: return CombatVfx.CurseColor;
            case CardType.Defense: return CombatVfx.HolyColor;
            case CardType.Junk: return new Color(0.6f, 0.6f, 0.6f);
            default: return CombatVfx.EmberColor;
        }
    }

    Mesh GetQuad()
    {
        if (quad != null) return quad;
        quad = new Mesh { name = "CardQuad" };
        quad.vertices = new[]
        {
            new Vector3(-0.5f, -0.5f, 0f), new Vector3(0.5f, -0.5f, 0f),
            new Vector3(-0.5f, 0.5f, 0f), new Vector3(0.5f, 0.5f, 0f)
        };
        quad.uv = new[] { new Vector2(0, 0), new Vector2(1, 0), new Vector2(0, 1), new Vector2(1, 1) };
        quad.triangles = new[] { 0, 2, 1, 2, 3, 1 };
        quad.RecalculateNormals();
        quad.RecalculateBounds();
        return quad;
    }

    IEnumerator Animate(Texture2D art, float riseTime, Color glowColor)
    {
        var go = new GameObject("CardPlay");
        go.layer = gameObject.layer;
        var t = go.transform;
        t.SetParent(transform, false);
        go.AddComponent<MeshFilter>().sharedMesh = GetQuad();
        Color tint = new Color(brightness, brightness, brightness, 1f);
        var mat = CombatVfx.CreateTransparentMaterial(tint, art, false);
        if (mat.HasProperty("_ZTest")) mat.SetFloat("_ZTest", (float)UnityEngine.Rendering.CompareFunction.Always);
        mat.renderQueue = (int)UnityEngine.Rendering.RenderQueue.Transparent + 100;
        var mr = go.AddComponent<MeshRenderer>();
        mr.sharedMaterial = mat;
        mr.shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.Off;
        mr.receiveShadows = false;

        Vector3 size = new Vector3(cardHeight * aspect, cardHeight, 1f);
        Quaternion q0 = Quaternion.Euler(startEuler), q1 = Quaternion.Euler(holdEuler);

        // Подъём к центру
        float time = 0f;
        while (time < riseTime)
        {
            time += Time.deltaTime;
            float k = Mathf.Clamp01(time / riseTime);
            float e = 1f - Mathf.Pow(1f - k, 3f); // ease-out
            t.localPosition = Vector3.LerpUnclamped(startPos, holdPos, e) + Vector3.up * Mathf.Sin(k * Mathf.PI) * 0.02f;
            t.localRotation = Quaternion.Slerp(q0, q1, e);
            t.localScale = size * Mathf.Lerp(0.8f, 1f, e);
            CombatVfx.SetColor(mat, new Color(tint.r, tint.g, tint.b, Mathf.Clamp01(k * 3f)));
            yield return null;
        }

        // Срабатывание: вспышка и полёт вперёд
        CombatVfx.Flash(t.position + transform.forward * 0.3f, 0.05f, glowColor * 0.6f, 0.18f);
        Vector3 from = t.localPosition;
        Vector3 to = new Vector3(0f, 0.05f, flyDistance);
        time = 0f;
        while (time < flyTime)
        {
            time += Time.deltaTime;
            float k = Mathf.Clamp01(time / flyTime);
            float e = k * k;
            t.localPosition = Vector3.Lerp(from, to, e);
            t.localRotation = Quaternion.Slerp(q1, Quaternion.Euler(-80f, 0f, 0f), e);
            t.localScale = size * Mathf.Lerp(1f, 2.2f, e);
            Color c = Color.Lerp(tint, glowColor * 0.8f, k);
            c.a = 1f - k;
            CombatVfx.SetColor(mat, c);
            yield return null;
        }
        Destroy(go);
        Destroy(mat);
    }

    void OnDestroy()
    {
        if (quad != null) Destroy(quad);
    }
}
