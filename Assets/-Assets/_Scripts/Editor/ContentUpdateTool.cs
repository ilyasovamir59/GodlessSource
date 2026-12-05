using System.Collections.Generic;
using System.IO;
using System.Linq;
using UnityEditor;
using UnityEditor.Animations;
using UnityEditor.SceneManagement;
using UnityEngine;

/// <summary>
/// Tools ▸ World ▸ Apply New Content — новое содержимое мира в открытой сцене (идемпотентно, можно запускать снова):
///   • огонь WarFX: зацикленные копии эффектов (в оригинале гаснут через 4 с и самоуничтожаются) — Prefabs/FX;
///   • томагавк: оружие из модели Tomahawk в сцене (префаб, предмет), лежит в ближайшем сундуке;
///     во всех сундуках — монеты и немного еды (ChestLoot);
///   • анимации из MixamoAnimations: второй вариант стойки у людей, быстрый бег у части рыцарей,
///     удар левой рукой (Bash) у монстров, магия культиста (Standing 2H Magic Attack 03);
///   • лампы у дверей, в домах, у торговцев и у ворот церкви (World_Lamps);
///   • озвучка людей (Resources/VoiceLibrary) из -Sounds/Реплики;
///   • карты у части торговцев, чёрное облачение главного культиста.
/// </summary>
public static class ContentUpdateTool
{
    public const string FxDir = "Assets/-Assets/Prefabs/FX";
    public const string FireHousePath = FxDir + "/Fire_House.prefab";
    public const string FireSmallPath = FxDir + "/Fire_Small.prefab";
    const string WarFx = "Assets/-Assets/GameAssets/JMO Assets/WarFX";
    const string FireHouseSrc = WarFx + "/_Effects/Fire/Black Smoke/WFX_Fire Natural Broad (Black Smoke).prefab";
    const string FireSmallSrc = WarFx + "/_Effects/Fire/Gray Smoke/WFX_Fire Natural (Gray Smoke).prefab";

    const string ItemDir = "Assets/-Assets/Items";
    const string ItemPrefabDir = "Assets/-Assets/Prefabs/Items";
    const string NpcDir = "Assets/-Assets/Prefabs/NPC";
    const string MixDir = "Assets/-Assets/MixamoAnimations/";
    const string VoiceDir = "Assets/-Assets/-Sounds/Реплики";
    const string VoicePath = "Assets/Resources/VoiceLibrary.asset";
    const string CardDir = "Assets/-Assets/Cards/Definitions";
    const string LeaderMat = "Assets/-Assets/-Models/Priest/Materials/diffuse_priest_logo.mat";

    [MenuItem("Tools/World/Apply New Content")]
    static void ApplyMenu()
    {
        if (EditorApplication.isPlayingOrWillChangePlaymode) { Debug.LogError("[Content] Exit Play Mode first."); return; }
        ApplyAll();
        var scene = EditorSceneManager.GetActiveScene();
        EditorSceneManager.MarkSceneDirty(scene);
        EditorSceneManager.SaveScene(scene);
        AssetDatabase.SaveAssets();
        Debug.Log("[Content] Done, scene saved.");
    }

    public static void ApplyAll()
    {
        MakeFireFx();
        SetupTomahawkAndChests();
        AnimationVariety();
        PlaceLamps();
        SetupVoices();
        SetupPopulation();
    }

    // =====================================================================
    // WarFX
    /// <summary>Зацикленные копии огня WarFX: loop, prewarm, без автоуничтожения; неподдержанные шейдеры — на URP.</summary>
    public static void MakeFireFx()
    {
        EnsureFolder("Assets/-Assets", "Prefabs");
        EnsureFolder("Assets/-Assets/Prefabs", "FX");
        LoopedCopy(FireHouseSrc, FireHousePath);
        LoopedCopy(FireSmallSrc, FireSmallPath);
    }

    static void LoopedCopy(string src, string dst)
    {
        if (AssetDatabase.LoadAssetAtPath<GameObject>(src) == null) { Debug.LogWarning("[Content] WarFX prefab not found: " + src); return; }
        var root = PrefabUtility.LoadPrefabContents(src);
        try
        {
            int removed = 0;
            foreach (var mb in root.GetComponentsInChildren<MonoBehaviour>(true))
            {
                if (mb == null) continue;
                string n = mb.GetType().Name;
                if (n.Contains("AutoDestruct") || n.Contains("AutoStop") || n.Contains("DeleteAfter") || n.StartsWith("WFX_Demo") || n.StartsWith("CFX_Demo"))
                { Object.DestroyImmediate(mb); removed++; }
            }
            var shaders = new HashSet<string>();
            foreach (var ps in root.GetComponentsInChildren<ParticleSystem>(true))
            {
                var m = ps.main;
                m.loop = true;
                m.prewarm = true;
                m.playOnAwake = true;
                m.stopAction = ParticleSystemStopAction.None;
                m.scalingMode = ParticleSystemScalingMode.Hierarchy;
                var r = ps.GetComponent<ParticleSystemRenderer>();
                if (r == null) continue;
                foreach (var mat in r.sharedMaterials)
                {
                    if (mat == null) continue;
                    shaders.Add($"{mat.name}: {mat.shader.name}{(mat.shader.isSupported ? "" : " (UNSUPPORTED)")}");
                    if (!mat.shader.isSupported) FixMaterial(mat);
                }
            }
            PrefabUtility.SaveAsPrefabAsset(root, dst);
            Debug.Log($"[Content] Looped fire {Path.GetFileName(dst)}: removed {removed} self-destruct scripts. Materials: {string.Join("; ", shaders)}");
        }
        finally { PrefabUtility.UnloadPrefabContents(root); }
    }

    /// <summary>Материал с неподдержанным шейдером — на URP Particles/Unlit (текстура и цвет переносятся).</summary>
    static void FixMaterial(Material mat)
    {
        var urp = Shader.Find("Universal Render Pipeline/Particles/Unlit");
        if (urp == null) return;
        var tex = mat.HasProperty("_MainTex") ? mat.GetTexture("_MainTex") : null;
        var col = mat.HasProperty("_TintColor") ? mat.GetColor("_TintColor") * 2f : mat.HasProperty("_Color") ? mat.GetColor("_Color") : Color.white;
        string old = mat.shader.name.ToLowerInvariant();
        mat.shader = urp;
        mat.SetFloat("_Surface", 1f);
        mat.SetFloat("_Blend", old.Contains("add") ? 2f : old.Contains("mult") ? 3f : 0f);
        if (tex != null) mat.SetTexture("_BaseMap", tex);
        mat.SetColor("_BaseColor", col);
        EditorUtility.SetDirty(mat);
        Debug.Log($"[Content] {mat.name}: shader {old} is not supported, switched to URP Particles Unlit.");
    }

