using UnityEngine;

/// <summary>
/// Закон поселений.
///   • Свидетели: удар по селянину или рыцарю — преступление, только если кто-то это видел.
///     Видят селяне и рыцари рядом, смотрящие в сторону героя, без стен между ними (ночью — ближе).
///     Рыцарь-свидетель (или ударенный рыцарь) сразу поднимает тревогу. Селянин-свидетель бежит к рыцарю
///     и доносит, добежав до него или через reportDelay секунд, — если герой не убьёт его раньше.
///     Убийство в доме или в лесу без свидетелей остаётся тайной.
///   • Вне закона: рыцари убивают героя, селяне шарахаются. Сбрасывается только смертью (перезагрузкой сцены).
///   • Тревога: когда монстры нападают на кого-то, ближайшие рыцари бегут к месту боя.
/// </summary>
public static class TownLaw
{
    public static bool PlayerOutlaw { get; private set; }

    /// <summary>Игрок стал вне закона.</summary>
    public static event System.Action OnOutlaw;
    /// <summary>Где-то идёт бой с монстрами: место и нападающий.</summary>
    public static event System.Action<Vector3, Actor> OnFight;
    /// <summary>Сообщение для HUD.</summary>
    public static event System.Action<string> OnNotice;

    static Vector3 lastFightPos;
    static float lastFightTime = -999f;

    public static float villagerSight = 22f, guardSight = 28f;
    /// <summary>Селянин-свидетель доносит через столько секунд (если раньше не добежал до рыцаря).</summary>
    public static float reportDelay = 12f;

    struct Witness { public Actor who; public float reportAt; public Vector3 crimePos; }
    static readonly System.Collections.Generic.List<Witness> witnesses = new System.Collections.Generic.List<Witness>();
    static Actor lastAssaultVictim;
    static float lastAssaultTime = -999f;
    static TownLawRunner runner;

    /// <summary>Сколько свидетелей ещё живы и не донесли.</summary>
    public static int PendingWitnesses => witnesses.Count;
    /// <summary>Свидетель увидел преступление (Actor — кто).</summary>
    public static event System.Action<Actor> OnWitnessed;

