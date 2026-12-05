using System.Collections;
using System.Collections.Generic;
using UnityEngine;

// Библиотека эффектов карт. Ключи (…Key) ссылаются на values карты — их видно в описании как {key}.
// Пустой ключ = используется число из поля по умолчанию.

// ===================== АТАКА =====================

[System.Serializable]
public class DamageConeEffect : CardEffect
{
    public string damageKey = "damage";
    public string rangeKey = "";
    public float range = 3f;
    [Tooltip("Full cone angle, degrees")]
    public float angle = 110f;
    public float knockback = 3f;
    public float stun = 0f;

    public override void Execute(CardContext ctx)
    {
        float r = ctx.Value(rangeKey, range);
        var targets = TargetQuery.Cone(ctx.Chest, ctx.Forward, r, angle, Team.Enemy);
        ctx.DamageAll(targets, ctx.Damage(damageKey), knockback, stun, ctx.Position);
        CombatVfx.Arc(ctx.Chest - Vector3.up * 0.2f, ctx.Forward, r, angle, CombatVfx.EmberColor, 0.3f);
    }
}

[System.Serializable]
public class DamageAreaEffect : CardEffect
{
    public string damageKey = "damage";
    public string radiusKey = "radius";
    public float radius = 4f;
    public float knockback = 6f;
    public float stun = 0.6f;

    public override void Execute(CardContext ctx)
    {
        float r = ctx.Value(radiusKey, radius);
        var targets = TargetQuery.Sphere(ctx.Chest, r, Team.Enemy);
        ctx.DamageAll(targets, ctx.Damage(damageKey), knockback, stun, ctx.Position);
        CombatVfx.Flash(ctx.Chest, r * 0.5f, CombatVfx.HolyColor, 0.35f);
    }
}

/// <summary>Рывок вперёд (или по WASD), неуязвимость на время рывка, урон по пути.</summary>
[System.Serializable]
public class DashEffect : CardEffect
{
    public string distanceKey = "distance";
    public float distance = 5f;
    public float duration = 0.18f;
    [Tooltip("Empty = no damage")]
    public string damageKey = "damage";
    public float pathRadius = 0.9f;
    public float knockback = 2f;
    public bool invulnerable = true;
    public float extraInvulnerability = 0.1f;
    [Tooltip("Direction from movement keys (dodge), otherwise from the view")]
    public bool useMoveInput = false;

    public override void Execute(CardContext ctx)
    {
        Vector3 dir = ctx.Forward;
        if (useMoveInput)
        {
            Vector3 v = ctx.player.Controller.HorizontalVelocity;
            if (v.sqrMagnitude > 0.5f) dir = v.normalized;
        }
        float dist = ctx.Value(distanceKey, distance);

        // Не проходим сквозь стены
        var cc = ctx.player.GetComponent<CharacterController>();
        float s = ctx.player.transform.lossyScale.y;
        float rad = cc != null ? cc.radius * s : 0.3f;
        Vector3 p1 = ctx.Position + Vector3.up * (rad + 0.3f);
        Vector3 p2 = ctx.Position + Vector3.up * Mathf.Max(rad + 0.3f, (cc != null ? cc.height * s : 1.6f) - rad);
        if (Physics.CapsuleCast(p1, p2, rad * 0.9f, dir, out RaycastHit hit, dist, ~0, QueryTriggerInteraction.Ignore)
            && hit.collider.GetComponentInParent<Health>() == null)
            dist = Mathf.Max(0f, hit.distance - 0.1f);

        if (invulnerable) ctx.Status.SetFlag(StatusFlag.Invulnerable, duration + extraInvulnerability);

        if (!string.IsNullOrEmpty(damageKey) && ctx.card.HasValue(damageKey))
        {
            var targets = TargetQuery.Capsule(ctx.Chest, ctx.Chest + dir * (dist + 0.6f), pathRadius, Team.Enemy);
            ctx.DamageAll(targets, ctx.Damage(damageKey), knockback, 0.2f, ctx.Position);
        }

        ctx.player.Controller.Dash(dir, dist, duration);
        ctx.player.Controller.Kick(new Vector2(0f, 1.5f));
        CombatVfx.Flash(ctx.Chest, 0.5f, CombatVfx.EmberColor, 0.2f);
    }
}

/// <summary>Летящая волна: пронзает врагов, отбрасывает.</summary>
[System.Serializable]
public class WaveEffect : CardEffect
{
    public string damageKey = "damage";
    public string rangeKey = "";
    public float range = 14f;
    public float speed = 24f;
    public float width = 2.2f;
    public float knockback = 5f;

    public override void Execute(CardContext ctx)
    {
        CombatVfx.Run(Fly(ctx, ctx.Chest, ctx.Forward, ctx.Value(rangeKey, range), ctx.Damage(damageKey)));
    }

