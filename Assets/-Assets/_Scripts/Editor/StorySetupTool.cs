using System.Collections.Generic;
using System.Linq;
using UnityEditor;
using UnityEditor.Events;
using UnityEditor.SceneManagement;
using UnityEngine;
using UnityEngine.Animations;
using UnityEngine.Playables;

/// <summary>
/// Сюжет, Акт I — на копии основной сцены (основная PlayerScene не трогается).
///   Tools ▸ Story ▸ Create Act I Scene — копирует PlayerScene в Scenes/StoryScene_Act1, открывает и строит сюжет;
///   Tools ▸ Story ▸ Rebuild Act I — перестроить сюжет в открытой сюжетной сцене (корень «Story» пересоздаётся).
/// Что строится:
///   • поле боя у места пробуждения: тела воинов (солдаты и скелеты древней войны) и рыцарей (подмога, пришедшая недавно),
///     в позах павших, потрёпанные (тёмные грязные материалы), запечены в статичные меши — не оживают;
///     вокруг — заглушки: воткнутые мечи, копья, щиты, стрелы, знамёна, разбитый частокол, телега, кровь;
///   • 4 тела с записками (E — обыскать), побочное задание «Letters of the Fallen»;
///   • ручей: ближайшая к пути в деревню кромка воды, катсцена от третьего лица (модель героя на коленях у воды,
///     анимацию добавишь сам), рядом — тело путника и капюшон (заглушка-кубик);
///   • деревня: дом, из которого выглядывает мальчик (заглушки-капсулы), мать уводит его;
///   • задания основного сюжета Акта I и заготовка Акта II, журнал (J), маскировка капюшоном.
/// </summary>
public static class StorySetupTool
{
    const string SourceScene = "Assets/Scenes/PlayerScene.unity";
    const string StoryScene = "Assets/Scenes/StoryScene_Act1.unity";
    const string StoryDir = "Assets/-Assets/Story";
    const string QuestDir = StoryDir + "/Quests";
    const string CorpseDir = StoryDir + "/Corpses";
    const string MatDir = StoryDir + "/Materials";
    const string NpcDir = "Assets/-Assets/Prefabs/NPC";
    const string CardDir = "Assets/-Assets/Cards/Definitions";
    const string HeroModel = "Assets/-Assets/-Models/MainChar/3307cd15-9d33-4773-b742-89773e2b6eda/T-Pose (1).fbx";

    static System.Random rng;
    static Terrain terrain;
    static float waterY = 0.5f;
    static readonly Dictionary<Material, Material> worn = new Dictionary<Material, Material>();
    static readonly Dictionary<string, Material> ph = new Dictionary<string, Material>();
    static int meshCounter;

    // ======================================================================
    [MenuItem("Tools/Story/Create Act I Scene")]
    public static void CreateScene()
    {
        if (!EditorSceneManager.SaveCurrentModifiedScenesIfUserWantsTo()) return;
        if (AssetDatabase.LoadAssetAtPath<SceneAsset>(StoryScene) != null
            && !EditorUtility.DisplayDialog("Story", "StoryScene_Act1 already exists. Replace it with a fresh copy of PlayerScene?", "Replace", "Cancel"))
            return;
        AssetDatabase.DeleteAsset(StoryScene);
        if (!AssetDatabase.CopyAsset(SourceScene, StoryScene)) { Debug.LogError("[Story] Could not copy " + SourceScene); return; }
        EditorSceneManager.OpenScene(StoryScene, OpenSceneMode.Single);
        Build();
        AddToBuildSettings();
    }

    [MenuItem("Tools/Story/Rebuild Act I")]
    public static void RebuildMenu()
    {
        var scene = EditorSceneManager.GetActiveScene();
        if (scene.path != StoryScene)
        {
            EditorUtility.DisplayDialog("Story", "Open StoryScene_Act1 first (or use Create Act I Scene). PlayerScene is never changed by the story tools.", "OK");
            return;
        }
        Build();
    }

    /// <summary>
    /// Только тропа к реке (без пересборки Акта I — ручные правки сцены сохраняются):
    /// старая Trail_ToRiver заменяется, яблоня переезжает к тропе, тексты целей обновляются.
    /// </summary>
    [MenuItem("Tools/Story/Add River Trail")]
    public static void AddTrailMenu()
    {
        var scene = EditorSceneManager.GetActiveScene();
        if (scene.path != StoryScene) { EditorUtility.DisplayDialog("Story", "Open StoryScene_Act1 first.", "OK"); return; }
        rng = new System.Random(1608);
        ph.Clear();
        terrain = Terrain.activeTerrain;
        var water = GameObject.Find("water");
        if (water != null) waterY = water.transform.position.y;
        var root = GameObject.Find("Story");
        var battle = GameObject.Find("Battlefield");
        var stream = GameObject.Find("Stream");
        var tut = Object.FindFirstObjectByType<TutorialDirector>();
        if (root == null || battle == null || stream == null || tut == null) { Debug.LogWarning("[Story] Trail: rebuild Act I first."); return; }
        foreach (var g in Object.FindObjectsByType<TrailGuide>(FindObjectsInactive.Include, FindObjectsSortMode.None)) Object.DestroyImmediate(g.gameObject);
        Vector3 bank = tut.streamPoint != Vector3.zero ? tut.streamPoint : stream.transform.position;
        var pop = Object.FindFirstObjectByType<WorldPopulation>();
        var trail = BuildTrail(root.transform, battle.transform.position, bank, pop != null ? pop.church : null, tut);
        // Яблоня-заглушка из примитивов убрана
        foreach (var t in Object.FindObjectsByType<Transform>(FindObjectsInactive.Include, FindObjectsSortMode.None))
            if (t != null && t.name == "Apple tree (placeholder)") Object.DestroyImmediate(t.gameObject);
        tut.appleTree = null;
        EditorUtility.SetDirty(tut);
        SetObjective("awakening", "leave", "Leave the battlefield by the trodden path");
        SetObjective("reflection", "find_water", "Follow the path past the church to the river");
        EditorSceneManager.MarkSceneDirty(scene);
        EditorSceneManager.SaveScene(scene);
        AssetDatabase.SaveAssets();
    }

    static void SetObjective(string quest, string id, string text)
    {
        var q = AssetDatabase.LoadAssetAtPath<QuestDefinition>($"{QuestDir}/{quest}.asset");
        if (q == null || q.objectives == null) return;
        foreach (var o in q.objectives) if (o.id == id) o.text = text;
        EditorUtility.SetDirty(q);
    }

    /// <summary>Тестовые мертвецы у места пробуждения (из PlayerScene) — в сюжете бой начинается с обучения.</summary>
    static void RemoveTestEnemies()
    {
        foreach (var go in EditorSceneManager.GetActiveScene().GetRootGameObjects())
            if (go.name == "Enemy_DeadSoldier" || go.name == "Enemy_SkeletonWarrior")
            {
                Debug.Log("[Story] Removed test enemy " + go.name);
                Object.DestroyImmediate(go);
            }
    }

    static void AddToBuildSettings()
    {
        var list = EditorBuildSettings.scenes.ToList();
        if (list.Any(s => s.path == StoryScene)) return;
        list.Add(new EditorBuildSettingsScene(StoryScene, true));
        EditorBuildSettings.scenes = list.ToArray();
    }

    // ======================================================================
    static void Build()
    {
        rng = new System.Random(1607);
        worn.Clear(); ph.Clear(); meshCounter = 0;
        EnsureFolder("Assets/-Assets", "Story");
        EnsureFolder(StoryDir, "Quests");
        EnsureFolder(StoryDir, "Corpses");
        EnsureFolder(StoryDir, "Materials");
        foreach (var guid in AssetDatabase.FindAssets("t:Mesh", new[] { CorpseDir })) AssetDatabase.DeleteAsset(AssetDatabase.GUIDToAssetPath(guid));

        terrain = Terrain.activeTerrain;
        var water = GameObject.Find("water");
        if (water != null) waterY = water.transform.position.y;

        var old = GameObject.Find("Story");
        HeroPoseTool.CaptureFromScene(false);   // поза героя у ручья, как она стоит сейчас, переживает пересборку
        if (old != null) Object.DestroyImmediate(old);
        var root = new GameObject("Story").transform;

        var player = Object.FindFirstObjectByType<PlayerCombat>();
        if (player == null) { Debug.LogError("[Story] No player in the scene"); return; }
        Vector3 field = player.transform.position;
        var dagger = Object.FindFirstObjectByType<WeaponPickup>(FindObjectsInactive.Include);

        // ---- Задания, предметы, менеджеры ----
        var quests = CreateQuests();
        var hood = CreateHoodItem();
        var qm = new GameObject("QuestManager").AddComponent<QuestManager>();
        qm.transform.SetParent(root);
        qm.quests = quests;
        var uiGo = new GameObject("StoryUI", typeof(RectTransform));
        uiGo.transform.SetParent(root);
        uiGo.AddComponent<StoryUI>();
        var director = new GameObject("StoryDirector").AddComponent<StoryDirector>();
        director.transform.SetParent(root);
        director.battlefieldCenter = field;

        // ---- Обучение: ходьба, кинжал, 4 мертвеца, карты, колода, ещё 4 воина ----
        RemoveTestEnemies();
        var tut = new GameObject("TutorialDirector").AddComponent<TutorialDirector>();
        tut.transform.SetParent(root);
        tut.goodCard = AssetDatabase.LoadAssetAtPath<CardDefinition>(CardDir + "/02_SmolderingBlade.asset");
        tut.badCard = AssetDatabase.LoadAssetAtPath<CardDefinition>(CardDir + "/17_Tremor.asset");
        tut.emptyCard = AssetDatabase.LoadAssetAtPath<CardDefinition>(CardDir + "/15_Absorb.asset");
        var deadSoldier = AssetDatabase.LoadAssetAtPath<GameObject>(NpcDir + "/Monster_DeadSoldier.prefab");
        var skeleton = AssetDatabase.LoadAssetAtPath<GameObject>(NpcDir + "/Monster_SkeletonWarrior.prefab");
        tut.firstWave = new[] { deadSoldier, deadSoldier, skeleton, deadSoldier };
        tut.secondWave = new[] { skeleton, deadSoldier, skeleton, deadSoldier };
        tut.rewardCards = new[]
        {
            AssetDatabase.LoadAssetAtPath<CardDefinition>(CardDir + "/01_Slash.asset"),
            AssetDatabase.LoadAssetAtPath<CardDefinition>(CardDir + "/10_ShieldOfFaith.asset"),
        };
        director.tutorial = tut;
        // Огонёк: в начале 3, растёт медленно за убийства
        if (player.GetComponent<EmberGrowth>() == null) player.gameObject.AddComponent<EmberGrowth>();
        var deckUi = new GameObject("DeckUI", typeof(RectTransform)).AddComponent<DeckUI>();
        deckUi.transform.SetParent(root);

        // ---- Поле боя ----
        var battle = new GameObject("Battlefield").transform;
        battle.SetParent(root);
        battle.position = field;
        var corpses = PlaceCorpses(battle, field, dagger != null ? dagger.transform.position : field);
        PlaceBattleProps(battle, field, corpses);
        AddNotes(corpses);
        AddLoot(battle, corpses, field, dagger);

        // ---- Ручей и катсцена ----
        var villageZone = Object.FindObjectsByType<Settlement>(FindObjectsSortMode.None).FirstOrDefault(s => s.kind == Settlement.Kind.Village);
        Vector3 villagePos = villageZone != null ? villageZone.Center : field + Vector3.forward * 80f;
        BuildStream(root, field, villagePos, hood, out Vector3 streamPos);
        // Тропа мимо церкви к реке; яблоня — у тропы
        var popForTrail = Object.FindFirstObjectByType<WorldPopulation>();
        var trail = BuildTrail(root, field, streamPos, popForTrail != null ? popForTrail.church : null, tut);
        tut.appleTree = null;   // яблоня-заглушка из примитивов убрана
        tut.streamPoint = streamPos;

        // ---- Деревня: мальчик ----
        // Жительницы (модель женщины) — нужны и деревне, и Акту II
        var pop = Object.FindFirstObjectByType<WorldPopulation>();
        if (pop != null && pop.femalePrefab == null) FemaleVillagerSetupTool.Apply(pop);
        VillageBoyScene boyScene = null;
        if (villageZone != null) boyScene = BuildVillage(root, villageZone, streamPos);

        // ---- Города ----
        foreach (var town in Object.FindObjectsByType<Settlement>(FindObjectsSortMode.None).Where(s => s.kind == Settlement.Kind.Town))
        {
            var t = new GameObject("Trigger_Town_" + town.displayName).AddComponent<StoryTrigger>();
            t.transform.SetParent(root);
            t.transform.position = town.Center;
            t.zone = town;
            t.progressQuest = "those_who_hide";
            t.progressObjective = "find_town";
            var t2 = new GameObject("Trigger_Act2_" + town.displayName).AddComponent<StoryTrigger>();
            t2.transform.SetParent(root);
            t2.transform.position = town.Center;
            t2.zone = town;
            t2.requireActiveQuest = "the_watchers";
            t2.stayTime = 30f;
            t2.progressQuest = "the_watchers";
            t2.progressObjective = "look_around";
            BuildWatcher(root, town, pop);
        }

        // ---- Акт II: сожжённая деревня, церковь на холме ----
        if (villageZone != null) BuildVillageBurn(root, villageZone, boyScene, pop);
        BuildChurch(root, pop);

        AssetDatabase.SaveAssets();
        var scene = EditorSceneManager.GetActiveScene();
        EditorSceneManager.MarkSceneDirty(scene);
        EditorSceneManager.SaveScene(scene);
        Debug.Log($"[Story] Act I built in {scene.name}: {corpses.Count} bodies, stream at {streamPos:F0}, {quests.Length} quests.");
    }

    // ======================================================================
    // Задания
    static QuestDefinition[] CreateQuests()
    {
        var list = new List<QuestDefinition>();
        list.Add(Quest("awakening", "Awakening", true,
            "You open your eyes on an old battlefield, among the bodies of the fallen. You do not remember dying. You do not remember how long you have lain here. The banners have rotted and the steel has rusted... and yet some of the dead wear fresh armor.",
            "The field is behind you. The dead stay where they fell, as the dead should.",
            new[] { "reflection" }, 0,
            O("search", "Search the fallen around you", ObjectiveKind.Manual, 4),
            O("take_weapon", "Equip the dagger (inventory, I)", ObjectiveKind.EquipWeapon),
            O("kill", "Put the risen dead back to rest", ObjectiveKind.Manual, 4),
            O("cards", "Take the cards that fell from the dead", ObjectiveKind.Manual, 3),
            O("deck", "Raise your hand (Tab) and play the empty card", ObjectiveKind.Manual),
            O("second", "Survive the second rising", ObjectiveKind.Manual, 4),
            O("leave", "Leave the battlefield by the trodden path", ObjectiveKind.Manual)));
        list.Add(Quest("reflection", "The Reflection", true,
            "Your skin is cold, though you do not feel the cold. Your mouth is dry, though you do not feel thirst. There must be water nearby: wash the grave dirt from your face.",
            "The face in the water was not a living face. Better that no one sees it.",
            new[] { "those_who_hide" }, 0,
            O("find_water", "Follow the path past the church to the river", ObjectiveKind.Manual),
            O("look", "Look at your reflection", ObjectiveKind.Manual),
            O("find_hood", "Find something to hide your face", ObjectiveKind.HaveItem, 1, "hood"),
            O("wear_hood", "Wear the hood (inventory, I)", ObjectiveKind.WearItem, 1, "hood")));
        list.Add(Quest("those_who_hide", "Those Who Hide", true,
            "Smoke rises to the north east. Where there is smoke, there are people... and perhaps answers.",
            "Doors close when you pass. Children are pulled inside. You are what they fear in the dark.",
            new[] { "the_watchers" }, 0,
            O("reach_village", "Find the small village", ObjectiveKind.Manual),
            O("hear_boy", "Find out why the village is so quiet", ObjectiveKind.Manual),
            O("find_town", "Seek answers in a larger town", ObjectiveKind.Manual)));
        // ---- Акт II ----
        list.Add(Quest("the_watchers", "Eyes in the Crowd", true,
            "The town is loud and crowded, and no one looks twice at a hooded stranger. Almost no one.",
            "A letter to the Abbot. They have been following you since the ford... and they know about the little village by the stream.",
            new[] { "ashes" }, 0,
            O("look_around", "Walk the streets of the town", ObjectiveKind.Manual),
            O("spot_watcher", "Corner the man who keeps watching you", ObjectiveKind.Manual),
            O("read_report", "Read the letter he dropped", ObjectiveKind.ReadNotes, 1, "abbot_report")));
        list.Add(Quest("ashes", "Ashes by the Stream", true,
            "What shall be done with them, the letter asked. Return to the little village by the stream before the Church answers.",
            "The Church answered. The ones still breathing were taken to the church on the hill.",
            new[] { "the_abbots_flock" }, 0,
            O("return", "Return to the village by the stream", ObjectiveKind.Manual),
            O("find_boy", "Find the boy who called to his mother", ObjectiveKind.Manual),
            O("survivor", "Speak with the survivor", ObjectiveKind.Manual)));
        list.Add(Quest("the_abbots_flock", "The Abbots Flock", true,
            "The faithful who fall will not stay fallen, the hymn says. The Abbot waits for you on the hill... and so do his people.",
            "",
            new string[0], 0,
            O("reach_church", "Climb to the church on the hill", ObjectiveKind.Manual),
            O("faithful", "Survive the faithful", ObjectiveKind.Manual, 3),
            O("continue", "The story continues... (Act III in development)", ObjectiveKind.Manual)));
        list.Add(Quest("letters_of_the_fallen", "Letters of the Fallen", false,
            "The dead on the battlefield still carry their letters and orders. Perhaps their words will tell you what happened here.",
            "Old words from an old war. And one fresh order, sealed by the Church.",
            new string[0], 15,
            O("read", "Search the bodies for letters", ObjectiveKind.ReadNotes, 4, "fallen")));
        return list.ToArray();
    }

