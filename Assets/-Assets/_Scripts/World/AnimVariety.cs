using UnityEngine;

/// <summary>
/// Разнообразие движений одной модели: второй вариант стойки (IdleVar) у части людей и быстрый бег (RunVar)
/// у части рыцарей — такие бегут заметно быстрее остальных. Параметры есть в контроллерах после
/// Tools ▸ World ▸ Apply New Content; нет параметра — компонент ничего не делает.
/// Значения повторно выставляются раз в несколько секунд: Animator сбрасывает параметры, когда его выключают.
/// </summary>
public class AnimVariety : MonoBehaviour
{
    [Range(0f, 1f)] public float altIdleChance = 0.5f;
    [Range(0f, 1f)] public float fastRunChance = 0.4f;
    [Tooltip("Run speed of the fast runners (m/s)")]
    public float fastRunSpeed = 4.7f;

    public bool AltIdle { get; private set; }
    public bool FastRunner { get; private set; }

    static readonly int IdleVarHash = Animator.StringToHash("IdleVar");
    static readonly int RunVarHash = Animator.StringToHash("RunVar");
    Animator animator;
    bool hasIdle, hasRun;
    float next;

    void Start()
    {
        animator = GetComponentInChildren<Animator>(true);
        if (animator == null || animator.runtimeAnimatorController == null) { enabled = false; return; }
        foreach (var p in animator.parameters)
        {
            if (p.nameHash == IdleVarHash) hasIdle = true;
            if (p.nameHash == RunVarHash) hasRun = true;
        }
        AltIdle = hasIdle && Random.value < altIdleChance;
        FastRunner = hasRun && Random.value < fastRunChance;
        if (FastRunner)
        {
            var e = GetComponent<SimpleMeleeEnemy>();
            if (e != null && e.runSpeed > 0f) e.runSpeed = Mathf.Max(e.runSpeed, fastRunSpeed);
        }
        if (!hasIdle && !hasRun) enabled = false;
        Apply();
    }

    void Update()
    {
        if (Time.time < next) return;
        next = Time.time + 3f;
        Apply();
    }

    void Apply()
    {
        if (animator == null || !animator.isActiveAndEnabled) return;
        if (hasIdle) animator.SetFloat(IdleVarHash, AltIdle ? 1f : 0f);
        if (hasRun) animator.SetFloat(RunVarHash, FastRunner ? 1f : 0f);
    }
}