    // =====================================================================
    // Томагавк и сундуки
    static void SetupTomahawkAndChests()
    {
        var model = Object.FindObjectsByType<Transform>(FindObjectsInactive.Include, FindObjectsSortMode.None)
            .FirstOrDefault(t => t.name == "Tomahawk" && t.GetComponentInParent<MeleeWeapon>() == null && t.GetComponentInParent<Actor>() == null);
        ItemDefinition tomahawk = AssetDatabase.LoadAssetAtPath<ItemDefinition>(ItemDir + "/tomahawk.asset");
        Vector3 tomahawkPos = model != null ? model.position : Vector3.zero;
        if (model != null)
        {
            var prefab = BuildTomahawkPrefab(model);
            tomahawk = Item("tomahawk", "Tomahawk", ItemCategory.Weapon,
                "A short war axe on an ash handle. Heavy in the hand: it splits bone where a dagger only scratches. Slower to recover, harder to stop.",
                new Color(0.55f, 0.42f, 0.3f), 22);
            tomahawk.weaponPrefab = prefab != null ? prefab.GetComponent<MeleeWeapon>() : null;
            EditorUtility.SetDirty(tomahawk);
        }
        else if (tomahawk == null) Debug.LogWarning("[Content] No Tomahawk object in the scene and no tomahawk item yet.");

        // Еда и травы для сундуков
        var food = new[] { "wild_apples", "sloes", "hawthorn", "pale_mushrooms", "grave_moss" }
            .Select(id => AssetDatabase.LoadAssetAtPath<ItemDefinition>($"{ItemDir}/{id}.asset")).Where(i => i != null).ToArray();
        var chests = Object.FindObjectsByType<Chest>(FindObjectsInactive.Include, FindObjectsSortMode.None);
        Chest axeChest = model != null ? chests.OrderBy(c => (c.transform.position - tomahawkPos).sqrMagnitude).FirstOrDefault() : null;
        if (axeChest == null && tomahawk != null)
            axeChest = chests.FirstOrDefault(c => { var l = c.GetComponent<ChestLoot>(); return l != null && l.items.Any(e => e != null && e.item == tomahawk); });
        int i = 0;
        foreach (var c in chests)
        {
            var loot = c.GetComponent<ChestLoot>() ?? Undo.AddComponent<ChestLoot>(c.gameObject);
            Undo.RecordObject(loot, "Chest loot");
            loot.seed = 1000 + i * 37;
            var entries = food.Select(f => new ChestLoot.Entry { item = f, count = f.id == "wild_apples" ? 2 : 1, chance = 0.6f }).ToList();
            if (c == axeChest && tomahawk != null)
            {
                entries.Insert(0, new ChestLoot.Entry { item = tomahawk, count = 1, chance = 1f });
                loot.coins = new Vector2Int(8, 15);
            }
            else loot.coins = new Vector2Int(3, 12);
            loot.items = entries.ToArray();
            loot.onlyOneRandom = true;
            EditorUtility.SetDirty(loot);
            i++;
        }
        // Модель в сцене — теперь в сундуке
        if (model != null && axeChest != null && model.gameObject.activeSelf)
        {
            Undo.RecordObject(model.gameObject, "Tomahawk");
            model.gameObject.SetActive(false);
        }
        Debug.Log($"[Content] Chests with loot: {chests.Length}. Tomahawk {(tomahawk != null && tomahawk.weaponPrefab != null ? "OK" : "MISSING")} in the chest at {(axeChest != null ? axeChest.transform.position.ToString("F0") : "-")} ({(axeChest != null ? Vector3.Distance(axeChest.transform.position, tomahawkPos).ToString("F1") : "-")} m from the model).");
    }

    /// <summary>
    /// Префаб оружия: корень — в точке хвата (нижняя четверть рукояти), +Z вдоль рукояти к голове топора,
    /// +Y — к лезвию (как у кинжала: +Z лезвие, +Y режущая кромка), хват кинжала из сцены.
    /// </summary>
    static GameObject BuildTomahawkPrefab(Transform model) => BuildWeaponPrefab(model, "Tomahawk Weapon", "handle", "head", 0.2f, 0.48f, null);