    static QuestObjective O(string id, string text, ObjectiveKind kind, int count = 1, string param = "")
        => new QuestObjective { id = id, text = text, kind = kind, count = count, param = param };

    static QuestDefinition Quest(string id, string title, bool main, string desc, string done, string[] next, int reward, params QuestObjective[] objectives)
    {
        string path = $"{QuestDir}/{id}.asset";
        var q = AssetDatabase.LoadAssetAtPath<QuestDefinition>(path);
        if (q == null) { q = ScriptableObject.CreateInstance<QuestDefinition>(); AssetDatabase.CreateAsset(q, path); }
        q.id = id; q.title = title; q.main = main; q.description = desc; q.completedText = done;
        q.nextQuests = next; q.rewardCoins = reward; q.objectives = objectives;
        EditorUtility.SetDirty(q);
        return q;
    }

    static ItemDefinition CreateHoodItem()
    {
        const string path = "Assets/-Assets/Items/hood.asset";
        if (!AssetDatabase.IsValidFolder("Assets/-Assets/Items")) AssetDatabase.CreateFolder("Assets/-Assets", "Items");
        var it = AssetDatabase.LoadAssetAtPath<ItemDefinition>(path);
        if (it == null) { it = ScriptableObject.CreateInstance<ItemDefinition>(); AssetDatabase.CreateAsset(it, path); }
        it.id = "hood"; it.displayName = "Hood"; it.category = ItemCategory.Clothing; it.hidesFace = true;
        it.description = "A worn traveller hood of coarse wool. Pulled low, it hides your face in shadow: people will not run from you at first sight.";
        it.color = new Color(0.32f, 0.27f, 0.22f); it.maxStack = 1; it.sellPrice = 3;
        EditorUtility.SetDirty(it);
        return it;
    }

    // ======================================================================
    // Тела
    /// <summary>
    /// Начало обучения: 4 ближайших к месту пробуждения тела можно обыскать (BattlefieldLoot).
    /// По порядку обыска: дикие яблоки, пусто, боярышник и монеты, в последнем — кинжал (до этого он спрятан).
    /// </summary>
    static void AddLoot(Transform battle, List<Corpse> corpses, Vector3 field, WeaponPickup dagger)
    {
        var free = corpses.Where(c => c.go.GetComponentInChildren<BodySearch>() == null)
                          .OrderBy(c => (c.hips - field).sqrMagnitude).Take(4).ToList();
        if (free.Count == 0) return;
        Debug.Log("[Story] Loot bodies at " + string.Join(", ", free.Select(c => Vector3.Distance(c.hips, field).ToString("0.0") + " m")));
        var loot = new GameObject("Tutorial loot").AddComponent<BattlefieldLoot>();
        loot.transform.SetParent(battle);
        loot.transform.position = field;
        var bodies = new List<LootBody>();
        foreach (var c in free)
        {
            var col = c.go.transform.Find("Collider");
            var lb = (col != null ? col.gameObject : c.go).AddComponent<LootBody>();
            lb.maxDistance = 3.2f;
            lb.group = loot;
            bodies.Add(lb);
        }
        loot.bodies = bodies.ToArray();
        var apples = AssetDatabase.LoadAssetAtPath<ItemDefinition>("Assets/-Assets/Items/wild_apples.asset");
        var hawthorn = AssetDatabase.LoadAssetAtPath<ItemDefinition>("Assets/-Assets/Items/hawthorn.asset");
        loot.finds = new[]
        {
            new BattlefieldLoot.Find { item = apples, count = 2 },
            new BattlefieldLoot.Find { line = "Only rust and bones." },
            new BattlefieldLoot.Find { item = hawthorn, count = 1, coins = 3 },
        };
        loot.dagger = dagger;
        if (dagger != null)
        {
            dagger.gameObject.SetActive(true);
            if (dagger.item == null)
            {
                dagger.item = AssetDatabase.LoadAssetAtPath<ItemDefinition>("Assets/-Assets/Items/dagger.asset");
                EditorUtility.SetDirty(dagger);
            }
        }
    }

    /// <summary>Яблоня по дороге к ручью (заглушка: ствол, крона, яблоки) — на ней обучение еде.</summary>
    static ForageSpot BuildAppleTree(Transform root, Vector3 field, Vector3 stream)
    {
        Vector3 dir = stream - field; dir.y = 0f;
        float len = dir.magnitude;
        if (len < 1f) return null;
        dir /= len;
        Vector3 side = Vector3.Cross(Vector3.up, dir);
        Vector3 pos = field + dir * Mathf.Min(len * 0.5f, 45f);
        foreach (float off in new[] { 3f, -3f, 5f, -5f, 1.5f, 8f, -8f })
        {
            var p = pos + side * off; p.y = H(p);
            if (p.y > waterY + 0.3f && !Blocked(p)) { pos = p; break; }
        }
        pos.y = H(pos);
        var g = new GameObject("Apple tree (placeholder)").transform;
        g.SetParent(root);
        g.position = pos;
        g.rotation = Quaternion.Euler(0f, R(0f, 360f), 0f);
        var trunk = Prim(PrimitiveType.Cylinder, g, "Trunk", "Wood", new Vector3(0.32f, 1.3f, 0.32f), true);
        trunk.transform.localPosition = Vector3.up * 1.3f;
        trunk.transform.localRotation = Quaternion.Euler(4f, 0f, 3f);
        foreach (var (lp, sc) in new[] { (new Vector3(0f, 3.1f, 0f), 2.6f), (new Vector3(0.8f, 2.7f, 0.3f), 1.7f), (new Vector3(-0.7f, 2.8f, -0.4f), 1.8f) })
        {
            var crown = Prim(PrimitiveType.Sphere, g, "Crown", "Leaves", Vector3.one * sc, false);
            crown.transform.localPosition = lp;
        }
        var spot = g.gameObject.AddComponent<ForageSpot>();
        spot.item = AssetDatabase.LoadAssetAtPath<ItemDefinition>("Assets/-Assets/Items/wild_apples.asset");
        spot.amount = new Vector2Int(2, 3);
        spot.regrowTime = 900f;
        spot.lookHeight = 2.0f;
        spot.radius = 1.4f;
        spot.maxDistance = 3.6f;
        for (int i = 0; i < 7; i++)
        {
            float a = i * 51f;
            var apple = Prim(PrimitiveType.Sphere, g, "Apple", "Apple", Vector3.one * 0.13f, false);
            apple.transform.localPosition = Quaternion.Euler(0f, a, 0f) * new Vector3(1.05f + R(-0.15f, 0.2f), 0f, 0f) + Vector3.up * R(2.0f, 2.6f);
        }
        return spot;
    }

    class Corpse { public GameObject go; public string kind; public Vector3 hips; }

    static List<Corpse> PlaceCorpses(Transform parent, Vector3 center, Vector3 dagger)
    {
        var soldier = AssetDatabase.LoadAssetAtPath<GameObject>(NpcDir + "/Monster_DeadSoldier.prefab");
        var skeleton = AssetDatabase.LoadAssetAtPath<GameObject>(NpcDir + "/Monster_SkeletonWarrior.prefab");
        var knight = AssetDatabase.LoadAssetAtPath<GameObject>(NpcDir + "/Knight.prefab");
        var res = new List<Corpse>();
        var used = new List<Vector3>();
        var group = new GameObject("Bodies").transform;
        group.SetParent(parent);
        // Рыцари пришли подмогой со стороны города — лежат кучнее, с одной стороны поля
        float knightSector = R(0f, 360f);
        var plan = new List<(GameObject prefab, string kind)>();
        for (int i = 0; i < 13; i++) plan.Add((soldier, "soldier"));
        for (int i = 0; i < 6; i++) plan.Add((skeleton, "skeleton"));
        for (int i = 0; i < 7; i++) plan.Add((knight, "knight"));
        int idx = 0;
        foreach (var (prefab, kind) in plan)
        {
            if (prefab == null) continue;
            for (int attempt = 0; attempt < 40; attempt++)
            {
                float ang = kind == "knight" ? knightSector + R(-40f, 40f) : R(0f, 360f);
                float dist = idx < 3 ? R(3f, 6.5f) : R(4f, 32f);   // пара тел совсем рядом с местом пробуждения
                Vector3 p = center + Quaternion.Euler(0f, ang, 0f) * Vector3.forward * dist;
                p.y = H(p);
                if (p.y < waterY + 0.1f) continue;
                if ((p - center).sqrMagnitude < 2.6f * 2.6f || (p - dagger).sqrMagnitude < 1.6f * 1.6f) continue;
                if (used.Any(u => (u - p).sqrMagnitude < 2.2f * 2.2f)) continue;
                if (Slope(p) > 28f || Blocked(p)) continue;
                var c = BuildCorpse(prefab, kind, p, group, idx);
                if (c != null) { res.Add(c); used.Add(p); idx++; }
                break;
            }
        }
        return res;
    }

    static Corpse BuildCorpse(GameObject prefab, string kind, Vector3 ground, Transform parent, int index)
    {
        var inst = (GameObject)Object.Instantiate(prefab);
        inst.transform.SetPositionAndRotation(Vector3.zero, Quaternion.identity);
        foreach (var a in inst.GetComponentsInChildren<Animator>()) a.enabled = false;
        var b = Bones(inst.transform);
        bool faceUp = R(0f, 1f) < 0.55f;
        PoseFallen(b, faceUp);

        float yaw = R(0f, 360f), roll = R(-30f, 30f);
        inst.transform.rotation = Quaternion.Euler(0f, yaw, 0f) * Quaternion.Euler(faceUp ? -90f : 90f, 0f, 0f) * Quaternion.AngleAxis(roll, Vector3.up);
        inst.transform.position = ground;
        // Ни одна часть тела не уходит под землю
        float lift = -10f;
        foreach (var (name, clear) in new[] { ("Hips", 0.13f), ("Spine1", 0.13f), ("Spine2", 0.12f), ("Head", 0.1f), ("LeftArm", 0.06f), ("RightArm", 0.06f),
                     ("LeftForeArm", 0.05f), ("RightForeArm", 0.05f), ("LeftHand", 0.04f), ("RightHand", 0.04f), ("LeftLeg", 0.06f), ("RightLeg", 0.06f), ("LeftFoot", 0.05f), ("RightFoot", 0.05f) })
            if (b.TryGetValue(name, out var t)) lift = Mathf.Max(lift, H(t.position) + clear - t.position.y);
        if (lift > -10f) inst.transform.position += Vector3.up * lift;

        var corpse = new GameObject($"Body_{kind}_{index:00}");
        corpse.transform.SetParent(parent);
        corpse.transform.position = ground;
        Bake(inst, corpse.transform, kind);

        // Коллайдер вдоль тела (таз → голова): для обыска и чтобы не проходить сквозь
        Vector3 hips = b.TryGetValue("Hips", out var h) ? h.position : ground;
        Vector3 head = b.TryGetValue("Head", out var hd) ? hd.position : hips + Vector3.forward;
        var col = new GameObject("Collider");
        col.transform.SetParent(corpse.transform);
        Vector3 mid = (hips + head) * 0.5f;
        Vector3 along = head - hips; along.y = 0f;
        col.transform.SetPositionAndRotation(mid, along.sqrMagnitude > 1e-4f ? Quaternion.LookRotation(along) : Quaternion.identity);
        var box = col.AddComponent<BoxCollider>();
        box.size = new Vector3(0.55f, 0.32f, Mathf.Max(0.6f, (head - hips).magnitude + 0.5f));
        Object.DestroyImmediate(inst);
        return new Corpse { go = corpse, kind = kind, hips = hips };
    }

    static Dictionary<string, Transform> Bones(Transform root)
    {
        var d = new Dictionary<string, Transform>();
        foreach (var t in root.GetComponentsInChildren<Transform>(true))
        {
            string n = t.name;
            int i = n.LastIndexOf(':');
            if (i >= 0) n = n.Substring(i + 1);
            if (!d.ContainsKey(n)) d[n] = t;
        }
        return d;
    }

    static void Aim(Transform bone, Transform child, Vector3 dir)
    {
        if (bone == null || child == null) return;
        Vector3 cur = child.position - bone.position;
        if (cur.sqrMagnitude < 1e-8f) return;
        bone.rotation = Quaternion.FromToRotation(cur, dir.normalized) * bone.rotation;
    }

    static Transform Child(Dictionary<string, Transform> b, Transform bone, params string[] names)
    {
        foreach (var n in names) if (b.TryGetValue(n, out var t)) return t;
        return bone != null && bone.childCount > 0 ? bone.GetChild(0) : null;
    }

    /// <summary>Поза павшего в «стоячей» системе модели (лицо +Z, левая сторона −X): руки раскинуты, ноги чуть врозь, голова набок.</summary>
    static void PoseFallen(Dictionary<string, Transform> b, bool faceUp)
    {
        if (b.TryGetValue("Spine", out var sp)) sp.rotation = Quaternion.AngleAxis(R(-15f, 15f), Vector3.up) * Quaternion.AngleAxis(R(-10f, 10f), Vector3.forward) * sp.rotation;
        if (b.TryGetValue("Spine1", out var sp1)) sp1.rotation = Quaternion.AngleAxis(R(-8f, 8f), Vector3.up) * sp1.rotation;
        for (int s = -1; s <= 1; s += 2)
        {
            string side = s < 0 ? "Left" : "Right";
            b.TryGetValue(side + "Arm", out var arm);
            b.TryGetValue(side + "ForeArm", out var fore);
            float a = R(0f, 1f) < 0.15f ? R(120f, 160f) : R(15f, 105f);
            Vector3 dir = new Vector3(s * Mathf.Sin(a * Mathf.Deg2Rad), -Mathf.Cos(a * Mathf.Deg2Rad), faceUp ? R(-0.35f, 0.45f) : R(-0.2f, 0.02f));   // ничком +Z смотрит в землю
            Aim(arm, fore, dir);
            if (fore != null)
            {
                Vector3 target = (faceUp ? new Vector3(-s * 0.5f, 0.2f, 1f) : new Vector3(-s * 0.4f, 0.6f, -0.05f)).normalized;
                Vector3 fdir = Vector3.RotateTowards(dir.normalized, target, R(0f, 75f) * Mathf.Deg2Rad, 0f);
                Aim(fore, Child(b, fore, side + "Hand"), fdir);
            }
            b.TryGetValue(side + "UpLeg", out var thigh);
            b.TryGetValue(side + "Leg", out var shin);
            float spread = R(4f, 22f);
            bool bent = faceUp && R(0f, 1f) < 0.3f;   // ничком колени не сгибаем — иначе тело встаёт «планкой»
            float knee = bent ? R(20f, 60f) : (faceUp ? R(0f, 10f) : 0f);
            Vector3 tdir = new Vector3(s * Mathf.Sin(spread * Mathf.Deg2Rad), -Mathf.Cos(spread * Mathf.Deg2Rad), 0f);
            tdir = Vector3.RotateTowards(tdir, Vector3.forward, knee * Mathf.Deg2Rad, 0f);
            Aim(thigh, shin, tdir);
            if (shin != null)
            {
                Vector3 sdir = Vector3.RotateTowards(tdir, new Vector3(0f, -1f, -0.6f).normalized, (bent ? knee * 1.6f : R(0f, 10f)) * Mathf.Deg2Rad, 0f);
                Aim(shin, Child(b, shin, side + "Foot"), sdir);
            }
        }
        if (b.TryGetValue("Head", out var head))
        {
            float turn = faceUp ? R(-60f, 60f) : (R(0f, 1f) < 0.5f ? R(-80f, -50f) : R(50f, 80f));   // ничком — щекой в землю
            head.rotation = Quaternion.AngleAxis(turn, Vector3.up) * Quaternion.AngleAxis(R(-20f, 15f), Vector3.right) * head.rotation;
        }
    }

