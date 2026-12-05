using UnityEngine;

/// <summary>
/// Музыка игры (клипы — Resources/MusicLibrary, собирает Tools ▸ Menu ▸ Setup Main Menu):
///   • главное меню — трек меню;
///   • день — дневные треки по очереди, ночь — ночной;
///   • бой — боевой трек (держится несколько секунд после боя);
///   • горит деревня рядом — тревожный трек;
///   • ночью снаружи — сверчки (отдельная петля, громкость по темноте).
/// Смены — плавные (две дорожки накрест). Громкость — GameSettings.Music. Живёт между сценами.
/// </summary>
public class MusicDirector : MonoBehaviour
{
    public static MusicDirector Instance { get; private set; }
    public float crossfade = 3f;
    public float battleHold = 7f;

    AudioSource a, b, crickets;
    AudioSource cur;
    AudioClip want;
    MusicLibrary lib;
    PlayerCombat player;
    float battleUntil, fadeAll = 1f, fadeAllTarget = 1f, fadeAllSpeed = 1f, nextScan;
    int dayIndex;
    VillageBurn[] burns = new VillageBurn[0];
    bool menu;

    [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.AfterSceneLoad)]
    static void AutoCreate()
    {
        UnityEngine.SceneManagement.SceneManager.sceneLoaded += (s, m) => { Ensure(); if (Instance != null) Instance.OnScene(); };
        Ensure();
    }

    public static void Ensure()
    {
        if (Instance != null) return;
        if (Resources.Load<MusicLibrary>("MusicLibrary") == null) return;
        var go = new GameObject("MusicDirector");
        DontDestroyOnLoad(go);
        go.AddComponent<MusicDirector>();
    }

    /// <summary>Приглушить всё (экран загрузки); после загрузки сцены громкость вернётся сама.</summary>
    public static void FadeAll(float time)
    {
        if (Instance == null) return;
        Instance.fadeAllTarget = 0f;
        Instance.fadeAllSpeed = 1f / Mathf.Max(0.1f, time);
    }

    void Awake()
    {
        Instance = this;
        lib = Resources.Load<MusicLibrary>("MusicLibrary");
        a = Make("MusicA", false); b = Make("MusicB", false);
        crickets = Make("Crickets", true);
        crickets.clip = lib != null ? lib.crickets : null;
        cur = a;
        OnScene();
    }

    AudioSource Make(string n, bool loop)
    {
        var s = new GameObject(n).AddComponent<AudioSource>();
        s.transform.SetParent(transform, false);
        s.playOnAwake = false;
        s.loop = loop;
        s.spatialBlend = 0f;
        s.ignoreListenerPause = !loop;   // музыка играет и в паузе, сверчки — нет
        s.volume = 0f;
        return s;
    }

    void OnScene()
    {
        menu = FindFirstObjectByType<MainMenu>() != null;
        player = FindFirstObjectByType<PlayerCombat>();
        burns = FindObjectsByType<VillageBurn>(FindObjectsSortMode.None);
        fadeAllTarget = 1f;
        fadeAllSpeed = 0.7f;
        want = null;
    }

    AudioClip Pick()
    {
        if (lib == null) return null;
        if (menu || player == null) return lib.menu;
        if (player.InCombat) battleUntil = Time.unscaledTime + battleHold;
        if (Time.unscaledTime < battleUntil && lib.battle != null) return lib.battle;
        if (lib.tension != null)
            foreach (var vb in burns)
                if (vb != null && vb.Burned && (vb.transform.position - player.transform.position).sqrMagnitude < 90f * 90f) return lib.tension;
        var dn = DayNightCycle.Instance;
        bool night = dn != null && dn.IsNight;
        if (night && lib.night != null && lib.night.Length > 0) return lib.night[dayIndex % lib.night.Length];
        if (lib.day != null && lib.day.Length > 0) return lib.day[dayIndex % lib.day.Length];
        return null;
    }

    void Update()
    {
        if (lib == null) return;
        float dt = Time.unscaledDeltaTime;
        if (Time.unscaledTime >= nextScan) { nextScan = Time.unscaledTime + 0.5f; want = Pick(); }

        // Трек закончился сам — следующий из того же набора
        if (cur.clip != null && !cur.isPlaying && cur.clip == want && !AudioListener.pause) { dayIndex++; want = Pick(); if (want == cur.clip) cur.Play(); }

        if (want != cur.clip)
        {
            var other = cur == a ? b : a;
            if (other.clip != want) { other.clip = want; other.volume = 0f; if (want != null) other.Play(); }
            cur = other;
        }
        fadeAll = Mathf.MoveTowards(fadeAll, fadeAllTarget, dt * fadeAllSpeed);
        float target = GameSettings.MusicVolume * (lib != null ? lib.volume : 1f) * fadeAll;
        float sp = dt / Mathf.Max(0.1f, crossfade);
        var off = cur == a ? b : a;
        cur.volume = Mathf.MoveTowards(cur.volume, cur.clip == lib.battle ? target * 1.1f : target, sp * Mathf.Max(target, 0.2f));
        off.volume = Mathf.MoveTowards(off.volume, 0f, sp * Mathf.Max(target, 0.2f));
        if (off.volume <= 0f && off.isPlaying) off.Stop();

        // Сверчки ночью
        if (crickets.clip != null)
        {
            var dn = DayNightCycle.Instance;
            float night = !menu && player != null && dn != null ? Mathf.Clamp01((dn.NightAmount - 0.3f) / 0.5f) : 0f;
            float cv = night * lib.cricketsVolume * (GameSettings.Sounds / 8f) * fadeAll;
            crickets.volume = Mathf.MoveTowards(crickets.volume, cv, dt * 0.25f);
            if (crickets.volume > 0.001f && !crickets.isPlaying) crickets.Play();
            else if (crickets.volume <= 0.001f && crickets.isPlaying) crickets.Stop();
        }
    }
}
