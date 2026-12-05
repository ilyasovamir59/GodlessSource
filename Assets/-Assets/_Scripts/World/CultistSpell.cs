using UnityEngine;

/// <summary>
/// Заклинание культиста: тёмный сгусток летит к игроку (слегка доворачивает), от него можно увернуться.
/// Попадание — Cultist.ApplySpell: урон, медленный толчок, оглушение с головокружением, минус Огонёк.
/// Упирается в стену — гаснет.
/// </summary>
public class CultistSpell : MonoBehaviour
{
    public float speed = 7f;
    public float turnRate = 55f;   // град/с — от сгустка можно отойти в сторону
    public float lifetime = 4f;
    public float hitRadius = 0.7f;

    Cultist caster;
    PlayerCombat target;
    Vector3 dir;
    float born;
    Material mat;
    Transform core;

    public static void Launch(Cultist caster, Vector3 from, PlayerCombat target)
    {
        var go = new GameObject("CultistSpell");
        go.transform.position = from;
        var s = go.AddComponent<CultistSpell>();
        s.caster = caster;
        s.target = target;
        Vector3 aim = target.View.position - Vector3.up * 0.35f;
        s.dir = (aim - from).normalized;
        s.born = Time.time;
        s.Build();
        if (Sfx.Has(SoundKeys.CardType(CardType.Curse))) Sfx.Play(SoundKeys.CardType(CardType.Curse), from, 0.7f, 0.8f, 2f, 25f);
    }

    void Build()
    {
        var sphere = GameObject.CreatePrimitive(PrimitiveType.Sphere);
        Destroy(sphere.GetComponent<Collider>());
        core = sphere.transform;
        core.SetParent(transform, false);
        core.localScale = Vector3.one * 0.32f;
        mat = CombatVfx.CreateTransparentMaterial(new Color(0.45f, 0.12f, 0.65f, 0.85f));
        var mr = sphere.GetComponent<MeshRenderer>();
        mr.sharedMaterial = mat;
        mr.shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.Off;
        var light = gameObject.AddComponent<Light>();
        light.type = LightType.Point;
        light.color = new Color(0.55f, 0.2f, 0.8f);
        light.range = 4f;
        light.intensity = 2f;
    }

    void Update()
    {
        float dt = Time.deltaTime;
        if (target == null || Time.time - born > lifetime) { Fizzle(); return; }
        Vector3 aim = target.View.position - Vector3.up * 0.35f;
        Vector3 want = (aim - transform.position).normalized;
        dir = Vector3.RotateTowards(dir, want, turnRate * Mathf.Deg2Rad * dt, 0f);
        Vector3 step = dir * speed * dt;

        if (Physics.SphereCast(transform.position, 0.12f, dir, out RaycastHit hit, step.magnitude, ~0, QueryTriggerInteraction.Ignore))
        {
            bool isTarget = hit.collider.transform.IsChildOf(target.transform);
            bool isCaster = caster != null && hit.collider.transform.IsChildOf(caster.transform);
            if (!isTarget && !isCaster && hit.collider.GetComponentInParent<Actor>() == null) { Fizzle(); return; }
        }
        transform.position += step;

        // Пульсирует
        float pulse = 1f + Mathf.Sin(Time.time * 18f) * 0.15f;
        core.localScale = Vector3.one * 0.32f * pulse;
        if (Random.value < dt * 20f) CombatVfx.Flash(transform.position, 0.12f, CombatVfx.CurseColor * 0.8f, 0.25f);

        if ((aim - transform.position).sqrMagnitude < hitRadius * hitRadius)
        {
            if (caster != null) caster.ApplySpell(target, transform.position - dir * 2f);
            Destroy(gameObject);
        }
    }

    void Fizzle()
    {
        CombatVfx.Flash(transform.position, 0.4f, CombatVfx.CurseColor, 0.3f);
        Destroy(gameObject);
    }

    void OnDestroy() { if (mat != null) Destroy(mat); }
}