    IEnumerator Fly(CardContext ctx, Vector3 start, Vector3 dir, float maxRange, float dmg)
    {
        var vfx = CombatVfx.Wave(start, dir, width, CombatVfx.EmberColor);
        var hitSet = new HashSet<Health>();
        float traveled = 0f;
        Vector3 prev = start;
        while (traveled < maxRange && vfx != null)
        {
            float step = speed * Time.deltaTime;
            traveled += step;
            Vector3 cur = start + dir * traveled;
            // Волна гаснет о стену
            if (Physics.Raycast(prev, dir, out RaycastHit wall, step, ~0, QueryTriggerInteraction.Ignore)
                && wall.collider.GetComponentInParent<Health>() == null
                && wall.collider.GetComponentInParent<PlayerCombat>() == null)
                break;
            foreach (var h in TargetQuery.Capsule(prev, cur, width * 0.5f, Team.Enemy))
                if (hitSet.Add(h)) ctx.player.DealDamage(h, dmg, dir, knockback, 0.3f);
            vfx.transform.position = cur;
            prev = cur;
            yield return null;
        }
        if (vfx != null)
        {
            CombatVfx.Flash(vfx.transform.position, 0.6f, CombatVfx.EmberColor, 0.2f);
            var mr = vfx.GetComponent<MeshRenderer>();
            if (mr != null) Object.Destroy(mr.sharedMaterial);
            var mf = vfx.GetComponent<MeshFilter>();
            if (mf != null) Object.Destroy(mf.sharedMesh);
            Object.Destroy(vfx);
        }
    }
}

/// <summary>Урон в конусе: база + за каждую карту-хлам в сбросе и изгнании.</summary>
[System.Serializable]
public class DamagePerJunkEffect : CardEffect
{
    public string baseKey = "damage";
    public string perJunkKey = "perJunk";
    public float range = 4f;
    public float angle = 90f;

    public override void Execute(CardContext ctx)
    {
        int junk = ctx.controller.Deck.CountInPiles(CardType.Junk, includeDiscard: true, includeExhaust: true);
        float mul = ctx.Status.GetMultiplier(StatType.CardDamage);
        float dmg = (ctx.Value(baseKey) + ctx.Value(perJunkKey) * junk) * mul;
        var targets = TargetQuery.Cone(ctx.Chest, ctx.Forward, range, angle, Team.Enemy);
        ctx.DamageAll(targets, dmg, 2f, 0f, ctx.Position);
        CombatVfx.Arc(ctx.Chest - Vector3.up * 0.2f, ctx.Forward, range, angle, CombatVfx.CurseColor, 0.35f);
    }
}

/// <summary>Метка: цель получает больше урона; убийство помеченной цели тянет карту (PlayerCombat).</summary>
[System.Serializable]
public class MarkTargetEffect : CardEffect
{
    public string durationKey = "duration";
    public float duration = 8f;
    public string bonusKey = "bonus";
    public float bonus = 0.4f;
    public float range = 20f;
    public float aimAngle = 25f;

    public override void Execute(CardContext ctx)
    {
        var target = TargetQuery.BestInView(ctx.View, range, aimAngle, Team.Enemy);
        if (target == null || target.Status == null) return;
        float d = ctx.Value(durationKey, duration);
        target.Status.SetFlag(StatusFlag.Marked, d);
        target.Status.RemoveModifiers(this);
        target.Status.AddModifier(this, StatType.DamageTaken, ctx.Value(bonusKey, bonus), d);
        CombatVfx.Flash(TargetQuery.Center(target), 0.7f, CombatVfx.CurseColor, 0.4f);
    }
}

// ===================== ЗАРЯДЫ И БАФФЫ =====================

/// <summary>Заряды на следующие удары кинжалом (Тлеющий клинок, Казнь, Крит).</summary>
[System.Serializable]
public class WeaponChargeEffect : CardEffect
{
    public ChargeType charge = ChargeType.EmpoweredHit;
    public string countKey = "hits";
    public int count = 1;
    [Tooltip("Charge strength: damage bonus / execute threshold (0..1)")]
    public string valueKey = "bonus";
    public float value = 0f;
    [Tooltip("<= 0 = until spent")]
    public string durationKey = "";
    public float duration = 0f;

    public override void Execute(CardContext ctx)
    {
        ctx.Status.AddCharges(charge, Mathf.RoundToInt(ctx.Value(countKey, count)),
            ctx.Value(valueKey, value), ctx.Value(durationKey, duration));
        CombatVfx.Flash(ctx.View.position + ctx.View.forward * 0.5f - ctx.View.up * 0.2f, 0.15f, CombatVfx.EmberColor, 0.3f);
    }
}

