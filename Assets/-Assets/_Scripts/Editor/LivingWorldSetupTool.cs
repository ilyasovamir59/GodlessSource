using System.Collections.Generic;
using System.Linq;
using UnityEditor;
using UnityEditor.Animations;
using UnityEditor.SceneManagement;
using UnityEngine;

/// <summary>
/// Tools ▸ World ▸ Setup Living World
///   • зоны «Где обычно обитают …» → Settlement (поселение рыцарей и людей / деревня / логово монстров),
///     коробки-разметка скрываются; «Точка продавца» привязываются к своим поселениям;
///   • MedievalMan (hero.fbx) → житель: Humanoid-риг, анимации солдата (покой/шаг) и бег — через копии клипов как Humanoid;
///   • PSX_Knight_Dark → рыцарь: тот же боевой ИИ, что у врагов, но на стороне людей (faction = Guard);
///   • префабы жителя, рыцаря и монстров (из Enemy_SkeletonWarrior / Enemy_DeadSoldier) → WorldPopulation.
/// Модели скелета и солдата не меняются.
/// </summary>
public static class LivingWorldSetupTool
{
    const string HeroPath = "Assets/-Assets/-Models/NPC/hero.fbx";
    const string PrefabDir = "Assets/-Assets/Prefabs/NPC";
    const string AnimDir = "Assets/-Assets/Animation/NPC";
    const string MarketDir = "Assets/-Assets/GameAssets/Market/";
    internal const string PriestWalk = "Assets/-Assets/-Models/Priest/Walking (3).fbx";

    [MenuItem("Tools/World/Setup Living World")]
    public static void SetupMenu()
    {
        if (EditorApplication.isPlayingOrWillChangePlaymode) { Debug.LogError("[World] Exit Play Mode."); return; }
        SetupAll();
        var scene = EditorSceneManager.GetActiveScene();
        EditorSceneManager.MarkSceneDirty(scene);
        EditorSceneManager.SaveScene(scene);
    }

    public static void SetupAll()
    {
        EnsureFolder(PrefabDir);
        EnsureFolder(AnimDir);
        FixMisplacedLods();
        int zones = SetupZones(out int merchantsLinked);
        var villager = SetupVillager();
        var knight = SetupKnight();
        var monsters = SetupMonsterPrefabs();

        var popGo = GameObject.Find("WorldPopulation");
        if (popGo == null) { popGo = new GameObject("WorldPopulation"); Undo.RegisterCreatedObjectUndo(popGo, "Living World"); }
        var pop = Get<WorldPopulation>(popGo);
        Undo.RecordObject(pop, "Living World");
        pop.villagerPrefab = villager;
        pop.knightPrefab = knight;
        pop.monsterPrefabs = monsters;
        CultistSetupTool.Apply(pop);   // культисты: префаб из модели священника, церковь на холме
        FemaleVillagerSetupTool.Apply(pop);   // жительницы: модель Character_Female_01
        pop.spawnAwayFromPlayer = 60f;
        pop.packRespawnDelay = 300f;
        pop.packSize = new Vector2Int(4, 7);          // мало стай, зато толпами
        pop.raidInterval = new Vector2(300f, 540f);
        pop.props = new[]
        {
            Prop("basket_apples", 0.42f), Prop("basket_potatoes", 0.42f), Prop("basket_onions", 0.42f),
            Prop("basket_tomatoes", 0.42f), Prop("bread", 0.3f), Prop("baguette", 0.55f), Prop("jutesack_closed", 0.5f),
        }.Where(p => p.prefab != null).ToArray();
        EditorUtility.SetDirty(pop);
        AssetDatabase.SaveAssets();
        ReloadNpcPrefabs();
        BakeNavMesh();
        ForagingSetupTool.SetupAll();   // предметы, места сбора плодов, без манекена
        DayNightSetupTool.SetupAll();   // смена дня и ночи (сутки 15 минут)
        EquipmentSetupTool.SetupAll(pop);   // кинжал и фонарь в инвентаре, фонари рыцарям на ночь
        ContentUpdateTool.ApplyAll();   // огонь WarFX, томагавк и сундуки, анимации, лампы, озвучка, карты у торговцев
        Debug.Log($"[World] Living world: {zones} zones, {merchantsLinked} merchant points, villager {(villager ? "OK" : "MISSING")}, knight {(knight ? "OK" : "MISSING")}, monsters {monsters.Length}, props {pop.props.Length}.");
    }

