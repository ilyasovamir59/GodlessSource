using System.Collections.Generic;
using UnityEngine;

/// <summary>
/// «Огонёк» — энергия для карт. Не сгорает со временем: зарабатывается кинжалом, тратится картами.
///
/// Экономика:
///   • Удар кинжалом = 1 фрагмент, добивающий удар комбо = +1 фрагмент.
///   • 3 фрагмента = 1 Огонёк.  Убийство = +emberOnKill Огонька (обычно 1).
///   • Анти-фарм: с одной цели не больше maxFragmentsPerTarget фрагментов за targetWindow сек
///     (нельзя бесконечно «доить» толстого врага или манекен).
///   • Множитель StatType.EmberGain (проклятие «Гниль») режет фрагменты от ударов,
///     но не награду за убийство и не Огонёк от карт.
/// </summary>
[DisallowMultipleComponent]
public class EmberResource : MonoBehaviour
{
    [Header("Pool")]
    public int maxEmber = 10;
    [Tooltip("Ember at the start of a fight")]
    public int startEmber = 3;

    [Header("Fragments from hits")]
    public int fragmentsPerEmber = 3;
    public float fragmentsPerHit = 1f;
    public float finisherBonusFragments = 1f;

    [Header("Anti-farming")]
    [Tooltip("Max fragments from one target per window")]
    public float maxFragmentsPerTarget = 4f;
    [Tooltip("Window length (s)")]
    public float targetWindow = 6f;

    public int Current { get; private set; }
    /// <summary>0..1 — прогресс до следующего Огонька.</summary>
    public float FragmentProgress => fragments / Mathf.Max(1, fragmentsPerEmber);

    public event System.Action OnChanged;
    /// <summary>Получен целый Огонёк (для вспышки в HUD).</summary>
    public event System.Action<int> OnGained;

    float fragments;
    StatusController status;

    struct TargetRecord { public float windowStart; public float gained; }
    readonly Dictionary<Health, TargetRecord> targets = new Dictionary<Health, TargetRecord>();

    void Awake()
    {
        status = GetComponent<StatusController>();
    }

    public void ResetForCombat()
    {
        Current = Mathf.Clamp(startEmber, 0, maxEmber);
        fragments = 0f;
        targets.Clear();
        OnChanged?.Invoke();
    }

    public bool CanSpend(int amount) => amount <= Current;

    /// <summary>Сменить предел Огонька (рост по мере развития). fill — сразу заполнить до нового предела.</summary>
    public void SetMax(int max, bool fill = false)
    {
        maxEmber = Mathf.Clamp(max, 1, 10);
        Current = fill ? maxEmber : Mathf.Min(Current, maxEmber);
        OnChanged?.Invoke();
    }

    public bool Spend(int amount)
    {
        if (amount < 0 || amount > Current) return false;
        Current -= amount;
        OnChanged?.Invoke();
        return true;
    }

    /// <summary>Прямое получение (карты, парирование, убийства). Не режется «Гнилью».</summary>
    public void Gain(int amount)
    {
        if (amount <= 0) return;
        int before = Current;
        Current = Mathf.Min(maxEmber, Current + amount);
        if (Current >= maxEmber) fragments = 0f;
        OnChanged?.Invoke();
        if (Current > before) OnGained?.Invoke(Current - before);
    }

    /// <summary>Фрагменты (удары). Учитывают множитель EmberGain.</summary>
    public void GainFragments(float amount)
    {
        if (amount <= 0f) return;
        if (status != null) amount *= status.GetMultiplier(StatType.EmberGain);
        if (Current >= maxEmber) { fragments = 0f; OnChanged?.Invoke(); return; }

        fragments += amount;
        int whole = 0;
        while (fragments >= fragmentsPerEmber - 0.0001f)
        {
            fragments -= fragmentsPerEmber;
            whole++;
        }
        if (whole > 0) Gain(whole); else OnChanged?.Invoke();
    }

    /// <summary>Попадание кинжалом по цели.</summary>
    public void RegisterHit(Health target, bool finisher, float bonusFragments = 0f)
    {
        if (target == null || !target.grantsEmber) return;
        float amount = fragmentsPerHit + (finisher ? finisherBonusFragments : 0f) + bonusFragments;
        GainFragments(ClampByTarget(target, amount));
    }

    /// <summary>Убийство цели.</summary>
    public void RegisterKill(Health target)
    {
        if (target == null || !target.grantsEmber) return;
        Gain(target.emberOnKill);
        targets.Remove(target);
    }

    float ClampByTarget(Health target, float amount)
    {
        float now = Time.time;
        if (!targets.TryGetValue(target, out var rec) || now - rec.windowStart > targetWindow)
            rec = new TargetRecord { windowStart = now, gained = 0f };
        float allowed = Mathf.Clamp(maxFragmentsPerTarget - rec.gained, 0f, amount);
        rec.gained += allowed;
        targets[target] = rec;
        return allowed;
    }
}
