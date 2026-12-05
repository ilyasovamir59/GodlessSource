using UnityEngine;
using UnityEngine.UI;

/// <summary>
/// Лицевая сторона карты для нового шаблона (titledArt): название и рамка нарисованы на арте,
/// внизу слева кулак (атака), справа щит (защита). Ненужный значок перечёркивается крестиком:
/// атака — крест на щите, защита — крест на кулаке, пустые и проклятия — оба.
/// Зоны — доли карты: x0, yTop0, x1, yTop1 (как в CombatHUD).
/// </summary>
public static class CardFace
{
    public static readonly Vector4 Fist = new Vector4(0.10f, 0.60f, 0.29f, 0.73f);
    public static readonly Vector4 Shield = new Vector4(0.715f, 0.61f, 0.915f, 0.74f);
    public static readonly Vector4 Desc = new Vector4(0.09f, 0.75f, 0.91f, 0.95f);

    public static void SetZone(RectTransform rt, Vector4 zone)
    {
        rt.anchorMin = new Vector2(zone.x, 1f - zone.w);
        rt.anchorMax = new Vector2(zone.z, 1f - zone.y);
        rt.offsetMin = rt.offsetMax = Vector2.zero;
    }

    /// <summary>Крестик поверх значка (скрыт, пока карта не нового шаблона).</summary>
    public static RawImage MakeCross(RectTransform parent, string name, Vector4 zone)
    {
        // Зона значка — отдельный контейнер: AspectRatioFitter (FitInParent) растягивает якоря на весь родитель,
        // поэтому крест вписывается в контейнер, а не во всю карту
        var zoneGo = new GameObject(name + " zone", typeof(RectTransform));
        zoneGo.transform.SetParent(parent, false);
        var zrt = (RectTransform)zoneGo.transform;
        SetZone(zrt, zone);
        // Чуть больше значка
        zrt.offsetMin = new Vector2(-4f, -4f);
        zrt.offsetMax = new Vector2(4f, 4f);

        var go = new GameObject(name, typeof(RectTransform));
        go.transform.SetParent(zrt, false);
        var img = go.AddComponent<RawImage>();
        img.raycastTarget = false;
        // Квадратный: крест не должен сплющиваться
        var fit = go.AddComponent<AspectRatioFitter>();
        fit.aspectMode = AspectRatioFitter.AspectMode.FitInParent;
        fit.aspectRatio = 1f;
        go.SetActive(false);
        return img;
    }

    public static bool CrossFist(CardType t) => t != CardType.Attack;
    public static bool CrossShield(CardType t) => t != CardType.Defense;

    public static void ApplyCrosses(CardDefinition def, RawImage fist, RawImage shield, Color tint)
    {
        bool on = def != null && def.titledArt && def.crossMark != null;
        if (fist != null)
        {
            fist.gameObject.SetActive(on && CrossFist(def.type));
            if (on) { fist.texture = def.crossMark; fist.color = new Color(tint.r * 0.9f, tint.g * 0.9f, tint.b * 0.9f, 0.92f); }
        }
        if (shield != null)
        {
            shield.gameObject.SetActive(on && CrossShield(def.type));
            if (on) { shield.texture = def.crossMark; shield.color = new Color(tint.r * 0.9f, tint.g * 0.9f, tint.b * 0.9f, 0.92f); }
        }
    }
}
