using UnityEngine;

/// <summary>
/// Здоровье + блок (щит) + обработка парирования/неуязвимости.
/// Общий компонент для игрока, врагов и манекенов.
/// Порядок обработки урона: неуязвимость → парирование → множитель DamageTaken → блок → HP.
/// </summary>
[DisallowMultipleComponent]
public class Health : MonoBehaviour
{
    public Team team = Team.Enemy;
    public float maxHealth = 40f;

    [Header("Enemy reward (Ember)")]
    [Tooltip("Whether hits on this target grant Ember. Disable for summoned or harmless targets.")]
    public bool grantsEmber = true;
    [Tooltip("Ember per kill")]
    public int emberOnKill = 1;

    public float Current { get; private set; }
    public float Block { get; private set; }
    public bool IsDead { get; private set; }
    public float Normalized => maxHealth > 0f ? Current / maxHealth : 0f;
    public StatusController Status { get; private set; }

    public event System.Action<DamageInfo, DamageResult> OnDamaged;
    public event System.Action<DamageInfo> OnParried;
    public event System.Action<DamageInfo> OnDeath;
    public event System.Action OnChanged;
    /// <summary>Здоровье не падает ниже floor (0 — выключено, как обычно). Например, обучение не даёт умереть.</summary>
    [System.NonSerialized] public float floor;
    /// <summary>Удар довёл здоровье до floor.</summary>
    public event System.Action OnFloorReached;

    float blockExpireTime;

    void Awake()
    {
        Status = GetComponent<StatusController>();
        Current = maxHealth;
    }

    void Update()
    {
        if (Block > 0f && Time.time >= blockExpireTime)
        {
            Block = 0f;
            OnChanged?.Invoke();
        }
    }

    public DamageResult TakeDamage(DamageInfo info)
    {
        var result = new DamageResult();
        if (IsDead || info.amount <= 0f) { result.ignored = true; return result; }
        if (info.sourceTeam == team && info.kind != DamageKind.SelfCost) { result.ignored = true; return result; }

        if (!info.ignoreDefenses && Status != null)
        {
            if (Status.HasFlag(StatusFlag.Invulnerable)) { result.ignored = true; return result; }

            if (info.canBeParried && Status.HasFlag(StatusFlag.Parry))
            {
                Status.ClearFlag(StatusFlag.Parry); // одно парирование на окно
                result.parried = true;
                OnParried?.Invoke(info);
                return result;
            }
        }

        float amount = info.amount;
        if (Status != null && !info.ignoreDefenses) amount *= Status.GetMultiplier(StatType.DamageTaken);

        if (!info.ignoreDefenses && Block > 0f)
        {
            float absorbed = Mathf.Min(Block, amount);
            Block -= absorbed;
            amount -= absorbed;
            result.blocked = absorbed;
        }

        if (amount > 0f)
        {
            result.dealt = Mathf.Min(Current, amount);
            Current -= amount;
        }
        bool floored = false;
        if (floor > 0f && Current < floor) { Current = floor; floored = true; }

        if (info.stun > 0f && Status != null) Status.SetFlag(StatusFlag.Stunned, info.stun);

        if (Current <= 0f)
        {
            Current = 0f;
            IsDead = true;
            result.killed = true;
        }

        OnDamaged?.Invoke(info, result);
        OnChanged?.Invoke();
        if (result.killed) OnDeath?.Invoke(info);
        if (floored) OnFloorReached?.Invoke();
        return result;
    }

    public void Heal(float amount)
    {
        if (IsDead || amount <= 0f) return;
        Current = Mathf.Min(maxHealth, Current + amount);
        OnChanged?.Invoke();
    }

    /// <summary>Блок суммируется, срок обновляется до самого позднего.</summary>
    public void AddBlock(float amount, float duration)
    {
        if (IsDead || amount <= 0f) return;
        Block += amount;
        blockExpireTime = Mathf.Max(blockExpireTime, Time.time + duration);
        OnChanged?.Invoke();
    }

    public void Revive(float fraction = 1f)
    {
        IsDead = false;
        Block = 0f;
        Current = Mathf.Max(1f, maxHealth * fraction);
        OnChanged?.Invoke();
    }
}
