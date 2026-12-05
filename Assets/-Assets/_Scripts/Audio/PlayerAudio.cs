using UnityEngine;

/// <summary>
/// Звуки игрока. Добавляется сам (PlayerCombat.Start), ссылок не требует.
///   • шаги по поверхности (трава / земля / дерево / камень / вода), бег, прыжок, приземление;
///   • кинжал: достать, убрать, взмах (лёгкий, выше тоном), попадание;
///   • урон, блок, парирование, смерть; сердцебиение при низком здоровье;
///   • розыгрыш карт (у каждой карты свой звук), нехватка Огонька, получение Огонька.
/// </summary>
public class PlayerAudio : MonoBehaviour
{
    [Range(0f, 1f)] public float footstepVolume = 0.55f;
    [Tooltip("Heartbeat starts below this health share")]
    [Range(0f, 1f)] public float heartbeatHealth = 0.35f;

    FirstPersonController fpc;
    PlayerCombat combat;
    CardCombatController cards;
    MeleeWeapon hookedWeapon;
    AudioSource heartbeat;
    float heartbeatTarget;

    void Start()
    {
        fpc = GetComponent<FirstPersonController>();
        combat = GetComponent<PlayerCombat>();
        cards = GetComponent<CardCombatController>();

        if (fpc != null)
        {
            fpc.OnFootstep += OnFootstep;
            fpc.OnJump += OnJump;
            fpc.OnLand += OnLand;
        }
        if (combat != null)
        {
            combat.OnArmed += OnArmed;
            combat.OnSheathChanged += OnSheath;
            combat.OnParrySuccess += () => Sfx.Play(SoundKeys.PlayerParry, Ear, 1f);
            combat.Health.OnDamaged += OnDamaged;
            combat.Health.OnDeath += _ => OnDeath();
            if (combat.Ember != null) combat.Ember.OnGained += n => Sfx.Play2D(SoundKeys.EmberGain, 0.8f);
        }
        if (cards != null)
        {
            cards.OnCardPlayed += OnCardPlayed;
            cards.OnPlayFailed += (slot, reason) => Sfx.Play2D(SoundKeys.CardFail, 0.7f);
        }
        HookWeapon();
    }

    Vector3 Ear => combat != null ? combat.View.position : transform.position + Vector3.up * 1.6f;
    Vector3 Feet => transform.position;

    // ---------- Шаги ----------
    void OnFootstep()
    {
        if (fpc == null || !fpc.IsGrounded) return;
        var surface = Sfx.DetectSurface(Feet, transform);
        bool run = fpc.IsSprinting;
        float vol = footstepVolume * (fpc.IsCrouching ? 0.45f : run ? 1.15f : 1f);
        string key = SoundKeys.Step(surface, run ? "run" : "walk");
        if (!Sfx.Has(key)) key = SoundKeys.Step(surface, "walk");
        Sfx.Play(key, Feet, vol, 1f, 1f, 15f);
    }

    void OnJump()
    {
        var surface = Sfx.DetectSurface(Feet, transform);
        Sfx.Play(SoundKeys.Step(surface, "jump"), Feet, footstepVolume * 0.8f, 1f, 1f, 15f);
    }

    void OnLand(float speed)
    {
        var surface = Sfx.DetectSurface(Feet, transform);
        float vol = footstepVolume * Mathf.Clamp(speed / 8f, 0.6f, 1.4f);
        Sfx.Play(SoundKeys.Step(surface, "land"), Feet, vol, 1f, 1f, 15f);
    }

    // ---------- Кинжал ----------
    void HookWeapon()
    {
        var w = combat != null ? combat.Weapon : null;
        if (w == hookedWeapon) return;
        if (hookedWeapon != null) { hookedWeapon.OnSwing -= OnSwing; hookedWeapon.OnHit -= OnHit; }
        hookedWeapon = w;
        if (w != null) { w.OnSwing += OnSwing; w.OnHit += OnHit; }
    }

    void OnArmed()
    {
        HookWeapon();
        Sfx.Play(SoundKeys.DaggerDraw, Ear, 0.9f);
    }

