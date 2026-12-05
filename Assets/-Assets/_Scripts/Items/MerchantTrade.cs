using UnityEngine;

/// <summary>
/// Торговля с продавцом: E — открыть окно продажи (InventoryUI в режиме торговли).
/// Продавец платит sellPrice предмета × priceMultiplier. Вешается на продавцов при появлении (WorldPopulation).
/// Не торгует, если убегает, мёртв или игрок вне закона.
/// </summary>
[RequireComponent(typeof(Villager))]
public class MerchantTrade : Interactable
{
    [Tooltip("Multiplier on item prices for this merchant")]
    public float priceMultiplier = 1f;
    public string merchantName = "Merchant";
    [Tooltip("Cards this merchant sells (bought once each). Empty - sells no cards")]
    public System.Collections.Generic.List<CardDefinition> cardsForSale = new System.Collections.Generic.List<CardDefinition>();
    public int cardBasePrice = 18, cardPricePerCost = 8;
    [Tooltip("Goods this merchant sells (rare weapons...). Buy price = sell price x buyMarkup")]
    public System.Collections.Generic.List<ItemDefinition> itemsForSale = new System.Collections.Generic.List<ItemDefinition>();
    public float buyMarkup = 2.5f;

    Villager villager;

    void Awake()
    {
        villager = GetComponent<Villager>();
        maxDistance = 3.2f;
    }

    public bool Available => villager != null && !villager.IsDead && !villager.IsFleeing && !TownLaw.PlayerOutlaw;

    public override string Prompt => Available ? "(E) Trade" : "";

    public int PriceOf(ItemDefinition item) => item == null ? 0 : Mathf.Max(1, Mathf.RoundToInt(item.sellPrice * priceMultiplier));

    public override void Interact(PlayerCombat player)
    {
        if (!Available) return;
        var ui = InventoryUI.Instance;
        if (ui != null) ui.OpenTrade(this);
        GetComponent<NpcVoice>()?.GreetNow();
    }

    public bool SellsCards => (cardsForSale != null && cardsForSale.Count > 0) || SellsItems;
    public bool SellsItems => itemsForSale != null && itemsForSale.Count > 0;

    public int BuyPrice(ItemDefinition item) => item == null ? 0 : Mathf.Max(1, Mathf.RoundToInt(item.sellPrice * buyMarkup * priceMultiplier));

    /// <summary>Купить предмет у продавца: монеты из сумки, предмет — в сумку (уходит с прилавка).</summary>
    public bool BuyItem(PlayerCombat player, ItemDefinition item)
    {
        if (player == null || item == null || !Available || !itemsForSale.Contains(item)) return false;
        var inv = player.Inventory;
        int price = BuyPrice(item);
        if (inv == null || inv.coins < price) return false;
        if (inv.Add(item, 1, false) <= 0) { TownLaw.Notice("The bag is full"); return false; }
        inv.AddCoins(-price);
        itemsForSale.Remove(item);
        TownLaw.Notice(item.IsWeapon ? $"+ {item.displayName} - equip it in the bag (I)" : "+ " + item.displayName);
        return true;
    }

    public int CardPrice(CardDefinition card) => card == null ? 0
        : Mathf.Max(1, Mathf.RoundToInt((cardBasePrice + cardPricePerCost * Mathf.Max(0, card.cost)) * priceMultiplier));

    /// <summary>Купить карту: монеты из сумки, карта — в колоду героя. false — не хватает монет или карты нет.</summary>
    public bool BuyCard(PlayerCombat player, CardDefinition card)
    {
        if (player == null || card == null || !Available || !cardsForSale.Contains(card)) return false;
        var inv = player.Inventory;
        var cards = player.GetComponent<CardCombatController>();
        int price = CardPrice(card);
        if (inv == null || cards == null || inv.coins < price) return false;
        inv.AddCoins(-price);
        cards.AddCard(card);
        cardsForSale.Remove(card);
        TownLaw.Notice("+ " + card.displayName);
        return true;
    }

    /// <summary>Продать count штук. Возвращает выручку.</summary>
    public int Sell(PlayerInventory inv, ItemDefinition item, int count)
    {
        if (inv == null || item == null || !Available) return 0;
        int sold = inv.Remove(item, count);
        int coins = sold * PriceOf(item);
        inv.AddCoins(coins);
        return coins;
    }
}
