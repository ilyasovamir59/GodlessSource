using System.Collections.Generic;
using System.Linq;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;

/// <summary>
/// Tools ▸ Audio ▸ Setup Sound Design
///   • собирает Assets/Resources/SoundLibrary.asset из фэнтези-пака (-Sounds/OGG Files) и природных звуков;
///   • травяные шаги игрока (из FirstPersonController) переносит в библиотеку — дальше шаги ведёт PlayerAudio;
///   • вешает PlayerAudio на игрока и EnemyAudio на врагов (солдат — доспех, скелет — кости);
///   • ставит зоны реверберации: «лес» на весь мир и «комната» в каждом маленьком домике.
/// Вызывается также из Tools ▸ Combat ▸ Setup Combat.
/// </summary>
public static class SoundSetupTool
{
    const string LibPath = "Assets/Resources/SoundLibrary.asset";
    const string S = "Assets/-Assets/-Sounds/";
    const string P = S + "OGG Files/";
    const string Steps = P + "SFX/Footsteps/";
    const string Sword = P + "SFX/Attacks/Sword Attacks Hits and Blocks/";
    const string Spells = P + "SFX/Spells/";
    const string Doors = P + "SFX/Doors Gates and Chests/";
    const string Loops = P + "BGS Loops/";

    [MenuItem("Tools/Audio/Setup Sound Design")]
    static void Menu()
    {
        if (EditorApplication.isPlayingOrWillChangePlaymode) { Debug.LogError("[SoundSetup] Exit Play Mode."); return; }
        SetupAll();
        var scene = EditorSceneManager.GetActiveScene();
        EditorSceneManager.MarkSceneDirty(scene);
        EditorSceneManager.SaveScene(scene);
    }

    public static void SetupAll()
    {
        var lib = BuildLibrary(out int groups, out int missing);
        int enemies = SetupEnemies();
        bool player = SetupPlayer(lib);
        int zones = SetupReverb();
        AssetDatabase.SaveAssets();
        Debug.Log($"[SoundSetup] Library: {groups} groups ({missing} missing files), enemies: {enemies}, player: {(player ? "yes" : "no")}, reverb zones: {zones}.");
    }

    /// <summary>Добавить в библиотеку дневные петли окружения (без пересборки остального).</summary>
    public static int EnsureDayAmbience()
    {
        var lib = AssetDatabase.LoadAssetAtPath<SoundLibrary>(LibPath);
        if (lib == null) return 0;
        var add = new (string key, float vol, string path)[]
        {
            (SoundKeys.AmbForestDay, 0.6f, Loops + "Forest Day/Forest Day.ogg"),
            (SoundKeys.AmbForestDayRain, 0.6f, Loops + "Forest Day/Forest Day Rain.ogg"),
            (SoundKeys.AmbForestDayStorm, 0.65f, Loops + "Forest Day/Forest Day Storm.ogg"),
            (SoundKeys.AmbInteriorDay, 0.55f, Loops + "Interior Day/Inside Day.ogg"),
            (SoundKeys.AmbInteriorDayRain, 0.55f, Loops + "Interior Day/Inside Day Rain.ogg"),
            (SoundKeys.AmbInteriorDayStorm, 0.6f, Loops + "Interior Day/Inside Day Storm.ogg"),
        };
        var groups = lib.groups.Where(g => !add.Any(a => a.key == g.key)).ToList();
        int n = 0;
        foreach (var a in add)
        {
            var c = AssetDatabase.LoadAssetAtPath<AudioClip>(a.path);
            if (c == null) { Debug.LogWarning("[SoundSetup] Missing: " + a.path); continue; }
            groups.Add(new SoundLibrary.Group { key = a.key, clips = new[] { c }, volume = a.vol, pitch = Vector2.one });
            n++;
        }
        lib.groups = groups;
        EditorUtility.SetDirty(lib);
        return n;
    }

