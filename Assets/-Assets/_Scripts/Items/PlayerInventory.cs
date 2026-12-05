using System.Collections.Generic;
using UnityEngine;

/// <summary>
/// Инвентарь игрока: ячейки со стопками предметов, кошель монет и снаряжение:
///   • Weapon — оружие (правая рука, достаётся на Q). Подобранный кинжал встаёт сюда сам;
///   • Held — предмет «в руках» (фонарь): лежит в ячейке, но сейчас в руках. Достал оружие — убран обратно.
/// Окно — InventoryUI (I), торговля — MerchantTrade.
/// </summary>
[DisallowMultipleComponent]
public class PlayerInventory : MonoBehaviour
{
    [System.Serializable]
    public class Stack
    {
        public ItemDefinition item;
        public int count;
    }

    public int slotCount = 24;
    public int coins;
    [Tooltip("Items the player starts with")]
    public List<Stack> startingItems = new List<Stack>();

    public readonly List<Stack> slots = new List<Stack>();

    public event System.Action OnChanged;
    /// <summary>Сменилось оружие или предмет в руках.</summary>
    public event System.Action OnEquipmentChanged;

    /// <summary>Оружие в слоте оружия (не занимает ячейку).</summary>
    public ItemDefinition Weapon { get; private set; }
    /// <summary>Что сейчас в руках (фонарь); null — руки свободны.</summary>
    public ItemDefinition Held { get; private set; }

    /// <summary>Что надето (капюшон); null — ничего. Предмет остаётся в сумке.</summary>
    public ItemDefinition Worn { get; private set; }

    /// <summary>Надеть (null — снять). Только одежду из сумки.</summary>
    public void SetWorn(ItemDefinition item)
    {
        if (item != null && (!item.Wearable || Count(item) <= 0)) return;
        if (Worn == item) return;
        Worn = item;
        OnEquipmentChanged?.Invoke();
        OnChanged?.Invoke();
    }

    public void SetWeapon(ItemDefinition item)
    {
        if (Weapon == item) return;
        Weapon = item;
        OnEquipmentChanged?.Invoke();
        OnChanged?.Invoke();
    }

    /// <summary>Взять в руки (null — убрать в сумку). Только то, что есть в сумке.</summary>
    public void SetHeld(ItemDefinition item)
    {
        if (item != null && (!item.Holdable || Count(item) <= 0)) return;
        if (Held == item) return;
        Held = item;
        OnEquipmentChanged?.Invoke();
        OnChanged?.Invoke();
    }
    /// <summary>Подобрано (предмет, сколько) — для всплывающего сообщения.</summary>
    public event System.Action<ItemDefinition, int> OnItemAdded;
    /// <summary>Предмет использован (съеден, выпит).</summary>
    public event System.Action<ItemDefinition> OnItemUsed;

    void Awake()
    {
        foreach (var s in startingItems) if (s != null && s.item != null) Add(s.item, s.count, false);
    }

    public int Count(ItemDefinition item)
    {
        int n = 0;
        foreach (var s in slots) if (s.item == item) n += s.count;
        return n;
    }

    /// <summary>Сколько ещё влезет.</summary>
    public int SpaceFor(ItemDefinition item)
    {
        if (item == null) return 0;
        int stack = Mathf.Max(1, item.maxStack), space = 0;
        foreach (var s in slots) if (s.item == item) space += stack - s.count;
        space += (slotCount - slots.Count) * stack;
        return space;
    }

    /// <summary>Положить. Возвращает, сколько поместилось.</summary>
    public int Add(ItemDefinition item, int amount, bool notify = true)
    {
        if (item == null || amount <= 0) return 0;
        int stack = Mathf.Max(1, item.maxStack), left = amount;
        foreach (var s in slots)
        {
            if (left <= 0) break;
            if (s.item != item || s.count >= stack) continue;
            int put = Mathf.Min(left, stack - s.count);
            s.count += put; left -= put;
        }
        while (left > 0 && slots.Count < slotCount)
        {
            int put = Mathf.Min(left, stack);
            slots.Add(new Stack { item = item, count = put });
            left -= put;
        }
        int added = amount - left;
        if (added > 0)
        {
            OnChanged?.Invoke();
            if (notify) OnItemAdded?.Invoke(item, added);
        }
        return added;
    }

    /// <summary>Убрать. Возвращает, сколько убрано.</summary>
    public int Remove(ItemDefinition item, int amount)
    {
        if (item == null || amount <= 0) return 0;
        int left = amount;
        for (int i = slots.Count - 1; i >= 0 && left > 0; i--)
        {
            var s = slots[i];
            if (s.item != item) continue;
            int take = Mathf.Min(left, s.count);
            s.count -= take; left -= take;
            if (s.count <= 0) slots.RemoveAt(i);
        }
        if (left != amount)
        {
            if (Held == item && Count(item) <= 0) { Held = null; OnEquipmentChanged?.Invoke(); }
            if (Worn == item && Count(item) <= 0) { Worn = null; OnEquipmentChanged?.Invoke(); }
            OnChanged?.Invoke();
        }
        return amount - left;
    }

    public void AddCoins(int n)
    {
        if (n == 0) return;
        coins = Mathf.Max(0, coins + n);
        OnChanged?.Invoke();
    }

    /// <summary>Съесть или применить один предмет.</summary>
    public bool Use(ItemDefinition item)
    {
        if (item == null || !item.Usable || Count(item) <= 0) return false;
        var health = GetComponent<Health>();
        var stamina = GetComponent<PlayerStamina>();
        if (health != null && item.healAmount > 0f)
        {
            if (health.IsDead) return false;
            health.Heal(item.healAmount);
        }
        if (stamina != null && item.staminaAmount > 0f) stamina.Restore(item.staminaAmount);
        Remove(item, 1);
        OnItemUsed?.Invoke(item);
        return true;
    }
}
