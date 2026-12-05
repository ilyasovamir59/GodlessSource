using UnityEngine;

// Общие типы боевой системы.

public enum Team { Player, Enemy, Neutral }

public enum DamageKind { Melee, Card, SelfCost, Environment }

/// <summary>Множители характеристик. Итоговый множитель = 1 + сумма модификаторов (не ниже 0).</summary>
public enum StatType
{
    MeleeDamage,   // урон кинжала
    CardDamage,    // урон карт
    DamageTaken,   // входящий урон (метка, проклятия)
    EmberGain,     // получение Огонька от ударов
    AttackSpeed,   // скорость атак кинжалом
    MoveSpeed,     // скорость передвижения
}

/// <summary>Временные флаги состояния.</summary>
public enum StatusFlag { Invulnerable, Parry, Stunned, Marked }

/// <summary>Заряды: срабатывают на следующих ударах кинжала.</summary>
public enum ChargeType
{
    EmpoweredHit, // +урон и +фрагмент Огонька на ударе (Тлеющий клинок)
    ExecuteHit,   // казнь цели с низким HP (Казнь); value = порог HP 0..1
    CritHit,      // следующий удар x2 (Шаг в тень+)
}

public struct DamageInfo
{
    public float amount;
    public GameObject source;
    public Team sourceTeam;
    public DamageKind kind;
    public Vector3 point;
    public Vector3 direction;
    public float knockback;
    public float stun;            // оглушение цели, сек
    public bool canBeParried;     // ближний удар врага — можно парировать
    public bool ignoreDefenses;   // мимо блока/неуязвимости (плата HP картами)
    public bool isCritical;

    public static DamageInfo Simple(float amount, GameObject source, Team team, DamageKind kind)
        => new DamageInfo { amount = amount, source = source, sourceTeam = team, kind = kind };
}

public struct DamageResult
{
    public float dealt;      // ушло в здоровье
    public float blocked;    // поглотил блок
    public bool killed;
    public bool parried;
    public bool ignored;     // неуязвимость / уже мёртв / свой
}

/// <summary>Реализуют враги, которых можно отбросить.</summary>
public interface IKnockbackReceiver
{
    void ApplyKnockback(Vector3 velocity, float stunSeconds);
}