    // ---------------- Библиотека ----------------
    static SoundLibrary BuildLibrary(out int groupCount, out int missing)
    {
        if (!AssetDatabase.IsValidFolder("Assets/Resources")) AssetDatabase.CreateFolder("Assets", "Resources");
        var lib = AssetDatabase.LoadAssetAtPath<SoundLibrary>(LibPath);
        if (lib == null) { lib = ScriptableObject.CreateInstance<SoundLibrary>(); AssetDatabase.CreateAsset(lib, LibPath); }

        // Травяные шаги: берём те, что были у игрока (или из прошлой версии библиотеки)
        var grass = new List<AudioClip>();
        var fpc = Object.FindFirstObjectByType<FirstPersonController>(FindObjectsInactive.Include);
        if (fpc != null && fpc.footstepClips != null) grass.AddRange(fpc.footstepClips.Where(c => c != null));
        if (grass.Count == 0)
        {
            var old = lib.groups.FirstOrDefault(g => g.key == SoundKeys.Step(Surface.Grass, "walk"));
            if (old != null && old.clips != null) grass.AddRange(old.clips.Where(c => c != null));
        }

        missing = 0;
        var groups = new List<SoundLibrary.Group>();
        int miss = 0;
        void G(string key, float vol, float pMin, float pMax, params string[] paths)
        {
            var clips = new List<AudioClip>();
            foreach (var path in paths)
            {
                var c = AssetDatabase.LoadAssetAtPath<AudioClip>(path);
                if (c != null) clips.Add(c);
                else { miss++; Debug.LogWarning("[SoundSetup] Missing: " + path); }
            }
            if (clips.Count > 0) groups.Add(new SoundLibrary.Group { key = key, clips = clips.ToArray(), volume = vol, pitch = new Vector2(pMin, pMax) });
        }
        void GC(string key, float vol, float pMin, float pMax, IEnumerable<AudioClip> clips)
        {
            var arr = clips.Where(c => c != null).ToArray();
            if (arr.Length > 0) groups.Add(new SoundLibrary.Group { key = key, clips = arr, volume = vol, pitch = new Vector2(pMin, pMax) });
        }
        string[] N(string prefix, int count, string ext = ".ogg") => Enumerable.Range(1, count).Select(i => $"{prefix} {i}{ext}").ToArray();

        // Окружение: ночь — мрачнее
        G(SoundKeys.AmbForest, 0.6f, 1f, 1f, Loops + "Forest Night/Forest Night.ogg");
        G(SoundKeys.AmbForestRain, 0.6f, 1f, 1f, Loops + "Forest Night/Forest Night Rain.ogg");
        G(SoundKeys.AmbForestStorm, 0.65f, 1f, 1f, Loops + "Forest Night/Forest Night Storm.ogg");
        G(SoundKeys.AmbInterior, 0.55f, 1f, 1f, Loops + "Interior Night/Inside Night.ogg");
        G(SoundKeys.AmbInteriorRain, 0.55f, 1f, 1f, Loops + "Interior Night/Inside Night Rain.ogg");
        G(SoundKeys.AmbInteriorStorm, 0.6f, 1f, 1f, Loops + "Interior Night/Inside Night Storm.ogg");
        // Днём — светлее (по DayNightCycle)
        G(SoundKeys.AmbForestDay, 0.6f, 1f, 1f, Loops + "Forest Day/Forest Day.ogg");
        G(SoundKeys.AmbForestDayRain, 0.6f, 1f, 1f, Loops + "Forest Day/Forest Day Rain.ogg");
        G(SoundKeys.AmbForestDayStorm, 0.65f, 1f, 1f, Loops + "Forest Day/Forest Day Storm.ogg");
        G(SoundKeys.AmbInteriorDay, 0.55f, 1f, 1f, Loops + "Interior Day/Inside Day.ogg");
        G(SoundKeys.AmbInteriorDayRain, 0.55f, 1f, 1f, Loops + "Interior Day/Inside Day Rain.ogg");
        G(SoundKeys.AmbInteriorDayStorm, 0.6f, 1f, 1f, Loops + "Interior Day/Inside Day Storm.ogg");
        G(SoundKeys.Crows, 0.5f, 0.88f, 1.02f, S + "crow-calls.wav");
        G(SoundKeys.BranchSnap, 0.75f, 0.85f, 1.05f, S + "branch-snap.wav");
        G(SoundKeys.Thunder, 0.55f, 0.8f, 1f, S + "thunder-distant.wav");
        G(SoundKeys.Frogs, 0.4f, 0.95f, 1.05f, S + "frogs-pond.wav");
        G(SoundKeys.Drip, 0.35f, 0.9f, 1.1f, S + "water-drip-cave.wav");

        // Шаги
        foreach (var surf in new[] { "Dirt", "Stone", "Wood", "Water" })
        {
            var s = (Surface)System.Enum.Parse(typeof(Surface), surf);
            string d = Steps + surf + "/" + surf;
            G(SoundKeys.Step(s, "walk"), 0.7f, 0.92f, 1.08f, N(d + " Walk", 5));
            G(SoundKeys.Step(s, "run"), 0.75f, 0.95f, 1.08f, N(d + " Run", 5));
            G(SoundKeys.Step(s, "jump"), 0.6f, 0.95f, 1.05f, d + " Jump.ogg");
            G(SoundKeys.Step(s, "land"), 0.8f, 0.92f, 1.05f, d + " Land.ogg");
            G(SoundKeys.Step(s, "walk", true), 0.7f, 0.92f, 1.08f, N(d + " Chain Walk", 5));
            G(SoundKeys.Step(s, "run", true), 0.75f, 0.95f, 1.08f, N(d + " Chain Run", 5));
            G(SoundKeys.Step(s, "land", true), 0.85f, 0.92f, 1.05f, d + " Chain Land.ogg");
        }
        // Трава: шаги игрока из ассета травы; прыжок/кольчуга — как по земле
        string dirt = Steps + "Dirt/Dirt";
        if (grass.Count > 0)
        {
            GC(SoundKeys.Step(Surface.Grass, "walk"), 0.8f, 0.9f, 1.1f, grass);
            GC(SoundKeys.Step(Surface.Grass, "run"), 0.9f, 1.0f, 1.15f, grass);
        }
        else
        {
            G(SoundKeys.Step(Surface.Grass, "walk"), 0.6f, 0.92f, 1.08f, N(dirt + " Walk", 5));
            G(SoundKeys.Step(Surface.Grass, "run"), 0.65f, 0.95f, 1.08f, N(dirt + " Run", 5));
        }
        G(SoundKeys.Step(Surface.Grass, "jump"), 0.5f, 0.95f, 1.05f, dirt + " Jump.ogg");
        G(SoundKeys.Step(Surface.Grass, "land"), 0.7f, 0.92f, 1.05f, dirt + " Land.ogg");
        G(SoundKeys.Step(Surface.Grass, "walk", true), 0.65f, 0.92f, 1.08f, N(dirt + " Chain Walk", 5));
        G(SoundKeys.Step(Surface.Grass, "run", true), 0.7f, 0.95f, 1.08f, N(dirt + " Chain Run", 5));
        G(SoundKeys.Step(Surface.Grass, "land", true), 0.8f, 0.92f, 1.05f, dirt + " Chain Land.ogg");

        // Кинжал — лёгкий клинок: выше тоном и тише меча
        G(SoundKeys.DaggerSwing, 0.5f, 1.25f, 1.45f, N(Sword + "Sword Attack", 3));
        G(SoundKeys.DaggerHit, 0.8f, 1.05f, 1.2f, N(Sword + "Sword Impact Hit", 3));
        G(SoundKeys.DaggerDraw, 0.5f, 1.25f, 1.4f, N(Sword + "Sword Unsheath", 2));
        G(SoundKeys.DaggerSheath, 0.5f, 1.25f, 1.4f, N(Sword + "Sword Sheath", 2));

        // Игрок
        G(SoundKeys.PlayerHurt, 0.9f, 0.78f, 0.9f, N(Sword + "Sword Impact Hit", 3));
        G(SoundKeys.PlayerBlocked, 0.8f, 0.95f, 1.05f, N(Sword + "Sword Blocked", 3));
        G(SoundKeys.PlayerParry, 1f, 0.95f, 1.05f, N(Sword + "Sword Parry", 3));
        G(SoundKeys.PlayerDeath, 0.9f, 0.65f, 0.7f, S + "thunder-distant.wav");
        G(SoundKeys.Heartbeat, 0.8f, 1f, 1f, S + "wake/freesound_community-heartbeat-54250.mp3");
        G(SoundKeys.EmberGain, 0.22f, 1.3f, 1.5f, N(P + "SFX/Torch/Light Torch", 2));
        G(SoundKeys.CardFail, 0.35f, 0.6f, 0.7f, N(P + "SFX/Chopping and Mining/chop", 4));

        // Враги
        G(SoundKeys.EnemySwing, 0.8f, 0.95f, 1.05f, N(Sword + "Sword Attack", 3));
        G(SoundKeys.EnemyAlertSoldier, 0.8f, 0.85f, 0.95f, N(Sword + "Sword Unsheath", 2));
        G(SoundKeys.EnemyAlertSkeleton, 0.7f, 1.3f, 1.5f, S + "branch-snap.wav");
        G(SoundKeys.EnemyHurtArmor, 0.5f, 0.95f, 1.05f, N(Sword + "Sword Blocked", 3));
        G(SoundKeys.EnemyHurtBone, 0.6f, 1.0f, 1.15f, N(P + "SFX/Chopping and Mining/mine", 5));
        G(SoundKeys.EnemyDeathBody, 1f, 0.95f, 1.05f, Steps + "Dirt/Dirt Chain Land.ogg");
        G(SoundKeys.EnemyDeathBones, 0.9f, 0.9f, 1.1f, N(P + "SFX/Chopping and Mining/mine", 5));
        G(SoundKeys.EnemyWeaponDrop, 0.6f, 0.75f, 0.85f, N(Sword + "Sword Blocked", 3));

        // Мир
        G(SoundKeys.DoorOpen, 0.8f, 0.93f, 1.05f, N(Doors + "Door Open", 2));
        G(SoundKeys.DoorClose, 0.8f, 0.93f, 1.05f, N(Doors + "Door Close", 2));
        G(SoundKeys.ChestUnlock, 0.7f, 0.95f, 1.05f, Doors + "Lock Unlock.ogg");
        G(SoundKeys.ChestOpen, 0.85f, 0.95f, 1.05f, N(Doors + "Chest Open", 2));

        // Карты — у каждой свой голос
        G(SoundKeys.Card("Slash"), 0.7f, 0.95f, 1.05f, N(Spells + "Firespray", 2));
        G(SoundKeys.Card("SmolderingBlade"), 0.7f, 0.95f, 1.05f, N(Spells + "Firebuff", 2));
        G(SoundKeys.Card("Lunge"), 0.7f, 1.1f, 1.2f, N(Spells + "Fireball", 3));
        G(SoundKeys.Card("AshWave"), 0.8f, 0.75f, 0.85f, N(Spells + "Wave Attack", 2));
        G(SoundKeys.Card("Execution"), 0.8f, 0.72f, 0.8f, N(Spells + "Firebuff", 2));
        G(SoundKeys.Card("Flurry"), 0.6f, 1.2f, 1.3f, N(Spells + "Firebuff", 2));
        G(SoundKeys.Card("BrandOfHeresy"), 0.8f, 0.7f, 0.8f, N(Spells + "Spell Impact", 3));
        G(SoundKeys.Card("HollowEcho"), 0.7f, 0.65f, 0.75f, N(Spells + "Ice Barrage", 2));
        G(SoundKeys.Card("SacrificialAsh"), 0.7f, 0.68f, 0.75f, N(Spells + "Fireball", 3));
        G(SoundKeys.Card("ShieldOfFaith"), 0.7f, 0.95f, 1.05f, N(Spells + "Rock Wall", 2));
        G(SoundKeys.Card("Parry"), 0.5f, 1.3f, 1.4f, N(Spells + "Ice Wall", 2));
        G(SoundKeys.Card("Repulsion"), 0.8f, 0.95f, 1.05f, N(Spells + "Rock Meteor Throw", 2));
        G(SoundKeys.Card("ShadowStep"), 0.7f, 0.8f, 0.9f, N(Spells + "Ice Throw", 2));
        G(SoundKeys.Card("Penance"), 0.5f, 0.78f, 0.85f, N(Spells + "Waterspray", 2));
        G(SoundKeys.CardType(CardType.Attack), 0.7f, 0.95f, 1.05f, N(Spells + "Fireball", 3));
        G(SoundKeys.CardType(CardType.Defense), 0.7f, 0.95f, 1.05f, N(Spells + "Rock Wall", 2));
        G(SoundKeys.CardType(CardType.Junk), 0.4f, 1.25f, 1.35f, N(Spells + "Spell Impact", 3));
        G(SoundKeys.CardType(CardType.Curse), 0.7f, 0.55f, 0.65f, N(Spells + "Spell Impact", 3));

        missing = miss;
        lib.groups = groups;
        EditorUtility.SetDirty(lib);
        groupCount = groups.Count;

        // Длинные петли — потоком, чтобы не держать в памяти
        foreach (var g in groups.Where(g => g.key.StartsWith("amb.forest") || g.key.StartsWith("amb.interior")))
            foreach (var c in g.clips) SetStreaming(c);
        return lib;
    }