    /// <summary>
    /// Перечитывает префабы NPC с диска. Контроллеры пересобираются, и префаб в памяти редактора мог остаться
    /// со ссылкой на уже уничтоженный объект: на диске всё верно, а у заспавненных NPC контроллер пустой, и они скользят без анимации.
    /// </summary>
    static void ReloadNpcPrefabs()
    {
        foreach (var guid in AssetDatabase.FindAssets("t:Prefab", new[] { PrefabDir }))
        {
            string path = AssetDatabase.GUIDToAssetPath(guid);
            AssetDatabase.ImportAsset(path, ImportAssetOptions.ForceUpdate);
            var go = AssetDatabase.LoadAssetAtPath<GameObject>(path);
            if (go == null) continue;
            foreach (var an in go.GetComponentsInChildren<Animator>(true))
                if (an.runtimeAnimatorController == null)
                    Debug.LogWarning($"[World] {path}: animator «{an.name}» has no controller — NPCs from it will not animate.");
        }
    }

    const string NavMeshPath = "Assets/-Assets/Navigation/WorldNavMesh.asset";

    /// <summary>
    /// Запекает NavMesh по коллайдерам сцены (террейн, дома, стены, деревья) — по нему жители, рыцари и монстры
    /// строят маршрут (NavRoute) и проходят в города через ворота. Двери в запекание не входят (NPC их открывают),
    /// вода — непроходима, сами NPC и игрок на время запекания выключаются.
    /// </summary>
    [MenuItem("Tools/World/Bake NavMesh")]
    public static void BakeNavMesh()
    {
        EnsureFolder("Assets/-Assets/Navigation");
        var go = GameObject.Find("WorldNavMesh");
        if (go == null) { go = new GameObject("WorldNavMesh"); Undo.RegisterCreatedObjectUndo(go, "NavMesh"); }
        var surf = Get<Unity.AI.Navigation.NavMeshSurface>(go);
        surf.collectObjects = Unity.AI.Navigation.CollectObjects.All;
        surf.useGeometry = UnityEngine.AI.NavMeshCollectGeometry.PhysicsColliders;
        surf.layerMask = ~0;
        surf.agentTypeID = 0; // Humanoid

        // Двери — проходимы (открываются), вода — нет
        foreach (var d in Object.FindObjectsByType<Door>(FindObjectsSortMode.None))
        {
            var m = Get<Unity.AI.Navigation.NavMeshModifier>(d.gameObject);
            m.ignoreFromBuild = true;
        }
        // Ворота церкви — тоже (открываются на собрание культистов)
        foreach (var g in Object.FindObjectsByType<ChurchGate>(FindObjectsSortMode.None))
        {
            var m = Get<Unity.AI.Navigation.NavMeshModifier>(g.gameObject);
            m.ignoreFromBuild = true;
        }
        foreach (var t in Object.FindObjectsByType<Transform>(FindObjectsSortMode.None))
        {
            if (!t.name.ToLowerInvariant().Contains("water") || t.GetComponent<Collider>() == null) continue;
            var m = Get<Unity.AI.Navigation.NavMeshModifier>(t.gameObject);
            m.overrideArea = true;
            m.area = 1; // Not Walkable
        }

        // NPC, игрок и прочие живые — не препятствия
        var hidden = new List<GameObject>();
        foreach (var a in Object.FindObjectsByType<Actor>(FindObjectsSortMode.None))
            if (a.gameObject.activeSelf) { a.gameObject.SetActive(false); hidden.Add(a.gameObject); }
        foreach (var pc in Object.FindObjectsByType<PlayerCombat>(FindObjectsSortMode.None))
            if (pc.gameObject.activeSelf) { pc.gameObject.SetActive(false); hidden.Add(pc.gameObject); }
        var watch = System.Diagnostics.Stopwatch.StartNew();
        try
        {
            surf.RemoveData();
            surf.navMeshData = null;
            surf.BuildNavMesh();
        }
        finally
        {
            foreach (var h in hidden) if (h != null) h.SetActive(true);
        }
        var data = surf.navMeshData;
        if (data == null) { Debug.LogWarning("[World] NavMesh: nothing was baked."); return; }
        // Перезапись на месте: ссылки на ассет остаются живыми
        var old = AssetDatabase.LoadAssetAtPath<UnityEngine.AI.NavMeshData>(NavMeshPath);
        if (old != null) AssetDatabase.DeleteAsset(NavMeshPath);
        AssetDatabase.CreateAsset(data, NavMeshPath);
        surf.navMeshData = data;
        surf.AddData();
        EditorUtility.SetDirty(surf);
        EditorSceneManager.MarkSceneDirty(go.scene);
        AssetDatabase.SaveAssets();
        var tri = UnityEngine.AI.NavMesh.CalculateTriangulation();
        Debug.Log($"[World] NavMesh baked in {watch.Elapsed.TotalSeconds:F1} s: {tri.vertices.Length} vertices, bounds {data.sourceBounds.size:F0}.");
    }