[System.Serializable]
public class StatBuffEffect : CardEffect
{
    public StatType stat = StatType.AttackSpeed;
    public string valueKey = "bonus";
    public float value = 0.4f;
    public string durationKey = "duration";
    public float duration = 5f;

    public override void Execute(CardContext ctx)
    {
        ctx.Status.AddModifier(ctx.card, stat, ctx.Value(valueKey, value), ctx.Value(durationKey, duration));
    }
}

// ===================== ЗАЩИТА =====================

[System.Serializable]
public class BlockEffect : CardEffect
{
    public string blockKey = "block";
    public string durationKey = "duration";
    public float duration = 6f;

    public override void Execute(CardContext ctx)
    {
        ctx.player.Health.AddBlock(ctx.Value(blockKey), ctx.Value(durationKey, duration));
        CombatVfx.Flash(ctx.Chest, 0.9f, CombatVfx.HolyColor, 0.3f);
    }
}

/// <summary>Окно парирования: следующий парируемый удар отменяется, враг оглушён, +Огонёк.</summary>
[System.Serializable]
public class ParryEffect : CardEffect
{
    public string windowKey = "window";
    public float window = 0.45f;

    public override void Execute(CardContext ctx)
    {
        ctx.Status.SetFlag(StatusFlag.Parry, ctx.Value(windowKey, window));
    }
}

[System.Serializable]
public class InvulnerabilityEffect : CardEffect
{
    public string durationKey = "";
    public float duration = 0.4f;

    public override void Execute(CardContext ctx) =>
        ctx.Status.SetFlag(StatusFlag.Invulnerable, ctx.Value(durationKey, duration));
}

[System.Serializable]
public class HealEffect : CardEffect
{
    public string amountKey = "heal";

    public override void Execute(CardContext ctx)
    {
        ctx.player.Health.Heal(ctx.Value(amountKey));
        CombatVfx.Flash(ctx.Chest, 0.8f, new Color(0.5f, 1f, 0.5f), 0.4f);
    }
}

// ===================== РЕСУРСЫ И КОЛОДА =====================

/// <summary>Плата здоровьем (мимо блока и неуязвимости).</summary>
[System.Serializable]
public class LoseHealthEffect : CardEffect
{
    public string amountKey = "hpCost";

    public override void Execute(CardContext ctx) => LoseHealth(ctx, ctx.Value(amountKey));

    public static void LoseHealth(CardContext ctx, float amount)
    {
        if (amount <= 0f) return;
        var info = DamageInfo.Simple(amount, ctx.player.gameObject, Team.Player, DamageKind.SelfCost);
        info.ignoreDefenses = true;
        ctx.player.Health.TakeDamage(info);
    }
}

[System.Serializable]
public class GainEmberEffect : CardEffect
{
    public string amountKey = "ember";
    public int amount = 1;

    public override void Execute(CardContext ctx) =>
        ctx.player.Ember.Gain(Mathf.RoundToInt(ctx.Value(amountKey, amount)));
}

[System.Serializable]
public class DrawCardsEffect : CardEffect
{
    public string countKey = "draw";
    public int count = 1;

    public override void Execute(CardContext ctx) =>
        ctx.controller.Draw(Mathf.RoundToInt(ctx.Value(countKey, count)));
}

/// <summary>«Впитать+»: изгоняет проклятие из руки; если проклятий нет — фрагменты Огонька.</summary>
[System.Serializable]
public class ExhaustCurseFromHandEffect : CardEffect
{
    public float fallbackFragments = 1f;

    public override void Execute(CardContext ctx)
    {
        if (!ctx.controller.ExhaustFirstInHand(CardType.Curse))
            ctx.player.Ember.GainFragments(fallbackFragments);
    }
}

// ===================== ПАССИВНЫЕ (проклятия) =====================

/// <summary>Пока карта в руке — модификатор характеристики (например −25% урона клинка).</summary>
[System.Serializable]
public class WhileInHandStatEffect : CardEffect
{
    public StatType stat = StatType.MeleeDamage;
    public string valueKey = "penalty";
    public float value = -0.25f;

    public override void OnEnterHand(CardContext ctx) =>
        ctx.Status.AddModifier(ctx.card, stat, ctx.Value(valueKey, value));

    public override void OnLeaveHand(CardContext ctx) => ctx.Status.RemoveModifiers(ctx.card);
}

/// <summary>При взятии в руку — потеря здоровья.</summary>
[System.Serializable]
public class OnDrawLoseHealthEffect : CardEffect
{
    public string amountKey = "hpCost";

    public override void OnDrawn(CardContext ctx)
    {
        LoseHealthEffect.LoseHealth(ctx, ctx.Value(amountKey));
        CombatVfx.Flash(ctx.Chest, 0.6f, CombatVfx.BloodColor, 0.3f);
    }
}
