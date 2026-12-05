/// <summary>
/// Кузница: улучшение экземпляра карты. Ассет не дублируется — у экземпляра
/// просто включается upgraded, и карта берёт upgradedValue / upgradedCost /
/// upgradedDescription / эффекты с условием OnlyUpgraded.
/// </summary>
public static class CardForge
{
    public static bool CanUpgrade(CardInstance card) =>
        card != null && card.definition != null && card.definition.canUpgrade && !card.upgraded;

    public static bool Upgrade(CardInstance card)
    {
        if (!CanUpgrade(card)) return false;
        card.upgraded = true;
        return true;
    }

    /// <summary>Что изменится при ковке — для окна кузницы: «урон 9 → 13, стоимость 1 → 0».</summary>
    public static string DescribeUpgrade(CardInstance card)
    {
        if (card == null || card.definition == null) return "";
        var def = card.definition;
        var sb = new System.Text.StringBuilder();
        if (def.upgradedCost >= 0 && def.upgradedCost != def.cost)
            sb.Append($"cost {def.cost} to {def.upgradedCost}. ");
        foreach (var v in def.values)
            if (!UnityEngine.Mathf.Approximately(v.baseValue, v.upgradedValue))
                sb.Append($"{KeyLabel(v.key)}: {CardInstance.Format(v.baseValue, v.kind)} to {CardInstance.Format(v.upgradedValue, v.kind)}. ");
        foreach (var e in def.effects)
            if (e != null && e.condition == EffectCondition.OnlyUpgraded)
                sb.Append("New effect. ");
        return sb.ToString().Trim();
    }

    /// <summary>Читаемое имя числа карты (ключи values).</summary>
    public static string KeyLabel(string key)
    {
        switch (key)
        {
            case "damage": return "damage";
            case "block": return "block";
            case "heal": return "healing";
            case "bonus": return "bonus";
            case "distance": return "range";
            case "range": return "range";
            case "radius": return "radius";
            case "duration": return "duration";
            case "draw": return "cards";
            case "ember": return "Ember";
            case "hits": return "hits";
            case "hpCost": return "health cost";
            case "penalty": return "penalty";
            case "perJunk": return "per junk";
            case "threshold": return "threshold";
            case "window": return "window";
            default: return key;
        }
    }
}
