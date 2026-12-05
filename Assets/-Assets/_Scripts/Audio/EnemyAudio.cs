using UnityEngine;

/// <summary>
/// Звуки врага. Вешается Tools ▸ Combat ▸ Setup Enemies (или сам из SimpleMeleeEnemy, если нет).
///   • шаги по пройденному расстоянию и поверхности; Armored — с бряцанием кольчуги, Bones — сухой стук костей;
///   • заметил игрока: солдат вынимает меч, скелет хрустит костями;
///   • свист удара перед попаданием; ответ тела на попадание; смерть (падение тела / рассыпающиеся кости).
/// </summary>
[RequireComponent(typeof(SimpleMeleeEnemy))]
public class EnemyAudio : MonoBehaviour
{
    public enum Body { Armored, Bones }

    public Body body = Body.Armored;
    [Tooltip("Meters per step when walking")]
    public float strideLength = 1.35f;
    [Range(0f, 1f)] public float footstepVolume = 0.6f;
    public float pitch = 1f;

    SimpleMeleeEnemy enemy;
    Health health;
    Vector3 lastPos;
    float distanceAcc;

    void Awake()
    {
        enemy = GetComponent<SimpleMeleeEnemy>();
        health = GetComponent<Health>();
        lastPos = transform.position;
    }

    void OnEnable()
    {
        enemy.OnAlert += OnAlert;
        enemy.OnWindup += OnWindup;
        health.OnDeath += OnDeath;
    }

    void OnDisable()
    {
        enemy.OnAlert -= OnAlert;
        enemy.OnWindup -= OnWindup;
        health.OnDeath -= OnDeath;
    }

    Vector3 Chest => transform.position + Vector3.up * 1.3f;

    void Update()
    {
        if (health.IsDead) return;
        Vector3 d = transform.position - lastPos; d.y = 0f;
        lastPos = transform.position;
        float moved = d.magnitude;
        if (moved > 1f) { distanceAcc = 0f; return; } // телепорт / рывок от отбрасывания
        distanceAcc += moved;
        float speed = enemy.CurrentSpeed;
        bool run = speed > enemy.walkSpeed * 1.4f;
        float stride = strideLength * (run ? 1.5f : 1f);
        if (distanceAcc >= stride)
        {
            distanceAcc = 0f;
            Step(run);
        }
    }

    void Step(bool run)
    {
        var surface = Sfx.DetectSurface(transform.position, transform);
        bool chain = body == Body.Armored;
        // Скелет: камень (сухой стук) на земле и траве, свои звуки на дереве и в воде
        if (body == Body.Bones && (surface == Surface.Grass || surface == Surface.Dirt)) surface = Surface.Stone;
        string kind = run ? "run" : "walk";
        string key = SoundKeys.Step(surface, kind, chain);
        if (!Sfx.Has(key)) key = SoundKeys.Step(surface, kind);
        if (!Sfx.Has(key)) key = SoundKeys.Step(Surface.Dirt, "walk");
        float vol = footstepVolume * (body == Body.Bones ? 0.55f : 1f);
        float p = pitch * (body == Body.Bones ? 1.35f : 0.9f);
        Sfx.Play(key, transform.position, vol, p, 1.5f, 22f);
    }

    void OnAlert()
    {
        Sfx.Play(body == Body.Bones ? SoundKeys.EnemyAlertSkeleton : SoundKeys.EnemyAlertSoldier, Chest, 1f, pitch, 2f, 30f);
    }

    void OnWindup()
    {
        // Свист — за ~0.2 с до удара
        float delay = Mathf.Max(0f, enemy.windupTime - 0.22f);
        float p = pitch * (body == Body.Bones ? 1.05f : 0.82f);
        Sfx.PlayDelayed(SoundKeys.EnemySwing, Chest, delay, 0.9f, p);
    }

    /// <summary>Отклик тела на попадание (вызывает PlayerAudio при ударе кинжалом).</summary>
    public void PlayHurt(Vector3 point)
    {
        if (body == Body.Bones) Sfx.Play(SoundKeys.EnemyHurtBone, point, 0.7f, pitch * 1.3f);
        else Sfx.Play(SoundKeys.EnemyHurtArmor, point, 0.45f, pitch * 1.1f);
    }

    void OnDeath(DamageInfo info)
    {
        if (body == Body.Bones)
        {
            Sfx.Play(SoundKeys.EnemyDeathBones, Chest, 1f, pitch * 1.15f);
            Sfx.PlayDelayed(SoundKeys.EnemyDeathBones, transform.position, 0.35f, 0.8f, pitch * 0.95f);
            Sfx.PlayDelayed(SoundKeys.Step(Surface.Stone, "land"), transform.position, 0.5f, 0.8f, 1.2f);
        }
        else
        {
            Sfx.PlayDelayed(SoundKeys.EnemyDeathBody, transform.position, 0.4f, 1f, pitch * 0.85f);
            Sfx.PlayDelayed(SoundKeys.EnemyWeaponDrop, transform.position, 0.55f, 0.7f, pitch * 0.9f);
        }
    }
}
