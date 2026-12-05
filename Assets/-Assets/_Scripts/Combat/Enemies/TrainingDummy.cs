using System.Collections;
using UnityEngine;

/// <summary>
/// Манекен для проверки урона и карт. Не атакует, после «смерти» восстанавливается.
/// Даёт Огонёк как обычный враг (с анти-фарм лимитом EmberResource).
/// </summary>
[RequireComponent(typeof(Health), typeof(StatusController))]
public class TrainingDummy : MonoBehaviour, IKnockbackReceiver
{
    public float respawnDelay = 3f;
    [Tooltip("Visual part that wobbles when hit")]
    public Transform visual;

    Health health;
    float wobbleVel;
    Vector3 wobbleAxis;
    float wobbleAngle;

    void Awake()
    {
        health = GetComponent<Health>();
        health.team = Team.Enemy;
        if (visual == null && transform.childCount > 0) visual = transform.GetChild(0);
    }

    void OnEnable()
    {
        health.OnDamaged += HandleDamaged;
        health.OnDeath += HandleDeath;
    }

    void OnDisable()
    {
        health.OnDamaged -= HandleDamaged;
        health.OnDeath -= HandleDeath;
    }

    void HandleDamaged(DamageInfo info, DamageResult r) => Push(info.direction, 8f + r.dealt);

    public void ApplyKnockback(Vector3 velocity, float stun) => Push(velocity, velocity.magnitude * 4f);

    void Push(Vector3 dir, float strength)
    {
        dir.y = 0f;
        if (dir.sqrMagnitude < 0.001f) return;
        wobbleAxis = Vector3.Cross(Vector3.up, dir.normalized);
        wobbleVel += Mathf.Min(strength, 40f) * 6f;
    }

    void Update()
    {
        if (visual == null) return;
        // Пружина: отклонение возвращается к нулю
        wobbleVel += (-wobbleAngle * 120f - wobbleVel * 9f) * Time.deltaTime;
        wobbleAngle += wobbleVel * Time.deltaTime;
        wobbleAngle = Mathf.Clamp(wobbleAngle, -35f, 35f);
        visual.localRotation = Quaternion.AngleAxis(wobbleAngle, transform.InverseTransformDirection(wobbleAxis.sqrMagnitude > 0 ? wobbleAxis : Vector3.right));
    }

    void HandleDeath(DamageInfo info)
    {
        StartCoroutine(Respawn());
    }

    IEnumerator Respawn()
    {
        if (visual != null) visual.gameObject.SetActive(false);
        CombatVfx.Flash(transform.position + Vector3.up, 1f, CombatVfx.EmberColor, 0.4f);
        yield return new WaitForSeconds(respawnDelay);
        if (visual != null) visual.gameObject.SetActive(true);
        health.Revive();
        GetComponent<StatusController>().ClearAll();
    }
}