    /// <summary>Запечь позу в статичные меши (без скелета и аниматора) с потрёпанными материалами.</summary>
    static void Bake(GameObject inst, Transform parent, string kind)
    {
        foreach (var smr in inst.GetComponentsInChildren<SkinnedMeshRenderer>())
        {
            if (smr.sharedMesh == null) continue;
            var mesh = new Mesh { name = $"Corpse_{kind}_{meshCounter}" };
            smr.BakeMesh(mesh, true);
            mesh.RecalculateBounds();
            AssetDatabase.CreateAsset(mesh, $"{CorpseDir}/corpse_{meshCounter++:000}.asset");
            var go = new GameObject(smr.name);
            go.transform.SetParent(parent, false);
            go.transform.SetPositionAndRotation(smr.transform.position, smr.transform.rotation);
            go.AddComponent<MeshFilter>().sharedMesh = mesh;
            var mr = go.AddComponent<MeshRenderer>();
            mr.sharedMaterials = smr.sharedMaterials.Select(Worn).ToArray();
            GameObjectUtility.SetStaticEditorFlags(go, StaticEditorFlags.BatchingStatic | StaticEditorFlags.OccluderStatic | StaticEditorFlags.OccludeeStatic);
        }
        foreach (var mf in inst.GetComponentsInChildren<MeshFilter>())
        {
            var mr0 = mf.GetComponent<MeshRenderer>();
            if (mr0 == null || mf.sharedMesh == null) continue;
            var go = new GameObject(mf.name);
            go.transform.SetParent(parent, false);
            go.transform.SetPositionAndRotation(mf.transform.position, mf.transform.rotation);
            go.transform.localScale = mf.transform.lossyScale;
            go.AddComponent<MeshFilter>().sharedMesh = mf.sharedMesh;
            go.AddComponent<MeshRenderer>().sharedMaterials = mr0.sharedMaterials.Select(Worn).ToArray();
        }
    }

    /// <summary>Потрёпанная копия материала: темнее, грязнее, без блеска (исходные материалы моделей не меняются).</summary>
    static Material Worn(Material m)
    {
        if (m == null) return null;
        if (worn.TryGetValue(m, out var w)) return w;
        string path = $"{MatDir}/{Sanitize(m.name)}_Worn.mat";
        w = AssetDatabase.LoadAssetAtPath<Material>(path);
        if (w == null) { w = new Material(m); AssetDatabase.CreateAsset(w, path); }
        else w.CopyPropertiesFromMaterial(m);
        var tint = new Color(0.6f, 0.53f, 0.46f, 1f);
        if (w.HasProperty("_BaseColor")) w.SetColor("_BaseColor", w.GetColor("_BaseColor") * tint);
        if (w.HasProperty("_Color")) w.SetColor("_Color", w.GetColor("_Color") * tint);
        if (w.HasProperty("_Smoothness")) w.SetFloat("_Smoothness", 0.05f);
        if (w.HasProperty("_Glossiness")) w.SetFloat("_Glossiness", 0.05f);
        EditorUtility.SetDirty(w);
        worn[m] = w;
        return w;
    }

    static string Sanitize(string s)
    {
        foreach (char c in System.IO.Path.GetInvalidFileNameChars()) s = s.Replace(c, '_');
        return s;
    }

    static void AddNotes(List<Corpse> corpses)
    {
        var notes = new (string kind, string title, string text, int coins)[]
        {
            ("soldier", "Unsent letter", "Mira,\nThey say the war will end at the ford. The priests walked through the camp tonight and blessed every blade. I did not feel blessed. I felt counted.\nKiss the little one for me. Tell him his father was not afraid.\n- T.", 4),
            ("soldier", "Bloodied orders", "To all companies of the line:\nHold the ford until the second bell. No man retreats. His Grace the Abbot has read the old prophecy to the captains: the faithful who fall here will not stay fallen.\nFight without fear.", 0),
            ("knight", "Sealed dispatch", "By order of the Church, to the relief column:\nRide to the old battlefield at the ford. Reports say the dead walk there again. If one of them walks and does not attack, do not harm him. Watch him. Report to the Abbot and to no one else.\nHe is the one we have waited for.", 9),
            ("skeleton", "Scrap of a hymn", "When the bell is silent and the field is red,\nthe one who fell shall walk among the dead.\nHe shall not speak, he shall not weep,\nand the faithful shall have him to keep.", 0),
        };
        var taken = new HashSet<Corpse>();
        foreach (var n in notes)
        {
            // Не самое ближнее к месту пробуждения тело — пусть поищет
            var c = corpses.Where(x => x.kind == n.kind && !taken.Contains(x)).Skip(1).FirstOrDefault()
                    ?? corpses.FirstOrDefault(x => x.kind == n.kind && !taken.Contains(x));
            if (c == null) continue;
            taken.Add(c);
            var col = c.go.transform.Find("Collider");
            var bs = (col != null ? col.gameObject : c.go).AddComponent<BodySearch>();
            bs.noteTitle = n.title;
            bs.noteText = n.text;
            bs.coins = n.coins;
            bs.maxDistance = 3.2f;
            c.go.name += " (letter)";
        }
    }

    // ======================================================================
    // Заглушки поля боя
    static void PlaceBattleProps(Transform parent, Vector3 center, List<Corpse> corpses)
    {
        var g = new GameObject("Placeholders (props)").transform;
        g.SetParent(parent);
        // Воткнутые мечи
        for (int i = 0; i < 10; i++) Sword(g, Around(center, 3f, 30f), R(5f, 28f));
        // Копья: воткнутые под углом или лежащие
        for (int i = 0; i < 9; i++)
        {
            Vector3 p = Around(center, 4f, 32f);
            bool lying = R(0f, 1f) < 0.45f;
            var spear = Prim(PrimitiveType.Cylinder, g, "Spear", "Wood", new Vector3(0.05f, 1.2f, 0.05f), false);
            spear.transform.rotation = Quaternion.Euler(0f, R(0f, 360f), 0f) * Quaternion.Euler(lying ? 88f : R(20f, 50f), 0f, 0f);
            spear.transform.position = p + (lying ? Vector3.up * 0.04f : spear.transform.up * 0.95f);
            var tip = Prim(PrimitiveType.Cube, spear.transform, "Tip", "Iron", new Vector3(0.9f, 0.18f, 0.25f), false);
            tip.transform.localPosition = new Vector3(0f, 1.05f, 0f);
        }
        // Щиты
        for (int i = 0; i < 7; i++)
        {
            Vector3 p = Around(center, 3f, 30f);
            bool lean = R(0f, 1f) < 0.4f;
            var sh = Prim(PrimitiveType.Cylinder, g, "Shield", R(0f, 1f) < 0.5f ? "Wood" : "Iron", new Vector3(0.62f, 0.02f, 0.62f), false);
            sh.transform.rotation = Quaternion.Euler(0f, R(0f, 360f), 0f) * Quaternion.Euler(lean ? R(60f, 78f) : R(0f, 12f), 0f, 0f);
            sh.transform.position = p + Vector3.up * (lean ? 0.28f : 0.03f);
        }
        // Стрелы пучками
        for (int c = 0; c < 7; c++)
        {
            Vector3 cp = Around(center, 3f, 30f);
            float dirYaw = R(0f, 360f);
            int n = rng.Next(4, 9);
            for (int i = 0; i < n; i++)
            {
                Vector3 p = cp + new Vector3(R(-0.9f, 0.9f), 0f, R(-0.9f, 0.9f));
                p.y = H(p);
                var ar = Prim(PrimitiveType.Cylinder, g, "Arrow", "Wood", new Vector3(0.012f, 0.36f, 0.012f), false);
                ar.transform.rotation = Quaternion.Euler(0f, dirYaw + R(-15f, 15f), 0f) * Quaternion.Euler(R(25f, 55f), 0f, 0f);
                ar.transform.position = p + ar.transform.up * 0.2f;
                var fl = Prim(PrimitiveType.Cube, ar.transform, "Fletching", "Cloth", new Vector3(4f, 0.12f, 0.3f), false);
                fl.transform.localPosition = new Vector3(0f, 0.85f, 0f);
            }
        }
        // Знамёна
        for (int i = 0; i < 3; i++)
        {
            Vector3 p = Around(center, 8f, 30f);
            var pole = Prim(PrimitiveType.Cylinder, g, "Banner", "Wood", new Vector3(0.06f, 1.6f, 0.06f), false);
            pole.transform.rotation = Quaternion.Euler(0f, R(0f, 360f), 0f) * Quaternion.Euler(R(8f, 35f), 0f, 0f);
            pole.transform.position = p + pole.transform.up * 1.35f;
            var cloth = Prim(PrimitiveType.Cube, pole.transform, "Cloth (torn)", "Cloth", new Vector3(14f, 0.55f, 0.25f), false);
            cloth.transform.localPosition = new Vector3(7.2f, 0.62f, 0f);
            cloth.transform.localRotation = Quaternion.Euler(0f, 0f, R(-8f, 8f));
        }
        // Разбитый частокол — дугой по краю поля
        float arc = R(0f, 360f);
        for (int i = 0; i < 14; i++)
        {
            float a = arc + i * 7f;
            Vector3 p = center + Quaternion.Euler(0f, a, 0f) * Vector3.forward * R(26f, 29f);
            p.y = H(p);
            if (p.y < waterY + 0.1f || Blocked(p)) continue;
            bool fallen = R(0f, 1f) < 0.35f;
            var stake = Prim(PrimitiveType.Cylinder, g, "Palisade stake", "Wood", new Vector3(0.24f, 1.1f, 0.24f), true);
            stake.transform.rotation = Quaternion.Euler(0f, a + R(-20f, 20f), 0f) * Quaternion.Euler(fallen ? R(70f, 88f) : R(-14f, 22f), 0f, 0f);
            stake.transform.position = p + (fallen ? Vector3.up * 0.14f : stake.transform.up * 0.9f);
        }
        for (int i = 0; i < 2; i++)
        {
            Vector3 p = Around(center, 18f, 27f);
            var wall = Prim(PrimitiveType.Cube, g, "Broken rampart", "Ash", new Vector3(R(1.6f, 2.8f), R(0.6f, 1.2f), 0.4f), true);
            wall.transform.rotation = Quaternion.Euler(R(-8f, 8f), R(0f, 360f), R(-12f, 12f));
            wall.transform.position = p + Vector3.up * (wall.transform.localScale.y * 0.4f);
        }
        // Разбитая телега
        {
            Vector3 p = Around(center, 10f, 22f);
            var cart = new GameObject("Broken cart").transform;
            cart.SetParent(g);
            cart.position = p;
            cart.rotation = Quaternion.Euler(0f, R(0f, 360f), 0f);
            var bed = Prim(PrimitiveType.Cube, cart, "Bed", "Wood", new Vector3(2f, 0.12f, 1.1f), true);
            bed.transform.localPosition = new Vector3(0f, 0.45f, 0f);
            bed.transform.localRotation = Quaternion.Euler(0f, 0f, -14f);
            for (int s = -1; s <= 1; s += 2)
            {
                var side = Prim(PrimitiveType.Cube, cart, "Side", "Wood", new Vector3(2f, 0.35f, 0.06f), false);
                side.transform.localPosition = new Vector3(0f, 0.65f, s * 0.53f);
                side.transform.localRotation = Quaternion.Euler(0f, 0f, -14f);
            }
            var w1 = Prim(PrimitiveType.Cylinder, cart, "Wheel", "Wood", new Vector3(0.8f, 0.04f, 0.8f), false);
            w1.transform.localPosition = new Vector3(0.6f, 0.45f, 0.62f);
            w1.transform.localRotation = Quaternion.Euler(90f, 0f, 0f);
            var w2 = Prim(PrimitiveType.Cylinder, cart, "Wheel (fallen)", "Wood", new Vector3(0.8f, 0.04f, 0.8f), false);
            w2.transform.localPosition = new Vector3(-0.4f, 0.05f, -1.3f);
        }
        // Кострище
        {
            Vector3 p = Around(center, 6f, 16f);
            var pit = Prim(PrimitiveType.Cylinder, g, "Burnt fire pit", "Ash", new Vector3(1.4f, 0.01f, 1.4f), false);
            pit.transform.position = p + Vector3.up * 0.01f;
            for (int i = 0; i < 4; i++)
            {
                var log = Prim(PrimitiveType.Cylinder, pit.transform.parent, "Charred log", "Ash", new Vector3(0.1f, 0.35f, 0.1f), false);
                log.transform.rotation = Quaternion.Euler(0f, i * 90f + R(-20f, 20f), 0f) * Quaternion.Euler(80f, 0f, 0f);
                log.transform.position = p + log.transform.up * 0.25f + Vector3.up * 0.06f;
            }
        }
        // Кровь под частью тел
        foreach (var c in corpses)
        {
            if (R(0f, 1f) > 0.45f) continue;
            Vector3 p = c.hips + new Vector3(R(-0.3f, 0.3f), 0f, R(-0.3f, 0.3f));
            p.y = H(p) + 0.012f;
            var pool = Prim(PrimitiveType.Cylinder, c.go.transform, "Blood", "Blood", new Vector3(R(0.7f, 1.5f), 0.004f, R(0.6f, 1.2f)), false);
            pool.transform.position = p;
            pool.transform.rotation = Quaternion.Euler(0f, R(0f, 360f), 0f);
        }
    }

    static void Sword(Transform parent, Vector3 p, float tilt)
    {
        var s = new GameObject("Sword (stuck)").transform;
        s.SetParent(parent);
        s.rotation = Quaternion.Euler(0f, R(0f, 360f), 0f) * Quaternion.Euler(tilt, 0f, 0f);
        s.position = p - s.up * 0.22f;
        var blade = Prim(PrimitiveType.Cube, s, "Blade", "Iron", new Vector3(0.05f, 0.85f, 0.008f), false);
        blade.transform.localPosition = new Vector3(0f, 0.42f, 0f);
        var guard = Prim(PrimitiveType.Cube, s, "Guard", "Iron", new Vector3(0.22f, 0.03f, 0.03f), false);
        guard.transform.localPosition = new Vector3(0f, 0.86f, 0f);
        var grip = Prim(PrimitiveType.Cylinder, s, "Grip", "Wood", new Vector3(0.03f, 0.08f, 0.03f), false);
        grip.transform.localPosition = new Vector3(0f, 0.95f, 0f);
    }

    static GameObject Prim(PrimitiveType type, Transform parent, string name, string mat, Vector3 scale, bool keepCollider)
    {
        var go = GameObject.CreatePrimitive(type);
        go.name = name;
        go.transform.SetParent(parent, false);
        go.transform.localScale = scale;
        if (!keepCollider) Object.DestroyImmediate(go.GetComponent<Collider>());
        go.GetComponent<MeshRenderer>().sharedMaterial = PH(mat);
        return go;
    }

