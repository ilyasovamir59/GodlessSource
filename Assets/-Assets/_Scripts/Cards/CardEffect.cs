using System.Collections.Generic;
using UnityEngine;

/// <summary>Когда эффект активен: всегда, только у обычной или только у улучшенной карты.</summary>
public enum EffectCondition { Always, OnlyBase, OnlyUpgraded }

/// <summary>
/// Базовый эффект карты. Эффекты хранятся в CardDefinition через [SerializeReference],
/// поэтому новая механика = новый класс-наследник, без новых ассетов и без правок старых карт.
///
/// Числа эффект берёт из values карты по ключу (ctx.Value("damage")) — так ковка
/// и модификаторы автоматически меняют и поведение, и текст описания.
///
/// Активный эффект: Execute (при розыгрыше).
/// Пассивные хуки: OnEnterHand / OnLeaveHand (проклятия), OnDrawn (при взятии в руку).
/// </summary>
[System.Serializable]
public abstract class CardEffect
{
    public EffectCondition condition = EffectCondition.Always;

    public bool IsActiveFor(CardInstance card) =>
        condition == EffectCondition.Always ||
        (condition == EffectCondition.OnlyUpgraded) == card.upgraded;

    public virtual void Execute(CardContext ctx) { }
    public virtual void OnEnterHand(CardContext ctx) { }
    public virtual void OnLeaveHand(CardContext ctx) { }
    public virtual void OnDrawn(CardContext ctx) { }
}

/// <summary>Всё, что нужно эффекту при срабатывании: карта, игрок, колода, направление.</summary>
public class CardContext
{
    public CardInstance card;
    public PlayerCombat player;
    public CardCombatController controller;

    public CardContext(CardInstance card, PlayerCombat player, CardCombatController controller)
    {
        this.card = card; this.player = player; this.controller = controller;
    }

    public StatusController Status => player.Status;
    public Transform View => player.View;
    public Vector3 Position => player.transform.position;
    /// <summary>Горизонтальное направление взгляда.</summary>
    public Vector3 Forward
    {
        get
        {
            Vector3 f = View.forward; f.y = 0f;
            return f.sqrMagnitude > 0.001f ? f.normalized : player.transform.forward;
        }
    }
    /// <summary>Точка на уровне груди игрока (для конусов/сфер).</summary>
    public Vector3 Chest => Position + Vector3.up * (player.Controller != null
        ? player.Controller.standHeight * 0.55f * player.transform.lossyScale.y : 1f);

    /// <summary>Число карты по ключу; пустой ключ или нет значения — fallback.</summary>
    public float Value(string key, float fallback = 0f)
    {
        if (string.IsNullOrEmpty(key) || !card.HasValue(key)) return fallback;
        return card.GetValue(key, fallback);
    }

    /// <summary>Урон карты с учётом множителя CardDamage.</summary>
    public float Damage(string key, float fallback = 0f) =>
        Value(key, fallback) * Status.GetMultiplier(StatType.CardDamage);

    public void DamageAll(List<Health> targets, float amount, float knockback = 0f, float stun = 0f, Vector3? fromPoint = null)
    {
        foreach (var t in targets)
        {
            Vector3 dir = fromPoint.HasValue ? TargetQuery.Center(t) - fromPoint.Value : Forward;
            player.DealDamage(t, amount, dir, knockback, stun);
        }
    }
}