    /// <summary>
    /// Группа LOD, у которой видимые модели (LOD0) расставлены в сцене, а упрощённые копии (LOD1/LOD2) остались на старых местах:
    /// вблизи копии не видны, но их коллайдеры — невидимые стены на дороге, а издалека они всплывают вместо домов.
    /// Копии выключаются (не удаляются), группа LOD отключается — LOD0 рисуется всегда. Отменяется через Undo.
    /// </summary>
    static void FixMisplacedLods()
    {
        foreach (var lg in Object.FindObjectsByType<LODGroup>(FindObjectsInactive.Exclude, FindObjectsSortMode.None))
        {
            var lods = lg.GetLODs();
            if (lods.Length < 2) continue;
            var lod0 = new HashSet<Renderer>(lods[0].renderers.Where(r => r != null));
            if (lod0.Count == 0) continue;
            // Копия «не на месте», если рядом с ней нет ни одной модели LOD0
            var stray = new List<Renderer>();
            for (int i = 1; i < lods.Length; i++)
                foreach (var r in lods[i].renderers)
                    if (r != null && !lod0.Contains(r) && !lod0.Any(l => Vector3.Distance(l.bounds.center, r.bounds.center) < 2f))
                        stray.Add(r);
            if (stray.Count == 0) continue;
            Undo.RecordObject(lg, "Fix LOD");
            lg.enabled = false;
            int off = 0;
            for (int i = 1; i < lods.Length; i++)
                foreach (var r in lods[i].renderers)
                    if (r != null && !lod0.Contains(r) && r.gameObject.activeSelf) { Undo.RecordObject(r.gameObject, "Fix LOD"); r.gameObject.SetActive(false); off++; }
            EditorUtility.SetDirty(lg);
            Debug.Log($"[World] {lg.name}: {stray.Count} LOD copies stood away from the visible models (invisible walls). Turned off {off} LOD1+ objects, LOD group disabled — LOD0 is always drawn.");
        }
    }

