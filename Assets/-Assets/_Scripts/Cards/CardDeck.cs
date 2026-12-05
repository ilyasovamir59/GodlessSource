using System.Collections.Generic;
using UnityEngine;

/// <summary>
/// Колода в бою: добор → рука → сброс (+ изгнание).
/// Когда добор пуст — сброс перемешивается и становится новым добором.
/// Не знает про эффекты и Огонёк — только перемещает карты.
/// </summary>
public class CardDeck
{
    public readonly List<CardInstance> drawPile = new List<CardInstance>();
    public readonly List<CardInstance> hand = new List<CardInstance>();
    public readonly List<CardInstance> discardPile = new List<CardInstance>();
    public readonly List<CardInstance> exhaustPile = new List<CardInstance>();

    public int handLimit = 6;

    public event System.Action OnChanged;
    public event System.Action OnReshuffled;

    public void Init(IEnumerable<CardInstance> cards)
    {
        drawPile.Clear(); hand.Clear(); discardPile.Clear(); exhaustPile.Clear();
        foreach (var c in cards)
        {
            if (c == null || c.definition == null) continue;
            c.combatCostDelta = 0;
            drawPile.Add(c);
        }
        Shuffle(drawPile);
        OnChanged?.Invoke();
    }

    public static void Shuffle(List<CardInstance> list)
    {
        for (int i = list.Count - 1; i > 0; i--)
        {
            int j = Random.Range(0, i + 1);
            (list[i], list[j]) = (list[j], list[i]);
        }
    }

    /// <summary>Взять одну карту. null — рука полна или карт не осталось вовсе.</summary>
    public CardInstance DrawOne()
    {
        if (hand.Count >= handLimit) return null;
        if (drawPile.Count == 0)
        {
            if (discardPile.Count == 0) return null;
            drawPile.AddRange(discardPile);
            discardPile.Clear();
            Shuffle(drawPile);
            OnReshuffled?.Invoke();
        }
        var card = drawPile[drawPile.Count - 1];
        drawPile.RemoveAt(drawPile.Count - 1);
        hand.Add(card);
        OnChanged?.Invoke();
        return card;
    }

    public void MoveToDiscard(CardInstance card)
    {
        hand.Remove(card);
        discardPile.Add(card);
        OnChanged?.Invoke();
    }

    public void MoveToExhaust(CardInstance card)
    {
        hand.Remove(card);
        exhaustPile.Add(card);
        OnChanged?.Invoke();
    }

    /// <summary>Убрать из руки (карта «в полёте» — разыгрывается).</summary>
    public void TakeFromHand(CardInstance card)
    {
        hand.Remove(card);
        OnChanged?.Invoke();
    }

    public int CountInPiles(CardType type, bool includeDiscard, bool includeExhaust, bool includeHand = false, bool includeDraw = false)
    {
        int n = 0;
        if (includeDiscard) foreach (var c in discardPile) if (c.Type == type) n++;
        if (includeExhaust) foreach (var c in exhaustPile) if (c.Type == type) n++;
        if (includeHand) foreach (var c in hand) if (c.Type == type) n++;
        if (includeDraw) foreach (var c in drawPile) if (c.Type == type) n++;
        return n;
    }

    public int TotalCards => drawPile.Count + hand.Count + discardPile.Count + exhaustPile.Count;
}