    [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.SubsystemRegistration)]
    static void ResetStatics()
    {
        PlayerOutlaw = false;
        OnOutlaw = null; OnFight = null; OnNotice = null; OnWitnessed = null;
        lastFightTime = -999f;
        witnesses.Clear();
        lastAssaultVictim = null; lastAssaultTime = -999f;
        UnityEngine.SceneManagement.SceneManager.sceneLoaded -= OnSceneLoaded;
        UnityEngine.SceneManagement.SceneManager.sceneLoaded += OnSceneLoaded;
    }

    static void OnSceneLoaded(UnityEngine.SceneManagement.Scene s, UnityEngine.SceneManagement.LoadSceneMode m)
    {
        PlayerOutlaw = false;
        lastFightTime = -999f;
        witnesses.Clear();
    }

    /// <summary>
    /// Герой ударил мирного или рыцаря. Преступление станет известно, только если есть свидетели.
    /// Вызывать после применения урона (жертва может быть уже мертва — тогда она не свидетель).
    /// </summary>
    public static void ReportAssault(Actor victim)
    {
        if (PlayerOutlaw || victim == null) return;
        var player = Actor.Player;
        if (player == null) { ReportCrime(victim); return; }
        EnsureRunner();
        // Один удар может прийти двумя путями (Actor и рыцарь) — свидетелей ищем раз в 0.3 с на жертву
        bool repeat = victim == lastAssaultVictim && Time.time - lastAssaultTime < 0.3f;
        lastAssaultVictim = victim; lastAssaultTime = Time.time;

        int before = witnesses.Count;
        // Сама жертва, если выжила, — свидетель
        if (victim.IsAlive) AddWitness(victim, victim.transform.position);
        if (!repeat)
        {
            Vector3 crime = victim.transform.position;
            Vector3 seen = player.Chest;
            float night = DayNightCycle.Instance != null ? DayNightCycle.Instance.NightAmount : 0f;
            float k = Mathf.Lerp(1f, 0.45f, night);
            var all = Actor.All;
            for (int i = 0; i < all.Count; i++)
            {
                var a = all[i];
                if (a == victim || !a.IsAlive || (a.faction != Faction.Villager && a.faction != Faction.Guard)) continue;
                float range = (a.faction == Faction.Guard ? guardSight : villagerSight) * k;
                Vector3 to = seen - a.Eye;
                float d = to.magnitude;
                if (d > range) continue;
                Vector3 flat = new Vector3(to.x, 0f, to.z);
                // Вблизи слышат и оборачиваются; дальше — только если смотрят в ту сторону
                if (d > 5f && Vector3.Angle(a.transform.forward, flat) > 105f) continue;
                if (!Actor.LineOfSight(a.Eye, seen, a.transform, player.transform)) continue;
                AddWitness(a, crime);
            }
        }
        if (PlayerOutlaw) return;
        if (witnesses.Count > before) Notice(witnesses.Count == 1 ? "Someone saw you!" : "Witnesses saw you!");
        else if (!repeat && !victim.IsAlive && witnesses.Count == 0) Notice("No one saw it.");
    }

    static void AddWitness(Actor a, Vector3 crime)
    {
        if (PlayerOutlaw) return;
        for (int i = 0; i < witnesses.Count; i++) if (witnesses[i].who == a) return;
        if (a.faction == Faction.Guard) { ReportCrime(a, "A knight saw you. The knights will hunt you down!"); return; }
        witnesses.Add(new Witness { who = a, reportAt = Time.time + reportDelay * Random.Range(0.8f, 1.2f), crimePos = crime });
        var v = a.GetComponent<Villager>();
        if (v != null) v.WitnessCrime(Actor.Player);
        OnWitnessed?.Invoke(a);
    }

    /// <summary>Свидетели бегут доносить: добежал до рыцаря или прошло время — герой вне закона. Убитый свидетель молчит.</summary>
    internal static void TickWitnesses()
    {
        if (witnesses.Count == 0) return;
        if (PlayerOutlaw) { witnesses.Clear(); return; }
        for (int i = witnesses.Count - 1; i >= 0; i--)
        {
            var w = witnesses[i];
            if (w.who == null || !w.who.IsAlive)
            {
                witnesses.RemoveAt(i);
                if (witnesses.Count == 0) Notice("The witness is silenced.");
                continue;
            }
            bool nearGuard = Actor.Nearest(w.who.transform.position, 7f, x => x.faction == Faction.Guard) != null;
            if (nearGuard || Time.time >= w.reportAt)
            {
                ReportCrime(w.who, "A witness told the knights. They hunt you now!");
                return;
            }
        }
    }

    static void EnsureRunner()
    {
        if (runner != null) return;
        var go = new GameObject("TownLaw");
        go.hideFlags = HideFlags.HideInHierarchy;
        runner = go.AddComponent<TownLawRunner>();
    }

    /// <summary>Преступление стало известно: герой вне закона.</summary>
    public static void ReportCrime(Actor victim, string message = "You struck an innocent. The knights will hunt you down!")
    {
        if (PlayerOutlaw) return;
        PlayerOutlaw = true;
        witnesses.Clear();
        Debug.Log($"[TownLaw] Crime reported by {(victim != null ? victim.name : "someone")}: the player is now an outlaw.");
        OnOutlaw?.Invoke();
        Notice(message);
        // Рыцари сбегаются к месту преступления
        if (victim != null) RaiseFight(victim.transform.position, Actor.Player);
    }

    public static void ReportFight(Vector3 pos, Actor attacker)
    {
        // Не спамим: одна тревога на место раз в 2 с
        if (Time.time - lastFightTime < 2f && (pos - lastFightPos).sqrMagnitude < 15f * 15f) return;
        RaiseFight(pos, attacker);
    }

    static void RaiseFight(Vector3 pos, Actor attacker)
    {
        lastFightTime = Time.time;
        lastFightPos = pos;
        OnFight?.Invoke(pos, attacker);
    }

    public static void Notice(string text) => OnNotice?.Invoke(text);
}


/// <summary>Служебный объект: каждый кадр проверяет свидетелей (TownLaw).</summary>
public class TownLawRunner : MonoBehaviour
{
    void Update() => TownLaw.TickWitnesses();
}
