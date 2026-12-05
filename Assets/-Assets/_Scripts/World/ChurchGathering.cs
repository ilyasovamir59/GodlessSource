using System.Collections.Generic;
using UnityEngine;

/// <summary>
/// Собрание культистов в церкви на холме. Бьёт колокол (ChurchBell.OnToll) —
///   • ворота церкви медленно открываются, в притворе уже стоят «братья» из глубины церкви
///     (их больше, чем ходит по миру);
///   • все мирные культисты со всей карты идут к церкви, проходят через ворота и скрываются в глубине
///     (если у модели есть зал — встают по местам лицом к алтарю);
///   • когда собрались все (или вышло время), собрание длится holdTime секунд, затем расходятся;
///   • ворота закрываются, когда разошлись и героя нет рядом; пришедшие из глубины исчезают за ними.
/// Ударить кого-то на собрании — обычная реакция культиста (см. Cultist), собрание при этом распускается.
/// Ставится Tools/World/Setup Cultists (объект ChurchGathering у церкви).
/// </summary>
public class ChurchGathering : MonoBehaviour
{
    public ChurchGate gate;
    [Tooltip("Point outside the gate where cultists line up to enter")]
    public Transform yard;
    public Vector2Int innerCount = new Vector2Int(4, 7);
    public float holdTime = 50f;
    public float maxWait = 210f;
    public float closeDelay = 30f;

    enum Phase { Idle, Gathering, Holding, Dispersing }
    Phase phase = Phase.Idle;
    float phaseUntil;
    readonly List<Vector3> slots = new List<Vector3>();
    readonly List<Cultist> participants = new List<Cultist>();
    readonly List<Cultist> inner = new List<Cultist>();
    Vector3 facing;
    Transform player;

    public static ChurchGathering Instance { get; private set; }
    public bool Active => phase != Phase.Idle;

    void Awake() => Instance = this;

    /// <summary>
    /// Точка «в глубине церкви», откуда выходят культисты (у двери в глубину, в зале или сразу за воротами),
    /// и направление наружу. false — у церкви нет ворот.
    /// </summary>
    public bool InsidePoint(out Vector3 point, out Vector3 outward)
    {
        point = default; outward = Vector3.forward;
        if (gate == null) return false;
        gate.EnsureMeasured();
        if (slots.Count == 0 && porch.Count == 0 && !hasDoor) BuildSlots();
        outward = -gate.Inward;
        if (hasDoor) point = doorPoint;
        else if (slots.Count > 0 && gate.Inward.sqrMagnitude > 0.5f && Vector3.Dot(slots[0] - gate.Center, gate.Inward) > 0f) point = slots[0];
        else point = new Vector3(gate.Center.x, gate.Floor, gate.Center.z) + gate.Inward * 1.2f;
        return true;
    }
    void OnEnable() => ChurchBell.OnToll += Begin;
    void OnDisable() => ChurchBell.OnToll -= Begin;

    void Start()
    {
        var pc = FindFirstObjectByType<PlayerCombat>();
        if (pc != null) player = pc.transform;
        BuildSlots();
    }

    // ---------------- Места ----------------
    // Модель церкви без зала: за воротами неглубокий притвор, дальше глухая стена.
    // В притворе по бокам прохода стоят «братья», а пришедшие проходят до стены и исчезают «в глубине церкви».
    readonly List<Vector3> porch = new List<Vector3>();
    Vector3 doorPoint;
    bool hasDoor;

    void BuildSlots()
    {
        slots.Clear(); porch.Clear(); hasDoor = false;
        if (gate == null) return;
        gate.EnsureMeasured();
        Vector3 c = gate.Center, inward = gate.Inward, across = gate.Across;
        facing = inward;
        float floor = gate.Floor;
        Vector3 entry = new Vector3(c.x, floor + 1.1f, c.z) + inward * 0.4f;

        // Глубина прохода за воротами — до стены
        float depth = 0f;
        if (Physics.Raycast(entry, inward, out RaycastHit wallHit, 30f, ~0, QueryTriggerInteraction.Ignore)) depth = wallHit.distance + 0.4f;
        else depth = 30f;

        if (depth >= 8f)
        {
            // Настоящий зал: ряды мест лицом к алтарю
            for (float d = Mathf.Min(depth - 1.5f, 15f); d >= 4.5f; d -= 1.8f)
                for (float lat = -3.6f; lat <= 3.61f; lat += 1.5f)
                    if (FreeSpot(c + inward * d + across * lat, floor, entry, out Vector3 g)) slots.Add(g);
        }
        else if (depth >= 1.8f)
        {
            // Притвор: «дверь в глубину» у стены по центру, места по бокам прохода
            if (FreeSpot(c + inward * (depth - 0.75f), floor, entry, out Vector3 dp)) { doorPoint = dp; hasDoor = true; }
            float half = gate.Width * 0.5f - 0.45f;
            for (float d = depth - 0.9f; d >= 0.9f; d -= 0.95f)
                for (int side = -1; side <= 1; side += 2)
                    for (float lat = half; lat >= 0.95f; lat -= 0.9f)
                        if (FreeSpot(c + inward * d + across * side * lat, floor, entry, out Vector3 g)) porch.Add(g);
        }

        // Нет ни зала, ни притвора — собираются перед воротами
        if (slots.Count < 3 && !hasDoor)
        {
            slots.Clear();
            if (yard != null)
                for (int row = 0; row < 3; row++)
                    for (int col = -2; col <= 2; col++)
                        if (Settlement.GroundAt(yard.position - inward * (2f + row * 1.6f) + across * col * 1.4f, out Vector3 g)) slots.Add(g);
        }
        Debug.Log($"[Church] Behind the gate {depth:F1} m. Hall places {slots.Count}, porch places {porch.Count}, door into the church {(hasDoor ? "yes" : "no")}.");
    }