    /// <summary>
    /// Оружие из модели в сцене: корень — в точке хвата (gripFrac длины от рукояти), +Z — от рукояти к голове/клинку.
    /// handleKey/headKey — части имён мешей рукояти и головы (клинка). inHand — длина в руке, м. tune — свои параметры удара.
    /// </summary>
    static GameObject BuildWeaponPrefab(Transform model, string prefabName, string handleKey, string headKey, float gripFrac, float inHand, System.Action<MeleeWeapon> tune)
    {
        EnsureFolder("Assets/-Assets", "Prefabs");
        EnsureFolder("Assets/-Assets/Prefabs", "Items");
        bool wasActive = model.gameObject.activeSelf;
        model.gameObject.SetActive(true);
        var copy = Object.Instantiate(model.gameObject);
        model.gameObject.SetActive(wasActive);
        copy.name = "Model";
        copy.transform.SetPositionAndRotation(model.position, model.rotation);
        copy.transform.localScale = model.lossyScale;
        foreach (var c in copy.GetComponentsInChildren<Collider>(true)) Object.DestroyImmediate(c);
        foreach (var mb in copy.GetComponentsInChildren<MonoBehaviour>(true)) Object.DestroyImmediate(mb);

        var mfs = copy.GetComponentsInChildren<MeshFilter>(true).Where(m => m.sharedMesh != null).ToArray();
        var handle = mfs.FirstOrDefault(m => m.name.ToLowerInvariant().Contains(handleKey)) ?? mfs.OrderByDescending(m => m.sharedMesh.bounds.size.magnitude).First();
        var head = mfs.FirstOrDefault(m => m.name.ToLowerInvariant().Contains(headKey));
        // Ось рукояти — самая длинная сторона её меша
        Vector3 sz = handle.sharedMesh.bounds.size;
        Vector3 la = sz.x >= sz.y && sz.x >= sz.z ? Vector3.right : sz.y >= sz.z ? Vector3.up : Vector3.forward;
        Vector3 dir = handle.transform.TransformDirection(la).normalized;
        Vector3 handleC = handle.transform.TransformPoint(handle.sharedMesh.bounds.center);
        Vector3 headC = head != null ? head.transform.TransformPoint(head.sharedMesh.bounds.center) : handleC + dir;
        if (Vector3.Dot(headC - handleC, dir) < 0f) dir = -dir;
        Vector3 edge = Vector3.ProjectOnPlane(headC - handleC, dir);
        if (edge.sqrMagnitude < 1e-6f && head != null)
        {
            Vector3 hs = head.sharedMesh.bounds.size;
            Vector3 ha = hs.x >= hs.y && hs.x >= hs.z ? Vector3.right : hs.y >= hs.z ? Vector3.up : Vector3.forward;
            edge = Vector3.ProjectOnPlane(head.transform.TransformDirection(ha), dir);
        }
        if (edge.sqrMagnitude < 1e-6f) edge = Vector3.Cross(dir, Vector3.up);
        edge.Normalize();
        // Протяжённость вдоль рукояти
        float min = float.PositiveInfinity, max = float.NegativeInfinity;
        foreach (var mf in mfs)
            foreach (var v in mf.sharedMesh.vertices)
            {
                float d = Vector3.Dot(mf.transform.TransformPoint(v) - handleC, dir);
                min = Mathf.Min(min, d); max = Mathf.Max(max, d);
            }
        float length = Mathf.Max(0.01f, max - min);
        Vector3 grip = handleC + dir * (min + length * gripFrac);

        var root = new GameObject(prefabName);
        root.transform.SetPositionAndRotation(grip, Quaternion.LookRotation(dir, edge));
        copy.transform.SetParent(root.transform, true);
        foreach (var r in copy.GetComponentsInChildren<Renderer>(true)) r.shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.Off;

        var w = root.AddComponent<MeleeWeapon>();
        var dagger = Object.FindObjectsByType<WeaponPickup>(FindObjectsInactive.Include, FindObjectsSortMode.None)
            .Select(p => p.GetComponent<MeleeWeapon>()).FirstOrDefault(m => m != null);
        if (dagger != null)
        {
            w.gripBladeAxis = dagger.gripBladeAxis;
            w.gripEdgeAxis = dagger.gripEdgeAxis;
            w.gripEuler = dagger.gripEuler;
            w.gripPosition = dagger.gripPosition;
            w.hitPoint = dagger.hitPoint;
            w.recoverPoint = Mathf.Min(1f, dagger.recoverPoint + 0.06f);
        }
        // Размер в руке: ~0.48 м (в масштабе корня 1 — исходная длина модели)
        w.worldScale = inHand / length;
        w.handScale = 1f;
        w.holdUpright = true;
        w.uprightTilt = 18f;
        w.damage = 7f;
        w.finisherDamage = 10f;
        w.damageSpread = 2f;
        w.knockback = 4f;
        w.finisherKnockback = 7f;
        w.finisherStun = 0.55f;
        w.range = 2.35f;
        w.radius = 0.5f;
        w.maxTargets = 2;
        w.comboWindow = 0.8f;
        w.hitStop = 0.07f;
        w.finisherHitStop = 0.12f;
        w.cameraShake = 0.85f;
        w.finisherLunge = 0.4f;
        w.trailColor = new Color(0.9f, 0.85f, 0.75f, 0.2f);

        tune?.Invoke(w);
        var prefab = PrefabUtility.SaveAsPrefabAsset(root, ItemPrefabDir + "/" + prefabName + ".prefab");
        Object.DestroyImmediate(root);
        Debug.Log($"[Content] {prefabName}: model length {length:F2} (x{w.worldScale:F2} in hand), damage {w.damage}/{w.finisherDamage}, grip from {(dagger != null ? "the dagger" : "defaults")}.");
        return prefab;
    }

    /// <summary>
    /// Меч: модель Longsword из открытой сцены → оружие «Longsword» (дорогое, сильнее томагавка),
    /// продают два торговца (WorldPopulation.rareGoods). Модель в сцене не трогается.
    /// </summary>
    [MenuItem("Tools/World/Make Sword Item")]
    public static void SetupSword()
    {
        string startScene = EditorSceneManager.GetActiveScene().path;
        bool hasModel = Object.FindObjectsByType<Transform>(FindObjectsInactive.Include, FindObjectsSortMode.None).Any(t => t.name == "Longsword");
        if (!hasModel)
        {
            EditorSceneManager.SaveOpenScenes();
            EditorSceneManager.OpenScene("Assets/Scenes/MainMenuScene.unity");
        }
        SetupSwordHere();
        if (!string.IsNullOrEmpty(startScene) && EditorSceneManager.GetActiveScene().path != startScene)
        {
            EditorSceneManager.SaveOpenScenes();
            EditorSceneManager.OpenScene(startScene);
        }
    }