    static Material PH(string name)
    {
        if (ph.TryGetValue(name, out var m)) return m;
        string path = $"{MatDir}/PH_{name}.mat";
        m = AssetDatabase.LoadAssetAtPath<Material>(path);
        if (m == null)
        {
            var shader = Shader.Find("Universal Render Pipeline/Lit"); if (shader == null) shader = Shader.Find("Standard");
            m = new Material(shader);
            AssetDatabase.CreateAsset(m, path);
        }
        Color c; float smooth = 0.1f, metal = 0f;
        switch (name)
        {
            case "Iron": c = new Color(0.36f, 0.35f, 0.33f); smooth = 0.35f; metal = 0.8f; break;
            case "Wood": c = new Color(0.27f, 0.19f, 0.12f); break;
            case "Cloth": c = new Color(0.33f, 0.07f, 0.06f); break;
            case "Blood": c = new Color(0.12f, 0.01f, 0.008f); smooth = 0.18f; break;
            case "Ash": c = new Color(0.12f, 0.11f, 0.1f); break;
            case "Hood": c = new Color(0.46f, 0.38f, 0.27f); break;
            case "Child": c = new Color(0.72f, 0.64f, 0.5f); break;
            case "Mother": c = new Color(0.32f, 0.22f, 0.18f); break;
            case "Leaves": c = new Color(0.16f, 0.2f, 0.09f); break;
            case "Apple": c = new Color(0.55f, 0.12f, 0.06f); smooth = 0.4f; break;
            case "Paper": c = new Color(0.78f, 0.72f, 0.58f); break;
            default: c = Color.gray; break;
        }
        if (m.HasProperty("_BaseColor")) m.SetColor("_BaseColor", c);
        if (m.HasProperty("_Color")) m.SetColor("_Color", c);
        if (m.HasProperty("_Smoothness")) m.SetFloat("_Smoothness", smooth);
        if (m.HasProperty("_Metallic")) m.SetFloat("_Metallic", metal);
        EditorUtility.SetDirty(m);
        ph[name] = m;
        return m;
    }

    // ======================================================================
    // Тропа с поля боя мимо церкви к реке: протоптанная земля (меш с рваными краями) + столбики,
    // маршрут — A* по сетке рельефа в обход построек, воды и крутых склонов. TrailGuide ведёт по ней огоньками.
    const string TrailTexPath = MatDir + "/Trail_Dirt.png";
    const string TrailMatPath = MatDir + "/Trail_Dirt.mat";
    const string TrailMeshPath = MatDir + "/Trail_Mesh.asset";

    static Vector3[] BuildTrail(Transform root, Vector3 field, Vector3 bank, Transform church, TutorialDirector tut)
    {
        Vector3 toBank = bank - field; toBank.y = 0f;
        if (toBank.magnitude < 10f) return null;
        // Начало — край поля в сторону реки, конец — берег (на суше)
        Vector3 start = field + toBank.normalized * 10f;
        Vector3 goal = bank - toBank.normalized * 1.5f;
        var pts = new List<Vector3>();
        if (church != null)
        {
            // «За церковью»: путь огибает церковь со стороны, ближней к полю, и спускается к воде
            Vector3 c = church.position;
            Vector3 viaDir = Vector3.Cross(Vector3.up, (bank - field).normalized);
            Vector3 side = Vector3.Dot(field - c, viaDir) > 0f ? viaDir : -viaDir;
            Vector3 via = FreeNear(c + side * 16f, 14f);
            pts.AddRange(Route(start, via));
            var tail = Route(via, goal);
            if (tail.Count > 0) tail.RemoveAt(0);
            pts.AddRange(tail);
        }
        else pts.AddRange(Route(start, goal));
        if (pts.Count < 2) { Debug.LogWarning("[Story] Trail: no route to the river."); return null; }

        var smooth = Smooth(pts, 0.8f);
        var g = new GameObject("Trail_ToRiver").transform;
        g.SetParent(root);
        g.position = smooth[0];

        // Меш: 5 рядов поперёк (края выше и шире — текстура срезает их рвано)
        var mesh = new Mesh { name = "Trail_Mesh" };
        var verts = new List<Vector3>(); var uvs = new List<Vector2>(); var tris = new List<int>();
        float[] across = { -1f, -0.5f, 0f, 0.5f, 1f };
        float run = 0f;
        for (int i = 0; i < smooth.Count; i++)
        {
            Vector3 p = smooth[i];
            Vector3 fwd = (smooth[Mathf.Min(i + 1, smooth.Count - 1)] - smooth[Mathf.Max(i - 1, 0)]); fwd.y = 0f;
            fwd = fwd.sqrMagnitude > 1e-4f ? fwd.normalized : Vector3.forward;
            Vector3 right = Vector3.Cross(Vector3.up, fwd);
            if (i > 0) run += Vector3.Distance(smooth[i - 1], p);
            float w = 1.15f + Mathf.PerlinNoise(run * 0.08f, 3.1f) * 0.7f;
            // У самого начала и у воды — уже
            w *= Mathf.Clamp01(run / 6f) * 0.6f + 0.4f;
            foreach (float a in across)
            {
                Vector3 v = p + right * a * w;
                v.y = H(v) + 0.045f + (Mathf.Abs(a) < 0.6f ? 0.01f : 0f);
                verts.Add(v - g.position);
                uvs.Add(new Vector2((a + 1f) * 0.5f, run / 3.2f));
            }
            if (i > 0)
            {
                int b0 = (i - 1) * 5, b1 = i * 5;
                for (int k = 0; k < 4; k++)
                {
                    tris.Add(b0 + k); tris.Add(b1 + k); tris.Add(b1 + k + 1);
                    tris.Add(b0 + k); tris.Add(b1 + k + 1); tris.Add(b0 + k + 1);
                }
            }
        }
        mesh.SetVertices(verts); mesh.SetUVs(0, uvs); mesh.SetTriangles(tris, 0);
        mesh.RecalculateNormals(); mesh.RecalculateBounds(); mesh.RecalculateTangents();
        AssetDatabase.DeleteAsset(TrailMeshPath);
        AssetDatabase.CreateAsset(mesh, TrailMeshPath);
        var ground = new GameObject("Trail_Ground");
        ground.transform.SetParent(g, false);
        ground.AddComponent<MeshFilter>().sharedMesh = mesh;
        var mr = ground.AddComponent<MeshRenderer>();
        mr.sharedMaterial = TrailMaterial();
        mr.shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.Off;
        GameObjectUtility.SetStaticEditorFlags(ground, 0);

        // Столбики вдоль тропы: каждые ~22 м, через сторону; у поворота к церкви — указатель
        float next = 10f, acc = 0f; int n = 0;
        for (int i = 1; i < smooth.Count - 4; i++)
        {
            acc += Vector3.Distance(smooth[i - 1], smooth[i]);
            if (acc < next) continue;
            next += R(11f, 15f);
            Vector3 fwd = smooth[i + 1] - smooth[i - 1]; fwd.y = 0f; fwd.Normalize();
            Vector3 right = Vector3.Cross(Vector3.up, fwd);
            Vector3 p = smooth[i] + right * ((n++ % 2 == 0) ? 2.1f : -2.1f);
            p.y = H(p);
            if (p.y < waterY + 0.2f || Blocked(p)) continue;
            var post = Prim(PrimitiveType.Cube, g, "Trail post", "Wood", new Vector3(0.14f, 1.1f, 0.14f), true);
            post.transform.position = p + Vector3.up * 0.45f;
            post.transform.rotation = Quaternion.LookRotation(fwd) * Quaternion.Euler(R(-6f, 6f), R(0f, 40f), R(-8f, 8f));
            // Тряпица на столбике — видно издалека
            var rag = Prim(PrimitiveType.Cube, g, "Rag", "Trail_Rag", new Vector3(0.05f, 0.42f, 0.2f), false);
            rag.transform.position = post.transform.position + post.transform.up * 0.42f + post.transform.right * 0.09f;
            rag.transform.rotation = post.transform.rotation * Quaternion.Euler(0f, 0f, -12f);
            // Через столб — тлеющая плошка сверху: видно издалека и в темноте
            if (n % 2 == 0)
            {
                var ember = Prim(PrimitiveType.Sphere, g, "Ember", "Trail_Ember", Vector3.one * 0.11f, false);
                ember.transform.position = post.transform.position + post.transform.up * 0.6f;
                ember.GetComponent<MeshRenderer>().shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.Off;
            }
        }

        TrailExtraMaterials();
        var guide = g.gameObject.AddComponent<TrailGuide>();
        guide.points = smooth.ToArray();
        guide.tutorial = tut;
        Debug.Log($"[Story] Trail to the river: {smooth.Count} points, {run:0} m{(church != null ? ", past the church" : "")}.");
        return guide.points;
    }

    /// <summary>Точка тропы на расстоянии s от начала.</summary>
    static Vector3 TrailAt(Vector3[] pts, float s)
    {
        for (int i = 1; i < pts.Length; i++)
        {
            float d = Vector3.Distance(pts[i - 1], pts[i]);
            if (s <= d) return Vector3.Lerp(pts[i - 1], pts[i], d > 1e-4f ? s / d : 0f);
            s -= d;
        }
        return pts[pts.Length - 1];
    }

    static Vector3 FreeNear(Vector3 p, float radius)
    {
        p.y = H(p);
        if (TrailWalkable(p)) return p;
        for (float r = 2f; r <= radius; r += 2f)
            for (int a = 0; a < 12; a++)
            {
                Vector3 q = p + Quaternion.Euler(0f, a * 30f, 0f) * Vector3.forward * r;
                q.y = H(q);
                if (TrailWalkable(q)) return q;
            }
        return p;
    }

    static bool TrailWalkable(Vector3 p)
    {
        if (H(p) < waterY + 0.15f) return false;
        if (Slope(p) > 32f) return false;
        foreach (var c in Physics.OverlapSphere(p + Vector3.up * 1f, 1.1f, ~0, QueryTriggerInteraction.Ignore))
            if (!(c is TerrainCollider) && c.GetComponentInParent<FirstPersonController>() == null
                && c.GetComponentInParent<Health>() == null && c.attachedRigidbody == null) return false;
        return true;
    }

    /// <summary>A* по сетке 2 м: дешевле ровно и прямо, дорого — склоны; вода и постройки непроходимы.</summary>
    static List<Vector3> Route(Vector3 a, Vector3 b)
    {
        Physics.SyncTransforms();
        const float cell = 2f;
        float margin = 40f;
        float minX = Mathf.Min(a.x, b.x) - margin, minZ = Mathf.Min(a.z, b.z) - margin;
        int w = Mathf.CeilToInt((Mathf.Abs(a.x - b.x) + margin * 2f) / cell) + 1;
        int h = Mathf.CeilToInt((Mathf.Abs(a.z - b.z) + margin * 2f) / cell) + 1;
        Vector3 Pos(int x, int z) { var p = new Vector3(minX + x * cell, 0f, minZ + z * cell); p.y = H(p); return p; }
        int Idx(Vector3 p) => Mathf.Clamp(Mathf.RoundToInt((p.z - minZ) / cell), 0, h - 1) * w + Mathf.Clamp(Mathf.RoundToInt((p.x - minX) / cell), 0, w - 1);
        var walk = new sbyte[w * h];   // 0 — не проверено, 1 — можно, -1 — нельзя
        int si = Idx(a), gi = Idx(b);
        bool Ok(int i)
        {
            if (i == si || i == gi) return true;
            if (walk[i] == 0) walk[i] = (sbyte)(TrailWalkable(Pos(i % w, i / w)) ? 1 : -1);
            return walk[i] > 0;
        }
        var gScore = new float[w * h];
        var from = new int[w * h];
        var closed = new bool[w * h];
        for (int i = 0; i < gScore.Length; i++) { gScore[i] = float.MaxValue; from[i] = -1; }
        var open = new SortedSet<(float f, int i)>();
        gScore[si] = 0f;
        Vector3 gp = Pos(gi % w, gi / w);
        open.Add((0f, si));
        int[] dx = { 1, -1, 0, 0, 1, 1, -1, -1 }, dz = { 0, 0, 1, -1, 1, -1, 1, -1 };
        int guard = 0;
        while (open.Count > 0 && guard++ < 200000)
        {
            var cur = open.Min; open.Remove(cur);
            int ci = cur.i;
            if (closed[ci]) continue;
            closed[ci] = true;
            if (ci == gi) break;
            int cx = ci % w, cz = ci / w;
            Vector3 cp = Pos(cx, cz);
            for (int k = 0; k < 8; k++)
            {
                int nx = cx + dx[k], nz = cz + dz[k];
                if (nx < 0 || nz < 0 || nx >= w || nz >= h) continue;
                int ni = nz * w + nx;
                if (closed[ni] || !Ok(ni)) continue;
                Vector3 np = Pos(nx, nz);
                float len = k < 4 ? cell : cell * 1.4142f;
                float climb = Mathf.Abs(np.y - cp.y) / len;
                float cost = len * (1f + climb * 6f + Slope(np) / 25f);
                float ng = gScore[ci] + cost;
                if (ng >= gScore[ni]) continue;
                gScore[ni] = ng; from[ni] = ci;
                open.Add((ng + Vector3.Distance(np, gp), ni));
            }
        }
        var path = new List<Vector3>();
        if (from[gi] < 0 && gi != si) { path.Add(a); path.Add(b); return path; }
        for (int i = gi; i >= 0; i = from[i]) path.Add(i == gi ? b : i == si ? a : Pos(i % w, i / w));
        path.Reverse();
        // Срезать лишние ступеньки сетки: прямой отрезок, если он весь проходим
        var cut = new List<Vector3> { path[0] };
        int s0 = 0;
        while (s0 < path.Count - 1)
        {
            int best = s0 + 1;
            for (int j = Mathf.Min(path.Count - 1, s0 + 12); j > s0 + 1; j--)
                if (LineOk(path[s0], path[j])) { best = j; break; }
            cut.Add(path[best]);
            s0 = best;
        }
        return cut;
    }

    static bool LineOk(Vector3 a, Vector3 b)
    {
        float d = Vector3.Distance(a, b);
        for (float t = 1.5f; t < d; t += 1.5f)
        {
            Vector3 p = Vector3.Lerp(a, b, t / d); p.y = H(p);
            if (!TrailWalkable(p)) return false;
        }
        return true;
    }

    /// <summary>Catmull-Rom через опорные точки, шаг step метров, высота — по рельефу.</summary>
    static List<Vector3> Smooth(List<Vector3> ctrl, float step)
    {
        var o = new List<Vector3>();
        for (int i = 0; i < ctrl.Count - 1; i++)
        {
            Vector3 p0 = ctrl[Mathf.Max(i - 1, 0)], p1 = ctrl[i], p2 = ctrl[i + 1], p3 = ctrl[Mathf.Min(i + 2, ctrl.Count - 1)];
            int n = Mathf.Max(1, Mathf.CeilToInt(Vector3.Distance(p1, p2) / step));
            for (int k = 0; k < n; k++)
            {
                float t = k / (float)n, t2 = t * t, t3 = t2 * t;
                Vector3 q = 0.5f * (2f * p1 + (-p0 + p2) * t + (2f * p0 - 5f * p1 + 4f * p2 - p3) * t2 + (-p0 + 3f * p1 - 3f * p2 + p3) * t3);
                q.y = H(q);
                o.Add(q);
            }
        }
        var last = ctrl[ctrl.Count - 1]; last.y = H(last);
        o.Add(last);
        return o;
    }

    static void TrailExtraMaterials()
    {
        var rag = PH("Trail_Rag");
        rag.SetColor("_BaseColor", new Color(0.55f, 0.08f, 0.06f));
        EditorUtility.SetDirty(rag);
        var em = PH("Trail_Ember");
        em.SetColor("_BaseColor", new Color(1f, 0.55f, 0.2f));
        em.EnableKeyword("_EMISSION");
        em.SetColor("_EmissionColor", new Color(1f, 0.5f, 0.15f) * 2.2f);
        em.globalIlluminationFlags = MaterialGlobalIlluminationFlags.None;
        EditorUtility.SetDirty(em);
    }

