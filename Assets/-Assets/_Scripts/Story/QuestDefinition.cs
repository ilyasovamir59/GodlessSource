using UnityEngine;

/// <summary>Чем закрывается цель задания.</summary>
public enum ObjectiveKind
{
    /// <summary>Сюжетным событием: StoryTrigger, катсцена, сценарий (QuestManager.Progress).</summary>
    Manual,
    /// <summary>Убить count чудовищ (нежить, звери).</summary>
    KillMonsters,
    /// <summary>Иметь в сумке предмет с id = param.</summary>
    HaveItem,
    /// <summary>Носить предмет с id = param (капюшон).</summary>
    WearItem,
    /// <summary>Держать оружие в слоте Weapon.</summary>
    EquipWeapon,
    /// <summary>Прочитать count записок с меткой param.</summary>
    ReadNotes,
}

[System.Serializable]
public class QuestObjective
{
    public string id = "objective";
    [Tooltip("Text in the journal and on screen (DoodleCry characters only)")]
    public string text = "Do something";
    public ObjectiveKind kind = ObjectiveKind.Manual;
    [Min(1)] public int count = 1;
    [Tooltip("Item id for HaveItem and WearItem, note tag for ReadNotes")]
    public string param = "";
    [Tooltip("Optional objectives do not block the quest")]
    public bool optional;
}

/// <summary>
/// Задание (ассет). Мир открытый, как в «Ведьмаке»: цели можно выполнить в любом порядке и даже до того,
/// как задание выдано (подобрал оружие раньше — цель засчитается сразу). На экране цели открываются по порядку.
/// Создаёт Tools ▸ Story ▸ Build Act I (Assets/-Assets/Story/Quests), можно добавлять свои: Create ▸ Game ▸ Quest.
/// Тексты — английские и только символами шрифта DoodleCry (без / ' % и кавычек).
/// </summary>
[CreateAssetMenu(menuName = "Game/Quest", fileName = "Quest")]
public class QuestDefinition : ScriptableObject
{
    public string id = "quest";
    public string title = "Quest";
    [Tooltip("Main story quest (otherwise a side quest)")]
    public bool main = true;
    [TextArea(3, 8)] public string description = "";
    [TextArea(2, 5)] public string completedText = "";
    public QuestObjective[] objectives = new QuestObjective[0];
    [Tooltip("Quests that start when this one is completed")]
    public string[] nextQuests = new string[0];
    public int rewardCoins;
}