    static void SetupSwordHere()
    {
        var model = Object.FindObjectsByType<Transform>(FindObjectsInactive.Include, FindObjectsSortMode.None)
            .FirstOrDefault(t => t.name == "Longsword" && t.GetComponentInParent<MeleeWeapon>() == null);
        var sword = AssetDatabase.LoadAssetAtPath<ItemDefinition>(ItemDir + "/sword.asset");
        if (model != null)
        {
            var prefab = BuildWeaponPrefab(model, "Longsword Weapon", "grip", "blade", 0.1f, 0.95f, w =>
            {
                w.damage = 11f; w.finisherDamage = 16f; w.damageSpread = 2f;
                w.knockback = 4.5f; w.finisherKnockback = 8f; w.finisherStun = 0.6f;
                w.range = 2.8f; w.radius = 0.6f; w.maxTargets = 3;
                w.uprightTilt = 25f;
                w.trailColor = new Color(0.85f, 0.88f, 0.95f, 0.25f);
            });
            sword = Item("sword", "Longsword", ItemCategory.Weapon,
                "A knight's longsword of good steel. Long reach, deep cuts: it strikes several foes at once. Few in this land can afford one.",
                new Color(0.7f, 0.72f, 0.78f), 60);
            sword.weaponPrefab = prefab != null ? prefab.GetComponent<MeleeWeapon>() : null;
            var icon = AssetDatabase.LoadAssetAtPath<Texture2D>("Assets/-Assets/-Textures/items/Sword.png");
            if (icon != null) sword.icon = icon;
            EditorUtility.SetDirty(sword);
            // Эпический меч для аукциона: тот же клинок, но сильнее и даёт быстрый шаг
            var epicPrefab = BuildWeaponPrefab(model, "Ashen Oath Weapon", "grip", "blade", 0.1f, 1f, w =>
            {
                w.damage = 17f; w.finisherDamage = 25f; w.damageSpread = 2f;
                w.knockback = 5.5f; w.finisherKnockback = 9f; w.finisherStun = 0.75f;
                w.range = 3f; w.radius = 0.65f; w.maxTargets = 4;
                w.uprightTilt = 25f;
                w.moveSpeedMul = 1.2f;
                w.trailColor = new Color(1f, 0.55f, 0.2f, 0.35f);
            });
            var epic = Item("ashen_oath", "Ashen Oath", ItemCategory.Weapon,
                "An old blade blessed and cursed in the same breath. It bites deeper than any sword of the knights, and while you carry it your steps are quick and light. Sold only at auction.",
                new Color(1f, 0.55f, 0.2f), 120);
            epic.weaponPrefab = epicPrefab != null ? epicPrefab.GetComponent<MeleeWeapon>() : null;
            if (icon != null) epic.icon = icon;
            EditorUtility.SetDirty(epic);
            AssetDatabase.SaveAssets();
            Debug.Log("[Content] Sword item ready: Items/sword.asset, prefab Longsword Weapon. Epic: Items/ashen_oath.asset.");
        }
        else if (sword == null) { Debug.LogWarning("[Content] No Longsword in the open scene: open MainMenuScene and run again."); return; }
        var pop = Object.FindFirstObjectByType<WorldPopulation>();
        if (pop != null)
        {
            pop.rareGoods = new[] { sword };
            EditorUtility.SetDirty(pop);
            SetupAuctionAndIncubator(pop);
            UnityEditor.SceneManagement.EditorSceneManager.MarkSceneDirty(pop.gameObject.scene);
            UnityEditor.SceneManagement.EditorSceneManager.SaveScene(pop.gameObject.scene);
            Debug.Log("[Content] Two merchants will sell the Longsword in " + pop.gameObject.scene.name);
        }
        else
        {
            // Меч сделан в другой сцене — проставить продавцов в сцене Акта I
            var cur = UnityEditor.SceneManagement.EditorSceneManager.GetActiveScene().path;
            UnityEditor.SceneManagement.EditorSceneManager.SaveOpenScenes();
            var st = UnityEditor.SceneManagement.EditorSceneManager.OpenScene("Assets/Scenes/StoryScene_Act1.unity");
            var p2 = Object.FindFirstObjectByType<WorldPopulation>();
            if (p2 != null)
            {
                p2.rareGoods = new[] { sword };
                EditorUtility.SetDirty(p2);
                SetupAuctionAndIncubator(p2);
                UnityEditor.SceneManagement.EditorSceneManager.MarkSceneDirty(st);
                UnityEditor.SceneManagement.EditorSceneManager.SaveScene(st);
                Debug.Log("[Content] Two merchants will sell the Longsword in StoryScene_Act1");
            }
            if (!string.IsNullOrEmpty(cur)) UnityEditor.SceneManagement.EditorSceneManager.OpenScene(cur);
        }
    }

    /// <summary>Аукцион (эпический меч) и инкубатор чудовищ в заброшенной церкви — в сцене с WorldPopulation.</summary>
    static void SetupAuctionAndIncubator(WorldPopulation pop)
    {
        var epic = AssetDatabase.LoadAssetAtPath<ItemDefinition>(ItemDir + "/ashen_oath.asset");
        var house = Object.FindFirstObjectByType<AuctionHouse>(FindObjectsInactive.Include);
        if (house == null) house = new GameObject("AuctionHouse").AddComponent<AuctionHouse>();
        house.item = epic;
        house.population = pop;
        EditorUtility.SetDirty(house);

        // Заброшенная церковь: модель «PSX Abandoned Church», иначе церковь дальше всего от церкви культа
        var all = Object.FindObjectsByType<Transform>(FindObjectsInactive.Exclude, FindObjectsSortMode.None);
        // Метка, поставленная вручную («инкубатор»), важнее всего
        Transform marker = all.FirstOrDefault(t => t.name.ToLowerInvariant() == "инкубатор" || t.name.ToLowerInvariant() == "incubator");
        Transform church = marker != null ? marker : all.FirstOrDefault(t => t.name.StartsWith("PSX Abandoned Church"));
        if (church == null)
        {
            Vector3 cult = pop.church != null ? pop.church.position : Vector3.zero;
            church = all.Where(t => (t.name == "Church" || t.name == "Church (1)") && t.GetComponentInChildren<Renderer>() != null)
                        .OrderByDescending(t => (t.position - cult).sqrMagnitude).FirstOrDefault();
        }
        foreach (var old in Object.FindObjectsByType<ChurchIncubator>(FindObjectsInactive.Include, FindObjectsSortMode.None)) Object.DestroyImmediate(old.gameObject);
        if (church == null) { Debug.LogWarning("[Content] No abandoned church found for the monster incubator."); return; }
        var rs = church.GetComponentsInChildren<Renderer>();
        Bounds b;
        if (rs.Length > 0) { b = rs[0].bounds; foreach (var r in rs) b.Encapsulate(r.bounds); }
        else b = new Bounds(church.position + Vector3.up * 2f, new Vector3(14f, 6f, 14f));   // метка без модели: круг 7 м
        var inc = new GameObject("ChurchIncubator").AddComponent<ChurchIncubator>();
        inc.transform.position = new Vector3(b.center.x, b.min.y, b.center.z);
        inc.monsterPrefabs = pop.monsterPrefabs;
        var rng = new System.Random(77);
        var growths = new List<Transform>();
        Physics.SyncTransforms();
        for (int i = 0; i < 9; i++)
        {
            // Половина — внутри (на полу), половина — у стен снаружи
            bool inside = i % 2 == 0;
            Vector3 p;
            if (inside) p = new Vector3(Mathf.Lerp(b.min.x, b.max.x, 0.25f + (float)rng.NextDouble() * 0.5f), b.max.y + 1f, Mathf.Lerp(b.min.z, b.max.z, 0.25f + (float)rng.NextDouble() * 0.5f));
            else
            {
                float a = (float)rng.NextDouble() * Mathf.PI * 2f;
                p = b.center + new Vector3(Mathf.Cos(a) * (b.extents.x + 2.5f), 0f, Mathf.Sin(a) * (b.extents.z + 2.5f));
                p.y = b.max.y + 1f;
            }
            if (!Physics.Raycast(p, Vector3.down, out RaycastHit hit, b.size.y + 30f, ~0, QueryTriggerInteraction.Ignore)) continue;
            if (inside)
            {
                // Луч мог упасть на крышу: ищем пол — последнее попадание ниже середины
                var hits = Physics.RaycastAll(p, Vector3.down, b.size.y + 30f, ~0, QueryTriggerInteraction.Ignore).OrderBy(h => h.distance).ToArray();
                foreach (var h in hits) if (h.point.y < b.min.y + b.size.y * 0.3f) { hit = h; break; }
            }
            var g = new GameObject("Growth " + i).transform;
            g.SetParent(inc.transform, true);
            g.position = hit.point;
            g.rotation = Quaternion.FromToRotation(Vector3.up, hit.normal) * Quaternion.Euler(0f, (float)rng.NextDouble() * 360f, 0f);
            float size = 0.7f + (float)rng.NextDouble() * 0.6f;
            g.localScale = Vector3.one * size;
            int blobs = 2 + rng.Next(3);
            for (int k = 0; k < blobs; k++)
            {
                var s = GameObject.CreatePrimitive(PrimitiveType.Sphere);
                Object.DestroyImmediate(s.GetComponent<Collider>());
                s.name = "Blob";
                s.transform.SetParent(g, false);
                float r = 0.35f + (float)rng.NextDouble() * 0.4f;
                s.transform.localScale = new Vector3(r, r * 0.55f, r * (0.8f + (float)rng.NextDouble() * 0.4f));
                s.transform.localPosition = new Vector3(((float)rng.NextDouble() - 0.5f) * 0.6f, r * 0.15f, ((float)rng.NextDouble() - 0.5f) * 0.6f);
                s.GetComponent<Renderer>().shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.Off;
            }
            growths.Add(g);
        }
        inc.growths = growths.ToArray();
        Debug.Log($"[Content] Monster incubator in {church.name}: {growths.Count} growths. Auction lot: {(epic != null ? epic.displayName : "none")}.");
    }