    /// <summary>Протоптанная земля: бурая с камешками, края рваные (alpha clip), без прозрачности.</summary>
    static Material TrailMaterial()
    {
        var tex = AssetDatabase.LoadAssetAtPath<Texture2D>(TrailTexPath);
        if (tex == null)
        {
            const int S = 256;
            var t = new Texture2D(S, S, TextureFormat.RGBA32, true);
            var px = new Color[S * S];
            for (int y = 0; y < S; y++)
                for (int x = 0; x < S; x++)
                {
                    float u = x / (float)S, v = y / (float)S;
                    // Тайлится по v (вдоль тропы): шум по окружности
                    float a = v * Mathf.PI * 2f;
                    float nx = Mathf.Cos(a) * 1.6f, nz = Mathf.Sin(a) * 1.6f;
                    float big = Mathf.PerlinNoise(u * 3f + nx + 10f, nz + 10f);
                    float fine = Mathf.PerlinNoise(u * 22f + nx * 7f + 40f, nz * 7f + 40f);
                    float pebble = Mathf.PerlinNoise(u * 60f + nx * 19f + 70f, nz * 19f + 70f);
                    float edge = 1f - Mathf.Abs(u - 0.5f) * 2f;          // 1 в середине, 0 на краях
                    float rag = edge + (big - 0.5f) * 0.55f + (fine - 0.5f) * 0.35f;
                    float alpha = Mathf.Clamp01((rag - 0.28f) * 6f);
                    // Колея посередине темнее и плотнее
                    float rut = Mathf.Exp(-Mathf.Pow((u - 0.35f) * 9f, 2f)) + Mathf.Exp(-Mathf.Pow((u - 0.65f) * 9f, 2f));
                    Color dirt = Color.Lerp(new Color(0.46f, 0.39f, 0.3f), new Color(0.62f, 0.54f, 0.42f), big * 0.7f + fine * 0.3f);
                    dirt *= 1f - rut * 0.18f;
                    if (pebble > 0.72f) dirt = Color.Lerp(dirt, new Color(0.7f, 0.68f, 0.63f), (pebble - 0.72f) * 3f);
                    dirt.a = alpha;
                    px[y * S + x] = dirt;
                }
            t.SetPixels(px); t.Apply();
            System.IO.File.WriteAllBytes(TrailTexPath, t.EncodeToPNG());
            Object.DestroyImmediate(t);
            AssetDatabase.ImportAsset(TrailTexPath);
            if (AssetImporter.GetAtPath(TrailTexPath) is TextureImporter ti)
            {
                ti.alphaIsTransparency = true;
                ti.wrapModeU = TextureWrapMode.Clamp;
                ti.wrapModeV = TextureWrapMode.Repeat;
                ti.SaveAndReimport();
            }
            tex = AssetDatabase.LoadAssetAtPath<Texture2D>(TrailTexPath);
        }
        var m = AssetDatabase.LoadAssetAtPath<Material>(TrailMatPath);
        if (m == null)
        {
            m = new Material(Shader.Find("Universal Render Pipeline/Lit"));
            AssetDatabase.CreateAsset(m, TrailMatPath);
        }
        m.SetTexture("_BaseMap", tex);
        m.SetColor("_BaseColor", Color.white);
        m.SetFloat("_AlphaClip", 1f);
        m.SetFloat("_Cutoff", 0.5f);
        m.EnableKeyword("_ALPHATEST_ON");
        m.SetFloat("_Smoothness", 0.08f);
        m.SetFloat("_Metallic", 0f);
        // Слабое свечение: тропу видно и ночью
        m.EnableKeyword("_EMISSION");
        m.SetTexture("_EmissionMap", tex);
        m.SetColor("_EmissionColor", new Color(0.2f, 0.17f, 0.13f));
        m.globalIlluminationFlags = MaterialGlobalIlluminationFlags.None;
        m.renderQueue = (int)UnityEngine.Rendering.RenderQueue.AlphaTest;
        EditorUtility.SetDirty(m);
        return m;
    }

    // ======================================================================
    // Ручей
    static void BuildStream(Transform root, Vector3 field, Vector3 village, ItemDefinition hood, out Vector3 bankPos)
    {
        bankPos = Vector3.Lerp(field, village, 0.45f);
        Vector3 toWater = (village - field).normalized;
        bool found = FindBank(field, village, out Vector3 bank, out Vector3 waterDir);
        if (found) { bankPos = bank; toWater = waterDir; }
        else Debug.LogWarning("[Story] No water edge found near the battlefield: the stream cutscene is placed halfway to the village.");
        bankPos.y = H(bankPos);
        toWater.y = 0f; toWater.Normalize();
        Vector3 right = Vector3.Cross(Vector3.up, toWater);

        var g = new GameObject("Stream").transform;
        g.SetParent(root);
        g.position = bankPos;
        g.rotation = Quaternion.LookRotation(toWater);

        // Актёр — модель героя: подходит к воде (Walk), опускается на колени (запечённая поза)
        GameObject actor = null;
        Vector3 headPos = bankPos + Vector3.up * 1.2f;
        CutsceneActor performer = null;
        actor = CreateHeroActor(g, "Hero (cutscene actor)");
        if (actor != null)
        {
            ResetPose(actor.GetComponent<CutsceneActor>());
            var b = Bones(actor.transform);
            PoseKneel(b);
            actor.transform.SetPositionAndRotation(bankPos - toWater * 0.15f, Quaternion.LookRotation(toWater));
            float lift = -10f;
            // Колени и носки на земле (руки лежат на бёдрах и не приподнимают тело)
            foreach (var n in new[] { "LeftLeg", "RightLeg", "LeftToeBase", "RightToeBase", "LeftFoot", "RightFoot" })
                if (b.TryGetValue(n, out var t)) lift = Mathf.Max(lift, Mathf.Max(H(t.position), waterY) + 0.05f - t.position.y);
            if (lift > -10f) actor.transform.position += Vector3.up * lift;
            if (b.TryGetValue("Head", out var head)) headPos = head.position;
            performer = actor.GetComponent<CutsceneActor>();
            BakePose(performer);
            // Поза, снятая со сцены (Tools ▸ Story ▸ Capture Hero Kneel Pose), важнее собственной
            if (HeroPoseTool.ApplyKneel(performer)) { BakePose(performer); headPos = performer.Head.position; }
            // Промежуточная поза падения: ноги подогнулись, корпус клонится вперёд
            ResetPose(performer); PoseBuckle(b); performer.buckleRotations = Grab(performer);
            for (int i = 0; i < performer.poseBones.Length; i++) performer.poseBones[i].localRotation = performer.poseRotations[i];
            // Путь к воде: 8 м по суше
            Vector3 end = bankPos - toWater * 0.75f;
            // Подход по самому ровному месту: из нескольких вариантов — с наименьшим перепадом высот
            Vector3 start = end - toWater * 8f;
            float bestSlope = float.MaxValue;
            foreach (float off in new[] { 0f, 2f, -2f, 4f, -4f, 6f, -6f })
            {
                Vector3 c = end - toWater * 8f + right * off;
                if (H(c) < waterY + 0.1f) continue;
                float slope = Mathf.Abs(H(c) - H(end)) + Mathf.Abs(H(Vector3.Lerp(c, end, 0.5f)) - (H(c) + H(end)) * 0.5f) * 2f;
                if (slope < bestSlope) { bestSlope = slope; start = c; }
            }
            performer.steps = new[]
            {
                new CutsceneActor.Step { kind = CutsceneActor.StepKind.Walk, from = start, to = end, duration = 0f },
                new CutsceneActor.Step { kind = CutsceneActor.StepKind.Pose, duration = 1.6f },
            };
        }

        // Планы камеры
        Vector3 P = bankPos;
        Vector3 waterSpot = P + toWater * 1.2f; waterSpot.y = waterY;
        var cut = new GameObject("Cutscene_Reflection").AddComponent<StoryCutscene>();
        cut.transform.SetParent(g, false);
        cut.actor = actor;
        cut.performer = performer;
        cut.completeQuest = "reflection";
        cut.completeObjective = "look";
        Vector3 walkStart = performer != null ? performer.steps[0].from : P - toWater * 8f;
        float walkTime = performer != null ? Vector3.Distance(performer.steps[0].from, performer.steps[0].to) / performer.walkSpeed : 6f;
        Vector3 mid = Vector3.Lerp(walkStart, P, 0.5f);
        var walkShot = Shot(cut.transform, "Shot0 (he walks to the water)",
            new Vector3(mid.x, H(mid) + 1.7f, mid.z) - right * 4.2f - toWater * 2.5f, mid,
            new Vector3(mid.x, H(mid) + 1.5f, mid.z) - right * 3.4f + toWater * 2.2f, P, Mathf.Max(3f, walkTime - 0.4f));
        walkShot.lookAtActor = performer != null;
        walkShot.untilActorStep = 1;   // план с колен начинается ровно, когда он падает
        var kneelShot = Shot(cut.transform, "Shot1 (he kneels)", P - toWater * 2.6f + right * 1.9f + Vector3.up * 1.5f, headPos,
                                                                 P - toWater * 2.1f + right * 1.4f + Vector3.up * 1.2f, headPos, 3f);
        kneelShot.lookAtActor = performer != null;
        kneelShot.lookOffset = new Vector3(0f, -0.35f, 0f);
        cut.shots = new[]
        {
            walkShot,
            kneelShot,
            Shot(cut.transform, "Shot2 (over the shoulder)", headPos - toWater * 1.35f + right * 0.75f + Vector3.up * 0.55f, waterSpot,
                                headPos - toWater * 1.1f + right * 0.6f + Vector3.up * 0.4f, waterSpot + toWater * 0.15f, 4.5f),
            Shot(cut.transform, "Shot3 (from the water)", new Vector3(P.x, waterY + 0.45f, P.z) + toWater * 1.9f - right * 0.7f, headPos,
                                new Vector3(P.x, waterY + 0.5f, P.z) + toWater * 1.45f - right * 0.45f, headPos, 5f),
        };

        var trig = new GameObject("Trigger_Stream").AddComponent<StoryTrigger>();
        trig.transform.SetParent(g, false);
        trig.transform.position = P;
        trig.radius = 6f;
        trig.startQuest = "reflection";
        trig.progressQuest = "reflection";
        trig.progressObjective = "find_water";
        trig.cutscene = cut;

        // Тело путника и капюшон рядом
        Vector3 camp = P - toWater * 2.5f + right * (R(0f, 1f) < 0.5f ? 6f : -6f);
        camp.y = H(camp);
        if (camp.y < waterY + 0.1f || Blocked(camp)) { camp = P - toWater * 5f; camp.y = H(camp); }
        var traveller = AssetDatabase.LoadAssetAtPath<GameObject>(NpcDir + "/Villager.prefab");
        if (traveller != null) BuildCorpse(traveller, "traveller", camp + right * 1.2f, g, 99);
        var crate = Prim(PrimitiveType.Cube, g, "Crate (placeholder)", "Wood", new Vector3(0.6f, 0.45f, 0.5f), true);
        crate.transform.position = camp + Vector3.up * 0.22f;
        crate.transform.rotation = Quaternion.Euler(0f, R(0f, 360f), 0f);
        var hoodGo = Prim(PrimitiveType.Cube, g, "Hood (placeholder)", "Hood", new Vector3(0.46f, 0.12f, 0.38f), true);
        hoodGo.transform.position = camp + Vector3.up * 0.5f;
        hoodGo.transform.rotation = Quaternion.Euler(R(-6f, 6f), R(0f, 360f), R(-6f, 6f));
        var pick = hoodGo.AddComponent<ItemPickup>();
        pick.item = hood;
        pick.count = 1;
    }

    /// <summary>Модель героя для катсцен: рост 1.8 м, запечённые позы ходьбы и стойки (CutsceneActor), стоит с опущенными руками.</summary>
    static GameObject CreateHeroActor(Transform parent, string name)
    {
        RestoreHeroImport();
        var model = AssetDatabase.LoadAssetAtPath<GameObject>(HeroModel);
        if (model == null) { Debug.LogWarning("[Story] No hero model " + HeroModel); return null; }
        var actor = (GameObject)PrefabUtility.InstantiatePrefab(model);
        actor.name = name;
        actor.transform.SetParent(parent, false);
        actor.transform.SetPositionAndRotation(Vector3.zero, Quaternion.identity);
        float hgt = 0.99f;
        var b0 = Bones(actor.transform);
        if (b0.TryGetValue("HeadTop_End", out var top)) hgt = Mathf.Max(0.5f, top.position.y);
        actor.transform.localScale = Vector3.one * (1.8f / hgt);
        foreach (var smr in actor.GetComponentsInChildren<SkinnedMeshRenderer>()) smr.updateWhenOffscreen = true;
        var anim = actor.GetComponent<Animator>();
        if (anim != null) anim.enabled = false;
        var perf = actor.AddComponent<CutsceneActor>();
        BakeWalk(perf);
        return actor;
    }

    /// <summary>Модель героя остаётся как была (Generic, без аватара): позы ставятся прямо на её кости.</summary>
    static void RestoreHeroImport()
    {
        var imp = AssetImporter.GetAtPath(HeroModel) as ModelImporter;
        if (imp != null && imp.animationType != ModelImporterAnimationType.Generic)
        {
            imp.animationType = ModelImporterAnimationType.Generic;
            imp.avatarSetup = ModelImporterAvatarSetup.NoAvatar;
            imp.SaveAndReimport();
        }
        if (AssetDatabase.LoadAssetAtPath<Object>(StoryDir + "/HeroCutscene.controller") != null) AssetDatabase.DeleteAsset(StoryDir + "/HeroCutscene.controller");
    }

    static readonly Dictionary<CutsceneActor, Quaternion[]> bindPose = new Dictionary<CutsceneActor, Quaternion[]>();

    /// <summary>Вернуть кости модели в исходную позу (T-поза), чтобы поставить новую.</summary>
    static void ResetPose(CutsceneActor perf)
    {
        if (!bindPose.TryGetValue(perf, out var r)) return;
        for (int i = 0; i < perf.poseBones.Length; i++) perf.poseBones[i].localRotation = r[i];
    }

    static Quaternion[] Grab(CutsceneActor perf) => perf.poseBones.Select(t => t.localRotation).ToArray();

    /// <summary>Ключи ходьбы и стойки (модель в начале координат лицом к +Z).</summary>
    static void BakeWalk(CutsceneActor perf)
    {
        var bones = perf.GetComponentsInChildren<Transform>(true).Where(t => t != perf.transform && t.GetComponent<Renderer>() == null).ToArray();
        perf.poseBones = bones;
        bindPose[perf] = Grab(perf);
        var b = Bones(perf.transform);
        ResetPose(perf); PoseWalk(b, -1); perf.walkA = Grab(perf);
        ResetPose(perf); PosePass(b, 1); perf.walkPassR = Grab(perf);
        ResetPose(perf); PoseWalk(b, 1); perf.walkB = Grab(perf);
        ResetPose(perf); PosePass(b, -1); perf.walkPassL = Grab(perf);
        ResetPose(perf); PoseStand(b); perf.standRotations = Grab(perf);
    }

    /// <summary>Ноги подкосились: колени согнуты, корпус наклонён вперёд, руки свисают.</summary>
    static void PoseBuckle(Dictionary<string, Transform> b)
    {
        for (int s = -1; s <= 1; s += 2)
        {
            Leg(b, s, new Vector3(0.1f, -0.75f, 0.66f), new Vector3(0.03f, -0.92f, -0.4f), new Vector3(0f, -0.3f, 1f));
            ArmPose(b, s, new Vector3(0.12f, -0.95f, 0.3f), new Vector3(0.05f, -0.9f, 0.4f));
        }
        if (b.TryGetValue("Spine", out var sp)) sp.rotation = Quaternion.AngleAxis(18f, Vector3.right) * sp.rotation;
        if (b.TryGetValue("Spine1", out var sp1)) sp1.rotation = Quaternion.AngleAxis(12f, Vector3.right) * sp1.rotation;
        if (b.TryGetValue("Head", out var head)) head.rotation = Quaternion.AngleAxis(15f, Vector3.right) * head.rotation;
    }

    static void Leg(Dictionary<string, Transform> b, int s, Vector3 thighDir, Vector3 shinDir, Vector3 footDir)
    {
        string side = s < 0 ? "Left" : "Right";
        b.TryGetValue(side + "UpLeg", out var thigh);
        b.TryGetValue(side + "Leg", out var shin);
        b.TryGetValue(side + "Foot", out var foot);
        Aim(thigh, shin, new Vector3(s * thighDir.x, thighDir.y, thighDir.z));
        Aim(shin, Child(b, shin, side + "Foot"), new Vector3(s * shinDir.x, shinDir.y, shinDir.z));
        if (foot != null) Aim(foot, Child(b, foot, side + "ToeBase"), footDir);
    }

