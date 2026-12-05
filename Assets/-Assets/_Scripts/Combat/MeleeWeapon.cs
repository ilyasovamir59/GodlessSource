using System.Collections.Generic;
using UnityEngine;

/// <summary>
/// Кинжал в руке игрока. Комбо из двух ударов (knife_hit_01 → knife_hit_02),
/// второй — добивающий: больше урона и +фрагмент Огонька.
///
/// Попадание: SphereCast из камеры в момент «удара» анимации (доля hitPoint от длины клипа).
/// Учитывает заряды StatusController: Тлеющий клинок, Казнь, Крит; множители MeleeDamage и AttackSpeed.
/// </summary>
public class MeleeWeapon : MonoBehaviour
{
    [Header("Damage")]
    [Tooltip("Starter dagger: low base damage")]
    public float damage = 4f;
    public float finisherDamage = 5.5f;
    [Tooltip("Random spread added to every hit: +-this value")]
    public float damageSpread = 1.5f;
    public float knockback = 2.5f;
    public float finisherKnockback = 5f;
    public float finisherStun = 0.35f;

    [Header("Swing")]
    public float range = 2.1f;
    public float radius = 0.45f;
    public int maxTargets = 2;
    [Tooltip("Part of the clip during which damage is dealt")]
    [Range(0.1f, 0.9f)] public float hitPoint = 0.38f;
    [Tooltip("Time after a hit during which the next hit continues the combo")]
    public float comboWindow = 0.7f;
    [Tooltip("Press early and the swing is buffered")]
    public float inputBuffer = 0.25f;
    [Tooltip("Part of the clip after which the next swing may start")]
    [Range(0.3f, 1f)] public float recoverPoint = 0.72f;

    [Header("Feel")]
    public float hitStop = 0.05f;
    public float finisherHitStop = 0.09f;
    public float cameraShake = 0.6f;
    [Tooltip("Short step forward on the finisher (m), grounded only")]
    public float finisherLunge = 0.35f;

    [Header("Blade trail")]
    public bool bladeTrail = true;
    public Color trailColor = new Color(1f, 0.6f, 0.3f, 0.22f);
    public float trailTime = 0.09f;
    [Tooltip("Part of the swing during which the trail is visible")]
    public Vector2 trailWindow = new Vector2(0.15f, 0.65f);

    [Header("Hand grip (hand.R bone axes: X across the hand, Y to fingers, Z to palm)")]
    [Tooltip("Grip point of the dagger (at the guard), world meters in bone axes")]
    public Vector3 gripPosition = new Vector3(-0.005f, 0.055f, 0.025f);
    [Tooltip("Blade direction (dagger +Z) in bone axes")]
    public Vector3 gripBladeAxis = new Vector3(-0.894f, 0.447f, 0f);
    [Tooltip("Cutting edge direction (dagger +Y) in bone axes")]
    public Vector3 gripEdgeAxis = new Vector3(0.447f, 0.894f, 0f);
    [Tooltip("Extra rotation on top of the axes (fine tuning)")]
    public Vector3 gripEuler = Vector3.zero;
    [Tooltip("Dagger world size (lossyScale), taken from the scene on pickup")]
    public float worldScale = 0f;
    [Tooltip("Size multiplier in hand")]
    public float handScale = 0.9f;
    [Tooltip("Held upright in the fist like the lantern (tomahawk): head up, edge forward. The swing still follows the hand")]
    public bool holdUpright;
    [Tooltip("Hero moves this much faster while this weapon is equipped (epic blades)")]
    public float moveSpeedMul = 1f;
    [Tooltip("Upright hold: head tilt forward, degrees")]
    public float uprightTilt = 18f;
    Quaternion uprightLocal; bool uprightReady; float uprightBlend;

    public bool IsEquipped { get; private set; }
    /// <summary>Нож в руке (не убран в ножны).</summary>
    public bool IsDrawn { get; private set; }
    public bool IsAttacking => Time.time < attackEndTime;
    public int ComboIndex => comboIndex;

    public event System.Action<Health, DamageResult, bool> OnHit; // цель, результат, добивающий
    /// <summary>Начало удара: добивающий ли, через сколько секунд момент попадания.</summary>
    public event System.Action<bool, float> OnSwing;

    PlayerCombat owner;
    Transform view;
    float attackStart, attackEndTime, hitTime, comboExpire, bufferedUntil;
    int comboIndex;
    bool hitPending;
    readonly RaycastHit[] hits = new RaycastHit[16];
    readonly List<Health> struck = new List<Health>();
    BladeTrail trail;
    Renderer[] renderers;

