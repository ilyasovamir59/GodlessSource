using System.Collections.Generic;
using UnityEngine;

public enum QuestState { NotStarted, Active, Completed }

/// <summary>
/// Журнал заданий и записок. Открытый мир: задания выдаются сюжетными триггерами (StoryTrigger) или по цепочке
/// (nextQuests), а их цели засчитываются в любом порядке — даже до выдачи задания.
///   • KillMonsters — по убийствам героя (PlayerCombat.OnKill), HaveItem/WearItem/EquipWeapon — по сумке,
///     ReadNotes — по прочитанным запискам, Manual — сюжетом (Progress / CompleteObjective).
///   • Все обязательные цели выполнены — задание закрыто, награда монетами, стартуют следующие.
/// Показывает всё QuestUI. Ставится Tools ▸ Story ▸ Build Act I.
/// </summary>
public class QuestManager : MonoBehaviour
{
    public static QuestManager Instance { get; private set; }

    public QuestDefinition[] quests = new QuestDefinition[0];

    public class Note
    {
        public string title, text, tag;
    }

    class Run
    {
        public QuestDefinition def;
        public QuestState state;
        public int[] progress;
        public float order;
    }

    readonly Dictionary<string, Run> runs = new Dictionary<string, Run>();
    readonly List<Note> notes = new List<Note>();
    readonly Dictionary<string, int> notesByTag = new Dictionary<string, int>();
    int totalKills;
    PlayerCombat player;
    float orderCounter;

    /// <summary>(задание, сообщение) — «New quest», «Quest updated», «Quest completed».</summary>
    public event System.Action<QuestDefinition, string> OnQuestEvent;
    public event System.Action OnChanged;
    public event System.Action<Note> OnNoteAdded;

    public IReadOnlyList<Note> Notes => notes;

    void Awake()
    {
        Instance = this;
        foreach (var q in quests)
            if (q != null && !runs.ContainsKey(q.id))
                runs[q.id] = new Run { def = q, state = QuestState.NotStarted, progress = new int[q.objectives.Length] };
    }

    void OnDestroy() { if (Instance == this) Instance = null; }

    void Start()
    {
        player = FindFirstObjectByType<PlayerCombat>();
        if (player != null)
        {
            player.OnKill += OnKill;
            if (player.Inventory != null)
            {
                player.Inventory.OnChanged += EvaluateAll;
                player.Inventory.OnEquipmentChanged += EvaluateAll;
            }
        }
    }

    // ---------------- Запросы ----------------
    public QuestState State(string id) => runs.TryGetValue(id, out var r) ? r.state : QuestState.NotStarted;
    public bool IsActive(string id) => State(id) == QuestState.Active;
    public QuestDefinition Get(string id) => runs.TryGetValue(id, out var r) ? r.def : null;

    public bool IsObjectiveDone(string questId, string objectiveId)
    {
        if (!runs.TryGetValue(questId, out var r)) return false;
        int i = IndexOf(r.def, objectiveId);
        return i >= 0 && r.progress[i] >= r.def.objectives[i].count;
    }

    public int ObjectiveProgress(string questId, int index) => runs.TryGetValue(questId, out var r) && index < r.progress.Length ? r.progress[index] : 0;

    /// <summary>Задания для журнала: сначала активные (новые выше), потом выполненные.</summary>
    public List<QuestDefinition> Listed(QuestState state)
    {
        var list = new List<Run>();
        foreach (var r in runs.Values) if (r.state == state) list.Add(r);
        list.Sort((a, b) => b.order.CompareTo(a.order));
        var res = new List<QuestDefinition>();
        foreach (var r in list) res.Add(r.def);
        return res;
    }

    /// <summary>Задание на экране: последнее активное основное, иначе последнее активное.</summary>
    public QuestDefinition Tracked
    {
        get
        {
            Run best = null;
            foreach (var r in runs.Values)
            {
                if (r.state != QuestState.Active) continue;
                if (best == null || (r.def.main && !best.def.main) || (r.def.main == best.def.main && r.order > best.order)) best = r;
            }
            return best?.def;
        }
    }

    /// <summary>Видимые цели: выполненные и первая невыполненная обязательная (с необязательными до неё).</summary>
    public List<int> VisibleObjectives(QuestDefinition q)
    {
        var res = new List<int>();
        if (q == null || !runs.TryGetValue(q.id, out var r)) return res;
        for (int i = 0; i < q.objectives.Length; i++)
        {
            res.Add(i);
            bool done = r.progress[i] >= q.objectives[i].count;
            if (!done && !q.objectives[i].optional && r.state == QuestState.Active) break;
        }
        return res;
    }

    // ---------------- Изменения ----------------
    public void StartQuest(string id)
    {
        if (!runs.TryGetValue(id, out var r)) { Debug.LogWarning("[Quest] No quest " + id); return; }
        if (r.state != QuestState.NotStarted) return;
        r.state = QuestState.Active;
        r.order = ++orderCounter;
        Debug.Log($"[Quest] Started: {r.def.title}");
        OnQuestEvent?.Invoke(r.def, "New quest");
        Evaluate(r, false);
        if (r.state == QuestState.Active) OnChanged?.Invoke();
    }