    static ItemDefinition Item(string id, string name, ItemCategory cat, string desc, Color color, int price)
    {
        string path = $"{ItemDir}/{id}.asset";
        var it = AssetDatabase.LoadAssetAtPath<ItemDefinition>(path);
        if (it == null) { it = ScriptableObject.CreateInstance<ItemDefinition>(); AssetDatabase.CreateAsset(it, path); }
        it.id = id; it.displayName = name; it.category = cat; it.description = desc; it.color = color;
        it.sellPrice = price; it.maxStack = 1;
        EditorUtility.SetDirty(it);
        return it;
    }

    // =====================================================================
    // Анимации
    public static void AnimationVariety()
    {
        // 1. Люди: вторая стойка (Unarmed Idle)
        var vctrl = AssetDatabase.LoadAssetAtPath<AnimatorController>("Assets/-Assets/Animation/NPC/Villager.controller");
        var unarmed = LivingWorldSetupTool.HumanoidClip(MixDir + "Unarmed Idle.fbx", "Villager_IdleUnarmed");
        int people = 0;
        if (vctrl != null && unarmed != null)
        {
            foreach (var tree in Trees(vctrl, "Locomotion")) if (Nest(vctrl, tree, 0f, "IdleVar", unarmed, "IdleVariety")) people++;
            foreach (var p in new[] { "Villager", "VillagerWoman" })
                AddVariety($"{NpcDir}/{p}.prefab", 0.5f, 0f);
        }
        // 2. Рыцари: быстрый бег (Standard Run) у части
        var kctrl = AssetDatabase.LoadAssetAtPath<AnimatorController>(EnemySetupTool.OutDir + "/Knight.controller");
        var kmodel = Model($"{NpcDir}/Knight.prefab");
        int knights = 0;
        if (kctrl != null && kmodel != null)
        {
            var run = EnemySetupTool.PickClip(new[] { MixDir + "Standard Run.fbx" }, kmodel, "Knight_RunFast", true);
            if (run != null)
            {
                foreach (var tree in Trees(kctrl, "Locomotion", "CalmLocomotion")) if (Nest(kctrl, tree, 2f, "RunVar", run, "RunVariety")) knights++;
                AddVariety($"{NpcDir}/Knight.prefab", 0f, 0.4f);
            }
        }
        // 3. Монстры: удар левой рукой (Bash)
        int bash = 0;
        foreach (var name in new[] { "DeadSoldier", "SkeletonWarrior" })
            if (AddAttack(name, $"{NpcDir}/Monster_{name}.prefab", MixDir + "Bash.fbx", "Bash")) bash++;
        // 4. Культист: магия новой анимацией
        bool magic = CultistMagic();
        AssetDatabase.SaveAssets();
        Debug.Log($"[Content] Animations: people idle variants {people}, knight run trees {knights}, monster bash {bash} of 2, cultist magic {(magic ? "OK" : "-")}.");
    }

    static IEnumerable<BlendTree> Trees(AnimatorController ctrl, params string[] states) =>
        ctrl.layers[0].stateMachine.states.Where(s => states.Contains(s.state.name)).Select(s => s.state.motion as BlendTree).Where(t => t != null);

    /// <summary>Ребёнок дерева с порогом threshold становится вложенным деревом по param: [старый клип, alt].</summary>
    static bool Nest(AnimatorController ctrl, BlendTree tree, float threshold, string param, Motion alt, string name)
    {
        if (!ctrl.parameters.Any(p => p.name == param)) ctrl.AddParameter(param, AnimatorControllerParameterType.Float);
        var ch = tree.children;
        for (int i = 0; i < ch.Length; i++)
        {
            if (Mathf.Abs(ch[i].threshold - threshold) > 0.01f || ch[i].motion == null) continue;
            if (ch[i].motion is BlendTree bt && bt.name == name)
            {
                var c2 = bt.children;
                if (c2.Length > 1) { c2[1].motion = alt; bt.children = c2; }
                EditorUtility.SetDirty(ctrl);
                return true;
            }
            var nb = new BlendTree { name = name, blendParameter = param, useAutomaticThresholds = false, hideFlags = HideFlags.HideInHierarchy };
            AssetDatabase.AddObjectToAsset(nb, ctrl);
            nb.AddChild(ch[i].motion, 0f);
            nb.AddChild(alt, 1f);
            ch[i].motion = nb;
            tree.children = ch;
            EditorUtility.SetDirty(tree);
            EditorUtility.SetDirty(ctrl);
            return true;
        }
        return false;
    }

    static Transform Model(string prefabPath)
    {
        var p = AssetDatabase.LoadAssetAtPath<GameObject>(prefabPath);
        var an = p != null ? p.GetComponentInChildren<Animator>(true) : null;
        return an != null ? an.transform : null;
    }

    static void AddVariety(string prefabPath, float altIdle, float fastRun)
    {
        if (AssetDatabase.LoadAssetAtPath<GameObject>(prefabPath) == null) return;
        var root = PrefabUtility.LoadPrefabContents(prefabPath);
        try
        {
            var v = root.GetComponent<AnimVariety>() ?? root.AddComponent<AnimVariety>();
            v.altIdleChance = altIdle;
            v.fastRunChance = fastRun;
            PrefabUtility.SaveAsPrefabAsset(root, prefabPath);
        }
        finally { PrefabUtility.UnloadPrefabContents(root); }
    }

