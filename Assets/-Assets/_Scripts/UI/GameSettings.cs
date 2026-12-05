using System.Collections.Generic;
using UnityEngine;

/// <summary>
/// Настройки игрока (PlayerPrefs): громкость общая, музыки и звуков, качество графики, разрешение, полный экран,
/// вертикальная синхронизация, чувствительность мыши. Применяются при старте и после каждой загрузки сцены.
/// </summary>
public static class GameSettings
{
    public static int Master = 8, Music = 6, Sounds = 8, Quality = -1, Resolution = -1, Sensitivity = 10;
    public static bool Fullscreen = true, VSync = true;
    static bool loaded;
    static readonly Dictionary<int, float> baseSens = new Dictionary<int, float>();
    static float baseSfx = -1f, baseAmb = -1f;

    public static float MusicVolume => Music / 10f;   // общая громкость — через AudioListener

    [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.AfterSceneLoad)]
    static void Init()
    {
        Load();
        Apply(true);
        UnityEngine.SceneManagement.SceneManager.sceneLoaded += (s, m) => Apply(false);
    }

    public static void Load()
    {
        if (loaded) return;
        loaded = true;
        Master = PlayerPrefs.GetInt("set.master", Master);
        Music = PlayerPrefs.GetInt("set.music", Music);
        Sounds = PlayerPrefs.GetInt("set.sounds", Sounds);
        Quality = PlayerPrefs.GetInt("set.quality", QualitySettings.GetQualityLevel());
        Resolution = PlayerPrefs.GetInt("set.res", -1);
        Sensitivity = PlayerPrefs.GetInt("set.sens", Sensitivity);
        Fullscreen = PlayerPrefs.GetInt("set.full", Screen.fullScreen ? 1 : 0) == 1;
        VSync = PlayerPrefs.GetInt("set.vsync", 1) == 1;
    }

    public static void Save()
    {
        PlayerPrefs.SetInt("set.master", Master);
        PlayerPrefs.SetInt("set.music", Music);
        PlayerPrefs.SetInt("set.sounds", Sounds);
        PlayerPrefs.SetInt("set.quality", Quality);
        PlayerPrefs.SetInt("set.res", Resolution);
        PlayerPrefs.SetInt("set.sens", Sensitivity);
        PlayerPrefs.SetInt("set.full", Fullscreen ? 1 : 0);
        PlayerPrefs.SetInt("set.vsync", VSync ? 1 : 0);
        PlayerPrefs.Save();
    }

    public static Resolution[] Resolutions
    {
        get
        {
            var list = new List<Resolution>();
            foreach (var r in Screen.resolutions)
                if (!list.Exists(x => x.width == r.width && x.height == r.height)) list.Add(r);
            return list.ToArray();
        }
    }

    public static void Apply(bool display = true)
    {
        AudioListener.volume = Master / 10f;
        var lib = SoundLibrary.Instance;
        if (lib != null)
        {
            if (baseSfx < 0f)
            {
                baseSfx = lib.sfxVolume; baseAmb = lib.ambienceVolume;
                // Ассет не должен запомнить множитель: вернуть исходное при выходе (и из Play Mode)
                Application.quitting += () => { if (lib != null) { lib.sfxVolume = baseSfx; lib.ambienceVolume = baseAmb; } };
            }
            lib.sfxVolume = Mathf.Max(0.001f, baseSfx) * Sounds / 8f;
            lib.ambienceVolume = Mathf.Max(0.001f, baseAmb) * Sounds / 8f;
        }
        foreach (var fpc in Object.FindObjectsByType<FirstPersonController>(FindObjectsSortMode.None))
        {
            int id = fpc.GetInstanceID();
            if (!baseSens.TryGetValue(id, out float b)) { b = fpc.mouseSensitivity; baseSens[id] = b; }
            fpc.mouseSensitivity = b * Sensitivity / 10f;
        }
        if (!display) return;
        if (Quality >= 0 && Quality < QualitySettings.names.Length && QualitySettings.GetQualityLevel() != Quality)
            QualitySettings.SetQualityLevel(Quality, true);
        QualitySettings.vSyncCount = VSync ? 1 : 0;
        var res = Resolutions;
        if (Resolution >= 0 && Resolution < res.Length)
            Screen.SetResolution(res[Resolution].width, res[Resolution].height, Fullscreen ? FullScreenMode.FullScreenWindow : FullScreenMode.Windowed);
        else if (Screen.fullScreen != Fullscreen) Screen.fullScreen = Fullscreen;
    }
}
