using System.Collections.Generic;
using UnityEngine;

/// <summary>Набор карт (стартовая колода, тестовая колода, награды).</summary>
[CreateAssetMenu(menuName = "Cards/Deck Preset", fileName = "Deck_")]
public class DeckPreset : ScriptableObject
{
    [System.Serializable]
    public struct Entry
    {
        public CardDefinition card;
        [Min(1)] public int count;
        public bool upgraded;
    }

    public List<Entry> entries = new List<Entry>();

    public List<CardInstance> Build()
    {
        var list = new List<CardInstance>();
        foreach (var e in entries)
        {
            if (e.card == null) continue;
            for (int i = 0; i < Mathf.Max(1, e.count); i++) list.Add(new CardInstance(e.card, e.upgraded));
        }
        return list;
    }
}
