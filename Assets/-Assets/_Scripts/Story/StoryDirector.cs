using System.Collections;
using UnityEngine;

/// <summary>
/// Режиссёр сюжетной сцены (Акт I). Мир открытый — он только запускает начало и следит за общими условиями:
///   • включает маскировку (PlayerDisguise): жители боятся открытого лица нежити, капюшон помогает;
///   • после пробуждения (WakeUpSequence) выдаёт первое задание и запускает обучение (TutorialDirector):
///     ходьба, кинжал, 4 мертвеца, карты, колода, ещё 4 воина (сами тела на поле не оживают);
///   • засчитывает «покинуть поле боя», когда герой ушёл дальше battlefieldRadius (после обучения).
/// Ставится Tools ▸ Story ▸ Create Act I Scene.
/// </summary>
public class StoryDirector : MonoBehaviour
{
    public string firstQuest = "awakening";
    public Vector3 battlefieldCenter;
    public float battlefieldRadius = 48f;
    public string leaveQuest = "awakening", leaveObjective = "leave";
    public TutorialDirector tutorial;

    PlayerCombat player;
    bool started;

    void Awake() => PlayerDisguise.Active = true;
    void OnDestroy() => PlayerDisguise.Active = false;

    IEnumerator Start()
    {
        player = FindFirstObjectByType<PlayerCombat>();
        if (player == null) yield break;
        var wake = player.GetComponent<WakeUpSequence>();
        yield return null;
        // Ждём, пока герой встанет
        while ((wake != null && wake.IsPlaying) || (player.Controller != null && player.Controller.InCutscene)) yield return null;
        yield return new WaitForSeconds(1f);
        started = true;
        QuestManager.Instance?.StartQuest(firstQuest);
        if (tutorial != null) tutorial.Begin();
    }

    void Update()
    {
        if (!started || player == null) return;
        if (tutorial != null && !tutorial.FieldDone) return;
        var qm = QuestManager.Instance;
        if (qm == null || qm.State(leaveQuest) != QuestState.Active || qm.IsObjectiveDone(leaveQuest, leaveObjective)) return;
        Vector3 d = player.transform.position - battlefieldCenter; d.y = 0f;
        if (d.sqrMagnitude > battlefieldRadius * battlefieldRadius) qm.CompleteObjective(leaveQuest, leaveObjective);
    }
}