    // ---------------- Зоны ----------------
    static int SetupZones(out int merchantsLinked)
    {
        var all = Object.FindObjectsByType<Transform>(FindObjectsInactive.Include, FindObjectsSortMode.None);
        var zones = new List<Settlement>();
        int townN = 0, lairN = 0;
        foreach (var t in all.OrderBy(x => x.name))
        {
            string n = t.name.ToLowerInvariant().Replace(" ", "");
            if (!n.StartsWith("гдеобычнообитают")) continue;
            var s = Get<Settlement>(t.gameObject);
            Undo.RecordObject(s, "Living World");
            if (n.Contains("монстр"))
            {
                s.kind = Settlement.Kind.MonsterLair; s.displayName = "Monster lair " + (++lairN);
            }
            else if (n.Contains("рыцар"))
            {
                s.kind = Settlement.Kind.Town; s.displayName = "Town " + (++townN);
            }
            else { s.kind = Settlement.Kind.Village; s.displayName = "Village"; }

            // Размер — по коробке разметки
            var box = t.GetComponent<BoxCollider>();
            Vector3 size = box != null ? Vector3.Scale(box.size, t.lossyScale) : t.lossyScale;
            s.size = new Vector3(Mathf.Abs(size.x), Mathf.Abs(size.y), Mathf.Abs(size.z));
            s.yaw = t.eulerAngles.y;
            float area = s.size.x * s.size.z;
            switch (s.kind)
            {
                case Settlement.Kind.Town: s.villagers = 6; s.knights = 4; break;
                case Settlement.Kind.Village: s.villagers = 3; s.knights = 1; break;
                default: s.packs = area > 20000f ? 2 : 1; break;   // мало стай, зато большие
            }
            // Разметку не видно и сквозь неё можно ходить
            var r = t.GetComponent<Renderer>();
            if (r != null && r.enabled) { Undo.RecordObject(r, "Living World"); r.enabled = false; }
            if (box != null && box.enabled) { Undo.RecordObject(box, "Living World"); box.enabled = false; }
            zones.Add(s);
        }

        // Точки продавцов → ближайшее поселение
        merchantsLinked = 0;
        var posts = new Dictionary<Settlement, List<Transform>>();
        foreach (var t in all)
        {
            string n = t.name.ToLowerInvariant().Replace(" ", "");
            if (!n.StartsWith("точкапродавца")) continue;
            Settlement best = null; float bd = float.MaxValue;
            foreach (var s in zones)
            {
                if (s.IsLair) continue;
                float d = Vector3.Distance(Flat(t.position), Flat(s.transform.position)) - s.Radius;
                if (d < bd) { bd = d; best = s; }
            }
            if (best == null) continue;
            if (!posts.TryGetValue(best, out var list)) posts[best] = list = new List<Transform>();
            list.Add(t);
            merchantsLinked++;
        }
        foreach (var s in zones)
        {
            Undo.RecordObject(s, "Living World");
            s.merchantPoints = posts.TryGetValue(s, out var l) ? l.ToArray() : new Transform[0];
            // Где много продавцов — меньше простых жителей
            if (s.kind == Settlement.Kind.Village && s.merchantPoints.Length >= 3) s.villagers = 3;
            if (s.kind == Settlement.Kind.Town && s.merchantPoints.Length == 0) { s.villagers = 5; s.knights = 3; }
            EditorUtility.SetDirty(s);
            Debug.Log($"[World] Zone «{s.name}» → {s.displayName} ({s.kind}), size {s.size.x:F0}x{s.size.z:F0}, merchants {s.merchantPoints.Length}, villagers {s.villagers}, knights {s.knights}, packs {(s.IsLair ? s.packs : 0)}");
        }
        return zones.Count;
    }