    static bool FreeSpot(Vector3 p, float floor, Vector3 entry, out Vector3 g)
    {
        g = p;
        p.y = floor + 2.6f;
        if (!Physics.Raycast(p, Vector3.down, out RaycastHit hit, 5f, ~0, QueryTriggerInteraction.Ignore)) return false;
        if (Mathf.Abs(hit.point.y - floor) > 1.6f) return false;
        g = hit.point;
        if (Physics.CheckCapsule(g + Vector3.up * 0.5f, g + Vector3.up * 1.6f, 0.3f, ~0, QueryTriggerInteraction.Ignore)) return false;
        return !Physics.Linecast(entry, g + Vector3.up * 1.1f, ~0, QueryTriggerInteraction.Ignore);
    }

    // ---------------- Ход собрания ----------------
    void Begin()
    {
        if (phase != Phase.Idle || gate == null || (slots.Count == 0 && !hasDoor)) return;
        var pop = FindFirstObjectByType<WorldPopulation>();
        participants.Clear();
        inner.Clear();
        Vector3 yardPos = yard != null ? yard.position : gate.Center - gate.Inward * 3f;
        // «Братья» из глубины церкви: в притворе по бокам прохода (или в дальних рядах зала)
        var visible = hasDoor ? porch : slots;
        int s = 0;
        int n = Mathf.Min(Random.Range(innerCount.x, innerCount.y + 1), hasDoor ? visible.Count : Mathf.Max(0, visible.Count - Cultist.All.Count));
        if (pop != null && pop.cultistPrefab != null)
        {
            for (int i = 0; i < n && s < visible.Count; i++, s++)
            {
                var go = Instantiate(pop.cultistPrefab, visible[s], Quaternion.LookRotation(facing));
                go.name = "Cultist (gathering)";
                go.SetActive(true);
                var c = go.GetComponent<Cultist>();
                if (c == null) { Destroy(go); continue; }
                c.transient = true;
                c.PlaceAtSlot(visible[s], facing);
                inner.Add(c);
            }
        }
        // Все мирные со всей карты — к церкви: через ворота в глубину (исчезают) или на свои места в зале
        foreach (var c in Cultist.All.ToArray())
        {
            if (c == null || c.IsDead || c.IsHostile || c.transient) continue;
            if (hasDoor) c.Gather(yardPos, doorPoint, facing, true);
            else if (s < slots.Count) c.Gather(yardPos, slots[s++], facing, false);
            else continue;
            participants.Add(c);
        }
        gate.Open();
        phase = Phase.Gathering;
        phaseUntil = Time.time + maxWait;
        Debug.Log($"[Church] The bell calls a gathering: {inner.Count} inside, {participants.Count} coming.");
    }

    void Update()
    {
        switch (phase)
        {
            case Phase.Gathering:
            {
                bool all = true, trouble = false;
                foreach (var c in participants)
                {
                    if (c == null || c.IsDead) continue;
                    if (c.IsHostile) trouble = true;
                    else if (!c.IsGathered) all = false;
                }
                foreach (var c in inner) if (c != null && c.IsHostile) trouble = true;
                if (trouble) { Disperse(); break; }
                if (all || Time.time >= phaseUntil) { phase = Phase.Holding; phaseUntil = Time.time + holdTime; }
                break;
            }
            case Phase.Holding:
            {
                bool trouble = false;
                foreach (var c in participants) if (c != null && c.IsHostile) trouble = true;
                foreach (var c in inner) if (c != null && c.IsHostile) trouble = true;
                if (trouble || Time.time >= phaseUntil) Disperse();
                break;
            }
            case Phase.Dispersing:
                if (Time.time < phaseUntil) break;
                // Закрываются, когда героя нет рядом и никто не стоит в проходе
                if (player != null && (player.position - gate.Center).sqrMagnitude < 25f * 25f) break;
                foreach (var c in Cultist.All)
                    if (c != null && !c.IsDead && !c.transient && (c.transform.position - gate.Center).sqrMagnitude < 5f * 5f) { phaseUntil = Time.time + 3f; return; }
                // Братья из глубины уходят за ворота (исчезают)
                foreach (var c in inner) if (c != null && !c.IsDead && !c.IsHostile) Destroy(c.gameObject);
                inner.Clear();
                participants.Clear();
                gate.Close();
                phase = Phase.Idle;
                Debug.Log("[Church] The gathering is over, the gate is closed.");
                break;
        }
    }

    void Disperse()
    {
        foreach (var c in participants) if (c != null && !c.IsDead) c.Dismiss();
        phase = Phase.Dispersing;
        phaseUntil = Time.time + closeDelay;
    }

    /// <summary>Отладка/сценарий: начать собрание без колокола.</summary>
    public void BeginNow() => Begin();
}