    static void ArmPose(Dictionary<string, Transform> b, int s, Vector3 armDir, Vector3 foreDir)
    {
        string side = s < 0 ? "Left" : "Right";
        b.TryGetValue(side + "Arm", out var arm);
        b.TryGetValue(side + "ForeArm", out var fore);
        Aim(arm, fore, new Vector3(s * armDir.x, armDir.y, armDir.z));
        Aim(fore, Child(b, fore, side + "Hand"), new Vector3(s * foreDir.x, foreDir.y, foreDir.z));
    }

    /// <summary>Стоит: руки опущены вдоль тела, локти чуть согнуты.</summary>
    static void PoseStand(Dictionary<string, Transform> b)
    {
        for (int s = -1; s <= 1; s += 2)
        {
            Leg(b, s, new Vector3(0.04f, -1f, 0.01f), new Vector3(0.02f, -1f, -0.02f), new Vector3(0f, -0.3f, 1f));
            ArmPose(b, s, new Vector3(0.13f, -1f, 0.03f), new Vector3(0.06f, -1f, 0.16f));
        }
    }

    /// <summary>Шаг: нога lead (−1 левая, 1 правая) впереди на пятке, другая сзади на носке; руки — наоборот.</summary>
    static void PoseWalk(Dictionary<string, Transform> b, int lead)
    {
        for (int s = -1; s <= 1; s += 2)
        {
            bool front = s == lead;
            if (front) Leg(b, s, new Vector3(0.04f, -0.94f, 0.34f), new Vector3(0.02f, -0.99f, 0.12f), new Vector3(0f, 0.1f, 1f));
            else Leg(b, s, new Vector3(0.04f, -0.96f, -0.28f), new Vector3(0.02f, -0.86f, -0.5f), new Vector3(0f, -0.75f, 0.66f));
            // Рука, противоположная передней ноге, — вперёд
            if (front) ArmPose(b, s, new Vector3(0.13f, -0.97f, -0.2f), new Vector3(0.06f, -0.98f, -0.05f));
            else ArmPose(b, s, new Vector3(0.13f, -0.96f, 0.24f), new Vector3(0.05f, -0.75f, 0.6f));
        }
        if (b.TryGetValue("Spine", out var sp)) sp.rotation = Quaternion.AngleAxis(3f, Vector3.right) * sp.rotation;
    }

    /// <summary>Проход: опорная нога прямо под телом, нога lift (−1 левая, 1 правая) согнута и проносится вперёд; руки у тела.</summary>
    static void PosePass(Dictionary<string, Transform> b, int lift)
    {
        for (int s = -1; s <= 1; s += 2)
        {
            if (s == lift) Leg(b, s, new Vector3(0.04f, -0.96f, 0.2f), new Vector3(0.02f, -0.8f, -0.6f), new Vector3(0f, -0.45f, 0.9f));
            else Leg(b, s, new Vector3(0.04f, -1f, 0.0f), new Vector3(0.02f, -1f, 0.0f), new Vector3(0f, -0.25f, 1f));
            ArmPose(b, s, new Vector3(0.13f, -1f, 0.03f), new Vector3(0.06f, -0.95f, 0.25f));
        }
        if (b.TryGetValue("Spine", out var sp)) sp.rotation = Quaternion.AngleAxis(3f, Vector3.right) * sp.rotation;
    }

    /// <summary>Запомнить текущую позу модели (кости + место) как цель шага Pose.</summary>
    static void BakePose(CutsceneActor perf)
    {
        if (perf == null) return;
        var bones = perf.poseBones != null && perf.poseBones.Length > 0 ? perf.poseBones
                  : perf.GetComponentsInChildren<Transform>(true).Where(t => t != perf.transform && t.GetComponent<Renderer>() == null).ToArray();
        perf.poseBones = bones;
        perf.posePositions = bones.Select(t => t.localPosition).ToArray();
        perf.poseRotations = bones.Select(t => t.localRotation).ToArray();
        perf.posePosition = perf.transform.position;
        perf.poseRotation = perf.transform.rotation;
    }

    static StoryCutscene.Shot Shot(Transform parent, string name, Vector3 fromPos, Vector3 fromLook, Vector3 toPos, Vector3 toLook, float dur)
    {
        var a = new GameObject(name + " from").transform;
        a.SetParent(parent, false);
        a.SetPositionAndRotation(fromPos, Quaternion.LookRotation(fromLook - fromPos));
        var b = new GameObject(name + " to").transform;
        b.SetParent(parent, false);
        b.SetPositionAndRotation(toPos, Quaternion.LookRotation(toLook - toPos));
        return new StoryCutscene.Shot { from = a, to = b, duration = dur };
    }

    /// <summary>На коленях, наклонился к воде, руки упёрлись в землю, взгляд вниз (стоячая система: лицо +Z).</summary>
    static void PoseKneel(Dictionary<string, Transform> b)
    {
        for (int s = -1; s <= 1; s += 2)
        {
            string side = s < 0 ? "Left" : "Right";
            b.TryGetValue(side + "UpLeg", out var thigh);
            b.TryGetValue(side + "Leg", out var shin);
            Aim(thigh, shin, new Vector3(s * 0.12f, -0.82f, 0.55f));
            Aim(shin, Child(b, shin, side + "Foot"), new Vector3(s * 0.04f, -0.06f, -1f));
            if (b.TryGetValue(side + "Foot", out var foot)) Aim(foot, Child(b, foot, side + "ToeBase"), new Vector3(0f, -0.15f, -1f));
        }
        // Устал: спина чуть согнута, плечи опущены, голова поникла к воде (не поклон)
        if (b.TryGetValue("Spine", out var sp)) sp.rotation = Quaternion.AngleAxis(6f, Vector3.right) * sp.rotation;
        if (b.TryGetValue("Spine1", out var sp1)) sp1.rotation = Quaternion.AngleAxis(9f, Vector3.right) * sp1.rotation;
        if (b.TryGetValue("Spine2", out var sp2)) sp2.rotation = Quaternion.AngleAxis(7f, Vector3.right) * sp2.rotation;
        for (int s = -1; s <= 1; s += 2)
            if (b.TryGetValue(s < 0 ? "LeftShoulder" : "RightShoulder", out var sh)) sh.rotation = Quaternion.AngleAxis(-s * 8f, Vector3.forward) * sh.rotation;
        if (b.TryGetValue("Neck", out var neck)) neck.rotation = Quaternion.AngleAxis(14f, Vector3.right) * neck.rotation;
        if (b.TryGetValue("Head", out var head)) head.rotation = Quaternion.AngleAxis(24f, Vector3.right) * head.rotation;
        for (int s = -1; s <= 1; s += 2)
        {
            string side = s < 0 ? "Left" : "Right";
            b.TryGetValue(side + "Arm", out var arm);
            b.TryGetValue(side + "ForeArm", out var fore);
            // Ладони на бёдрах
            Aim(arm, fore, new Vector3(s * 0.16f, -0.92f, 0.36f));
            Aim(fore, Child(b, fore, side + "Hand"), new Vector3(s * -0.05f, -0.45f, 0.9f));
        }
    }

    /// <summary>Кромка воды: суша у самой воды, ближе к пути «поле боя → деревня», в 40–150 м от поля.</summary>
    static bool FindBank(Vector3 field, Vector3 village, out Vector3 bank, out Vector3 dir)
    {
        bank = Vector3.zero; dir = Vector3.forward;
        if (terrain == null) return false;
        float best = float.MaxValue;
        var dirs = new Vector3[8];
        for (int i = 0; i < 8; i++) dirs[i] = Quaternion.Euler(0f, i * 45f, 0f) * Vector3.forward;
        var zones = Object.FindObjectsByType<Settlement>(FindObjectsSortMode.None).Where(z => z.IsHome).ToArray();
        for (float x = -160f; x <= 160f; x += 2f)
            for (float z = -160f; z <= 160f; z += 2f)
            {
                Vector3 p = field + new Vector3(x, 0f, z);
                float d = new Vector2(x, z).magnitude;
                if (d < 40f || d > 150f) continue;
                float h = H(p);
                if (h < waterY + 0.05f || h > waterY + 0.9f) continue;
                Vector3 wdir = Vector3.zero; int wet = 0;
                foreach (var dd in dirs)
                    if (H(p + dd * 2.2f) < waterY - 0.25f) { wdir += dd; wet++; }
                if (wet == 0 || wet > 4) continue;   // у кромки, а не на островке
                if (zones.Any(zz => zz.Contains(p, 4f))) continue;
                if (Slope(p) > 25f || Blocked(p)) continue;
                float score = DistToSegment(p, field, village) + Mathf.Abs(d - 75f) * 0.4f;
                if (score < best) { best = score; bank = p; dir = wdir.normalized; }
            }
        return best < float.MaxValue;
    }

    static float DistToSegment(Vector3 p, Vector3 a, Vector3 b)
    {
        Vector2 P = new Vector2(p.x, p.z), A = new Vector2(a.x, a.z), B = new Vector2(b.x, b.z);
        Vector2 ab = B - A;
        float t = Mathf.Clamp01(Vector2.Dot(P - A, ab) / Mathf.Max(1e-4f, ab.sqrMagnitude));
        return (P - (A + ab * t)).magnitude;
    }

    // ======================================================================
    // Деревня
    static VillageBoyScene BuildVillage(Transform root, Settlement village, Vector3 from)
    {
        var doors = Object.FindObjectsByType<Door>(FindObjectsSortMode.None).Where(d => village.Contains(d.transform.position, 6f)).ToList();
        if (doors.Count == 0) { Debug.LogWarning("[Story] No doors in the village: the boy scene is skipped."); return null; }
        // Ближайшая дверь, к которой герой может подойти так, чтобы крыльцо было видно (не загорожено другими домами)
        Door door = null;
        Vector3 dp = default, inward = default, pp = default, toDoor = default, walkA = default, walkB = default;
        foreach (var d in doors.OrderBy(d => (d.transform.position - from).sqrMagnitude))
            if (DoorApproach(d, out dp, out inward, out pp, out toDoor, out walkA, out walkB)) { door = d; break; }
        if (door == null)
        {
            Debug.LogWarning("[Story] Village cutscene: no door with a clear view, using the nearest one.");
            door = doors.OrderBy(d => (d.transform.position - from).sqrMagnitude).First();
            DoorApproach(door, out dp, out inward, out pp, out toDoor, out walkA, out walkB);
        }

        var g = new GameObject("Village_BoyScene").transform;
        g.SetParent(root);
        g.position = dp;
        var porch = new GameObject("Porch").transform; porch.SetParent(g);
        porch.position = pp;
        var inside = new GameObject("Inside").transform; inside.SetParent(g);
        Vector3 ip = dp + inward * 1.6f; ip.y = GroundBelow(ip, dp.y, DoorBottom(door) + 0.25f);
        inside.position = ip;
        // Проём двери: порог, здесь встаёт мать
        var doorway = new GameObject("Doorway").transform; doorway.SetParent(g);
        Vector3 wp = dp + inward * 0.2f; wp.y = GroundBelow(wp, dp.y, DoorBottom(door) + 0.25f);
        doorway.position = wp;

        var scene = g.gameObject.AddComponent<VillageBoyScene>();
        scene.door = door;
        scene.porchPoint = porch;
        scene.insidePoint = inside;
        scene.doorwayPoint = doorway;
        scene.boyVoice = AssetDatabase.LoadAssetAtPath<AudioClip>(VoiceDir + "/РебёнокИзДвери/1акт мальчик реплика 1.mp3");
        scene.motherVoice = AssetDatabase.LoadAssetAtPath<AudioClip>(VoiceDir + "/МатьРебёнка/1акт мама мальчик реплика1.mp3");
        var popV = Object.FindFirstObjectByType<WorldPopulation>();
        scene.boy = popV != null && popV.villagerPrefab != null
            ? NpcModel(popV.villagerPrefab, g, "Boy", ip, Quaternion.identity, 0.64f, BoyMaterial(popV), true)
            : Person(g, "Boy (placeholder)", 1.1f, 0.36f, "Child", ip);
        scene.mother = popV != null && popV.femalePrefab != null
            ? NpcModel(popV.femalePrefab, g, "Mother", ip, Quaternion.identity, 1f, Look(popV.femaleMaterials, 1), true)
            : Person(g, "Mother (placeholder)", 1.68f, 0.44f, "Mother", ip);
        scene.boy.SetActive(false);
        scene.mother.SetActive(false);

        // Катсцена: герой входит в деревню, камера резко поворачивается на дом — мальчик, мать, дверь. Дверь закрылась — конец.
        Vector3 side = Vector3.Cross(Vector3.up, toDoor);
        var hero = CreateHeroActor(g, "Hero (village cutscene actor)");
        StoryCutscene vcut = null;
        if (hero != null)
        {
            var perf = hero.GetComponent<CutsceneActor>();
            hero.transform.SetPositionAndRotation(walkA, Quaternion.LookRotation(toDoor));
            perf.steps = new[]
            {
                new CutsceneActor.Step { kind = CutsceneActor.StepKind.Walk, from = walkA, to = walkB, duration = 0f },
                new CutsceneActor.Step { kind = CutsceneActor.StepKind.Idle, duration = 60f },
            };
            vcut = new GameObject("Cutscene_Village").AddComponent<StoryCutscene>();
            vcut.transform.SetParent(g);
            vcut.actor = hero;
            vcut.performer = perf;
            float walkTime = Vector3.Distance(walkA, walkB) / perf.walkSpeed;
            Vector3 headA = walkA + Vector3.up * 1.6f;
            var s1 = Shot(vcut.transform, "Shot0 (he walks in)", walkA - toDoor * 3.2f + side * 1.4f + Vector3.up * 1.9f, headA,
                                                                 walkB - toDoor * 3.4f + side * 1.2f + Vector3.up * 1.8f, walkB + Vector3.up * 1.6f, Mathf.Max(3f, walkTime - 0.3f));
            s1.lookAtActor = true;
            s1.untilActorStep = 1;   // камера поворачивается к дому, как только он остановился
            s1.lookOffset = new Vector3(0f, -0.1f, 0f);
            Vector3 camHouse = walkB - toDoor * 0.8f + side * 0.9f + Vector3.up * 1.65f;
            Vector3 porchLook = pp + Vector3.up * 1.0f;
            var s2 = Shot(vcut.transform, "Shot1 (the house)", camHouse, porchLook, camHouse + (pp - camHouse).normalized * 1.2f, porchLook, 3f);
            s2.whipIn = true;
            s2.whipTime = 0.3f;
            s2.holdUntilReleased = true;
            s2.startTarget = scene;
            s2.startMessage = "Play";
            vcut.shots = new[] { s1, s2 };
            scene.watchTarget = hero.transform;
            scene.releaseOnDoorClosed = vcut;
        }

        var trig = new GameObject("Trigger_Boy").AddComponent<StoryTrigger>();
        trig.transform.SetParent(g);
        trig.transform.position = pp;
        trig.radius = 15f;
        trig.startQuest = "those_who_hide";
        if (vcut != null) trig.cutscene = vcut;
        else
        {
            if (trig.onFire == null) trig.onFire = new UnityEngine.Events.UnityEvent();
            UnityEventTools.AddVoidPersistentListener(trig.onFire, scene.Play);
        }

        var reach = new GameObject("Trigger_Village").AddComponent<StoryTrigger>();
        reach.transform.SetParent(root);
        reach.transform.position = village.Center;
        reach.zone = village;
        reach.progressQuest = "those_who_hide";
        reach.progressObjective = "reach_village";
        return scene;
    }

    // ======================================================================
    // Акт II
    const string ParticleMatPath = "Packages/com.unity.render-pipelines.universal/Runtime/Materials/ParticlesUnlit.mat";

    static Material Look(Material[] looks, int i) => looks != null && looks.Length > 0 ? looks[Mathf.Abs(i) % looks.Length] : null;

    const string VoiceDir = "Assets/-Assets/-Sounds/Реплики";
    const string BoyTexPath = "Assets/-Assets/-Models/NPC/boytexture/boy_texture.png";
    const string BoyMatPath = "Assets/-Assets/-Models/NPC/boytexture/Boy.mat";
    const string DeathFbx = "Assets/-Assets/MixamoAnimations/Falling Back Death.fbx";