    /// <summary>Засчитать цель (Manual). Задание стартует, если ещё не выдано.</summary>
    public void Progress(string questId, string objectiveId, int amount = 1)
    {
        if (!runs.TryGetValue(questId, out var r)) { Debug.LogWarning("[Quest] No quest " + questId); return; }
        int i = IndexOf(r.def, objectiveId);
        if (i < 0) { Debug.LogWarning($"[Quest] No objective {objectiveId} in {questId}"); return; }
        if (r.state == QuestState.Completed) return;
        var o = r.def.objectives[i];
        if (r.progress[i] >= o.count) return;
        r.progress[i] = Mathf.Min(o.count, r.progress[i] + amount);
        if (r.state == QuestState.NotStarted) { StartQuest(questId); return; }
        AfterProgress(r, i);
    }

    public void CompleteObjective(string questId, string objectiveId) => Progress(questId, objectiveId, 1000);

    /// <summary>Записка прочитана: в журнал, засчитывается целям ReadNotes с её меткой.</summary>
    public void AddNote(string title, string text, string tag)
    {
        foreach (var n in notes) if (n.title == title) return;
        var note = new Note { title = title, text = text, tag = tag };
        notes.Add(note);
        if (!string.IsNullOrEmpty(tag)) notesByTag[tag] = (notesByTag.TryGetValue(tag, out int c) ? c : 0) + 1;
        OnNoteAdded?.Invoke(note);
        EvaluateAll();
        OnChanged?.Invoke();
    }

    void OnKill(Health target)
    {
        if (target == null) return;
        var enemy = target.GetComponent<SimpleMeleeEnemy>();
        if (enemy == null || enemy.faction != Faction.Monster) return;
        totalKills++;
        // Убийства засчитываются только выданным заданиям (иначе «убить двоих» закрылось бы задолго до выдачи)
        foreach (var r in runs.Values)
        {
            if (r.state != QuestState.Active) continue;
            for (int i = 0; i < r.def.objectives.Length; i++)
            {
                var o = r.def.objectives[i];
                if (o.kind != ObjectiveKind.KillMonsters || r.progress[i] >= o.count) continue;
                r.progress[i]++;
                AfterProgress(r, i);
            }
        }
    }

    bool PreviousDone(Run r, int index)
    {
        for (int i = 0; i < index; i++)
            if (!r.def.objectives[i].optional && r.progress[i] < r.def.objectives[i].count) return false;
        return true;
    }

    void EvaluateAll()
    {
        foreach (var r in new List<Run>(runs.Values)) if (r.state == QuestState.Active) Evaluate(r, true);
    }

    /// <summary>Цели по состоянию мира (сумка, записки).</summary>
    void Evaluate(Run r, bool notify)
    {
        var inv = player != null ? player.Inventory : null;
        bool changed = false;
        for (int i = 0; i < r.def.objectives.Length; i++)
        {
            var o = r.def.objectives[i];
            if (r.progress[i] >= o.count) continue;
            int have = 0;
            switch (o.kind)
            {
                case ObjectiveKind.HaveItem: have = inv != null ? CountItem(inv, o.param) : 0; break;
                case ObjectiveKind.WearItem: have = inv != null && inv.Worn != null && inv.Worn.id == o.param ? 1 : 0; break;
                case ObjectiveKind.EquipWeapon: have = inv != null && inv.Weapon != null ? 1 : 0; break;
                case ObjectiveKind.ReadNotes: have = notesByTag.TryGetValue(o.param, out int c) ? c : 0; break;
                default: continue;
            }
            if (have > r.progress[i]) { r.progress[i] = Mathf.Min(o.count, have); changed = true; }
        }
        if (changed || !notify) CheckComplete(r, notify && changed);
    }

    static int CountItem(PlayerInventory inv, string id)
    {
        int n = 0;
        foreach (var s in inv.slots) if (s.item != null && s.item.id == id) n += s.count;
        return n;
    }

    void AfterProgress(Run r, int index)
    {
        if (r.state != QuestState.Active) return;
        CheckComplete(r, true);
    }

    void CheckComplete(Run r, bool announce)
    {
        if (r.state != QuestState.Active) return;
        for (int i = 0; i < r.def.objectives.Length; i++)
            if (!r.def.objectives[i].optional && r.progress[i] < r.def.objectives[i].count)
            {
                if (announce) { OnQuestEvent?.Invoke(r.def, "Quest updated"); OnChanged?.Invoke(); }
                return;
            }
        r.state = QuestState.Completed;
        r.order = ++orderCounter;
        Debug.Log($"[Quest] Completed: {r.def.title}");
        if (r.def.rewardCoins > 0 && player != null && player.Inventory != null) player.Inventory.AddCoins(r.def.rewardCoins);
        OnQuestEvent?.Invoke(r.def, "Quest completed");
        OnChanged?.Invoke();
        foreach (var next in r.def.nextQuests) if (!string.IsNullOrEmpty(next)) StartQuest(next);
    }

    static int IndexOf(QuestDefinition q, string objectiveId)
    {
        for (int i = 0; i < q.objectives.Length; i++) if (q.objectives[i].id == objectiveId) return i;
        return -1;
    }
}
