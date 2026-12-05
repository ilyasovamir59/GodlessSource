using UnityEditor;
using UnityEngine;

/// <summary>
/// Tools > Cards > Apply Card Art: привязывает новые арты карт (-Textures/Cards) к определениям,
/// включает новый шаблон (название на арте, крестики на ненужных значках) и выравнивает названия по артам.
/// </summary>
public static class CardArtTool
{
    const string TexDir = "Assets/-Assets/-Textures/Cards/";
    const string DefDir = "Assets/-Assets/Cards/Definitions/";

    // определение, файл арта, название как на арте
    static readonly string[,] Map =
    {
        { "02_SmolderingBlade", "Smoldering_Blade", "Smoldering Blade" },
        { "03_Lunge", "Lunge", "Lunge" },
        { "04_AshWave", "Ashwave", "Ashwave" },
        { "05_Execution", "Execution", "Execution" },
        { "06_Flurry", "Flurry", "Flurry" },
        { "07_BrandOfHeresy", "Brand_of_Heresy", "Brand of Heresy" },
        { "08_HollowEcho", "Void_Echo", "Void Echo" },
        { "09_SacrificialAsh", "Sacrificial_Ash", "Sacrificial Ash" },
        { "10_ShieldOfFaith", "Aegis_of_Faith", "Aegis of Faith" },
        { "11_Parry", "Riposite", "Riposte" },
        { "12_Repulsion", "Repulse", "Repulse" },
        { "13_ShadowStep", "Shadowstep", "Shadowstep" },
        { "14_Penance", "Penance", "Penance" },
        { "15_Absorb", "Absorb", "Absorb" },
        { "16_HollowPrayer", "Hollow_Prayer", "Hollow Prayer" },
        { "17_Tremor", "Tremor", "Tremor" },
        { "18_Rot", "Rot", "Rot" },
        { "19_Shackles", "Shackles", "Shackles" },
        { "20_BloodDebt", "Blood_Debt", "Blood Debt" },
    };

    [MenuItem("Tools/Cards/Apply Card Art")]
    public static void Apply()
    {
        var xPath = TexDir + "X.png";
        var xi = AssetImporter.GetAtPath(xPath) as TextureImporter;
        if (xi != null && (!xi.alphaIsTransparency || xi.wrapMode != TextureWrapMode.Clamp))
        {
            xi.alphaIsTransparency = true;
            xi.wrapMode = TextureWrapMode.Clamp;
            xi.mipmapEnabled = false;
            xi.SaveAndReimport();
        }
        var cross = AssetDatabase.LoadAssetAtPath<Texture2D>(xPath);
        int done = 0;
        for (int i = 0; i < Map.GetLength(0); i++)
        {
            var def = AssetDatabase.LoadAssetAtPath<CardDefinition>(DefDir + Map[i, 0] + ".asset");
            var tex = AssetDatabase.LoadAssetAtPath<Texture2D>(TexDir + Map[i, 1] + ".png");
            if (def == null || tex == null) { Debug.LogWarning($"[Cards] Skipped {Map[i, 0]} ({Map[i, 1]})"); continue; }
            var ti = AssetImporter.GetAtPath(TexDir + Map[i, 1] + ".png") as TextureImporter;
            if (ti != null && ti.wrapMode != TextureWrapMode.Clamp) { ti.wrapMode = TextureWrapMode.Clamp; ti.SaveAndReimport(); }
            def.art = tex;
            def.titledArt = true;
            def.crossMark = cross;
            def.displayName = Map[i, 2];
            EditorUtility.SetDirty(def);
            done++;
        }
        AssetDatabase.SaveAssets();
        Debug.Log($"[Cards] New art applied to {done} cards.");
    }
}
