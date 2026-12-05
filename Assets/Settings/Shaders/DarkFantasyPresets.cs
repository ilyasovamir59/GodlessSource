#if UNITY_EDITOR
using UnityEditor;
using UnityEngine;

// Material inspector -> three dots menu -> Dark Fantasy preset
public static class DarkFantasyPresets
{
    const string ShaderName = "Hidden/DarkFantasy/Screen";
    const string Menu = "CONTEXT/Material/Dark Fantasy/";

    [MenuItem(Menu + "Blue Forest")]
    static void BlueForest(MenuCommand cmd) => Apply(cmd,
        fogNear: Hex("34495A"), fogFar: Hex("8CA7BC"), start: 4f, density: 0.035f, ground: 0.35f,
        exposure: 1.0f, contrast: 1.12f, saturation: 0.7f,
        shadow: Hex("6C8098"), highlight: Hex("7B848C"),
        accent: Hex("4F6FE0"), accentAmount: 0.6f, bloom: 0.6f, threshold: 0.55f, vignette: 0.45f);

    [MenuItem(Menu + "Green Castle")]
    static void GreenCastle(MenuCommand cmd) => Apply(cmd,
        fogNear: Hex("1F3326"), fogFar: Hex("7E9C7E"), start: 6f, density: 0.028f, ground: 0.2f,
        exposure: 1.05f, contrast: 1.2f, saturation: 0.65f,
        shadow: Hex("6A8A72"), highlight: Hex("7E9680"),
        accent: Hex("9A3844"), accentAmount: 0.85f, bloom: 0.9f, threshold: 0.5f, vignette: 0.5f);

    [MenuItem(Menu + "Grey Northern Road")]
    static void GreyRoad(MenuCommand cmd) => Apply(cmd,
        fogNear: Hex("3A4042"), fogFar: Hex("B9BEC0"), start: 8f, density: 0.022f, ground: 0.15f,
        exposure: 0.9f, contrast: 1.25f, saturation: 0.3f,
        shadow: Hex("787F86"), highlight: Hex("808182"),
        accent: Hex("7A3FD0"), accentAmount: 0.9f, bloom: 0.5f, threshold: 0.65f, vignette: 0.4f);

    [MenuItem(Menu + "Blue Forest", true)]
    [MenuItem(Menu + "Green Castle", true)]
    [MenuItem(Menu + "Grey Northern Road", true)]
    static bool IsScreenMaterial(MenuCommand cmd) =>
        cmd.context is Material m && m.shader != null && m.shader.name == ShaderName;

    static Color Hex(string hex)
    {
        ColorUtility.TryParseHtmlString("#" + hex, out var c);
        return c;
    }

    static void Apply(MenuCommand cmd, Color fogNear, Color fogFar, float start, float density, float ground,
        float exposure, float contrast, float saturation, Color shadow, Color highlight,
        Color accent, float accentAmount, float bloom, float threshold, float vignette)
    {
        var m = (Material)cmd.context;
        Undo.RecordObject(m, "Dark Fantasy preset");
        m.SetColor("_FogColorNear", fogNear);
        m.SetColor("_FogColorFar", fogFar);
        m.SetFloat("_FogStart", start);
        m.SetFloat("_FogDensity", density);
        m.SetFloat("_GroundFog", ground);
        m.SetFloat("_Exposure", exposure);
        m.SetFloat("_Contrast", contrast);
        m.SetFloat("_Saturation", saturation);
        m.SetColor("_ShadowTint", shadow);
        m.SetColor("_HighlightTint", highlight);
        m.SetColor("_AccentColor", accent);
        m.SetFloat("_AccentAmount", accentAmount);
        m.SetFloat("_BloomAmount", bloom);
        m.SetFloat("_BloomThreshold", threshold);
        m.SetFloat("_Vignette", vignette);
        EditorUtility.SetDirty(m);
    }
}
#endif
