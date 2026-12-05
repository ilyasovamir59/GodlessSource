using System.Collections.Generic;
using System.IO;
using System.Linq;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;

/// <summary>
/// Tools ▸ Menu ▸ Setup Main Menu:
///   • Resources/MusicLibrary — треки из папки музыки (имена файлов на русском: майнменю, обычныеднивмире, музыканочи, битва, чутьчутьтревожно) и сверчки;
///   • музыка — потоковая загрузка (не держится в памяти целиком);
///   • рисунки меню и HUD — без пережатия до степени двойки, без мипмапов;
///   • MainMenuScene — объект MainMenu, старый холст с кнопкой выключается;
///   • порядок сцен в билде: MainMenuScene, StoryScene_Act1, PlayerScene.
/// </summary>
public static class MainMenuSetupTool
{
    const string MusicDir = "Assets/-Assets/-Sounds/Dark Ambient & FantasyMusic - The Origin";
    const string Crickets = "Assets/-Assets/-Sounds/звуксверчка.mp3";
    const string LibPath = "Assets/Resources/MusicLibrary.asset";
    const string MenuScene = "Assets/Scenes/MainMenuScene.unity";
    const string StoryScene = "Assets/Scenes/StoryScene_Act1.unity";
    const string PlayerScene = "Assets/Scenes/PlayerScene.unity";

    [MenuItem("Tools/Menu/Setup Main Menu")]
    public static void Setup()
    {
        if (!EditorSceneManager.SaveCurrentModifiedScenesIfUserWantsTo()) return;
        string back = EditorSceneManager.GetActiveScene().path;
        MakeMusic();
        FixTextures("Assets/Resources/Menu");
        FixTextures("Assets/Resources/HUD");
        SetupScene();
        BuildOrder();
        AssetDatabase.SaveAssets();
        if (!string.IsNullOrEmpty(back) && back != MenuScene) EditorSceneManager.OpenScene(back);
        Debug.Log("[Menu] Main menu ready: MainMenuScene is the first scene of the build.");
    }

    static AudioClip Clip(string name)
    {
        foreach (var ext in new[] { ".wav", ".mp3", ".ogg" })
        {
            var c = AssetDatabase.LoadAssetAtPath<AudioClip>($"{MusicDir}/{name}{ext}");
            if (c != null) return c;
        }
        Debug.LogWarning("[Menu] No music clip " + name);
        return null;
    }

    static void MakeMusic()
    {
        foreach (var guid in AssetDatabase.FindAssets("t:AudioClip", new[] { MusicDir }))
        {
            var imp = AssetImporter.GetAtPath(AssetDatabase.GUIDToAssetPath(guid)) as AudioImporter;
            if (imp == null) continue;
            var st = imp.defaultSampleSettings;
            if (st.loadType == AudioClipLoadType.Streaming && st.compressionFormat == AudioCompressionFormat.Vorbis) continue;
            st.loadType = AudioClipLoadType.Streaming;
            st.compressionFormat = AudioCompressionFormat.Vorbis;
            st.quality = 0.6f;
            imp.defaultSampleSettings = st;
            imp.loadInBackground = true;
            imp.SaveAndReimport();
        }
        var lib = AssetDatabase.LoadAssetAtPath<MusicLibrary>(LibPath);
        if (lib == null)
        {
            if (!AssetDatabase.IsValidFolder("Assets/Resources")) AssetDatabase.CreateFolder("Assets", "Resources");
            lib = ScriptableObject.CreateInstance<MusicLibrary>();
            AssetDatabase.CreateAsset(lib, LibPath);
        }
        lib.menu = Clip("майнменю");
        lib.day = new[] { Clip("обычныеднивмире"), Clip("ещё одна музыка дней"), Clip("3. Beginning Of Time") }.Where(c => c != null).ToArray();
        lib.night = new[] { Clip("музыканочи"), Clip("4. Earth") }.Where(c => c != null).ToArray();
        lib.tension = Clip("чутьчутьтревожно");
        lib.battle = Clip("битва");
        lib.crickets = AssetDatabase.LoadAssetAtPath<AudioClip>(Crickets);
        EditorUtility.SetDirty(lib);
        Debug.Log($"[Menu] Music: menu {(lib.menu != null)}, {lib.day.Length} day, {lib.night.Length} night, tension {(lib.tension != null)}, battle {(lib.battle != null)}, crickets {(lib.crickets != null)}.");
    }

    static void FixTextures(string dir)
    {
        foreach (var guid in AssetDatabase.FindAssets("t:Texture2D", new[] { dir }))
        {
            var ti = AssetImporter.GetAtPath(AssetDatabase.GUIDToAssetPath(guid)) as TextureImporter;
            if (ti == null || (ti.npotScale == TextureImporterNPOTScale.None && !ti.mipmapEnabled && ti.alphaIsTransparency)) continue;
            ti.npotScale = TextureImporterNPOTScale.None;
            ti.mipmapEnabled = false;
            ti.alphaIsTransparency = true;
            ti.wrapMode = TextureWrapMode.Clamp;
            ti.maxTextureSize = 2048;
            ti.textureCompression = TextureImporterCompression.CompressedHQ;
            ti.SaveAndReimport();
        }
    }

    static void SetupScene()
    {
        var scene = EditorSceneManager.OpenScene(MenuScene);
        var menu = Object.FindFirstObjectByType<MainMenu>(FindObjectsInactive.Include);
        if (menu == null) menu = new GameObject("MainMenu").AddComponent<MainMenu>();
        // Старый холст с кнопкой — выключить (новое меню собирается кодом)
        foreach (var c in Object.FindObjectsByType<Canvas>(FindObjectsInactive.Include, FindObjectsSortMode.None))
            if (c.transform.parent == null && c.GetComponentInChildren<UnityEngine.UI.Button>(true) != null && c.gameObject.activeSelf)
            {
                c.gameObject.SetActive(false);
                Debug.Log("[Menu] Old canvas disabled: " + c.name);
            }
        EditorSceneManager.MarkSceneDirty(scene);
        EditorSceneManager.SaveScene(scene);
    }

    static void BuildOrder()
    {
        var list = EditorBuildSettings.scenes.ToList();
        list.RemoveAll(s => s.path == MenuScene || s.path == StoryScene || s.path == PlayerScene);
        list.Insert(0, new EditorBuildSettingsScene(PlayerScene, true));
        list.Insert(0, new EditorBuildSettingsScene(StoryScene, true));
        list.Insert(0, new EditorBuildSettingsScene(MenuScene, true));
        EditorBuildSettings.scenes = list.ToArray();
    }
}