    /// <summary>Материал мальчика: копия материала жителя с его текстурой (лежит отдельно, взрослым жителям не достаётся).</summary>
    static Material BoyMaterial(WorldPopulation pop)
    {
        var tex = AssetDatabase.LoadAssetAtPath<Texture2D>(BoyTexPath);
        if (tex == null) return pop != null ? Look(pop.villagerMaterials, 2) : null;
        var m = AssetDatabase.LoadAssetAtPath<Material>(BoyMatPath);
        if (m == null)
        {
            var src = pop != null ? Look(pop.villagerMaterials, 0) : null;
            m = src != null ? new Material(src) : new Material(Shader.Find("Universal Render Pipeline/Lit"));
            m.name = "Boy";
            AssetDatabase.CreateAsset(m, BoyMatPath);
        }
        if (m.HasProperty("_BaseMap")) m.SetTexture("_BaseMap", tex);
        if (m.HasProperty("_MainTex")) m.SetTexture("_MainTex", tex);
        if (m.HasProperty("_BaseColor")) m.SetColor("_BaseColor", Color.white);
        if (m.HasProperty("_Color")) m.SetColor("_Color", Color.white);
        EditorUtility.SetDirty(m);
        return m;
    }

    /// <summary>Модель жителя без поведения (для сцен): из префаба убраны Villager, звук, ноша; keepBody=false — ещё и тело (CC, здоровье).</summary>
    static GameObject NpcModel(GameObject prefab, Transform parent, string name, Vector3 pos, Quaternion rot, float scale, Material mat, bool stripBody)
    {
        var go = (GameObject)PrefabUtility.InstantiatePrefab(prefab);
        PrefabUtility.UnpackPrefabInstance(go, PrefabUnpackMode.Completely, InteractionMode.AutomatedAction);
        go.name = name;
        go.SetActive(true);
        go.transform.SetParent(parent, true);
        go.transform.SetPositionAndRotation(pos, rot);
        go.transform.localScale = Vector3.one * scale;
        foreach (var c in go.GetComponentsInChildren<CarryProp>(true)) Object.DestroyImmediate(c.gameObject);
        // Порядок важен: сначала то, что требует другие компоненты (RequireComponent)
        foreach (var c in go.GetComponents<VillagerAudio>()) Object.DestroyImmediate(c);
        foreach (var c in go.GetComponents<Villager>()) Object.DestroyImmediate(c);
        if (stripBody)
        {
            foreach (var mb in go.GetComponents<MonoBehaviour>())
                if (mb != null && !(mb is Actor) && !(mb is Health)) Object.DestroyImmediate(mb);
            foreach (var c in go.GetComponents<Actor>()) Object.DestroyImmediate(c);
            foreach (var c in go.GetComponents<Health>()) Object.DestroyImmediate(c);
            foreach (var c in go.GetComponents<CharacterController>()) Object.DestroyImmediate(c);
        }
        if (go.GetComponent<Villager>() != null) Debug.LogWarning("[Story] Could not strip Villager from " + name);
        if (mat != null)
            foreach (var r in go.GetComponentsInChildren<Renderer>(true))
                r.sharedMaterials = Enumerable.Repeat(mat, r.sharedMaterials.Length).ToArray();
        var an = go.GetComponentInChildren<Animator>(true);
        if (an != null) { an.applyRootMotion = false; an.cullingMode = AnimatorCullingMode.AlwaysAnimate; }
        return go;
    }

    /// <summary>Ровный (без поворота) коллайдер по видимой модели — чтобы луч из камеры попадал в лежащее тело.</summary>
    static void HitBox(GameObject go, float pad = 0.1f)
    {
        var rends = go.GetComponentsInChildren<Renderer>(true);
        if (rends.Length == 0) return;
        Bounds b = rends[0].bounds;
        foreach (var r in rends) b.Encapsulate(r.bounds);
        // Тело в запечённой позе: границы скин-меша — по позе связки, а не по тому, как оно лежит
        var pts = go.GetComponentInChildren<SkinnedMeshRenderer>(true) != null ? MeshPoints(go, 7) : null;
        if (pts != null && pts.Count > 0) { b = new Bounds(pts[0], Vector3.zero); foreach (var v in pts) b.Encapsulate(v); }
        var hit = new GameObject("HitBox");
        hit.transform.SetParent(go.transform, true);
        hit.transform.SetPositionAndRotation(b.center, Quaternion.identity);
        var box = hit.AddComponent<BoxCollider>();
        Vector3 ls = hit.transform.lossyScale;
        box.size = new Vector3((b.size.x + pad) / ls.x, Mathf.Max(0.35f, b.size.y + pad) / ls.y, (b.size.z + pad) / ls.z);
    }

    /// <summary>
    /// Тело на земле: поза — последний кадр анимации падения на спину (Falling Back Death), запечённая в кости;
    /// лицом вниз — тело переворачивается вокруг своей оси. Потом наклон под склон и подъём так, чтобы ни одна вершина
    /// меша не уходила в землю (мальчик был «впечатан»). Animator выключен — поза не сбрасывается в игре.
    /// </summary>
    static GameObject Body(GameObject prefab, Transform parent, string name, Vector3 pos, float yaw, float scale, Material mat, bool faceDown)
    {
        Vector3 g = pos;
        Settlement.GroundAt(pos, out g);
        g.y = GroundBelow(g, g.y, g.y + 0.6f);
        var go = NpcModel(prefab, parent, name, g, Quaternion.Euler(0f, yaw, 0f), scale, mat, true);
        var an = go.GetComponentInChildren<Animator>(true);
        var clip = deathClip != null ? deathClip : (deathClip = LivingWorldSetupTool.HumanoidClip(DeathFbx, "Corpse_FallingBack"));
        bool posed = an != null && clip != null && SamplePose(an, clip, clip.length - 1f / 30f);
        if (an != null) an.enabled = false;
        if (!posed)
        {
            Debug.LogWarning($"[Story] {name}: no death pose, the body is laid down by rotation.");
            go.transform.rotation = Quaternion.Euler(0f, yaw, 0f) * Quaternion.Euler(faceDown ? 85f : -85f, 0f, 0f);
        }
        LayOnGround(go, an, posed && faceDown);
        foreach (var smr in go.GetComponentsInChildren<SkinnedMeshRenderer>(true)) smr.updateWhenOffscreen = true;   // кости не там, где границы префаба
        return go;
    }

    static AnimationClip deathClip;

    /// <summary>Поза из клипа в момент time — записывается прямо в кости (граф анимации в редакторе, затем снимок).</summary>
    static bool SamplePose(Animator an, AnimationClip clip, float time)
    {
        if (an == null || clip == null || !an.gameObject.activeInHierarchy) return false;
        an.enabled = true;
        var ts = an.GetComponentsInChildren<Transform>(true);
        var before = ts.Select(t => t.localRotation).ToArray();
        var graph = PlayableGraph.Create("CorpsePose");
        try
        {
            var output = AnimationPlayableOutput.Create(graph, "Pose", an);
            var cp = AnimationClipPlayable.Create(graph, clip);
            cp.SetApplyFootIK(false);
            cp.SetTime(Mathf.Max(0f, time));
            output.SetSourcePlayable(cp);
            graph.Evaluate(0f);
            var lp = ts.Select(t => t.localPosition).ToArray();
            var lr = ts.Select(t => t.localRotation).ToArray();
            var ls = ts.Select(t => t.localScale).ToArray();
            graph.Destroy();
            for (int i = 0; i < ts.Length; i++)
            {
                if (ts[i] == an.transform) continue;
                ts[i].localPosition = lp[i]; ts[i].localRotation = lr[i]; ts[i].localScale = ls[i];
            }
            float moved = 0f;
            for (int i = 0; i < ts.Length; i++) moved = Mathf.Max(moved, Quaternion.Angle(before[i], ts[i].localRotation));
            return moved > 5f;
        }
        finally { if (graph.IsValid()) graph.Destroy(); }
    }

    /// <summary>Перевернуть лицом вниз (если надо), наклонить под склон и поднять над землёй по вершинам меша.</summary>
    static void LayOnGround(GameObject go, Animator an, bool faceDown)
    {
        Transform Bone(HumanBodyBones b) => an != null && an.isHuman ? an.GetBoneTransform(b) : null;
        var hips = Bone(HumanBodyBones.Hips);
        var head = Bone(HumanBodyBones.Head);
        var lf = Bone(HumanBodyBones.LeftFoot); var rf = Bone(HumanBodyBones.RightFoot);
        if (hips != null && head != null && lf != null && rf != null)
        {
            Vector3 feet = (lf.position + rf.position) * 0.5f;
            // Поза легла не целиком (руки и ноги из клипа, а корпус стоит) — укладываем на спину: голова назад
            Vector3 up = head.position - feet;
            if (up.y > up.magnitude * 0.5f)
                go.transform.RotateAround(feet, go.transform.right, -90f);
            feet = (lf.position + rf.position) * 0.5f;
            Vector3 axis = head.position - feet; axis.y = 0f;
            if (faceDown && axis.sqrMagnitude > 0.01f) go.transform.RotateAround(hips.position, axis.normalized, 180f);
            // Наклон вдоль тела под склон земли
            feet = (lf.position + rf.position) * 0.5f;
            Vector3 flat = head.position - feet; flat.y = 0f;
            if (flat.sqrMagnitude > 0.04f)
            {
                float gh = GroundBelow(head.position, head.position.y, head.position.y + 0.6f);
                float gf = GroundBelow(feet, feet.y, feet.y + 0.6f);
                Vector3 want = flat + Vector3.up * Mathf.Clamp(gh - gf, -flat.magnitude * 0.6f, flat.magnitude * 0.6f);
                var q = Quaternion.FromToRotation(flat, want);
                q.ToAngleAxis(out float ang, out Vector3 ax);
                if (ang > 0.5f && ax.sqrMagnitude > 0.5f) go.transform.RotateAround(hips.position, ax, ang);
            }
        }
        // Ни одна вершина не ниже земли под ней
        var pts = MeshPoints(go, 3);
        if (pts.Count == 0) return;
        var cache = new Dictionary<Vector2Int, float>();
        float minOff = float.PositiveInfinity;
        foreach (var v in pts)
        {
            var key = new Vector2Int(Mathf.RoundToInt(v.x * 5f), Mathf.RoundToInt(v.z * 5f));
            if (!cache.TryGetValue(key, out float gy)) cache[key] = gy = GroundBelow(v, go.transform.position.y, go.transform.position.y + 0.5f);
            minOff = Mathf.Min(minOff, v.y - gy);
        }
        if (!float.IsInfinity(minOff)) go.transform.position += Vector3.up * (0.015f - minOff);
    }

    /// <summary>Вершины мешей в мире (скин — в текущей позе костей), каждая step-я.</summary>
    static List<Vector3> MeshPoints(GameObject go, int step)
    {
        var list = new List<Vector3>();
        var baked = new Mesh();
        foreach (var smr in go.GetComponentsInChildren<SkinnedMeshRenderer>(true))
        {
            if (smr.sharedMesh == null) continue;
            smr.BakeMesh(baked, true);
            var vs = baked.vertices;
            var t = smr.transform;
            for (int i = 0; i < vs.Length; i += step) list.Add(t.position + t.rotation * vs[i]);
        }
        foreach (var mf in go.GetComponentsInChildren<MeshFilter>(true))
        {
            if (mf.sharedMesh == null || mf.GetComponent<Renderer>() == null) continue;
            var vs = mf.sharedMesh.vertices;
            for (int i = 0; i < vs.Length; i += step) list.Add(mf.transform.TransformPoint(vs[i]));
        }
        Object.DestroyImmediate(baked);
        return list;
    }

    static StoryTalk Talk(GameObject go, string prompt, string quest, string objective, params (string who, string text)[] lines)
    {
        var t = go.AddComponent<StoryTalk>();
        t.prompt = prompt;
        t.requireActiveQuest = quest;
        t.progressQuest = quest;
        t.progressObjective = objective;
        t.maxDistance = 3.2f;
        t.lines = lines.Select(l => new StoryTalk.Line { speaker = l.who, text = l.text }).ToArray();
        return t;
    }

    static Bounds HouseBounds(Transform door)
    {
        for (var p = door.parent; p != null; p = p.parent)
        {
            var rends = p.GetComponentsInChildren<Renderer>();
            if (rends.Length == 0) continue;
            Bounds b = rends[0].bounds;
            foreach (var rr in rends) b.Encapsulate(rr.bounds);
            if (b.size.x > 3f && b.size.z > 3f && b.size.x < 40f && b.size.z < 40f) return b;
        }
        return new Bounds(door.position + Vector3.up * 2f, new Vector3(4f, 4f, 4f));
    }

    /// <summary>Город: соглядатай Церкви и его маршрут (каждый отрезок без стен на пути), письмо Аббату.</summary>
    static void BuildWatcher(Transform root, Settlement town, WorldPopulation pop)
    {
        if (pop == null || pop.villagerPrefab == null) return;
        var g = new GameObject("Act2_Watcher_" + town.displayName).transform;
        g.SetParent(root);
        g.position = town.Center;

        // Маршрут: старт недалеко от центра, дальше 3 отрезка по 10-18 м с чистой линией (дома не мешают)
        var pts = new List<Vector3>();
        var oldState = Random.state;
        Random.InitState(4242 + town.displayName.GetHashCode());
        for (int i = 0; i < 40 && pts.Count == 0; i++)
            if (town.RandomPoint(out Vector3 p, 0.5f) && (p - town.Center).magnitude > 8f) pts.Add(p);
        if (pts.Count == 0) pts.Add(town.Center);
        for (int k = 0; k < 3; k++)
        {
            Vector3 prev = pts[pts.Count - 1];
            for (int i = 0; i < 60; i++)
            {
                if (!town.RandomPoint(out Vector3 p, 0.85f)) continue;
                float d = (p - prev).magnitude;
                if (d < 10f || d > 20f) continue;
                if (pts.Any(q => (q - p).sqrMagnitude < 64f)) continue;
                if (Physics.Linecast(prev + Vector3.up * 1.1f, p + Vector3.up * 1.1f, ~0, QueryTriggerInteraction.Ignore)) continue;
                if (Physics.Linecast(prev + Vector3.up * 0.5f, p + Vector3.up * 0.5f, ~0, QueryTriggerInteraction.Ignore)) continue;
                pts.Add(p);
                break;
            }
        }
        Random.state = oldState;
        var route = new Transform[pts.Count];
        for (int i = 0; i < pts.Count; i++)
        {
            route[i] = new GameObject("Route" + i).transform;
            route[i].SetParent(g);
            route[i].position = pts[i];
        }

        var man = NpcModel(pop.villagerPrefab, g, "Watcher", pts[0], Quaternion.identity, 1f, Look(pop.villagerMaterials, 0), false);
        var health = man.GetComponent<Health>();
        if (health != null) { health.maxHealth = 10f; health.team = Team.Neutral; health.grantsEmber = false; }
        var w = man.AddComponent<WatcherNPC>();
        w.town = town;
        w.route = route;
        w.animator = man.GetComponentInChildren<Animator>(true);
        w.body = w.animator != null ? w.animator.gameObject : null;

        // Письмо, которое он роняет
        var letter = new GameObject("Letter_To_The_Abbot");
        letter.transform.SetParent(g);
        letter.transform.position = pts[0];
        var paper = Prim(PrimitiveType.Cube, letter.transform, "Paper", "Paper", new Vector3(0.3f, 0.015f, 0.4f), false);
        paper.transform.localPosition = Vector3.up * 0.06f;   // поверх травы
        var glow = new GameObject("Glow").AddComponent<Light>();   // заметно в траве, как тела с добычей
        glow.transform.SetParent(letter.transform, false);
        glow.transform.localPosition = Vector3.up * 0.5f;
        glow.type = LightType.Point; glow.color = new Color(1f, 0.62f, 0.3f); glow.intensity = 1.6f; glow.range = 2.5f; glow.shadows = LightShadows.None;
        var seal = Prim(PrimitiveType.Cylinder, letter.transform, "Seal", "Cloth", new Vector3(0.05f, 0.004f, 0.05f), false);
        seal.transform.localPosition = new Vector3(0.04f, 0.07f, -0.08f);
        var col = letter.AddComponent<BoxCollider>();
        col.center = Vector3.up * 0.1f; col.size = new Vector3(0.6f, 0.25f, 0.6f);
        var t = letter.AddComponent<StoryTalk>();
        t.prompt = "(E) Pick up the letter";
        t.maxDistance = 3f;
        t.hideAfter = true;
        t.noteTitle = "A letter to the Abbot";
        t.noteTag = "abbot_report";
        t.noteText = "To His Grace the Abbot.\n\nThe walker from the ford has come to the town, as you foretold. He wears a hood now and walks among the living, and they do not know him. He does not attack. He listens.\n\nBefore the town he passed the little village by the stream. A boy saw his face. The mother saw it, and the others behind their shutters. They have seen what was not meant to be seen. What shall be done with them?\n\nI await your word.\nBrother Ansel";
        letter.SetActive(false);
        w.letter = letter;
    }