    // ---------------- Житель ----------------
    static GameObject SetupVillager()
    {
        var model = FindSceneModel(HeroPath, "MedievalMan");
        if (model == null) { Debug.LogWarning("[World] MedievalMan (hero.fbx) is not in the scene."); return AssetDatabase.LoadAssetAtPath<GameObject>(PrefabDir + "/Villager.prefab"); }

        // 1. Humanoid-риг у модели жителя (у неё свой скелет — клипы mixamo пойдут через Humanoid)
        var imp = (ModelImporter)AssetImporter.GetAtPath(HeroPath);
        if (imp.animationType != ModelImporterAnimationType.Human)
        {
            imp.animationType = ModelImporterAnimationType.Human;
            imp.avatarSetup = ModelImporterAvatarSetup.CreateFromThisModel;
            imp.SaveAndReimport();
        }
        var avatar = AssetDatabase.LoadAllAssetsAtPath(HeroPath).OfType<Avatar>().FirstOrDefault();
        if (avatar == null || !avatar.isValid || !avatar.isHuman)
            Debug.LogError($"[World] hero.fbx: Humanoid avatar is not valid — the villager will not animate. Check Rig ▸ Configure.");

        // 2. Клипы как Humanoid (копии; оригиналы солдата не трогаем)
        var idle = HumanoidClip(EnemySetupTool.SoldierDir + "Idle.fbx", "Villager_Idle");
        // Шаг — обычная человеческая походка из Priest/Walking (3); если её нет — шаг солдата
        var walk = HumanoidClip("Assets/-Assets/-Models/Priest/Walking (3).fbx", "Villager_WalkPriest")
                   ?? HumanoidClip(EnemySetupTool.SoldierDir + "Standing Walk Forward.fbx", "Villager_Walk");
        var run = HumanoidClip(EnemySetupTool.ZombieDir + "Unarmed Run Forward.fbx", "Villager_Run");
        var ctrl = LocomotionController(AnimDir + "/Villager.controller", idle, walk, run);

        // 3. Корень без масштаба; рост — как у человека рядом с игроком (1.8) и монстрами
        var root = WrapModel(model, "NPC_Villager");
        float height = FitHeight(model, root, VillagerHeight);
        var cc = Get<CharacterController>(root.gameObject);
        cc.height = height; cc.radius = 0.3f; cc.center = new Vector3(0f, height * 0.5f + cc.skinWidth, 0f); cc.stepOffset = 0.35f;
        cc.slopeLimit = 50f;
        var health = Get<Health>(root.gameObject);
        health.team = Team.Neutral; health.maxHealth = 20f; health.grantsEmber = false; health.emberOnKill = 0;
        Get<Actor>(root.gameObject).faction = Faction.Villager;
        var v = Get<Villager>(root.gameObject);
        Get<VillagerAudio>(root.gameObject);

        var animator = Get<Animator>(model);
        Undo.RecordObject(animator, "Living World");
        if (avatar != null) animator.avatar = avatar;
        animator.runtimeAnimatorController = ctrl;
        animator.applyRootMotion = false;
        if (PrefabUtility.IsPartOfPrefabInstance(animator)) PrefabUtility.RecordPrefabInstancePropertyModifications(animator);
        Undo.RecordObject(v, "Living World");
        v.animator = animator;
        v.activityWeights = new[] { 0.28f, 0.22f, 0.14f, 0.12f, 0.08f, 0.16f };
        v.animWalkSpeed = 1.3f;
        v.animRunSpeed = 3.4f;
        EditorUtility.SetDirty(root.gameObject);

        var prefab = PrefabUtility.SaveAsPrefabAsset(root.gameObject, PrefabDir + "/Villager.prefab");
        Debug.Log($"[World] Villager: height {height:F2}, avatar {(avatar != null && avatar.isHuman ? "humanoid OK" : "INVALID")}, clips idle {(idle ? "ok" : "-")} walk {(walk ? "ok" : "-")} run {(run ? "ok" : "-")}");
        return prefab;
    }

