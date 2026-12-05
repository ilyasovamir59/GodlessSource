using System.Collections.Generic;
using UnityEngine;

/// <summary>Сторона живого существа в мире (кто кому враг).</summary>
public enum Faction { Player, Monster, Villager, Guard, Cultist }

/// <summary>
/// Любое живое существо мира: игрок, монстр, селянин, рыцарь.
/// Общий реестр — чтобы ИИ находил цели и угрозы без поиска по сцене.
/// Удар игрока по селянину или рыцарю — преступление, если его видели (TownLaw).
/// </summary>
[DisallowMultipleComponent]
public class Actor : MonoBehaviour
{
    public Faction faction = Faction.Villager;
    [Tooltip("Eye height above the feet")]
    public float eyeHeight = 1.6f;

    public static readonly List<Actor> All = new List<Actor>();

    public Health Health { get; private set; }
    public bool IsAlive => Health != null && !Health.IsDead && isActiveAndEnabled;
    public Vector3 Feet => transform.position;
    public Vector3 Eye => transform.position + Vector3.up * eyeHeight;
    public Vector3 Chest => transform.position + Vector3.up * eyeHeight * 0.8f;

    /// <summary>Кого сейчас атакует (для монстров/рыцарей) — союзники видят, кого защищать.</summary>
    [System.NonSerialized] public Actor currentTarget;
    /// <summary>Время последнего полученного урона.</summary>
    public float LastHurtTime { get; private set; } = -999f;
    public Actor LastAttacker { get; private set; }

    PlayerCombat player;

    void Awake()
    {
        Health = GetComponent<Health>();
        player = GetComponent<PlayerCombat>();
    }

    void OnEnable()
    {
        if (!All.Contains(this)) All.Add(this);
        if (Health != null) Health.OnDamaged += HandleDamaged;
    }

    void OnDisable()
    {
        All.Remove(this);
        if (Health != null) Health.OnDamaged -= HandleDamaged;
    }

    void HandleDamaged(DamageInfo info, DamageResult r)
    {
        if (r.ignored) return;
        LastHurtTime = Time.time;
        LastAttacker = info.source != null ? info.source.GetComponentInParent<Actor>() : null;
        // Игрок ударил мирного или стражу — преступление, если есть свидетели
        if (info.sourceTeam == Team.Player && (faction == Faction.Villager || faction == Faction.Guard))
            TownLaw.ReportAssault(this);
        // Нападение монстра — зовём рыцарей
        if (LastAttacker != null && LastAttacker.faction == Faction.Monster)
            TownLaw.ReportFight(transform.position, LastAttacker);
    }

    /// <summary>Игрок — цель только с оружием в руках (для монстров).</summary>
    public bool IsArmedPlayer => player != null && player.InCombat;
    public bool IsPlayer => faction == Faction.Player;

    /// <summary>Враждебны ли две стороны (с учётом «вне закона»).</summary>
    public static bool Hostile(Faction a, Faction b)
    {
        if (a == b) return false;
        // Культистов не трогают ни монстры, ни рыцари (с игроком они разбираются сами — см. Cultist)
        if (a == Faction.Cultist || b == Faction.Cultist) return false;
        if (a == Faction.Monster || b == Faction.Monster) return true;
        if ((a == Faction.Guard && b == Faction.Player) || (a == Faction.Player && b == Faction.Guard)) return TownLaw.PlayerOutlaw;
        return false;
    }

    public bool HostileTo(Actor other) => other != null && Hostile(faction, other.faction);

    /// <summary>Ближайший живой актёр подходящей стороны в радиусе.</summary>
    public static Actor Nearest(Vector3 pos, float radius, System.Predicate<Actor> filter, Actor exclude = null)
    {
        Actor best = null; float bestD = radius * radius;
        for (int i = 0; i < All.Count; i++)
        {
            var a = All[i];
            if (a == exclude || !a.IsAlive || !filter(a)) continue;
            float d = (a.transform.position - pos).sqrMagnitude;
            if (d < bestD) { bestD = d; best = a; }
        }
        return best;
    }

    public static Actor Player
    {
        get
        {
            for (int i = 0; i < All.Count; i++) if (All[i].faction == Faction.Player) return All[i];
            return null;
        }
    }

    /// <summary>Есть ли прямая видимость между двумя точками (игнорируя самих участников).</summary>
    public static bool LineOfSight(Vector3 from, Vector3 to, Transform self, Transform target)
    {
        Vector3 d = to - from;
        float dist = d.magnitude;
        if (dist < 0.01f) return true;
        int n = Physics.RaycastNonAlloc(from, d / dist, losHits, dist, ~0, QueryTriggerInteraction.Ignore);
        for (int i = 0; i < n; i++)
        {
            var t = losHits[i].collider.transform;
            if (self != null && t.IsChildOf(self)) continue;
            if (target != null && t.IsChildOf(target)) continue;
            if (t.GetComponentInParent<Actor>() != null) continue; // другие существа не загораживают
            return false;
        }
        return true;
    }

    static readonly RaycastHit[] losHits = new RaycastHit[12];
}