    /// <summary>Сожжённая деревня: огонь и дым над домами, тела, мальчик у своего крыльца, выжившая мать.</summary>
    static void BuildVillageBurn(Transform root, Settlement village, VillageBoyScene boyScene, WorldPopulation pop)
    {
        var g = new GameObject("Act2_VillageBurn").transform;
        g.SetParent(root);
        g.position = village.Center;
        var burn = g.gameObject.AddComponent<VillageBurn>();
        burn.village = village;
        burn.particleMaterial = AssetDatabase.LoadAssetAtPath<Material>(ParticleMatPath);
        if (burn.particleMaterial == null) Debug.LogWarning("[Story] URP ParticlesUnlit material not found: fire will use the default.");
        // Огонь WarFX (зацикленные копии — Tools/World/Apply New Content)
        ContentUpdateTool.MakeFireFx();
        burn.firePrefab = AssetDatabase.LoadAssetAtPath<GameObject>(ContentUpdateTool.FireHousePath);
        burn.smoulderPrefab = AssetDatabase.LoadAssetAtPath<GameObject>(ContentUpdateTool.FireSmallPath);

        // Огонь — над крышами ближайших домов, остальные дымятся
        var doors = Object.FindObjectsByType<Door>(FindObjectsSortMode.None).Where(d => village.Contains(d.transform.position, 6f))
            .OrderBy(d => (d.transform.position - village.Center).sqrMagnitude).ToList();
        var houses = new List<Bounds>();
        foreach (var d in doors)
        {
            var b = HouseBounds(d.transform);
            if (houses.Any(h => (h.center - b.center).sqrMagnitude < 9f)) continue;
            houses.Add(b);
        }
        var fires = new List<Transform>();
        var smokes = new List<Transform>();
        for (int i = 0; i < houses.Count; i++)
        {
            var b = houses[i];
            var p = new GameObject((i < 4 ? "Fire" : "Smoke") + i).transform;
            p.SetParent(g);
            p.position = new Vector3(b.center.x, b.max.y - 0.8f, b.center.z);
            (i < 4 ? fires : smokes).Add(p);
            if (smokes.Count >= 4) break;
        }
        burn.firePoints = fires.ToArray();
        burn.smokePoints = smokes.ToArray();

        var ruin = new GameObject("Ruin").transform;
        ruin.SetParent(g);
        burn.ruin = ruin.gameObject;
        var anims = new List<Animator>();
        if (pop == null || pop.villagerPrefab == null) { Debug.LogWarning("[Story] No villager prefab: the burned village has no bodies."); return; }

        // Тела жителей у центра деревни
        var oldState = Random.state;
        Random.InitState(777);
        for (int i = 0; i < 5; i++)
        {
            if (!village.RandomPoint(out Vector3 p, 0.55f)) continue;
            bool woman = i % 2 == 1 && pop.femalePrefab != null;
            var body = Body(woman ? pop.femalePrefab : pop.villagerPrefab, ruin, woman ? "Body_Woman" : "Body_Man", p, Random.Range(0f, 360f), 1f,
                            Look(woman ? pop.femaleMaterials : pop.villagerMaterials, i), Random.value < 0.5f);
            if (i == 0)
            {
                HitBox(body);
                var t = Talk(body, "(E) Look at the body", "", "",
                    ("", "Not burned. Cut down. The wounds are clean and even, as if they were made in prayer."),
                    ("", "A sign is scratched into the door behind him: the circle and the line of the Church."));
            }
        }
        Random.state = oldState;

        // Мальчик у своего крыльца и мать рядом с ним
        Vector3 porch = boyScene != null && boyScene.porchPoint != null ? boyScene.porchPoint.position : village.Center;
        Vector3 inward = boyScene != null && boyScene.insidePoint != null ? Vector3.ProjectOnPlane(boyScene.insidePoint.position - porch, Vector3.up).normalized : Vector3.forward;
        if (inward.sqrMagnitude < 0.01f) inward = Vector3.forward;
        Vector3 side = Vector3.Cross(Vector3.up, inward);
        Vector3 boyPos = porch - inward * 1.4f + side * 0.3f;
        float boyYaw = Quaternion.LookRotation(-inward).eulerAngles.y + 20f;
        var boy = Body(pop.villagerPrefab, ruin, "Body_Boy", boyPos, boyYaw, 0.64f, BoyMaterial(pop), false);
        HitBox(boy, 0.25f);
        Talk(boy, "(E) Look at the boy", "ashes", "find_boy",
            ("", "The boy who called to his mother. Mama, look, there is a man out there."),
            ("", "He only looked at you."));

        if (pop.femalePrefab != null)
        {
            Vector3 mp = boyPos + side * 1.3f - inward * 0.6f;
            Settlement.GroundAt(mp, out mp);
            var mother = NpcModel(pop.femalePrefab, ruin, "Survivor (the mother)", mp, Quaternion.LookRotation(boyPos - mp == Vector3.zero ? inward : Vector3.ProjectOnPlane(boyPos - mp, Vector3.up)), 1f, Look(pop.femaleMaterials, 1), true);
            var cap = mother.AddComponent<CapsuleCollider>();
            cap.center = Vector3.up * 0.8f; cap.height = 1.6f; cap.radius = 0.3f;
            var t = Talk(mother, "(E) Talk", "ashes", "survivor",
                ("Mother", "Do not come closer... Oh. It is you. The one from the road."),
                ("Mother", "They came at dawn. Men of the Church, with torches, and a hymn on their lips."),
                ("Mother", "They said our village had looked upon the walking dead. That eyes which see the dead belong to the dead."),
                ("Mother", "My boy... he was only looking at you. He was only looking."),
                ("Mother", "The ones still breathing they took up to the church on the hill. I hid in the well. I heard them singing all the way up."),
                ("Mother", "If you are what they say you are... then go up there. Make them stop singing."));
            t.facePlayer = true;
        }
        burn.corpseAnimators = anims.ToArray();

        var ret = new GameObject("Trigger_Ashes_Return").AddComponent<StoryTrigger>();
        ret.transform.SetParent(g);
        ret.transform.position = village.Center;
        ret.zone = village;
        ret.requireActiveQuest = "ashes";
        ret.progressQuest = "ashes";
        ret.progressObjective = "return";
        ruin.gameObject.SetActive(true);   // VillageBurn сам скрывает его до пожара
    }

    /// <summary>Церковь на холме: паства Аббата встречает героя.</summary>
    static void BuildChurch(Transform root, WorldPopulation pop)
    {
        if (pop == null || pop.church == null) { Debug.LogWarning("[Story] No church in WorldPopulation: Act II ends at the village."); return; }
        var g = new GameObject("Act2_Church").transform;
        g.SetParent(root);
        g.position = pop.church.position;
        var amb = g.gameObject.AddComponent<ChurchAmbush>();
        amb.population = pop;
        var trig = g.gameObject.AddComponent<StoryTrigger>();
        trig.radius = 20f;
        trig.requireActiveQuest = "the_abbots_flock";
        trig.progressQuest = "the_abbots_flock";
        trig.progressObjective = "reach_church";
        if (trig.onFire == null) trig.onFire = new UnityEngine.Events.UnityEvent();
        UnityEventTools.AddVoidPersistentListener(trig.onFire, amb.Fire);
    }

    static GameObject Person(Transform parent, string name, float height, float width, string mat, Vector3 pos)
    {
        var rootGo = new GameObject(name);
        rootGo.transform.SetParent(parent);
        rootGo.transform.position = pos;
        var body = Prim(PrimitiveType.Capsule, rootGo.transform, "Body", mat, new Vector3(width, height * 0.5f, width), false);
        body.transform.localPosition = Vector3.up * height * 0.5f;
        var head = Prim(PrimitiveType.Sphere, rootGo.transform, "Head", mat, Vector3.one * width * 0.62f, false);
        head.transform.localPosition = Vector3.up * (height - width * 0.25f);
        rootGo.SetActive(false);
        return rootGo;
    }

    static Vector3 HouseCenter(Transform door, Vector3 fallback)
    {
        for (var p = door.parent; p != null; p = p.parent)
        {
            var rends = p.GetComponentsInChildren<Renderer>();
            if (rends.Length == 0) continue;
            Bounds b = rends[0].bounds;
            foreach (var rr in rends) b.Encapsulate(rr.bounds);
            if (b.size.x > 3f && b.size.z > 3f && b.size.x < 40f && b.size.z < 40f) return b.center;
        }
        return fallback - door.forward;
    }

    /// <summary>
    /// Пол или земля под точкой, не выше maxY (низ двери): столы и ящики у крыльца — не пол,
    /// иначе мальчик с матерью выходили «по столу» и висели в воздухе.
    /// </summary>
    static float GroundBelow(Vector3 p, float refY, float maxY = float.PositiveInfinity)
    {
        var hits = Physics.RaycastAll(new Vector3(p.x, refY + 1.2f, p.z), Vector3.down, 4f, ~0, QueryTriggerInteraction.Ignore);
        float best = float.NegativeInfinity;
        foreach (var h in hits)
            if (h.point.y <= maxY && h.point.y > best) best = h.point.y;
        return best > float.NegativeInfinity ? best : H(p);
    }

    /// <summary>Низ двери (порог) — по её мешам/коллайдерам.</summary>
    static float DoorBottom(Door door)
    {
        float y = float.PositiveInfinity;
        foreach (var r in door.GetComponentsInChildren<Renderer>()) y = Mathf.Min(y, r.bounds.min.y);
        if (float.IsInfinity(y)) foreach (var c in door.GetComponentsInChildren<Collider>()) y = Mathf.Min(y, c.bounds.min.y);
        return float.IsInfinity(y) ? door.transform.position.y : y;
    }

    // ======================================================================
    // Утилиты
    static float R(float a, float b) => a + (float)rng.NextDouble() * (b - a);

    static float H(Vector3 p) => terrain != null ? terrain.SampleHeight(p) + terrain.transform.position.y : p.y;

    static float Slope(Vector3 p)
    {
        if (terrain == null) return 0f;
        Vector3 tp = p - terrain.transform.position;
        var td = terrain.terrainData;
        return td.GetSteepness(tp.x / td.size.x, tp.z / td.size.z);
    }

    /// <summary>Стоит ли что-то (дом, камень, дерево-коллайдер) прямо тут.</summary>
    /// <summary>
    /// Подход к двери спереди: крыльцо, направление и отрезок ходьбы, с которого (и с камеры за плечом) крыльцо видно.
    /// false — такого подхода нет (дверь загорожена другими домами).
    /// </summary>
    static bool DoorApproach(Door door, out Vector3 dp, out Vector3 inward, out Vector3 pp, out Vector3 toDoor, out Vector3 walkA, out Vector3 walkB)
    {
        dp = door.transform.position;
        Vector3 house = HouseCenter(door.transform, dp);
        inward = house - dp; inward.y = 0f;
        if (inward.sqrMagnitude < 0.01f) inward = DoorInward(door.transform, dp);
        inward.Normalize();
        pp = dp - inward * 1.3f; pp.y = GroundBelow(pp, dp.y, DoorBottom(door) + 0.25f);
        toDoor = inward;
        walkA = pp - toDoor * 15f; walkB = pp - toDoor * 9f;
        // Крыльцо свободно: ни стола, ни ящика (мальчик и мать выходят туда и стоят)
        foreach (var c in Physics.OverlapCapsule(pp + Vector3.up * 0.4f, pp + Vector3.up * 1.5f, 0.3f, ~0, QueryTriggerInteraction.Ignore))
            if (!(c is TerrainCollider) && !c.transform.IsChildOf(door.transform)) return false;
        bool found = false;
        foreach (float dist in new[] { 9f, 7.5f, 6f, 4.5f })
        {
            for (int k = 0; k <= 16 && !found; k++)
            {
                float ang = (k % 2 == 1 ? 1f : -1f) * ((k + 1) / 2) * 10f;   // 0, 10, -10, 20, -20 ... ±80
                Vector3 d = Quaternion.Euler(0f, ang, 0f) * inward;
                Vector3 a = pp - d * (dist + 6f), bb = pp - d * dist;
                a.y = H(a); bb.y = H(bb);
                if (Blocked(a) || Blocked(bb) || Blocked(Vector3.Lerp(a, bb, 0.5f)) || a.y < waterY + 0.2f) continue;
                Vector3 sd = Vector3.Cross(Vector3.up, d);
                Vector3 camCandidate = bb - d * 0.8f + sd * 0.9f + Vector3.up * 1.65f;
                Vector3 look = pp + Vector3.up * 0.8f;
                // С камеры и с места, где он стоит, должно быть видно крыльцо (мальчика) — без чужих домов между ними
                if (!ClearView(camCandidate, look, door.transform) || !ClearView(bb + Vector3.up * 1.6f, look, door.transform)
                    || !ClearView(Vector3.Lerp(a, bb, 0.5f) + Vector3.up * 1.6f, look, door.transform)) continue;
                toDoor = d; walkA = a; walkB = bb; found = true;
            }
            if (found) break;
        }
        return found;
    }

    /// <summary>
    /// Куда «внутрь дома» смотрит дверь, если у неё повёрнутые оси (модели из Blender): нормаль — тонкая сторона
    /// её коробки, а внутрь — та сторона, над которой крыша.
    /// </summary>
    static Vector3 DoorInward(Transform door, Vector3 dp)
    {
        var r = door.GetComponentInChildren<Renderer>();
        Vector3 n = Vector3.forward;
        if (r != null)
        {
            dp = r.bounds.center;
            n = r.bounds.size.x < r.bounds.size.z ? Vector3.right : Vector3.forward;
        }
        Physics.SyncTransforms();
        bool RoofAbove(Vector3 p) => Physics.Raycast(p, Vector3.up, 12f, ~0, QueryTriggerInteraction.Ignore);
        bool plus = RoofAbove(dp + n * 1.5f), minus = RoofAbove(dp - n * 1.5f);
        if (plus != minus) return plus ? n : -n;
        // Обе или ни одна: внутрь — туда, где ближе стена
        float Free(Vector3 d) => Physics.Raycast(dp, d, out var h, 30f, ~0, QueryTriggerInteraction.Ignore) ? h.distance : 30f;
        return Free(n) < Free(-n) ? n : -n;
    }

    /// <summary>Видно ли точку b из a (не считая самой двери и её дома).</summary>
    static bool ClearView(Vector3 a, Vector3 b, Transform door)
    {
        Physics.SyncTransforms();
        Vector3 d = b - a;
        foreach (var h in Physics.RaycastAll(a, d.normalized, d.magnitude, ~0, QueryTriggerInteraction.Ignore))
        {
            if (h.collider is TerrainCollider) return false;
            if (h.collider.transform.IsChildOf(door) || door.IsChildOf(h.collider.transform)) continue;
            if (h.distance > d.magnitude - 0.3f) continue;
            return false;
        }
        return true;
    }

    static bool Blocked(Vector3 p)
    {
        Physics.SyncTransforms();
        foreach (var c in Physics.OverlapSphere(p + Vector3.up * 0.7f, 0.55f, ~0, QueryTriggerInteraction.Ignore))
            if (!(c is TerrainCollider) && c.GetComponentInParent<FirstPersonController>() == null) return true;
        return false;
    }

    static Vector3 Around(Vector3 c, float min, float max)
    {
        for (int i = 0; i < 25; i++)
        {
            Vector3 p = c + Quaternion.Euler(0f, R(0f, 360f), 0f) * Vector3.forward * R(min, max);
            p.y = H(p);
            if (p.y > waterY + 0.1f && !Blocked(p) && (p - c).sqrMagnitude > 2.5f * 2.5f) return p;
        }
        Vector3 q = c + Vector3.forward * max; q.y = H(q);
        return q;
    }

    static void EnsureFolder(string parent, string name)
    {
        if (!AssetDatabase.IsValidFolder($"{parent}/{name}")) AssetDatabase.CreateFolder(parent, name);
    }
}