    // ---------------- Рыцарь ----------------
    static GameObject SetupKnight()
    {
        var model = FindSceneModel("Assets/-Assets/-Models/Knight/PSX_Knight_Dark.fbx", "PSX_Knight_Dark");
        if (model == null) { Debug.LogWarning("[World] PSX_Knight_Dark is not in the scene."); return AssetDatabase.LoadAssetAtPath<GameObject>(PrefabDir + "/Knight.prefab"); }
        var root = WrapModel(model, "NPC_Knight");
        foreach (var col in model.GetComponentsInChildren<Collider>()) Undo.DestroyObjectImmediate(col);
        float height = FitHeight(model, root, KnightHeight);
        var go = root.gameObject;
        var cc = Get<CharacterController>(go);
        cc.height = height; cc.radius = 0.38f; cc.center = new Vector3(0f, height * 0.5f + cc.skinWidth, 0f); cc.stepOffset = 0.35f;
        var health = Get<Health>(go);
        health.team = Team.Neutral; health.maxHealth = 80f; health.grantsEmber = false; health.emberOnKill = 0;
        Get<StatusController>(go);
        Get<Actor>(go).faction = Faction.Guard;
        var k = Get<SimpleMeleeEnemy>(go);
        Get<GuardPatrol>(go);
        var audio = Get<EnemyAudio>(go);
        audio.body = EnemyAudio.Body.Armored;
        audio.pitch = 0.95f;

        var spec = new EnemySetupTool.Spec
        {
            name = "Knight",
            idle = new[] { EnemySetupTool.SoldierDir + "Idle.fbx" },
            walk = new[] { EnemySetupTool.SoldierDir + "Standing Walk Forward.fbx" },
            run = new[] { EnemySetupTool.ZombieDir + "Unarmed Run Forward.fbx" },
            attacks = new[] { EnemySetupTool.SoldierDir + "Standing Melee Attack Horizontal.fbx", EnemySetupTool.SoldierDir + "Standing Melee Attack Downward.fbx" },
            calmWalk = new[] { PriestWalk },   // вне боя — обычная походка, как у жителей
        };
        var animator = Get<Animator>(model);
        var ctrl = EnemySetupTool.BuildController(spec, model.transform, out float attackLen, out bool hasRun);
        Undo.RecordObject(animator, "Living World");
        animator.runtimeAnimatorController = ctrl;
        animator.applyRootMotion = false;
        animator.cullingMode = AnimatorCullingMode.AlwaysAnimate;
        if (PrefabUtility.IsPartOfPrefabInstance(animator)) PrefabUtility.RecordPrefabInstancePropertyModifications(animator);

        Undo.RecordObject(k, "Living World");
        k.faction = Faction.Guard;
        k.animator = animator;
        k.attackVariants = ctrl.layers[0].stateMachine.states.Count(s => s.state.name.StartsWith("Attack"));
        k.hipsBone = model.GetComponentsInChildren<Transform>().FirstOrDefault(t => t.name.EndsWith("Hips"));
        k.damage = 9f;
        k.walkSpeed = 1.5f;
        k.runSpeed = hasRun ? 3.8f : 0f;
        k.runDistance = 6f;
        k.animWalkSpeed = 1.35f;
        k.animRunSpeed = 3.4f;
        k.attackRange = 2.3f;
        k.sightRange = 16f;
        k.sightAngle = 150f;
        k.loseRange = 30f;
        k.respondRange = 75f;
        k.patrolRadius = 4f;
        k.backOffAfterAttack = 0.25f;
        k.backOffWhenHit = 0.15f;
        k.cautiousHealth = 0.2f;
        k.attackCooldown = new Vector2(1f, 2.2f);
        if (attackLen > 0f)
        {
            k.windupTime = Mathf.Clamp(attackLen * 0.45f, 0.5f, 1.2f);
            k.recoverTime = Mathf.Clamp(attackLen * 0.5f, 0.5f, 1.4f);
        }
        EditorUtility.SetDirty(go);
        var prefab = PrefabUtility.SaveAsPrefabAsset(go, PrefabDir + "/Knight.prefab");
        Debug.Log($"[World] Knight: height {height:F2}, attacks {k.attackVariants}, run {(hasRun ? "yes" : "no")}, hips «{(k.hipsBone ? k.hipsBone.name : "-")}»");
        return prefab;
    }

    // ---------------- Монстры ----------------
    static GameObject[] SetupMonsterPrefabs()
    {
        var list = new List<GameObject>();
        foreach (var n in new[] { "Enemy_SkeletonWarrior", "Enemy_DeadSoldier" })
        {
            var go = GameObject.Find(n);
            string path = $"{PrefabDir}/Monster_{n.Substring(6)}.prefab";
            if (go != null)
            {
                var e = go.GetComponent<SimpleMeleeEnemy>();
                if (e != null) { Undo.RecordObject(e, "Living World"); e.faction = Faction.Monster; }
                var p = PrefabUtility.SaveAsPrefabAsset(go, path);
                if (p != null) list.Add(p);
            }
            else
            {
                var p = AssetDatabase.LoadAssetAtPath<GameObject>(path);
                if (p != null) list.Add(p);
            }
        }
        MonsterHeightTool.Apply();   // рост монстров — после пересохранения из сцены
        // Скелетов в стаях больше
        if (list.Count == 2) list.Add(list[0]);
        return list.ToArray();
    }