    /// <summary>Положить в руку: становится дочерним объектом сокета.</summary>
    public void Equip(PlayerCombat owner, Transform socket, Transform view)
    {
        this.owner = owner;
        this.view = view;
        if (worldScale <= 0f) worldScale = transform.lossyScale.x;

        foreach (var c in GetComponentsInChildren<Collider>()) c.enabled = false;
        foreach (var rb in GetComponentsInChildren<Rigidbody>()) rb.isKinematic = true;
        var pickup = GetComponent<WeaponPickup>();
        if (pickup != null) pickup.enabled = false;

        transform.SetParent(socket, false);
        ApplyGrip();
        // Тени от кинжала в руке не нужны (как и у рук)
        foreach (var r in GetComponentsInChildren<Renderer>())
        {
            r.shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.Off;
            r.gameObject.layer = socket.gameObject.layer;
        }
        renderers = GetComponentsInChildren<Renderer>();
        if (bladeTrail) CreateTrail();
        IsEquipped = true;
        IsDrawn = true;
    }

    /// <summary>Снять с руки, не уничтожая (оружие без префаба — например, кинжал из сцены — ждёт в сумке).</summary>
    public void Unequip()
    {
        if (trail != null) { Destroy(trail.gameObject); trail = null; }
        foreach (Transform c in transform)
            if (c.name == "TrailTip" || c.name == "TrailRoot") Destroy(c.gameObject);
        IsEquipped = false;
        IsDrawn = false;
        hitPending = false; attackEndTime = 0f; bufferedUntil = 0f;
        transform.SetParent(null, true);
        gameObject.SetActive(false);
    }

    /// <summary>Показать/спрятать кинжал (ножны). Спрятанный не бьёт.</summary>
    public void SetDrawn(bool drawn)
    {
        IsDrawn = drawn;
        if (drawn) SetVisible(true);
        else { bufferedUntil = 0f; hitPending = false; attackEndTime = 0f; }
        if (trail != null) { trail.Emitting = false; trail.Clear(); }
    }

    /// <summary>Только видимость мешей кинжала (для анимации ножен).</summary>
    public void SetVisible(bool visible)
    {
        if (renderers == null) return;
        foreach (var r in renderers) if (r != null) r.enabled = visible;
    }

    void CreateTrail()
    {
        // Кончик лезвия: самая дальняя по +Z точка мешей кинжала (в его локальных осях)
        float tipZ = 0f, baseZ = 0f;
        bool any = false;
        foreach (var mf in GetComponentsInChildren<MeshFilter>())
        {
            if (mf.sharedMesh == null) continue;
            var b = mf.sharedMesh.bounds;
            for (int i = 0; i < 8; i++)
            {
                Vector3 c = b.center + Vector3.Scale(b.extents, new Vector3((i & 1) == 0 ? -1 : 1, (i & 2) == 0 ? -1 : 1, (i & 4) == 0 ? -1 : 1));
                float z = transform.InverseTransformPoint(mf.transform.TransformPoint(c)).z;
                if (!any) { tipZ = baseZ = z; any = true; }
                tipZ = Mathf.Max(tipZ, z); baseZ = Mathf.Min(baseZ, z);
            }
        }
        if (!any) return;
        var tip = new GameObject("TrailTip").transform;
        tip.SetParent(transform, false);
        tip.localPosition = new Vector3(0f, 0f, Mathf.Lerp(baseZ, tipZ, 0.95f));
        var mid = new GameObject("TrailRoot").transform;
        mid.SetParent(transform, false);
        mid.localPosition = new Vector3(0f, 0f, Mathf.Lerp(baseZ, tipZ, 0.75f));
        trail = BladeTrail.Create(tip, mid, view != null ? view : transform.parent, trailColor, gameObject.layer);
        trail.lifetime = trailTime;
    }

    void OnDestroy()
    {
        if (trail != null) Destroy(trail.gameObject);
    }