    void OnSheath(bool drawn)
    {
        // Звук в момент, когда рука у ножен (≈ четверть клипа)
        Sfx.PlayDelayed(drawn ? SoundKeys.DaggerDraw : SoundKeys.DaggerSheath, Ear, drawn ? 0.12f : 0.25f, 0.9f);
    }

    void OnSwing(bool finisher, float hitDelay)
    {
        // Свист чуть раньше момента попадания
        float delay = Mathf.Max(0f, hitDelay - 0.12f);
        Sfx.PlayDelayed(SoundKeys.DaggerSwing, Ear, delay, finisher ? 1f : 0.8f, finisher ? 0.88f : 1f);
    }

    void OnHit(Health target, DamageResult result, bool finisher)
    {
        if (target == null || result.ignored) return;
        Vector3 p = TargetQuery.Center(target);
        if (result.parried || (result.dealt <= 0f && result.blocked > 0f))
        {
            Sfx.Play(SoundKeys.PlayerBlocked, p, 0.8f, 1.15f);
            return;
        }
        Sfx.Play(SoundKeys.DaggerHit, p, finisher ? 1f : 0.85f, finisher ? 0.92f : 1.05f);
        // Тело врага отвечает своим звуком (кость / доспех)
        var enemyAudio = target.GetComponent<EnemyAudio>();
        if (enemyAudio != null) enemyAudio.PlayHurt(p);
    }

    // ---------- Урон ----------
    void OnDamaged(DamageInfo info, DamageResult r)
    {
        if (r.ignored) return;
        if (r.parried) return; // звук парирования — через OnParrySuccess
        if (r.dealt <= 0f && r.blocked > 0f) { Sfx.Play(SoundKeys.PlayerBlocked, Ear, 1f); return; }
        if (r.dealt > 0f)
        {
            Sfx.Play(SoundKeys.PlayerHurt, Ear, Mathf.Clamp(r.dealt / 8f, 0.6f, 1.1f));
            if (r.blocked > 0f) Sfx.Play(SoundKeys.PlayerBlocked, Ear, 0.5f);
        }
    }

    void OnDeath()
    {
        Sfx.Play2D(SoundKeys.PlayerDeath, 1f);
        heartbeatTarget = 0f;
    }

    // ---------- Карты ----------
    void OnCardPlayed(CardInstance card)
    {
        if (card == null || card.definition == null) return;
        string key = SoundKeys.Card(card.definition.id);
        if (!Sfx.Has(key)) key = SoundKeys.CardType(card.definition.type);
        // Звук в момент срабатывания (толчок левой руки)
        Sfx.PlayDelayed(key, Ear + (combat != null ? combat.View.forward : transform.forward) * 0.8f,
            Mathf.Max(0f, card.definition.releaseDelay - 0.05f), 1f);
    }

    // ---------- Сердцебиение ----------
    void Update()
    {
        if (combat != null && combat.Weapon != hookedWeapon) HookWeapon();
        if (combat == null || combat.Health == null) return;

        float hp = combat.Health.Normalized;
        if (!combat.Health.IsDead) heartbeatTarget = hp < heartbeatHealth ? Mathf.Lerp(1f, 0.35f, hp / heartbeatHealth) : 0f;

        if (heartbeatTarget > 0.01f && heartbeat == null)
        {
            var g = Sfx.Library != null ? Sfx.Library.Get(SoundKeys.Heartbeat) : null;
            if (g == null) return;
            heartbeat = gameObject.AddComponent<AudioSource>();
            heartbeat.clip = g.clips[0];
            heartbeat.loop = true;
            heartbeat.spatialBlend = 0f;
            heartbeat.volume = 0f;
            heartbeat.Play();
        }
        if (heartbeat != null)
        {
            var g = Sfx.Library.Get(SoundKeys.Heartbeat);
            float max = g != null ? g.volume * Sfx.Library.sfxVolume : 0.8f;
            heartbeat.volume = Mathf.MoveTowards(heartbeat.volume, heartbeatTarget * max, Time.deltaTime * 0.6f);
            heartbeat.pitch = 1f + (1f - hp) * 0.25f; // чем хуже — тем чаще
            if (heartbeatTarget <= 0.01f && heartbeat.volume <= 0.001f) { Destroy(heartbeat); heartbeat = null; }
        }
    }
}
