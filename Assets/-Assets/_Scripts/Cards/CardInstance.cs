using System.Globalization;
using System.Text;
using System.Text.RegularExpressions;
using UnityEngine;

/// <summary>
/// Экземпляр карты в колоде игрока: ссылка на данные + уровень ковки + временные правки боя.
/// Один ассет CardDefinition может быть в колоде много раз — каждый экземпляр куётся отдельно.
/// </summary>
[System.Serializable]
public class CardInstance
{
    static int nextUid = 1;

    public CardDefinition definition;
    public bool upgraded;
    [System.NonSerialized] public int uid;
    /// <summary>Временная правка стоимости до конца боя (эффекты карт).</summary>
    [System.NonSerialized] public int combatCostDelta;

    public CardInstance(CardDefinition definition, bool upgraded = false)
    {
        this.definition = definition;
        this.upgraded = upgraded;
        uid = nextUid++;
    }

    public CardType Type => definition.type;
    public bool Has(CardKeywords k) => definition.Has(k);
    public bool IsPlayable => !definition.Has(CardKeywords.Unplayable);

    public string Name => upgraded ? definition.displayName + "+" : definition.displayName;

    public int BaseCost => upgraded && definition.upgradedCost >= 0 ? definition.upgradedCost : definition.cost;
    public int Cost => Mathf.Max(0, BaseCost + combatCostDelta);

    public float GetValue(string key, float fallback = 0f)
    {
        if (!definition.TryGetValue(key, out var v)) return fallback;
        return upgraded ? v.upgradedValue : v.baseValue;
    }

    public bool HasValue(string key) => definition.TryGetValue(key, out _);

    /// <summary>Значение с учётом характеристик игрока (урон карт и т.п.) — то, что увидит игрок.</summary>
    public float GetEffectiveValue(string key, StatusController stats)
    {
        float v = GetValue(key);
        if (definition.TryGetValue(key, out var cv) && cv.kind == CardValueKind.Damage && stats != null)
            v *= stats.GetMultiplier(StatType.CardDamage);
        return v;
    }

    /// <summary>Первое значение заданного вида (для значков кулака/щита на арте).</summary>
    public bool TryGetFirstOfKind(CardValueKind kind, StatusController stats, out float value)
    {
        foreach (var v in definition.values)
            if (v.kind == kind) { value = GetEffectiveValue(v.key, stats); return true; }
        value = 0f;
        return false;
    }

    static readonly Regex Token = new Regex(@"\{(\w+)\}");

    /// <summary>
    /// Описание с актуальными числами. Числа, отличающиеся от базы, подсвечиваются:
    /// зелёным — лучше (ковка/баффы), красным — хуже (проклятия).
    /// </summary>
    public string BuildDescription(StatusController stats, bool richText = true)
    {
        string template = upgraded && !string.IsNullOrEmpty(definition.upgradedDescription)
            ? definition.upgradedDescription
            : definition.description;
        if (string.IsNullOrEmpty(template)) template = "";

        string body = Token.Replace(template, m =>
        {
            string key = m.Groups[1].Value;
            if (!definition.TryGetValue(key, out var cv)) return m.Value;
            float shown = GetEffectiveValue(key, stats);
            string txt = Format(shown, cv.kind);
            if (!richText) return txt;
            if (shown > cv.baseValue + 0.01f) return $"<color=#1E7A1E>{txt}</color>";
            if (shown < cv.baseValue - 0.01f) return $"<color=#A3170F>{txt}</color>";
            return txt;
        });

        var sb = new StringBuilder(body);
        AppendKeyword(sb, CardKeywords.Unplayable, "Unplayable.");
        AppendKeyword(sb, CardKeywords.Sticky, "Sticky.");
        AppendKeyword(sb, CardKeywords.Ethereal, "Ethereal.");
        AppendKeyword(sb, CardKeywords.Exhaust, "Exhaust.");
        return sb.ToString();
    }

    void AppendKeyword(StringBuilder sb, CardKeywords k, string text)
    {
        if (!definition.Has(k)) return;
        if (sb.Length > 0) sb.Append(' ');
        sb.Append(text);
    }

    public static string Format(float v, CardValueKind kind)
    {
        switch (kind)
        {
            case CardValueKind.Percent: return Mathf.RoundToInt(v * 100f) + "%";
            case CardValueKind.Seconds: return v.ToString("0.#", CultureInfo.InvariantCulture) + "s";
            case CardValueKind.Damage:
            case CardValueKind.Block: return Mathf.RoundToInt(v).ToString();
            default:
                return Mathf.Approximately(v, Mathf.Round(v))
                    ? Mathf.RoundToInt(v).ToString()
                    : v.ToString("0.#", CultureInfo.InvariantCulture);
        }
    }

    public override string ToString() => $"{Name} [{Cost}]";
}
