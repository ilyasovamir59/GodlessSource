using System.Collections.Generic;
using UnityEngine;

/// <summary>
/// Все звуки игры: набор именованных групп (ключ → клипы + громкость + разброс высоты).
/// Лежит в Assets/Resources/SoundLibrary.asset, заполняется Tools ▸ Audio ▸ Setup Sound Design.
/// Код обращается по ключам из <see cref="SoundKeys"/>.
/// </summary>
[CreateAssetMenu(menuName = "Game/Sound Library")]
public class SoundLibrary : ScriptableObject
{
    [System.Serializable]
    public class Group
    {
        public string key;
        public AudioClip[] clips;
        [Range(0f, 1.5f)] public float volume = 1f;
        public Vector2 pitch = new Vector2(0.95f, 1.05f);
    }

    [Range(0f, 1f)] public float sfxVolume = 1f;
    [Range(0f, 1f)] public float ambienceVolume = 1f;
    public List<Group> groups = new List<Group>();

    static SoundLibrary instance;
    Dictionary<string, Group> map;

    public static SoundLibrary Instance
    {
        get
        {
            if (instance == null) instance = Resources.Load<SoundLibrary>("SoundLibrary");
            return instance;
        }
    }

    public Group Get(string key)
    {
        if (map == null || map.Count != groups.Count)
        {
            map = new Dictionary<string, Group>();
            foreach (var g in groups) if (g != null && !string.IsNullOrEmpty(g.key)) map[g.key] = g;
        }
        return map.TryGetValue(key, out var r) && r.clips != null && r.clips.Length > 0 ? r : null;
    }

    void OnValidate() => map = null;
}

/// <summary>Ключи групп звуков.</summary>
public static class SoundKeys
{
    // Окружение
    public const string AmbForest = "amb.forest", AmbForestRain = "amb.forest.rain", AmbForestStorm = "amb.forest.storm";
    public const string AmbInterior = "amb.interior", AmbInteriorRain = "amb.interior.rain", AmbInteriorStorm = "amb.interior.storm";
    public const string AmbForestDay = "amb.forest.day", AmbForestDayRain = "amb.forest.day.rain", AmbForestDayStorm = "amb.forest.day.storm";
    public const string AmbInteriorDay = "amb.interior.day", AmbInteriorDayRain = "amb.interior.day.rain", AmbInteriorDayStorm = "amb.interior.day.storm";
    public const string Crows = "amb.crows", BranchSnap = "amb.branch", Thunder = "amb.thunder", Frogs = "amb.frogs", Drip = "amb.drip";

    // Шаги: step.<surface>.<walk|run|jump|land>[.chain]
    public static string Step(Surface s, string kind, bool chain = false) =>
        $"step.{s.ToString().ToLowerInvariant()}.{kind}{(chain ? ".chain" : "")}";

    // Кинжал игрока
    public const string DaggerSwing = "dagger.swing", DaggerHit = "dagger.hit", DaggerDraw = "dagger.draw", DaggerSheath = "dagger.sheath";
    // Игрок
    public const string PlayerHurt = "player.hurt", PlayerBlocked = "player.blocked", PlayerParry = "player.parry",
        PlayerDeath = "player.death", Heartbeat = "player.heartbeat", EmberGain = "player.ember", CardFail = "card.fail";
    // Враги
    public const string EnemySwing = "enemy.swing", EnemyAlertSoldier = "enemy.alert.soldier", EnemyAlertSkeleton = "enemy.alert.skeleton",
        EnemyHurtArmor = "enemy.hurt.armor", EnemyHurtBone = "enemy.hurt.bone",
        EnemyDeathBody = "enemy.death.body", EnemyDeathBones = "enemy.death.bones", EnemyWeaponDrop = "enemy.weapondrop";
    // Мир
    public const string DoorOpen = "door.open", DoorClose = "door.close", ChestUnlock = "chest.unlock", ChestOpen = "chest.open";
    // Карты: card.<id>, card.type.<attack|defense|junk|curse>
    public static string Card(string id) => "card." + id;
    public static string CardType(CardType t) => "card.type." + t.ToString().ToLowerInvariant();
}