    /// <summary>Применить gripPosition/gripEuler (можно крутить в Play Mode в инспекторе).</summary>
    public void ApplyGrip()
    {
        if (transform.parent == null) return;
        // Кость кисти масштабирована (у рига ×100), поэтому смещение задаём в метрах мира
        Vector3 ps = transform.parent.lossyScale;
        transform.localPosition = new Vector3(gripPosition.x / Mathf.Max(1e-5f, ps.x),
            gripPosition.y / Mathf.Max(1e-5f, ps.y), gripPosition.z / Mathf.Max(1e-5f, ps.z));
        Vector3 blade = gripBladeAxis.sqrMagnitude > 0.0001f ? gripBladeAxis.normalized : Vector3.up;
        Vector3 edge = gripEdgeAxis.sqrMagnitude > 0.0001f ? gripEdgeAxis : Vector3.forward;
        transform.localRotation = Quaternion.LookRotation(blade, edge) * Quaternion.Euler(gripEuler);
        float s = (worldScale > 0f ? worldScale : 1f) * handScale;
        transform.localScale = new Vector3(s / Mathf.Max(1e-5f, ps.x), s / Mathf.Max(1e-5f, ps.y), s / Mathf.Max(1e-5f, ps.z));
    }

    void OnValidate()
    {
        if (Application.isPlaying && IsEquipped) ApplyGrip();
    }

    /// <summary>Нажатие атаки. Возвращает true, если удар начат или запомнен.</summary>
    public bool TryAttack()
    {
        if (!IsEquipped || !IsDrawn) return false;
        float now = Time.time;
        // Выносливость: без неё удар не начинается
        if (owner != null && owner.Stamina != null && !owner.Stamina.CanSpend(owner.Stamina.attackCost)) { owner.Stamina.TrySpend(owner.Stamina.attackCost); return false; }
        if (now < RecoverTime()) { bufferedUntil = now + inputBuffer; return true; }
        StartAttack();
        return true;
    }

    float RecoverTime() => attackStart + (attackEndTime - attackStart) * recoverPoint;

    void StartAttack()
    {
        float now = Time.time;
        comboIndex = (now <= comboExpire && comboIndex == 0) ? 1 : 0;
        if (owner != null && owner.Stamina != null) owner.Stamina.Spend(comboIndex == 1 ? owner.Stamina.finisherCost : owner.Stamina.attackCost);
        float speed = owner != null ? owner.Status.GetMultiplier(StatType.AttackSpeed) : 1f;
        float len = owner != null && owner.Arms != null ? owner.Arms.GetAttackLength(comboIndex) : 0.65f;
        float dur = len / Mathf.Max(0.1f, speed);

        attackStart = now;
        attackEndTime = now + dur;
        hitTime = now + dur * hitPoint;
        hitPending = true;
        bufferedUntil = 0f;
        comboExpire = attackEndTime + comboWindow;
        if (comboIndex == 1) comboExpire = 0f; // после добивающего комбо начинается заново
        OnSwing?.Invoke(comboIndex == 1, hitTime - now);

        if (owner != null && owner.Arms != null) owner.Arms.PlayAttack(comboIndex, speed);
        if (comboIndex == 1 && finisherLunge > 0f && owner != null && owner.Controller != null
            && owner.Controller.IsGrounded && !owner.Controller.IsDashing && view != null)
            owner.Controller.Dash(view.forward, finisherLunge, dur * 0.3f);
    }

    void LateUpdate()
    {
        if (!holdUpright || !IsEquipped || transform.parent == null) return;
        Transform cam = view != null ? view : (Camera.main != null ? Camera.main.transform : null);
        if (cam == null) return;
        if (IsAttacking && uprightReady) { transform.localRotation = uprightLocal; uprightBlend = 0f; return; }
        // Топорище вертикально, лезвие вперёд, голова чуть наклонена от себя
        Vector3 head = Quaternion.AngleAxis(uprightTilt, cam.right) * cam.up;
        Quaternion world = Quaternion.LookRotation(head, cam.forward);
        Quaternion local = Quaternion.Inverse(transform.parent.rotation) * world;
        uprightBlend = Mathf.MoveTowards(uprightBlend, 1f, Time.deltaTime * 4f);
        transform.localRotation = uprightReady ? Quaternion.Slerp(transform.localRotation, local, uprightBlend) : local;
        uprightLocal = transform.localRotation;
        uprightReady = true;
    }

    void Update()
    {
        if (!IsEquipped) return;
        float now = Time.time;
        if (trail != null)
        {
            float dur = Mathf.Max(0.01f, attackEndTime - attackStart);
            float phase = (now - attackStart) / dur;
            trail.Emitting = IsDrawn && IsAttacking && phase >= trailWindow.x && phase <= trailWindow.y;
        }
        if (hitPending && now >= hitTime)
        {
            hitPending = false;
            DoHit(comboIndex == 1);
        }
        if (bufferedUntil > 0f && now >= RecoverTime())
        {
            if (now <= bufferedUntil && (owner == null || owner.Stamina == null || owner.Stamina.CanSpend(owner.Stamina.attackCost))) StartAttack();
            else bufferedUntil = 0f;
        }
    }