    /// <summary>Ещё одна атака в контроллер монстра (AttackIndex = число прежних атак) и attackVariants у префаба и в сцене.</summary>
    static bool AddAttack(string name, string prefabPath, string fbx, string tag)
    {
        var ctrl = AssetDatabase.LoadAssetAtPath<AnimatorController>($"{EnemySetupTool.OutDir}/{name}.controller");
        var model = Model(prefabPath);
        if (ctrl == null || model == null) { Debug.LogWarning($"[Content] {name}: no controller or prefab."); return false; }
        var sm = ctrl.layers[0].stateMachine;
        var attacks = sm.states.Where(s => s.state.name.StartsWith("Attack")).Select(s => s.state).ToList();
        if (!attacks.Any(s => s.motion != null && s.motion.name.EndsWith("_" + tag)))
        {
            var clip = EnemySetupTool.PickClip(new[] { fbx }, model, $"{name}_{tag}", false);
            if (clip == null) { Debug.LogWarning($"[Content] {name}: {Path.GetFileName(fbx)} does not fit the rig."); return false; }
            var loco = sm.states.Select(s => s.state).FirstOrDefault(s => s.name == "Locomotion");
            int idx = attacks.Count;
            var st = sm.AddState("Attack" + (idx + 1), new Vector3(300 + idx * 220, 160));
            st.motion = clip;
            var t = sm.AddAnyStateTransition(st);
            t.AddCondition(AnimatorConditionMode.If, 0f, "Attack");
            t.AddCondition(AnimatorConditionMode.Equals, idx, "AttackIndex");
            t.duration = 0.12f; t.hasFixedDuration = true; t.canTransitionToSelf = false;
            if (loco != null)
            {
                var back = st.AddTransition(loco);
                back.hasExitTime = true; back.exitTime = 0.9f; back.duration = 0.2f; back.hasFixedDuration = true;
            }
            EditorUtility.SetDirty(ctrl);
        }
        int count = sm.states.Count(s => s.state.name.StartsWith("Attack"));
        var root = PrefabUtility.LoadPrefabContents(prefabPath);
        try
        {
            var e = root.GetComponent<SimpleMeleeEnemy>();
            if (e != null) { e.attackVariants = count; PrefabUtility.SaveAsPrefabAsset(root, prefabPath); }
        }
        finally { PrefabUtility.UnloadPrefabContents(root); }
        foreach (var e in Object.FindObjectsByType<SimpleMeleeEnemy>(FindObjectsInactive.Include, FindObjectsSortMode.None))
            if (e.animator != null && e.animator.runtimeAnimatorController == ctrl) { Undo.RecordObject(e, "Attacks"); e.attackVariants = count; EditorUtility.SetDirty(e); }
        return true;
    }

    static bool CultistMagic()
    {
        var ctrl = AssetDatabase.LoadAssetAtPath<AnimatorController>(EnemySetupTool.OutDir + "/Cultist.controller");
        string prefabPath = NpcDir + "/Cultist.prefab";
        var model = Model(prefabPath);
        if (ctrl == null || model == null) return false;
        var clip = EnemySetupTool.PickClip(new[] { MixDir + "Standing 2H Magic Attack 03.fbx" }, model, "Cultist_Magic", false);
        if (clip == null) return false;
        var st = ctrl.layers[0].stateMachine.states.Select(s => s.state).FirstOrDefault(s => s.name == "Attack2");
        if (st == null) return false;
        st.motion = clip;
        EditorUtility.SetDirty(ctrl);
        var root = PrefabUtility.LoadPrefabContents(prefabPath);
        try
        {
            var c = root.GetComponent<Cultist>();
            if (c != null) { c.castWindup = Mathf.Clamp(clip.length * 0.4f, 0.55f, 1.1f); PrefabUtility.SaveAsPrefabAsset(root, prefabPath); }
        }
        finally { PrefabUtility.UnloadPrefabContents(root); }
        Debug.Log($"[Content] Cultist magic clip {clip.length:F2} s.");
        return true;
    }

