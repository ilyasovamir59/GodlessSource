using UnityEngine;

/// <summary>
/// Звуковой фон мира. Создаётся сам при загрузке сцены с игроком.
///   • подложка «лес» ↔ «внутри дома» (крыша над головой) — плавный переход;
///   • день ↔ ночь по DayNightCycle (дневные и ночные петли, плавно); без цикла — всегда ночь;
///   • редкие события вокруг: вороны вдалеке, хруст ветки за спиной, гром вдали,
///     лягушки у воды, капли внутри домов;
///   • погода: Clear / Rain / Storm (в шторм гром чаще).
/// </summary>
public class AmbienceDirector : MonoBehaviour
{
    public enum Weather { Clear, Rain, Storm }

    public Weather weather = Weather.Clear;
    [Range(0f, 1f)] public float bedVolume = 0.5f;
    public float crossfadeTime = 1.6f;

    AudioSource outdoor, indoor, outdoorDay, indoorDay;
    Transform listener;
    float interiorBlend, nextInteriorCheck;
    bool inside;
    float nextCrow, nextBranch, nextThunder, nextFrog, nextDrip;
    Bounds waterBounds; bool hasWater;
    Weather appliedWeather = (Weather)(-1);

    [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.AfterSceneLoad)]
    static void AutoCreate()
    {
        UnityEngine.SceneManagement.SceneManager.sceneLoaded += (s, m) => TryCreate();
        TryCreate();
    }

    static void TryCreate()
    {
        if (FindFirstObjectByType<AmbienceDirector>() != null) return;
        if (FindFirstObjectByType<FirstPersonController>() == null) return;
        if (SoundLibrary.Instance == null) return;
        new GameObject("AmbienceDirector").AddComponent<AmbienceDirector>();
    }

    void Start()
    {
        outdoor = MakeLoop("Outdoor");
        indoor = MakeLoop("Indoor");
        outdoorDay = MakeLoop("OutdoorDay");
        indoorDay = MakeLoop("IndoorDay");
        foreach (var r in FindObjectsByType<Renderer>(FindObjectsSortMode.None))
            if (r.name.ToLowerInvariant() == "water") { waterBounds = r.bounds; hasWater = true; break; }
        float t = Time.time;
        nextCrow = t + Random.Range(6f, 15f);
        nextBranch = t + Random.Range(25f, 45f);
        nextThunder = t + Random.Range(30f, 60f);
        nextFrog = t + 5f;
        nextDrip = t + 8f;
    }

    AudioSource MakeLoop(string n)
    {
        var s = new GameObject(n).AddComponent<AudioSource>();
        s.transform.SetParent(transform, false);
        s.loop = true;
        s.spatialBlend = 0f;
        s.playOnAwake = false;
        s.volume = 0f;
        return s;
    }

    void ApplyWeather()
    {
        appliedWeather = weather;
        SetLoop(outdoor, weather == Weather.Storm ? SoundKeys.AmbForestStorm : weather == Weather.Rain ? SoundKeys.AmbForestRain : SoundKeys.AmbForest);
        SetLoop(indoor, weather == Weather.Storm ? SoundKeys.AmbInteriorStorm : weather == Weather.Rain ? SoundKeys.AmbInteriorRain : SoundKeys.AmbInterior);
        SetLoop(outdoorDay, weather == Weather.Storm ? SoundKeys.AmbForestDayStorm : weather == Weather.Rain ? SoundKeys.AmbForestDayRain : SoundKeys.AmbForestDay);
        SetLoop(indoorDay, weather == Weather.Storm ? SoundKeys.AmbInteriorDayStorm : weather == Weather.Rain ? SoundKeys.AmbInteriorDayRain : SoundKeys.AmbInteriorDay);
    }

    void SetLoop(AudioSource s, string key)
    {
        var g = Sfx.Library != null ? Sfx.Library.Get(key) : null;
        if (g == null) return;
        if (s.clip == g.clips[0] && s.isPlaying) return;
        s.clip = g.clips[0];
        s.time = Random.Range(0f, Mathf.Max(0f, s.clip.length - 1f)); // не с начала — меньше заметен шов
        s.Play();
    }

    void Update()
    {
        if (listener == null)
        {
            var l = FindFirstObjectByType<AudioListener>();
            if (l == null) return;
            listener = l.transform;
        }
        if (appliedWeather != weather) ApplyWeather();

        if (Time.time >= nextInteriorCheck)
        {
            nextInteriorCheck = Time.time + 0.25f;
            inside = UnderRoof(listener.position);
        }
        interiorBlend = Mathf.MoveTowards(interiorBlend, inside ? 1f : 0f, Time.deltaTime / Mathf.Max(0.1f, crossfadeTime));
        float master = bedVolume * (Sfx.Library != null ? Sfx.Library.ambienceVolume : 1f);
        // Равная мощность при переходах (дом/улица, день/ночь)
        float outK = Mathf.Cos(interiorBlend * Mathf.PI * 0.5f), inK = Mathf.Sin(interiorBlend * Mathf.PI * 0.5f);
        var cycle = DayNightCycle.Instance;
        bool hasDay = cycle != null && outdoorDay.clip != null;
        float night = hasDay ? cycle.NightAmount : 1f;
        float nightK = Mathf.Sin(night * Mathf.PI * 0.5f), dayK = Mathf.Cos(night * Mathf.PI * 0.5f);
        outdoor.volume = master * GroupVolume(outdoor) * outK * nightK;
        indoor.volume = master * GroupVolume(indoor) * inK * nightK;
        outdoorDay.volume = master * GroupVolume(outdoorDay) * outK * dayK;
        indoorDay.volume = master * GroupVolume(indoorDay) * inK * dayK;

        RandomEvents();
    }

    float GroupVolume(AudioSource s)
    {
        if (s.clip == null || Sfx.Library == null) return 1f;
        foreach (var g in Sfx.Library.groups)
            if (g.clips != null && g.clips.Length > 0 && g.clips[0] == s.clip) return g.volume;
        return 1f;
    }

    void RandomEvents()
    {
        float t = Time.time;
        Vector3 p = listener.position;
        float amb = Sfx.Library != null ? Sfx.Library.ambienceVolume : 1f;

        if (!inside && t >= nextCrow)
        {
            nextCrow = t + Random.Range(18f, 45f);
            Sfx.Play(SoundKeys.Crows, p + RandomRing(18f, 35f, 8f, 18f), amb, 1f, 8f, 70f);
        }
        if (!inside && t >= nextBranch)
        {
            nextBranch = t + Random.Range(30f, 75f);
            // За спиной — чтобы хотелось обернуться
            Vector3 back = -listener.forward; back.y = 0f;
            Vector3 dir = Quaternion.Euler(0f, Random.Range(-60f, 60f), 0f) * back.normalized;
            Sfx.Play(SoundKeys.BranchSnap, p + dir * Random.Range(7f, 14f) + Vector3.down * 1.2f, amb, Random.Range(0.85f, 1.1f), 3f, 35f);
        }
        if (t >= nextThunder)
        {
            nextThunder = t + (weather == Weather.Storm ? Random.Range(15f, 35f) : Random.Range(70f, 150f));
            Sfx.Play2D(SoundKeys.Thunder, amb * (inside ? 0.5f : 1f) * (weather == Weather.Clear ? 0.7f : 1f));
        }
        bool night = DayNightCycle.Instance == null || DayNightCycle.Instance.IsNight;
        if (hasWater && !inside && night && t >= nextFrog)
        {
            nextFrog = t + Random.Range(10f, 22f);
            Vector3 c = waterBounds.ClosestPoint(p);
            c.y = waterBounds.max.y;
            if ((c - p).magnitude < 35f) Sfx.Play(SoundKeys.Frogs, c, amb, 1f, 5f, 40f);
        }
        if (inside && t >= nextDrip)
        {
            nextDrip = t + Random.Range(12f, 25f);
            Sfx.Play(SoundKeys.Drip, p + RandomRing(2f, 4f, 0.5f, 1.5f), amb, 1f, 1f, 10f);
        }
    }

    static Vector3 RandomRing(float min, float max, float hMin, float hMax)
    {
        float a = Random.Range(0f, Mathf.PI * 2f), r = Random.Range(min, max);
        return new Vector3(Mathf.Cos(a) * r, Random.Range(hMin, hMax), Mathf.Sin(a) * r);
    }

    static readonly RaycastHit[] roofHits = new RaycastHit[8];

    /// <summary>Над головой крыша дома (а не крона дерева)?</summary>
    static bool UnderRoof(Vector3 head)
    {
        int n = Physics.RaycastNonAlloc(head + Vector3.up * 0.3f, Vector3.up, roofHits, 10f, ~0, QueryTriggerInteraction.Ignore);
        for (int i = 0; i < n; i++)
        {
            for (var t = roofHits[i].collider.transform; t != null; t = t.parent)
            {
                string s = t.name.ToLowerInvariant();
                if (s.Contains("house") || s.Contains("roof") || s.Contains("building") || s.Contains("tower") || s.StartsWith("sm_"))
                    return true;
            }
        }
        return false;
    }
}
