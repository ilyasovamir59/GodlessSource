using UnityEngine;

/// <summary>Шаги жителя по поверхности (тише и легче, чем у солдат), падение тела при смерти.</summary>
[RequireComponent(typeof(Villager))]
public class VillagerAudio : MonoBehaviour
{
    public float strideLength = 1.2f;
    [Range(0f, 1f)] public float footstepVolume = 0.35f;

    Villager villager;
    Health health;
    Vector3 lastPos;
    float acc;

    void Awake()
    {
        villager = GetComponent<Villager>();
        health = GetComponent<Health>();
        lastPos = transform.position;
    }

    void OnEnable() => health.OnDeath += OnDeath;
    void OnDisable() => health.OnDeath -= OnDeath;

    void Update()
    {
        if (villager.IsDead) return;
        Vector3 d = transform.position - lastPos; d.y = 0f;
        lastPos = transform.position;
        float m = d.magnitude;
        if (m > 1f) { acc = 0f; return; }
        acc += m;
        bool run = villager.IsRunning;
        if (acc < strideLength * (run ? 1.6f : 1f)) return;
        acc = 0f;
        // Далёкие шаги не считаем вовсе
        var l = Sfx.Listener;
        if (l != null && (l.position - transform.position).sqrMagnitude > 25f * 25f) return;
        var surface = Sfx.DetectSurface(transform.position, transform);
        string key = SoundKeys.Step(surface, run ? "run" : "walk");
        if (!Sfx.Has(key)) key = SoundKeys.Step(Surface.Dirt, "walk");
        Sfx.Play(key, transform.position, footstepVolume * (run ? 1.3f : 1f), Random.Range(1.02f, 1.12f), 1f, 16f);
    }

    void OnDeath(DamageInfo info)
    {
        Sfx.PlayDelayed(SoundKeys.EnemyDeathBody, transform.position, 0.45f, 0.6f, 1.15f);
    }
}
