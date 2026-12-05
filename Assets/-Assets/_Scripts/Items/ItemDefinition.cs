using UnityEngine;

public enum ItemCategory { Food, Herb, Valuable, Misc, Weapon, Tool, Clothing, Note }

/// <summary>
/// Описание предмета (ассет). Плоды, травы, трофеи — всё, что лежит в инвентаре.
/// Ассеты создаёт Tools ▸ World ▸ Setup Foraging (Assets/-Assets/Items), можно добавлять свои: Create ▸ Game ▸ Item.
/// Тексты — английские и только символами шрифта DoodleCry (без / ' %).
/// </summary>
[CreateAssetMenu(menuName = "Game/Item", fileName = "Item")]
public class ItemDefinition : ScriptableObject
{
    public string id = "item";
    public string displayName = "Item";
    [TextArea(2, 5)] public string description = "";
    public ItemCategory category = ItemCategory.Misc;
    [Tooltip("Optional icon; without it a colored token is drawn")]
    public Texture2D icon;
    public Color color = new Color(0.7f, 0.6f, 0.45f);

    [Header("Economy")]
    [Tooltip("Coins a merchant pays for one")]
    public int sellPrice = 1;
    public int maxStack = 20;

    [Header("Use (eat)")]
    public float healAmount;
    public float staminaAmount;

    [Header("Equipment")]
    [Tooltip("Weapon: prefab with MeleeWeapon, equipped into the weapon slot (right hand, Q)")]
    public MeleeWeapon weaponPrefab;
    [Tooltip("Tool (lantern...): model held in front of the player when chosen in the inventory")]
    public GameObject heldPrefab;
    [Tooltip("Clothing that hides the face (hood): people fear the hero less")]
    public bool hidesFace;

    public bool Usable => healAmount > 0f || staminaAmount > 0f;
    public bool IsWeapon => category == ItemCategory.Weapon;
    public bool Holdable => category == ItemCategory.Tool && heldPrefab != null;
    public bool Wearable => category == ItemCategory.Clothing;

    public string CategoryName
    {
        get
        {
            switch (category)
            {
                case ItemCategory.Food: return "Food";
                case ItemCategory.Herb: return "Herb";
                case ItemCategory.Valuable: return "Valuable";
                case ItemCategory.Weapon: return "Weapon";
                case ItemCategory.Tool: return "Tool";
                case ItemCategory.Clothing: return "Clothing";
                case ItemCategory.Note: return "Note";
                default: return "Misc";
            }
        }
    }
}