    // ---------------- Анимации ----------------
    /// <summary>Копия FBX с клипом, импортированная как Humanoid (петля, без смещения корня).</summary>
    internal static AnimationClip HumanoidClip(string srcFbx, string outName)
    {
        string dst = $"{AnimDir}/{outName}.fbx";
        if (AssetDatabase.LoadAssetAtPath<Object>(srcFbx) == null) { Debug.LogWarning($"[World] {srcFbx} not found."); return null; }
        if (AssetDatabase.LoadAssetAtPath<Object>(dst) == null) AssetDatabase.CopyAsset(srcFbx, dst);
        var imp = (ModelImporter)AssetImporter.GetAtPath(dst);
        bool dirty = imp.animationType != ModelImporterAnimationType.Human || imp.materialImportMode != ModelImporterMaterialImportMode.None;
        imp.animationType = ModelImporterAnimationType.Human;
        imp.avatarSetup = ModelImporterAvatarSetup.CreateFromThisModel;
        imp.materialImportMode = ModelImporterMaterialImportMode.None;
        imp.importAnimation = true;
        var clips = imp.clipAnimations.Length > 0 ? imp.clipAnimations : imp.defaultClipAnimations;
        foreach (var c in clips)
        {
            dirty |= !c.loopTime || !c.lockRootRotation || !c.lockRootHeightY || !c.lockRootPositionXZ;
            c.loopTime = true;
            c.loopPose = true;
            c.lockRootRotation = true; c.keepOriginalOrientation = true;
            c.lockRootHeightY = true; c.keepOriginalPositionY = true;
            c.lockRootPositionXZ = true; c.keepOriginalPositionXZ = true;
        }
        imp.clipAnimations = clips;
        if (dirty || imp.clipAnimations.Length == 0) imp.SaveAndReimport();
        return AssetDatabase.LoadAllAssetsAtPath(dst).OfType<AnimationClip>().FirstOrDefault(c => !c.name.StartsWith("__preview__"));
    }

    static AnimatorController LocomotionController(string path, AnimationClip idle, AnimationClip walk, AnimationClip run)
    {
        var ctrl = EnemySetupTool.FreshController(path);
        ctrl.AddParameter("Speed", AnimatorControllerParameterType.Float);
        var sm = ctrl.layers[0].stateMachine;
        var tree = new BlendTree { name = "Locomotion", blendParameter = "Speed", useAutomaticThresholds = false };
        AssetDatabase.AddObjectToAsset(tree, ctrl);
        if (idle == null) idle = walk;
        if (idle != null) tree.AddChild(idle, 0f);
        if (walk != null) tree.AddChild(walk, 1f);
        if (run != null) tree.AddChild(run, 2f);
        var loco = sm.AddState("Locomotion");
        loco.motion = tree;
        sm.defaultState = loco;
        EditorUtility.SetDirty(ctrl);
        return ctrl;
    }

    // ---------------- Рост ----------------
    const float VillagerHeight = 1.62f, KnightHeight = 1.72f; // глаза игрока на 1.65, монстры 1.56–1.6 (MonsterHeightTool)

    /// <summary>Рост по макушке скелета (в позе связки) — надёжнее, чем границы skinned-меша в редакторе.</summary>
    internal static float HeadHeight(Transform model, Transform feet)
    {
        Transform top = null, head = null;
        foreach (var t in model.GetComponentsInChildren<Transform>(true))
        {
            string n = t.name.ToLowerInvariant();
            if (n.Contains("headtop_end") || n == "head_end") top = t;
            else if (head == null && (n.EndsWith(":head") || n == "head")) head = t;
        }
        if (top != null) return top.position.y - feet.position.y;
        if (head != null) return head.position.y - feet.position.y + 0.12f;
        var rends = model.GetComponentsInChildren<Renderer>();
        if (rends.Length == 0) return 1.8f;
        Bounds b = rends[0].bounds;
        foreach (var r in rends) b.Encapsulate(r.bounds);
        return b.max.y - feet.position.y;
    }