    void DoHit(bool finisher)
    {
        if (view == null || owner == null) return;
        struck.Clear();
        Vector3 origin = view.position - view.forward * 0.2f;
        int n = Physics.SphereCastNonAlloc(origin, radius, view.forward, hits, range + 0.2f, ~0,
            QueryTriggerInteraction.Collide);
        System.Array.Sort(hits, 0, n, Comparer<RaycastHit>.Create((a, b) => a.distance.CompareTo(b.distance)));

        for (int i = 0; i < n && struck.Count < maxTargets; i++)
        {
            var h = hits[i].collider.GetComponentInParent<Health>();
            if (h == null || h.IsDead || h.team == owner.Health.team || struck.Contains(h)) continue;
            struck.Add(h);
            Vector3 point = hits[i].distance > 0f ? hits[i].point : hits[i].collider.ClosestPoint(origin);
            HitTarget(h, point, finisher);
        }

        // Промах по стене — короткая тряска, чтобы удар ощущался
        if (struck.Count == 0 && n > 0)
        {
            for (int i = 0; i < n; i++)
            {
                if (hits[i].collider.GetComponentInParent<PlayerCombat>() != null) continue;
                if (hits[i].collider.isTrigger) continue;
                owner.Controller.Shake(cameraShake * 0.3f, 0.08f);
                break;
            }
        }
    }

    void HitTarget(Health target, Vector3 point, bool finisher)
    {
        var status = owner.Status;
        float dmg = finisher ? finisherDamage : damage;
        dmg = Mathf.Max(1f, dmg + Random.Range(-damageSpread, damageSpread));
        float bonusFragments = 0f;
        bool crit = false, executed = false;

        if (status.ConsumeCharge(ChargeType.EmpoweredHit, out float emp))
        {
            dmg += emp;
            bonusFragments += 1f;
            CombatVfx.Flash(point, 0.35f, CombatVfx.EmberColor, 0.25f);
        }
        if (status.ConsumeCharge(ChargeType.CritHit, out _)) { dmg *= 2f; crit = true; }
        dmg *= status.GetMultiplier(StatType.MeleeDamage);

        if (status.GetCharges(ChargeType.ExecuteHit, out float threshold) > 0)
        {
            status.ConsumeCharge(ChargeType.ExecuteHit, out _);
            if (target.Normalized <= threshold)
            {
                dmg = target.Current + target.Block + 1f;
                executed = true;
                owner.Ember.Gain(1);
                CombatVfx.Flash(point, 0.8f, CombatVfx.BloodColor, 0.4f);
            }
            else dmg += 10f;
        }

        Vector3 dir = view.forward; dir.y = 0f; dir.Normalize();
        var info = new DamageInfo
        {
            amount = dmg,
            source = owner.gameObject,
            sourceTeam = owner.Health.team,
            kind = DamageKind.Melee,
            point = point,
            direction = dir,
            knockback = finisher ? finisherKnockback : knockback,
            stun = finisher ? finisherStun : 0f,
            isCritical = crit || executed,
            ignoreDefenses = executed,
        };
        var result = target.TakeDamage(info);
        if (result.ignored) return;

        var kb = target.GetComponentInParent<IKnockbackReceiver>();
        if (kb != null && info.knockback > 0f) kb.ApplyKnockback(dir * info.knockback, info.stun);

        owner.Ember.RegisterHit(target, finisher, bonusFragments);
        if (result.killed) owner.NotifyKill(target);

        CombatVfx.Flash(point, crit ? 0.4f : 0.22f, crit ? CombatVfx.HolyColor : CombatVfx.BloodColor, 0.18f);
        HitStop.Do(finisher || crit ? finisherHitStop : hitStop);
        owner.Controller.Shake(cameraShake * (finisher ? 1.5f : 1f), 0.12f);
        owner.Controller.Kick(new Vector2(comboIndex == 0 ? -0.6f : 0.6f, -0.5f));
        OnHit?.Invoke(target, result, finisher);
    }

    void OnDrawGizmosSelected()
    {
        if (view == null) return;
        Gizmos.color = new Color(1f, 0.4f, 0.1f, 0.5f);
        Gizmos.DrawWireSphere(view.position + view.forward * range, radius);
    }
}