    static void SetStreaming(AudioClip clip)
    {
        var imp = AssetImporter.GetAtPath(AssetDatabase.GetAssetPath(clip)) as AudioImporter;
        if (imp == null) return;
        var s = imp.defaultSampleSettings;
        if (s.loadType == AudioClipLoadType.Streaming) return;
        s.loadType = AudioClipLoadType.Streaming;
        imp.defaultSampleSettings = s;
        imp.SaveAndReimport();
    }

    // ---------------- Объекты сцены ----------------
    static int SetupEnemies()
    {
        int n = 0;
        foreach (var e in Object.FindObjectsByType<SimpleMeleeEnemy>(FindObjectsInactive.Include, FindObjectsSortMode.None))
        {
            var a = e.GetComponent<EnemyAudio>();
            if (a == null) a = Undo.AddComponent<EnemyAudio>(e.gameObject);
            Undo.RecordObject(a, "Setup Sound");
            bool bones = e.name.ToLowerInvariant().Contains("skeleton");
            a.body = bones ? EnemyAudio.Body.Bones : EnemyAudio.Body.Armored;
            a.strideLength = bones ? 1.2f : 1.35f;
            a.footstepVolume = bones ? 0.7f : 0.6f;
            n++;
        }
        return n;
    }

    static bool SetupPlayer(SoundLibrary lib)
    {
        var fpc = Object.FindFirstObjectByType<FirstPersonController>(FindObjectsInactive.Include);
        if (fpc == null) return false;
        if (fpc.GetComponent<PlayerAudio>() == null) Undo.AddComponent<PlayerAudio>(fpc.gameObject);
        // Шаги теперь играет PlayerAudio (по поверхности) — свои клипы контроллера отключаем
        if (fpc.footstepClips != null && fpc.footstepClips.Length > 0)
        {
            Undo.RecordObject(fpc, "Setup Sound");
            fpc.footstepClips = new AudioClip[0];
        }
        return true;
    }

