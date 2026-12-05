using UnityEngine;

/// <summary>
/// Тело павшего на поле боя: E — обыскать. Находится записка (открывается для чтения и уходит в журнал),
/// иногда монеты. Записки с меткой noteTag засчитываются заданию «Letters of the Fallen».
/// Тела не оживают — это просто мёртвые.
/// </summary>
public class BodySearch : Interactable
{
    public string noteTitle = "A letter";
    [TextArea(4, 12)] public string noteText = "";
    public string noteTag = "fallen";
    [Tooltip("Quest started by the first letter found")]
    public string startQuest = "letters_of_the_fallen";
    public int coins;

    bool searched;

    public override string Prompt => searched ? "" : "(E) Search the body";

    public override void Interact(PlayerCombat player)
    {
        if (searched || player == null) return;
        searched = true;
        if (Sfx.Has(SoundKeys.ChestOpen)) Sfx.Play(SoundKeys.ChestOpen, transform.position, 0.35f, 0.8f, 1f, 8f);
        if (coins > 0 && player.Inventory != null) player.Inventory.AddCoins(coins);
        var qm = QuestManager.Instance;
        if (qm != null && !string.IsNullOrEmpty(startQuest)) qm.StartQuest(startQuest);
        if (!string.IsNullOrEmpty(noteText))
        {
            qm?.AddNote(noteTitle, noteText, noteTag);
            StoryUI.Instance?.OpenNote(noteTitle, noteText + (coins > 0 ? $"\n\n(+{coins} coins)" : ""));
        }
        else if (coins > 0) TownLaw.Notice($"+{coins} coins");
    }
}
