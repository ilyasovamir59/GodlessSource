using System.Collections.Generic;
using UnityEngine;

/// <summary>
/// Баффы/дебаффы: временные множители характеристик, флаги состояния и заряды.
/// Используется и игроком, и врагами. Источник (source) позволяет снять все
/// модификаторы конкретной карты/проклятия разом.
/// </summary>
[DisallowMultipleComponent]
public class StatusController : MonoBehaviour
{
    struct Modifier
    {
        public object source;
        public StatType stat;
        public float value;
        public float endTime; // < 0 — бессрочно (пока не снимут по source)
    }

    struct Charge
    {
        public int count;
        public float value;
        public float endTime;
    }

    readonly List<Modifier> modifiers = new List<Modifier>();
    readonly Dictionary<StatusFlag, float> flags = new Dictionary<StatusFlag, float>();
    readonly Dictionary<ChargeType, Charge> charges = new Dictionary<ChargeType, Charge>();

    public event System.Action OnChanged;

    // ---------- Модификаторы ----------
    public void AddModifier(object source, StatType stat, float value, float duration = -1f)
    {
        modifiers.Add(new Modifier
        {
            source = source, stat = stat, value = value,
            endTime = duration > 0f ? Time.time + duration : -1f
        });
        OnChanged?.Invoke();
    }

    public void RemoveModifiers(object source)
    {
        if (modifiers.RemoveAll(m => Equals(m.source, source)) > 0) OnChanged?.Invoke();
    }

    public float GetMultiplier(StatType stat)
    {
        float sum = 0f;
        float now = Time.time;
        for (int i = 0; i < modifiers.Count; i++)
        {
            var m = modifiers[i];
            if (m.stat == stat && (m.endTime < 0f || m.endTime > now)) sum += m.value;
        }
        return Mathf.Max(0f, 1f + sum);
    }

    // ---------- Флаги ----------
    public void SetFlag(StatusFlag flag, float duration)
    {
        float end = Time.time + duration;
        if (!flags.TryGetValue(flag, out float cur) || cur < end) flags[flag] = end;
        OnChanged?.Invoke();
    }

    public bool HasFlag(StatusFlag flag) => flags.TryGetValue(flag, out float end) && end > Time.time;

    public float FlagTimeLeft(StatusFlag flag) =>
        flags.TryGetValue(flag, out float end) ? Mathf.Max(0f, end - Time.time) : 0f;

    public void ClearFlag(StatusFlag flag)
    {
        if (flags.Remove(flag)) OnChanged?.Invoke();
    }

    // ---------- Заряды ----------
    /// <summary>Добавить заряды. value — сила (берётся максимальная), duration ≤ 0 — бессрочно.</summary>
    public void AddCharges(ChargeType type, int count, float value, float duration = -1f)
    {
        charges.TryGetValue(type, out Charge c);
        if (c.endTime > 0f && c.endTime <= Time.time) c = default;
        c.count += count;
        c.value = Mathf.Max(c.value, value);
        c.endTime = duration > 0f ? Mathf.Max(c.endTime, Time.time + duration) : -1f;
        charges[type] = c;
        OnChanged?.Invoke();
    }

    public int GetCharges(ChargeType type, out float value)
    {
        value = 0f;
        if (!charges.TryGetValue(type, out Charge c)) return 0;
        if (c.endTime > 0f && c.endTime <= Time.time) { charges.Remove(type); return 0; }
        value = c.value;
        return c.count;
    }

    public bool ConsumeCharge(ChargeType type, out float value)
    {
        if (GetCharges(type, out value) <= 0) return false;
        var c = charges[type];
        c.count--;
        if (c.count <= 0) charges.Remove(type); else charges[type] = c;
        OnChanged?.Invoke();
        return true;
    }

    public void ClearAll()
    {
        modifiers.Clear(); flags.Clear(); charges.Clear();
        OnChanged?.Invoke();
    }

    void Update()
    {
        // Чистим истёкшие модификаторы, чтобы список не рос
        float now = Time.time;
        int removed = modifiers.RemoveAll(m => m.endTime >= 0f && m.endTime <= now);
        if (removed > 0) OnChanged?.Invoke();
    }

    /// <summary>Короткая строка активных эффектов для HUD.</summary>
    public string Describe()
    {
        var sb = new System.Text.StringBuilder();
        if (GetCharges(ChargeType.EmpoweredHit, out _) is int e && e > 0) sb.Append($"Smoldering Blade x{e}   ");
        if (GetCharges(ChargeType.ExecuteHit, out _) > 0) sb.Append("Execution   ");
        if (GetCharges(ChargeType.CritHit, out _) > 0) sb.Append("Crit   ");
        if (HasFlag(StatusFlag.Parry)) sb.Append("Parry   ");
        if (HasFlag(StatusFlag.Invulnerable)) sb.Append("Invulnerable   ");
        float atk = GetMultiplier(StatType.AttackSpeed);
        if (atk > 1.01f) sb.Append($"Attack speed +{Mathf.RoundToInt((atk - 1f) * 100)}%   ");
        float melee = GetMultiplier(StatType.MeleeDamage);
        if (melee < 0.99f) sb.Append($"Blade damage -{Mathf.RoundToInt((1f - melee) * 100)}%   ");
        float ember = GetMultiplier(StatType.EmberGain);
        if (ember < 0.99f) sb.Append($"Ember -{Mathf.RoundToInt((1f - ember) * 100)}%   ");
        float move = GetMultiplier(StatType.MoveSpeed);
        if (move < 0.99f) sb.Append($"Speed -{Mathf.RoundToInt((1f - move) * 100)}%   ");
        return sb.ToString();
    }
}