    // =====================================================================
    // Лампы
    static void PlaceLamps()
    {
        var lantern = AssetDatabase.LoadAssetAtPath<GameObject>(ItemPrefabDir + "/Lantern Held.prefab");
        if (lantern == null) { Debug.LogWarning("[Content] Lantern Held prefab not found (Tools/World/Setup Equipment): no lamps."); return; }
        var old = GameObject.Find("World_Lamps");
        if (old != null) Undo.DestroyObjectImmediate(old);
        var root = new GameObject("World_Lamps").transform;
        Undo.RegisterCreatedObjectUndo(root.gameObject, "Lamps");
        int wall = 0, inside = 0, posts = 0, church = 0;
        var rng = new System.Random(4711);
        Physics.SyncTransforms();

        var doors = Object.FindObjectsByType<Door>(FindObjectsSortMode.None)
            .Where(d => Settlement.All.Count == 0 || Object.FindObjectsByType<Settlement>(FindObjectsSortMode.None).Any(s => s.Contains(d.transform.position, 6f)))
            .ToList();
        var used = new List<Vector3>();
        foreach (var d in doors)
        {
            if (used.Any(u => (u - d.transform.position).sqrMagnitude < 16f)) continue;   // одна лампа на дом
            used.Add(d.transform.position);
            if (!DoorFrame(d, out Vector3 c, out Vector3 inward, out float width, out float bottom)) continue;
            Vector3 side = Vector3.Cross(Vector3.up, inward);
            // Снаружи у двери (у 70% домов), сбоку от проёма
            if (rng.NextDouble() < 0.7)
            {
                foreach (float s in new[] { 1f, -1f })
                {
                    Vector3 mount = new Vector3(c.x, bottom + 2.1f, c.z) - inward * 0.08f + side * s * (width * 0.5f + 0.35f);
                    Vector3 hang = mount - inward * 0.3f;
                    if (Physics.CheckSphere(hang + Vector3.down * 0.15f, 0.12f, ~0, QueryTriggerInteraction.Ignore)) continue;
                    if (!Physics.Raycast(hang, inward, 0.8f, ~0, QueryTriggerInteraction.Ignore)) continue;   // за лампой должна быть стена
                    WallLamp(root, lantern, mount, -inward, "Lamp_Door");
                    wall++;
                    break;
                }
            }
            // Внутри: лампа висит под потолком (если он есть)
            if (rng.NextDouble() < 0.6)
            {
                Vector3 p = new Vector3(c.x, bottom + 1.2f, c.z) + inward * 2.3f;
                if (Physics.Raycast(p, Vector3.up, out RaycastHit ceil, 3.5f, ~0, QueryTriggerInteraction.Ignore)
                    && Physics.Raycast(p, Vector3.down, out RaycastHit floor, 2f, ~0, QueryTriggerInteraction.Ignore)
                    && ceil.point.y - floor.point.y > 2.1f && !Physics.CheckSphere(p, 0.25f, ~0, QueryTriggerInteraction.Ignore))
                {
                    var go = Lamp(root, lantern, new Vector3(p.x, ceil.point.y - 0.05f, p.z), Quaternion.LookRotation(inward), "Lamp_Inside", 1.6f, 7f);
                    var chain = GameObject.CreatePrimitive(PrimitiveType.Cylinder);
                    Object.DestroyImmediate(chain.GetComponent<Collider>());
                    chain.name = "Chain";
                    chain.transform.SetParent(go.transform, false);
                    chain.transform.localScale = new Vector3(0.012f, 0.03f, 0.012f);
                    chain.transform.localPosition = Vector3.up * 0.0f;
                    SetMat(chain, new Color(0.15f, 0.13f, 0.11f));
                    inside++;
                }
            }
        }
        // Стены домов в поселениях (дверей-объектов мало): лампа на кронштейне на высоте 2.1 м, не чаще чем раз в 9 м
        var lampSpots = new List<Vector3>(used);
        foreach (var s in Object.FindObjectsByType<Settlement>(FindObjectsSortMode.None))
        {
            if (!s.IsHome) continue;
            int want = s.kind == Settlement.Kind.Town ? 14 : 6, got = 0;
            for (int k = 0; k < 400 && got < want; k++)
            {
                if (!s.RandomPoint(out Vector3 p, 0.95f, 4)) continue;
                Vector3 dir = Quaternion.Euler(0f, (float)rng.NextDouble() * 360f, 0f) * Vector3.forward;
                if (!Physics.Raycast(p + Vector3.up * 1.5f, dir, out RaycastHit hit, 4f, ~0, QueryTriggerInteraction.Ignore)) continue;
                if (hit.collider is TerrainCollider || Mathf.Abs(hit.normal.y) > 0.3f) continue;
                var cb = hit.collider.bounds;
                if (Mathf.Max(cb.size.x, cb.size.z) < 4f || cb.size.y < 2.5f || hit.collider.GetComponentInParent<Actor>() != null) continue;
                Vector3 n = hit.normal; n.y = 0f; n.Normalize();
                Vector3 mount = new Vector3(hit.point.x, p.y + 2.1f, hit.point.z) + n * 0.02f;
                if (lampSpots.Any(q => (q - mount).sqrMagnitude < 81f)) continue;
                if (!Physics.Raycast(mount + n * 0.4f, -n, 0.8f, ~0, QueryTriggerInteraction.Ignore)) continue;   // стена и на этой высоте
                if (Physics.CheckSphere(mount + n * 0.3f + Vector3.down * 0.15f, 0.13f, ~0, QueryTriggerInteraction.Ignore)) continue;
                WallLamp(root, lantern, mount, n, "Lamp_Wall");
                lampSpots.Add(mount);
                got++; wall++;
            }
        }
        // Торговцы: фонарь на столбе рядом с местом
        foreach (var s in Object.FindObjectsByType<Settlement>(FindObjectsSortMode.None))
            foreach (var m in s.merchantPoints)
            {
                if (m == null) continue;
                foreach (float side in new[] { 1.3f, -1.3f })
                {
                    Vector3 p = m.position + m.right * side;
                    if (!Settlement.GroundAt(p, out Vector3 g)) continue;
                    if (Physics.CheckCapsule(g + Vector3.up * 0.3f, g + Vector3.up * 2f, 0.15f, ~0, QueryTriggerInteraction.Ignore)) continue;
                    PostLamp(root, lantern, g, m.forward);
                    posts++;
                    break;
                }
            }
        // Ворота церкви: по лампе с каждой стороны
        var gate = Object.FindFirstObjectByType<ChurchGate>();
        if (gate != null)
        {
            gate.EnsureMeasured();
            foreach (float s in new[] { 1f, -1f })
            {
                Vector3 mount = new Vector3(gate.Center.x, gate.Floor + 2.4f, gate.Center.z) + gate.Across * s * (gate.Width * 0.5f + 0.45f) - gate.Inward * 0.1f;
                WallLamp(root, lantern, mount, -gate.Inward, "Lamp_Church");
                church++;
            }
        }
        Debug.Log($"[Content] Lamps: {wall} at doors, {inside} inside houses, {posts} at merchants, {church} at the church gate.");
    }

    static bool DoorFrame(Door d, out Vector3 center, out Vector3 inward, out float width, out float bottom)
    {
        var rs = d.GetComponentsInChildren<Renderer>();
        center = d.transform.position; inward = d.transform.forward; width = 1f; bottom = d.transform.position.y;
        if (rs.Length == 0) return false;
        Bounds b = rs[0].bounds; foreach (var r in rs) b.Encapsulate(r.bounds);
        center = b.center; bottom = b.min.y;
        width = Mathf.Max(0.8f, Mathf.Max(b.size.x, b.size.z));
        // Внутрь — к центру дома (родитель с разумными размерами)
        Vector3 house = center - d.transform.forward;
        for (var p = d.transform.parent; p != null; p = p.parent)
        {
            var hr = p.GetComponentsInChildren<Renderer>();
            if (hr.Length == 0) continue;
            Bounds hb = hr[0].bounds; foreach (var r in hr) hb.Encapsulate(r.bounds);
            if (hb.size.x > 3f && hb.size.z > 3f && hb.size.x < 40f && hb.size.z < 40f) { house = hb.center; break; }
        }
        // Нормаль двери — тонкая сторона её коробки; знак — к дому
        Vector3 n = b.size.x < b.size.z ? Vector3.right : Vector3.forward;
        if (Vector3.Dot(house - center, n) < 0f) n = -n;
        inward = n;
        return true;
    }

    static GameObject Lamp(Transform root, GameObject lantern, Vector3 handlePos, Quaternion rot, string name, float intensity, float range)
    {
        var go = new GameObject(name);
        go.transform.SetParent(root, false);
        go.transform.SetPositionAndRotation(handlePos, rot);
        var l = (GameObject)PrefabUtility.InstantiatePrefab(lantern, go.transform);
        l.transform.localPosition = Vector3.zero;
        l.transform.localRotation = Quaternion.identity;
        var light = l.GetComponentInChildren<Light>(true);
        if (light != null)
        {
            light.range = range;
            light.intensity = intensity;
            light.shadows = LightShadows.None;
        }
        var ll = go.AddComponent<LampLight>();
        ll.lamp = light;
        ll.intensity = intensity;
        return go;
    }