    static int SetupReverb()
    {
        int n = 0;
        // Лес на весь мир
        var world = GameObject.Find("Reverb_World");
        if (world == null) { world = new GameObject("Reverb_World"); Undo.RegisterCreatedObjectUndo(world, "Setup Sound"); }
        var fpc = Object.FindFirstObjectByType<FirstPersonController>(FindObjectsInactive.Include);
        world.transform.position = fpc != null ? fpc.transform.position : Vector3.zero;
        var wz = world.GetComponent<AudioReverbZone>();
        if (wz == null) wz = Undo.AddComponent<AudioReverbZone>(world);
        wz.reverbPreset = AudioReverbPreset.Forest;
        wz.minDistance = 500f;
        wz.maxDistance = 600f;
        n++;

        // Комната в каждом маленьком домике группы «houses» (зоны — в отдельном корне: у домов огромный масштаб)
        var zonesRoot = GameObject.Find("Reverb_Houses");
        if (zonesRoot == null) { zonesRoot = new GameObject("Reverb_Houses"); Undo.RegisterCreatedObjectUndo(zonesRoot, "Setup Sound"); }
        foreach (var houses in Object.FindObjectsByType<Transform>(FindObjectsInactive.Include, FindObjectsSortMode.None).Where(t => t.name.ToLowerInvariant() == "houses"))
        {
            foreach (Transform h in houses)
            {
                string name = h.name.ToLowerInvariant();
                if (!name.StartsWith("house") && !name.Contains("destroyed house")) continue;
                var r = h.GetComponent<Renderer>();
                if (r == null) continue;
                string zoneName = "Reverb_" + h.name;
                var zt = zonesRoot.transform.Find(zoneName);
                GameObject z = zt != null ? zt.gameObject : null;
                if (z == null)
                {
                    z = new GameObject(zoneName);
                    Undo.RegisterCreatedObjectUndo(z, "Setup Sound");
                    z.transform.SetParent(zonesRoot.transform, false);
                }
                z.transform.position = r.bounds.center;
                var az = z.GetComponent<AudioReverbZone>();
                if (az == null) az = Undo.AddComponent<AudioReverbZone>(z);
                float radius = Mathf.Min(r.bounds.extents.x, r.bounds.extents.z);
                az.reverbPreset = name.Contains("destroyed") ? AudioReverbPreset.Stoneroom : AudioReverbPreset.Room;
                az.minDistance = Mathf.Max(1f, radius * 0.7f);
                az.maxDistance = Mathf.Max(2f, radius * 1.1f);
                n++;
            }
        }
        return n;
    }
}
