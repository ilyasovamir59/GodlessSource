using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;

/// <summary>
/// Tools/World/Setup Day-Night — смена дня и ночи (сутки 15 минут):
/// материал неба Skybox/Day Night Blend из PSX Daysky / PSX Nightsky (HDR), объект DayNightCycle с солнцем,
/// дневные петли окружения в библиотеке звуков. Пост-процессинг не трогает.
/// </summary>
public static class DayNightSetupTool
{
    const string DayTex = "Assets/-Assets/GameAssets/PSX_Daysky_HDRI/DAYSKY.hdr";
    const string NightTex = "Assets/-Assets/GameAssets/PSX_Nightsky_HDRI/PSX_NIGHTSKY.hdr";
    const string MatPath = "Assets/Settings/Sky_DayNight.mat";
    const string ShaderName = "Skybox/Day Night Blend";

    [MenuItem("Tools/World/Setup Day-Night")]
    static void Menu()
    {
        if (EditorApplication.isPlayingOrWillChangePlaymode) { Debug.LogError("[DayNight] Exit Play Mode."); return; }
        SetupAll();
        var scene = EditorSceneManager.GetActiveScene();
        EditorSceneManager.MarkSceneDirty(scene);
        EditorSceneManager.SaveScene(scene);
    }

    public static void SetupAll()
    {
        var shader = Shader.Find(ShaderName);
        if (shader == null) { Debug.LogError("[DayNight] Shader not found: " + ShaderName); return; }
        var day = AssetDatabase.LoadAssetAtPath<Texture>(DayTex);
        var night = AssetDatabase.LoadAssetAtPath<Texture>(NightTex);
        if (day == null || night == null) { Debug.LogError("[DayNight] Sky textures missing."); return; }

        var mat = AssetDatabase.LoadAssetAtPath<Material>(MatPath);
        if (mat == null)
        {
            mat = new Material(shader) { name = "Sky_DayNight" };
            AssetDatabase.CreateAsset(mat, MatPath);
        }
        mat.shader = shader;
        mat.SetTexture("_DayTex", day);
        mat.SetTexture("_NightTex", night);
        mat.SetFloat("_Blend", 0f);
        EditorUtility.SetDirty(mat);
        RenderSettings.skybox = mat;

        // Солнце
        Light sun = RenderSettings.sun;
        if (sun == null)
            foreach (var l in Object.FindObjectsByType<Light>(FindObjectsInactive.Exclude, FindObjectsSortMode.None))
                if (l.type == LightType.Directional) { sun = l; break; }
        if (sun != null) RenderSettings.sun = sun;

        var go = GameObject.Find("DayNightCycle");
        if (go == null) { go = new GameObject("DayNightCycle"); Undo.RegisterCreatedObjectUndo(go, "Day-Night"); }
        var cycle = go.GetComponent<DayNightCycle>();
        if (cycle == null) cycle = go.AddComponent<DayNightCycle>();
        cycle.sun = sun;
        cycle.skybox = mat;
        cycle.dayLengthMinutes = 15f;
        cycle.moonIntensity = 0.8f;
        cycle.ambientTint = DayNightCycle.DefaultAmbient();
        EditorUtility.SetDirty(cycle);

        int loops = SoundSetupTool.EnsureDayAmbience();
        DynamicGI.UpdateEnvironment();
        AssetDatabase.SaveAssets();
        Debug.Log($"[DayNight] Sky {mat.name}, sun: {(sun != null ? sun.name : "none")}, day length {cycle.dayLengthMinutes} min, start {cycle.startHour}h, day ambience loops {loops}.");
    }
}
