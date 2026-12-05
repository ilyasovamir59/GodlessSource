using UnityEngine;

/// <summary>
/// Выносливость игрока. Тратится на бег (в секунду), прыжок и удары кинжалом,
/// восстанавливается после короткой паузы. На нуле — «одышка»: бежать нельзя,
/// пока шкала не наберёт exhaustedRecover; прыжок и удар требуют хотя бы половину своей цены.
/// Шкала — в CombatHUD (видна всегда, гаснет, когда полна и боя нет).
/// </summary>
[DisallowMultipleComponent]
public class PlayerStamina : MonoBehaviour
{
    public float maxStamina = 100f;
    [Tooltip("Units per second")]
    public float regenRate = 26f;
    [Tooltip("Seconds after spending before regeneration starts")]
    public float regenDelay = 0.9f;
    [Tooltip("Regeneration while walking (fraction of regenRate)")]
    [Range(0f, 1f)] public float walkingRegen = 0.7f;

    [Header("Costs")]
    [Tooltip("Units per second of sprint")]
    public float sprintCost = 15f;
    public float jumpCost = 14f;
    public float attackCost = 11f;
    public float finisherCost = 15f;

    [Header("Exhaustion")]
    [Tooltip("After hitting zero, sprint returns at this fraction")]
    [Range(0f, 1f)] public float exhaustedRecover = 0.3f;

    public float Current { get; private set; }
    public float Normalized => maxStamina > 0f ? Current / maxStamina : 0f;
    public bool Exhausted { get; private set; }

    /// <summary>Не хватило выносливости (для вспышки шкалы).</summary>
    public event System.Action OnDenied;

    FirstPersonController controller;
    float lastSpend = -10f;

    void Awake()
    {
        Current = maxStamina;
        controller = GetComponent<FirstPersonController>();
    }

    void OnEnable() { if (controller != null) controller.OnJump += HandleJump; }
    void OnDisable() { if (controller != null) controller.OnJump -= HandleJump; }

    void HandleJump() => Spend(jumpCost);

    public bool CanSpend(float cost) => !Exhausted && Current >= cost * 0.5f;

    /// <summary>Потратить (на ноль — одышка). Возвращает false, если не хватало даже половины.</summary>
    public bool TrySpend(float cost)
    {
        if (!CanSpend(cost)) { OnDenied?.Invoke(); return false; }
        Spend(cost);
        return true;
    }

    public void Spend(float cost)
    {
        if (cost <= 0f) return;
        Current = Mathf.Max(0f, Current - cost);
        lastSpend = Time.time;
        if (Current <= 0f) Exhausted = true;
    }

    public void Restore(float amount) => Current = Mathf.Min(maxStamina, Current + Mathf.Max(0f, amount));

    void Update()
    {
        float dt = Time.deltaTime;
        bool sprinting = controller != null && controller.IsSprinting
                         && controller.HorizontalVelocity.magnitude > controller.walkSpeed * 0.8f;
        if (sprinting) Spend(sprintCost * dt);
        else if (Time.time - lastSpend >= regenDelay)
        {
            bool moving = controller != null && controller.HorizontalVelocity.sqrMagnitude > 1f;
            Current = Mathf.Min(maxStamina, Current + regenRate * (moving ? walkingRegen : 1f) * dt);
        }
        if (Exhausted && Current >= maxStamina * exhaustedRecover) Exhausted = false;

        if (controller != null)
        {
            controller.canSprint = !Exhausted && Current > 1f;
            controller.canJump = CanSpend(jumpCost);
        }
    }
}