    /// <summary>Масштабирует модель (не ассет) до нужного роста, возвращает рост.</summary>
    internal static float FitHeight(GameObject model, Transform root, float target)
    {
        float h = HeadHeight(model.transform, root);
        if (h > 0.3f && Mathf.Abs(h - target) > 0.02f)
        {
            Undo.RecordObject(model.transform, "Living World");
            model.transform.localScale *= target / h;
            if (PrefabUtility.IsPartOfPrefabInstance(model)) PrefabUtility.RecordPrefabInstancePropertyModifications(model.transform);
        }
        // Для сравнения — рост монстров
        foreach (var n in new[] { "Enemy_SkeletonWarrior", "Enemy_DeadSoldier" })
        {
            var e = GameObject.Find(n);
            if (e != null && e.transform.childCount > 0) Debug.Log($"[World] Height of {n}: {HeadHeight(e.transform, e.transform):F2}");
        }
        Debug.Log($"[World] {root.name}: height was {h:F2}, now {target:F2} (player 1.80)");
        return target;
    }

    // ---------------- Утилиты ----------------
    internal static GameObject FindSceneModel(string assetPath, string fallbackName)
    {
        var src = AssetDatabase.LoadAssetAtPath<GameObject>(assetPath);
        foreach (var t in Object.FindObjectsByType<Transform>(FindObjectsInactive.Include, FindObjectsSortMode.None))
        {
            if (!t.gameObject.scene.IsValid()) continue;
            if (src != null && PrefabUtility.IsOutermostPrefabInstanceRoot(t.gameObject)
                && PrefabUtility.GetCorrespondingObjectFromOriginalSource(t.gameObject) == src) return t.gameObject;
        }
        foreach (var t in Object.FindObjectsByType<Transform>(FindObjectsInactive.Include, FindObjectsSortMode.None))
            if (t.name == fallbackName && t.gameObject.scene.IsValid()) return t.gameObject;
        return null;
    }

    /// <summary>Кладёт модель внутрь корня без масштаба, стоящего на земле.</summary>
    internal static Transform WrapModel(GameObject model, string rootName)
    {
        Transform root = model.transform.parent;
        if (root != null && root.name == rootName) return root;
        var go = new GameObject(rootName);
        Undo.RegisterCreatedObjectUndo(go, "Living World");
        go.transform.SetParent(model.transform.parent, false);
        Vector3 pos = model.transform.position;
        foreach (var h in Physics.RaycastAll(pos + Vector3.up * 2f, Vector3.down, 6f, ~0, QueryTriggerInteraction.Ignore).OrderBy(h => h.distance))
        {
            if (h.collider.transform.IsChildOf(model.transform)) continue;
            pos.y = h.point.y;
            break;
        }
        Vector3 fwd = model.transform.forward; fwd.y = 0f;
        go.transform.SetPositionAndRotation(pos, fwd.sqrMagnitude > 0.01f ? Quaternion.LookRotation(fwd) : Quaternion.identity);
        Undo.SetTransformParent(model.transform, go.transform, "Living World");
        return go.transform;
    }

    static WorldPopulation.PropEntry Prop(string name, float size) =>
        new WorldPopulation.PropEntry { prefab = AssetDatabase.LoadAssetAtPath<GameObject>(MarketDir + name + ".fbx"), size = size };

    internal static T Get<T>(GameObject go) where T : Component
    {
        var c = go.GetComponent<T>();
        return c != null ? c : Undo.AddComponent<T>(go);
    }

    static void EnsureFolder(string path)
    {
        if (AssetDatabase.IsValidFolder(path)) return;
        string parent = System.IO.Path.GetDirectoryName(path).Replace('\\', '/');
        EnsureFolder(parent);
        AssetDatabase.CreateFolder(parent, System.IO.Path.GetFileName(path));
    }

    static Vector3 Flat(Vector3 v) { v.y = 0f; return v; }
}
