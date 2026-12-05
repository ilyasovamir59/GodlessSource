using System.Collections;
using UnityEngine;

/// <summary>
/// Сюжетное взаимодействие клавишей E: поговорить с выжившей, осмотреть тело, подобрать письмо.
/// Проигрывает реплики субтитрами, может открыть записку (уходит в журнал, метка — для целей ReadNotes)
/// и засчитать цель задания. Нужен коллайдер (луч из камеры).
/// </summary>
public class StoryTalk : Interactable
{
    [System.Serializable]
    public struct Line
    {
        public string speaker;
        [TextArea] public string text;
        public float seconds;
    }

    public string prompt = "(E) Talk";
    [Tooltip("Only while this quest is active (empty - always)")]
    public string requireActiveQuest = "";
    public bool once = true;
    [Tooltip("Turn this object toward the hero while talking (for people)")]
    public bool facePlayer;
    public Line[] lines = new Line[0];

    [Header("Note (optional)")]
    public string noteTitle = "";
    [TextArea(4, 12)] public string noteText = "";
    public string noteTag = "";
    [Tooltip("Hide this object after the note is taken (a letter on the ground)")]
    public bool hideAfter;

    [Header("Quest")]
    public string startQuest = "";
    public string progressQuest = "";
    public string progressObjective = "";

    bool busy, done;

    public override string Prompt
    {
        get
        {
            if (busy || (done && once)) return "";
            var qm = QuestManager.Instance;
            if (!string.IsNullOrEmpty(requireActiveQuest) && (qm == null || !qm.IsActive(requireActiveQuest))) return "";
            return prompt;
        }
    }

    public override void Interact(PlayerCombat player)
    {
        if (string.IsNullOrEmpty(Prompt) || player == null) return;
        StartCoroutine(Run(player));
    }

    IEnumerator Run(PlayerCombat player)
    {
        busy = true;
        if (facePlayer)
        {
            Vector3 d = player.transform.position - transform.position; d.y = 0f;
            if (d.sqrMagnitude > 0.01f)
            {
                Quaternion from = transform.rotation, to = Quaternion.LookRotation(d);
                for (float t = 0f; t < 1f; t += Time.deltaTime / 0.4f) { transform.rotation = Quaternion.Slerp(from, to, Ease(t)); yield return null; }
                transform.rotation = to;
            }
        }
        var ui = StoryUI.Instance;
        foreach (var l in lines)
        {
            float s = l.seconds > 0f ? l.seconds : Mathf.Clamp(1.2f + l.text.Length * 0.055f, 2f, 7f);
            ui?.ShowSubtitle(l.speaker, l.text, s);
            yield return new WaitForSeconds(s + 0.15f);
        }
        var qm = QuestManager.Instance;
        if (!string.IsNullOrEmpty(noteText))
        {
            qm?.AddNote(noteTitle, noteText, noteTag);
            ui?.OpenNote(noteTitle, noteText);
        }
        if (qm != null)
        {
            if (!string.IsNullOrEmpty(startQuest)) qm.StartQuest(startQuest);
            if (!string.IsNullOrEmpty(progressQuest) && !string.IsNullOrEmpty(progressObjective)) qm.Progress(progressQuest, progressObjective);
        }
        done = true;
        busy = false;
        if (hideAfter) gameObject.SetActive(false);
    }
}
