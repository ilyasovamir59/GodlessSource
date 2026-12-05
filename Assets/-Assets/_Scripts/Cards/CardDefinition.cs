using System.Collections.Generic;
using UnityEngine;

public enum CardType { Attack, Defense, Junk, Curse }

[System.Flags]
public enum CardKeywords
{
    None = 0,
    Exhaust = 1 << 0,     // после розыгрыша изгоняется до конца боя
    Unplayable = 1 << 1,  // нельзя разыграть
    Ethereal = 1 << 2,    // при смене руки изгоняется, а не уходит в сброс
    Sticky = 1 << 3,      // не уходит из руки при смене руки (только розыгрышем)
}

/// <summary>Как показывать число в описании: урон и блок учитывают модификаторы.</summary>
public enum CardValueKind { Plain, Damage, Block, Percent, Seconds }

/// <summary>Именованное число карты. Описание ссылается на него как {key}.</summary>
[System.Serializable]
public struct CardValue
{
    public string key;
    public CardValueKind kind;
    public float baseValue;
    public float upgradedValue;

    public CardValue(string key, float baseValue, float upgradedValue, CardValueKind kind = CardValueKind.Plain)
    {
        this.key = key; this.baseValue = baseValue; this.upgradedValue = upgradedValue; this.kind = kind;
    }
}

/// <summary>Какой анимацией рук сопровождается розыгрыш.</summary>
public enum CardCastStyle { LeftHandPush, Quick }

/// <summary>
/// Данные карты (ассет). Арт хранится без текста — название, стоимость и описание
/// рисуются поверх программно, поэтому ковка и модификаторы обновляют цифры сами.
///
/// Числа — в списке values (база/улучшение), эффекты читают их по ключу.
/// Ковка = выбор upgradedValue, upgradedCost и эффектов с условием OnlyUpgraded.
/// </summary>
[CreateAssetMenu(menuName = "Cards/Card Definition", fileName = "Card_")]
public class CardDefinition : ScriptableObject
{
    [Header("Main")]
    public string id;
    public string displayName = "New Card";
    public CardType type = CardType.Attack;
    public CardKeywords keywords;
    [Tooltip("Art without text. Text is drawn over it in the hand; the 3D animation shows the clean art.")]
    public Texture2D art;
    [Tooltip("New template: the name, frame and icons are drawn on the art (fist left, shield right). The name text is hidden and unused icons are crossed out")]
    public bool titledArt;
    [Tooltip("Cross drawn over an unused icon (titled art only)")]
    public Texture2D crossMark;

    [Header("Cost (Ember)")]
    public int cost = 1;
    [Tooltip("-1 = unchanged when forged")]
    public int upgradedCost = -1;

    [Header("Text")]
    [TextArea(2, 5)]
    [Tooltip("Keys in braces are filled from values: {damage}, {block}...")]
    public string description;
    [TextArea(2, 5)]
    [Tooltip("Empty = use the normal description")]
    public string upgradedDescription;

    [Header("Values")]
    public List<CardValue> values = new List<CardValue>();

    [Header("Effects")]
    [SerializeReference] public List<CardEffect> effects = new List<CardEffect>();

    [Header("Forging and casting")]
    public bool canUpgrade = true;
    public CardCastStyle castStyle = CardCastStyle.LeftHandPush;
    [Tooltip("Seconds after the animation starts when effects fire")]
    public float releaseDelay = 0.28f;

    public bool Has(CardKeywords k) => (keywords & k) != 0;

    public bool TryGetValue(string key, out CardValue value)
    {
        for (int i = 0; i < values.Count; i++)
            if (values[i].key == key) { value = values[i]; return true; }
        value = default;
        return false;
    }

    void OnValidate()
    {
        if (string.IsNullOrEmpty(id)) id = name;
    }
}