    /// <summary>Лампа на кронштейне у стены: mount — на стене, лампа висит на out-0.3 м от неё.</summary>
    static void WallLamp(Transform root, GameObject lantern, Vector3 mount, Vector3 outward, string name)
    {
        outward.y = 0f; outward.Normalize();
        var go = Lamp(root, lantern, mount + outward * 0.3f, Quaternion.LookRotation(outward), name, 1.8f, 8f);
        var arm = GameObject.CreatePrimitive(PrimitiveType.Cube);
        Object.DestroyImmediate(arm.GetComponent<Collider>());
        arm.name = "Bracket";
        arm.transform.SetParent(go.transform, false);
        arm.transform.localPosition = new Vector3(0f, 0.02f, -0.15f);
        arm.transform.localScale = new Vector3(0.035f, 0.035f, 0.32f);
        SetMat(arm, new Color(0.12f, 0.1f, 0.09f));
    }

    static void PostLamp(Transform root, GameObject lantern, Vector3 ground, Vector3 facing)
    {
        facing.y = 0f; if (facing.sqrMagnitude < 0.01f) facing = Vector3.forward;
        var go = Lamp(root, lantern, ground + Vector3.up * 2.15f + facing.normalized * 0.32f, Quaternion.LookRotation(facing), "Lamp_Post", 1.9f, 9f);
        var pole = GameObject.CreatePrimitive(PrimitiveType.Cylinder);
        pole.name = "Pole";
        pole.transform.SetParent(go.transform, false);
        pole.transform.position = ground + Vector3.up * 1.15f;
        pole.transform.localScale = new Vector3(0.09f, 1.15f, 0.09f);
        var arm = GameObject.CreatePrimitive(PrimitiveType.Cube);
        Object.DestroyImmediate(arm.GetComponent<Collider>());
        arm.name = "Arm";
        arm.transform.SetParent(go.transform, false);
        arm.transform.localPosition = new Vector3(0f, 0.03f, -0.16f);
        arm.transform.localScale = new Vector3(0.04f, 0.04f, 0.36f);
        SetMat(pole, new Color(0.22f, 0.16f, 0.11f));
        SetMat(arm, new Color(0.12f, 0.1f, 0.09f));
    }

    static readonly Dictionary<Color, Material> mats = new Dictionary<Color, Material>();
    static void SetMat(GameObject go, Color c)
    {
        string path = $"Assets/-Assets/Prefabs/Items/LampPart_{ColorUtility.ToHtmlStringRGB(c)}.mat";
        var m = AssetDatabase.LoadAssetAtPath<Material>(path);
        if (m == null)
        {
            m = new Material(Shader.Find("Universal Render Pipeline/Lit")) { color = c };
            if (m.HasProperty("_BaseColor")) m.SetColor("_BaseColor", c);
            if (m.HasProperty("_Smoothness")) m.SetFloat("_Smoothness", 0.2f);
            AssetDatabase.CreateAsset(m, path);
        }
        var r = go.GetComponent<Renderer>();
        r.sharedMaterial = m;
        r.shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.Off;
    }

    // =====================================================================
    // Озвучка
    static void SetupVoices()
    {
        var lib = AssetDatabase.LoadAssetAtPath<VoiceLibrary>(VoicePath);
        if (lib == null) { lib = ScriptableObject.CreateInstance<VoiceLibrary>(); AssetDatabase.CreateAsset(lib, VoicePath); }
        AudioClip[] Load(string folder, System.Func<string, bool> pick) =>
            AssetDatabase.FindAssets("t:AudioClip", new[] { $"{VoiceDir}/{folder}" }).Select(AssetDatabase.GUIDToAssetPath)
                .Where(p => pick(Path.GetFileNameWithoutExtension(p).ToLowerInvariant().Replace(" ", "")))
                .Select(AssetDatabase.LoadAssetAtPath<AudioClip>).Where(c => c != null).ToArray();
        bool Has(string n, params string[] keys) => keys.Any(k => n.Contains(k.Replace(" ", "")));

        string[] manAnnoy = { "оставьменя", "чтотыхоче" };
        string[] merchant = { "товары", "хорошее" };
        lib.manAnnoyed = Load("ОбычныеСелянины", n => Has(n, manAnnoy));
        lib.merchantCall = Load("ОбычныеСелянины", n => Has(n, merchant) || Has(n, "приветствую", "добропожаловать"));
        lib.manGreet = Load("ОбычныеСелянины", n => !Has(n, manAnnoy) && !Has(n, merchant));
        lib.womanAnnoyed = Load("ЖенщинаСелянин", n => Has(n, "оставьнас"));
        lib.womanGreet = Load("ЖенщинаСелянин", n => !Has(n, "оставьнас"));
        string[] hostile = { "бросайоружие", "неиспытывай" };
        string[] annoyed = { "отойди", "нетнаэто", "тебесюда" };
        lib.knightHostile = Load("Рыцари", n => Has(n, hostile));
        lib.knightAnnoyed = Load("Рыцари", n => Has(n, annoyed));
        lib.knightCalm = Load("Рыцари", n => !Has(n, hostile) && !Has(n, annoyed));
        EditorUtility.SetDirty(lib);
        Debug.Log($"[Content] Voices: men {lib.manGreet.Length}+{lib.manAnnoyed.Length}, merchants {lib.merchantCall.Length}, women {lib.womanGreet.Length}+{lib.womanAnnoyed.Length}, knights {lib.knightCalm.Length}+{lib.knightAnnoyed.Length}+{lib.knightHostile.Length} hostile.");
    }

    // =====================================================================
    // Население: карты у торговцев, главный культист
    static void SetupPopulation()
    {
        var pop = Object.FindFirstObjectByType<WorldPopulation>();
        if (pop == null) { Debug.LogWarning("[Content] No WorldPopulation in the scene."); return; }
        Undo.RecordObject(pop, "Population");
        var swordItem = AssetDatabase.LoadAssetAtPath<ItemDefinition>(ItemDir + "/sword.asset");
        if (swordItem != null) pop.rareGoods = new[] { swordItem };
        pop.merchantCards = AssetDatabase.FindAssets("t:CardDefinition", new[] { CardDir }).Select(AssetDatabase.GUIDToAssetPath)
            .Select(AssetDatabase.LoadAssetAtPath<CardDefinition>)
            .Where(c => c != null && (c.type == CardType.Attack || c.type == CardType.Defense)).OrderBy(c => c.name).ToArray();
        pop.cultistLeaderMaterial = AssetDatabase.LoadAssetAtPath<Material>(LeaderMat);
        EditorUtility.SetDirty(pop);
        Debug.Log($"[Content] Merchants may sell {pop.merchantCards.Length} cards (chance {pop.cardMerchantChance:P0}). Cultist leader robe {(pop.cultistLeaderMaterial ? "OK" : "MISSING")}.");
    }

    static void EnsureFolder(string parent, string name)
    {
        if (!AssetDatabase.IsValidFolder($"{parent}/{name}")) AssetDatabase.CreateFolder(parent, name);
    }
}
