using UnityEngine;
using UnityEngine.Events;

/// <summary>
/// Сюжетная точка: герой вошёл в радиус (или в зону поселения) — выдать задание, засчитать цель, запустить сцену.
/// Мир открытый: срабатывает, даже если задание ещё не выдано (оно выдаётся этим же триггером).
/// Проверка дистанцией (без физических триггеров), раз в 0.2 с.
/// </summary>
public class StoryTrigger : MonoBehaviour
{
    [Header("Where")]
    public float radius = 6f;
    [Tooltip("If set, fires when the hero is inside this settlement instead of the radius")]
    public Settlement zone;

    [Header("When")]
    public bool once = true;
    [Tooltip("Fire only while this quest is active (empty - always)")]
    public string requireActiveQuest = "";
    [Tooltip("Do not fire once this quest is completed (empty - ignore)")]
    public string skipIfCompleted = "";
    [Tooltip("Do not fire during the wake up and cutscenes")]
    public bool waitForControl = true;
    [Tooltip("Seconds the hero must stay inside")]
    public float stayTime;

    [Header("Do")]
    public string startQuest = "";
    public string progressQuest = "";
    public string progressObjective = "";
    public StoryCutscene cutscene;
    public UnityEvent onFire;

    Transform player;
    FirstPersonController fpc;
    float next, inside;
    bool fired, wasIn;

    void Start()
    {
        var pc = FindFirstObjectByType<PlayerCombat>();
        if (pc != null) { player = pc.transform; fpc = pc.Controller; }
    }

    void Update()
    {
        if (fired && once) return;
        if (player == null || Time.time < next) return;
        next = Time.time + 0.2f;
        var qm = QuestManager.Instance;
        if (waitForControl && fpc != null && fpc.InCutscene) return;
        if (!string.IsNullOrEmpty(requireActiveQuest) && (qm == null || !qm.IsActive(requireActiveQuest))) return;
        if (!string.IsNullOrEmpty(skipIfCompleted) && qm != null && qm.State(skipIfCompleted) == QuestState.Completed) return;

        bool isIn = zone != null ? zone.Contains(player.position) : (player.position - transform.position).sqrMagnitude < radius * radius;
        if (!isIn) { inside = 0f; wasIn = false; return; }
        inside += 0.2f;
        if (wasIn || inside < stayTime) return;
        wasIn = true;   // повторный (не once) — только после выхода и нового входа
        Fire();
    }

    public void Fire()
    {
        fired = true;
        var qm = QuestManager.Instance;
        if (qm != null)
        {
            if (!string.IsNullOrEmpty(startQuest)) qm.StartQuest(startQuest);
            if (!string.IsNullOrEmpty(progressQuest) && !string.IsNullOrEmpty(progressObjective)) qm.Progress(progressQuest, progressObjective);
        }
        if (cutscene != null) cutscene.Play();
        onFire?.Invoke();
    }

    void OnDrawGizmosSelected()
    {
        Gizmos.color = new Color(1f, 0.7f, 0.2f, 0.6f);
        if (zone == null) Gizmos.DrawWireSphere(transform.position, radius);
    }
}
