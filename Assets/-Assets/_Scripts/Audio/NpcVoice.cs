using UnityEngine;

/// <summary>
/// Голос жителя, жительницы, торговца или рыцаря (клипы — VoiceLibrary).
///   • герой подошёл — короткая реплика (приветствие, торговец зазывает, рыцарь бурчит), потом долгая пауза;
///   • герой стоит вплотную — раздражённая реплика («оставь меня в покое»);
///   • рыцарь в бою с героем — угрозы («бросай оружие»).
/// Одновременно говорит только один человек (общая пауза), мёртвые и убегающие молчат.
/// Вешается в WorldPopulation при появлении (тип определяется сам: MerchantTrade, Villager.female, рыцарь).
/// </summary>
public class NpcVoice : MonoBehaviour
{
    public enum Kind { Auto, Man, Woman, Merchant, Knight }
    public Kind kind = Kind.Auto;
    public float greetRange = 4.5f, annoyRange = 1.8f, hostileRange = 14f;
    public Vector2 cooldown = new Vector2(35f, 80f);

    static float globalNext;
    AudioSource src;
    Transform player;
    Villager villager;
    SimpleMeleeEnemy knight;
    Health health;
    float next, closeSince = -1f;
    AudioClip last;

    public static NpcVoice Attach(GameObject go, Kind k = Kind.Auto)
    {
        var v = go.GetComponent<NpcVoice>() ?? go.AddComponent<NpcVoice>();
        if (k != Kind.Auto) v.kind = k;
        return v;
    }

    void Start()
    {
        villager = GetComponent<Villager>();
        knight = GetComponent<SimpleMeleeEnemy>();
        health = GetComponent<Health>();
        if (kind == Kind.Auto)
        {
            if (GetComponent<MerchantTrade>() != null) kind = Kind.Merchant;
            else if (villager != null) kind = villager.female ? Kind.Woman : Kind.Man;
            else if (knight != null) kind = Kind.Knight;
            else kind = Kind.Man;
        }
        var pc = FindFirstObjectByType<PlayerCombat>();
        player = pc != null ? pc.transform : null;
        src = gameObject.AddComponent<AudioSource>();
        src.playOnAwake = false;
        src.spatialBlend = 1f;
        src.rolloffMode = AudioRolloffMode.Linear;
        src.minDistance = 3f; src.maxDistance = 22f;
        src.dopplerLevel = 0f;
        src.pitch = kind == Kind.Knight ? Random.Range(0.94f, 1.02f) : Random.Range(0.96f, 1.05f);
        next = Time.time + Random.Range(2f, 8f);
    }

    bool Silent =>
        (health != null && health.IsDead) || (villager != null && (villager.IsDead || villager.IsFleeing || villager.IsHidden))
        || (knight != null && knight.IsDead) || TutorialUI.Showing;

    void Update()
    {
        if (player == null || src == null || Time.time < next) return;
        var lib = VoiceLibrary.Instance;
        if (lib == null) { enabled = false; return; }
        if (Silent || src.isPlaying) { next = Time.time + 0.5f; return; }
        float d = Vector3.Distance(player.position, transform.position);

        // Рыцарь дерётся с героем — угрозы, чаще остальных реплик
        if (kind == Kind.Knight && knight != null && knight.InCombat && knight.Target != null && knight.Target.IsPlayer)
        {
            if (d < hostileRange && Say(lib.knightHostile, lib, true)) { next = Time.time + Random.Range(7f, 13f); return; }
            next = Time.time + 1f;
            return;
        }

        if (d < annoyRange) { if (closeSince < 0f) closeSince = Time.time; }
        else closeSince = -1f;
        if (closeSince > 0f && Time.time - closeSince > 2.5f)
        {
            var set = kind == Kind.Knight ? lib.knightAnnoyed : kind == Kind.Woman ? lib.womanAnnoyed : lib.manAnnoyed;
            if (Say(set, lib, false)) { closeSince = -1f; next = Time.time + Random.Range(12f, 20f); return; }
        }
        if (d < greetRange)
        {
            AudioClip[] set;
            switch (kind)
            {
                case Kind.Merchant: set = Random.value < 0.7f ? lib.merchantCall : lib.manGreet; break;
                case Kind.Woman: set = lib.womanGreet; break;
                case Kind.Knight: set = lib.knightCalm; break;
                default: set = lib.manGreet; break;
            }
            if (Say(set, lib, false)) { next = Time.time + Random.Range(cooldown.x, cooldown.y); return; }
        }
        next = Time.time + 0.4f;
    }

    /// <summary>Сказать что-то из набора. force — не ждать общей паузы (угрозы в бою).</summary>
    bool Say(AudioClip[] set, VoiceLibrary lib, bool force)
    {
        if (!force && Time.time < globalNext) return false;
        var clip = VoiceLibrary.Pick(set, last);
        if (clip == null) return false;
        last = clip;
        float vol = lib.volume * (SoundLibrary.Instance != null ? SoundLibrary.Instance.sfxVolume : 1f);
        src.clip = clip;
        src.volume = vol;
        src.Play();
        globalNext = Time.time + clip.length / Mathf.Max(0.5f, src.pitch) + 1.5f;
        return true;
    }

    /// <summary>Торговец: реплика, когда герой открыл торговлю.</summary>
    public void GreetNow()
    {
        var lib = VoiceLibrary.Instance;
        if (lib == null || src == null || src.isPlaying || Silent) return;
        if (Say(kind == Kind.Merchant ? lib.merchantCall : kind == Kind.Woman ? lib.womanGreet : lib.manGreet, lib, true))
            next = Time.time + Random.Range(cooldown.x, cooldown.y);
    }
}
