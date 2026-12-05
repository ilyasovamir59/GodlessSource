using System.Linq;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;

/// <summary>
/// Tools ▸ World ▸ Setup Cultists (вызывается и из Setup Living World):
///   • модель священника (Priest/Walking_no_sword) → префаб культиста: рост человека, текстура священника
///     (притворяются), анимации: покой солдата, свой шаг, бег, удар кинжалом (солдат) и жест заклинания (зомби);
///   • в правую руку — копия кинжала игрока (видна только в бою);
///   • церковь на самом высоком месте (на холме) — база культистов; WorldPopulation держит их до 3 на карте.
/// Исходный FBX священника не меняется; образец в сцене выключается (культистов расставляет WorldPopulation).
/// </summary>
public static class CultistSetupTool
{
    const string PriestPath = "Assets/-Assets/-Models/Priest/Walking_no_sword.fbx";
    const string PriestMat = "Assets/-Assets/-Models/Priest/Materials/diffuse_cultist.mat";
    const string PrefabPath = "Assets/-Assets/Prefabs/NPC/Cultist.prefab";
    const float Height = 1.66f;

    [MenuItem("Tools/World/Setup Cultists")]
    static void Menu()
    {
        if (EditorApplication.isPlayingOrWillChangePlaymode) { Debug.LogError("[Cultists] Exit Play Mode."); return; }
        var popGo = GameObject.Find("WorldPopulation");
        var pop = popGo != null ? popGo.GetComponent<WorldPopulation>() : null;
        if (pop == null) { Debug.LogError("[Cultists] Run Tools > World > Setup Living World first."); return; }
        Apply(pop);
        var scene = EditorSceneManager.GetActiveScene();
        EditorSceneManager.MarkSceneDirty(scene);
        EditorSceneManager.SaveScene(scene);
    }

    public static void Apply(WorldPopulation pop)
    {
        var church = FindChurch();
        var prefab = BuildPrefab(church);
        Undo.RecordObject(pop, "Cultists");
        pop.cultistPrefab = prefab;
        // База — двор перед воротами церкви (пивот модели церкви далеко от самого здания)
        var yard = SetupChurch(church);
        pop.church = yard != null ? yard : church;
        pop.maxCultists = 3;
        pop.bellClip = AssetDatabase.LoadAssetAtPath<AudioClip>("Assets/-Assets/-Sounds/churchbell/mixkit-church-bell-calling-603.wav");
        // Разные мужчины: все материалы модели жителя (NPC/Materials)
        pop.villagerMaterials = AssetDatabase.FindAssets("t:Material", new[] { "Assets/-Assets/-Models/NPC/Materials" })
            .Select(AssetDatabase.GUIDToAssetPath).Where(p => !FemaleVillagerSetupTool.IsFemaleMaterial(p))   // женские — у жительниц
            .Select(p => AssetDatabase.LoadAssetAtPath<Material>(p)).Where(m => m != null).ToArray();
        EditorUtility.SetDirty(pop);
        Debug.Log($"[Cultists] Bell {(pop.bellClip ? "OK" : "MISSING")}, villager looks {pop.villagerMaterials.Length}. Prefab {(prefab != null ? "OK" : "MISSING")}, church: {(church != null ? church.name + " at " + church.position.ToString("F0") : "NOT FOUND")}, up to {pop.maxCultists} on the map.");
    }

    /// <summary>
    /// Ворота церкви (ChurchGate), двор перед ними (ChurchYard — сюда бегут и отсюда выходят культисты)
    /// и собрание по колоколу (ChurchGathering). Возвращает двор.
    /// </summary>
    static Transform SetupChurch(Transform church)
    {
        if (church == null) return null;
        Transform gateT = null;
        Renderer building = null;
        foreach (Transform t in church.GetComponentsInChildren<Transform>(true))
        {
            if (t == church) continue;
            if (gateT == null && t.name.ToLowerInvariant().Contains("gate")) gateT = t;
        }
        foreach (var r in church.GetComponentsInChildren<Renderer>(true))
        {
            if (gateT != null && r.transform.IsChildOf(gateT)) continue;
            if (building == null || r.bounds.size.sqrMagnitude > building.bounds.size.sqrMagnitude) building = r;
        }
        if (gateT == null || building == null) { Debug.LogWarning("[Church] No gate found in the church."); return null; }

        var gate = gateT.GetComponent<ChurchGate>();
        if (gate == null) gate = Undo.AddComponent<ChurchGate>(gateT.gameObject);
        gate.buildingCenter = building.bounds.center;
        const string D = "Assets/-Assets/-Sounds/OGG Files/SFX/Doors Gates and Chests/";
        gate.openSound = AssetDatabase.LoadAssetAtPath<AudioClip>(D + "Gate Open.ogg");
        gate.closeSound = AssetDatabase.LoadAssetAtPath<AudioClip>(D + "Gate Close.ogg");
        EditorUtility.SetDirty(gate);
        ChurchGate.Measure(gateT, gate.buildingCenter, out Vector3 center, out Vector3 across, out float width, out Vector3 inward, out float floor);

        var yardGo = GameObject.Find("ChurchYard");
        if (yardGo == null) { yardGo = new GameObject("ChurchYard"); Undo.RegisterCreatedObjectUndo(yardGo, "Church"); }
        Vector3 yp = new Vector3(center.x, floor, center.z) - inward * 4.5f;
        if (Physics.Raycast(yp + Vector3.up * 6f, Vector3.down, out RaycastHit hit, 15f, ~0, QueryTriggerInteraction.Ignore)) yp = hit.point;
        yardGo.transform.SetPositionAndRotation(yp, Quaternion.LookRotation(inward));

        var gathGo = GameObject.Find("ChurchGathering");
        if (gathGo == null) { gathGo = new GameObject("ChurchGathering"); Undo.RegisterCreatedObjectUndo(gathGo, "Church"); }
        gathGo.transform.position = center;
        var gath = gathGo.GetComponent<ChurchGathering>();
        if (gath == null) gath = gathGo.AddComponent<ChurchGathering>();
        gath.gate = gate;
        gath.yard = yardGo.transform;
        EditorUtility.SetDirty(gath);
        Debug.Log($"[Church] Gate {gateT.name}: width {width:F1} m, floor {floor:F1}, yard at {yp:F0}, building centre {gate.buildingCenter:F0}.");
        return yardGo.transform;
    }

    // Церковь на холме: из всех церквей — та, что стоит выше всех
    static Transform FindChurch()
    {
        var sources = new[] { "Assets/-Assets/-Models/Buildings/church/Church.fbx", "Assets/-Assets/-Models/Buildings/church/PSX Abandoned Church.fbx" }
            .Select(p => AssetDatabase.LoadAssetAtPath<GameObject>(p)).Where(g => g != null).ToArray();
        Transform best = null;
        foreach (var t in Object.FindObjectsByType<Transform>(FindObjectsSortMode.None))
        {
            if (!PrefabUtility.IsOutermostPrefabInstanceRoot(t.gameObject)) continue;
            var src = PrefabUtility.GetCorrespondingObjectFromOriginalSource(t.gameObject);
            bool church = sources.Contains(src) || t.name.ToLowerInvariant().Contains("church");
            if (!church) continue;
            if (best == null || t.position.y > best.position.y) best = t;
        }
        return best;
    }

    static GameObject BuildPrefab(Transform church)
    {
        // Свой образец (объекты священника, расставленные вручную, не трогаем)
        GameObject model = null;
        var existing = Object.FindObjectsByType<Transform>(FindObjectsInactive.Include, FindObjectsSortMode.None)
            .FirstOrDefault(t => t.name == "NPC_Cultist" && t.parent == null && t.gameObject.scene.IsValid());
        if (existing != null && existing.childCount > 0) model = existing.GetChild(0).gameObject;
        if (model == null)
        {
            var src = AssetDatabase.LoadAssetAtPath<GameObject>(PriestPath);
            if (src == null) { Debug.LogWarning("[Cultists] Priest model not found."); return AssetDatabase.LoadAssetAtPath<GameObject>(PrefabPath); }
            model = (GameObject)PrefabUtility.InstantiatePrefab(src);
            Undo.RegisterCreatedObjectUndo(model, "Cultists");
            model.transform.position = church != null ? church.position + church.forward * 6f : Vector3.zero;
        }
        var root = LivingWorldSetupTool.WrapModel(model, "NPC_Cultist");
        root.gameObject.SetActive(true);
        foreach (var col in model.GetComponentsInChildren<Collider>()) Undo.DestroyObjectImmediate(col);
        float height = LivingWorldSetupTool.FitHeight(model, root, Height);
        var go = root.gameObject;

        var cc = LivingWorldSetupTool.Get<CharacterController>(go);
        cc.height = height; cc.radius = 0.3f; cc.center = new Vector3(0f, height * 0.5f + cc.skinWidth, 0f);
        cc.stepOffset = 0.35f; cc.slopeLimit = 50f;
        var health = LivingWorldSetupTool.Get<Health>(go);
        health.team = Team.Neutral; health.maxHealth = 32f; health.grantsEmber = true; health.emberOnKill = 1;
        LivingWorldSetupTool.Get<StatusController>(go);
        var actor = LivingWorldSetupTool.Get<Actor>(go);
        actor.faction = Faction.Cultist; actor.eyeHeight = height - 0.1f;
        var cult = LivingWorldSetupTool.Get<Cultist>(go);

        // Текстура культиста (Priest/diffuse_cultist)
        var mat = AssetDatabase.LoadAssetAtPath<Material>(PriestMat);
        // И объектам «Kultist», расставленным вручную
        if (mat != null)
            foreach (var k in Object.FindObjectsByType<Transform>(FindObjectsInactive.Include, FindObjectsSortMode.None))
                if (k.name.ToLowerInvariant().Contains("kultist") && k.gameObject.scene.IsValid())
                    foreach (var r in k.GetComponentsInChildren<Renderer>(true))
                    {
                        Undo.RecordObject(r, "Cultists");
                        r.sharedMaterials = Enumerable.Repeat(mat, r.sharedMaterials.Length).ToArray();
                        if (PrefabUtility.IsPartOfPrefabInstance(r)) PrefabUtility.RecordPrefabInstancePropertyModifications(r);
                    }
        if (mat != null)
            foreach (var r in model.GetComponentsInChildren<Renderer>())
            {
                Undo.RecordObject(r, "Cultists");
                r.sharedMaterials = Enumerable.Repeat(mat, r.sharedMaterials.Length).ToArray();
                if (PrefabUtility.IsPartOfPrefabInstance(r)) PrefabUtility.RecordPrefabInstancePropertyModifications(r);
            }

        // Анимации (риг mixamo, как у солдата и зомби)
        var spec = new EnemySetupTool.Spec
        {
            name = "Cultist",
            idle = new[] { EnemySetupTool.SoldierDir + "Idle.fbx" },
            walk = new[] { LivingWorldSetupTool.PriestWalk, PriestPath },   // обычная человеческая походка, как у жителей
            run = new[] { EnemySetupTool.ZombieDir + "Unarmed Run Forward.fbx" },
            // 0 — кинжал, 1 — магия (двуручный каст из MixamoAnimations)
            attacks = new[] { EnemySetupTool.SoldierDir + "Standing Melee Attack Horizontal.fbx", EnemySetupTool.MixDir + "Standing 2H Magic Attack 03.fbx" },
        };
        var animator = LivingWorldSetupTool.Get<Animator>(model);
        var ctrl = EnemySetupTool.BuildController(spec, model.transform, out float attackLen, out bool hasRun);
        Undo.RecordObject(animator, "Cultists");
        animator.runtimeAnimatorController = ctrl;
        animator.applyRootMotion = false;
        if (PrefabUtility.IsPartOfPrefabInstance(animator)) PrefabUtility.RecordPrefabInstancePropertyModifications(animator);

        var hand = model.GetComponentsInChildren<Transform>(true).FirstOrDefault(t => t.name.EndsWith("RightHand"));
        Undo.RecordObject(cult, "Cultists");
        cult.animator = animator;
        cult.castHand = hand;
        cult.runSpeed = hasRun ? 3.7f : 2.4f;
        cult.daggerVisual = AttachDagger(hand);
        if (attackLen > 0f) cult.daggerWindup = Mathf.Clamp(attackLen * 0.4f, 0.3f, 0.7f);
        EditorUtility.SetDirty(go);

        var prefab = PrefabUtility.SaveAsPrefabAsset(go, PrefabPath);
        // Образец в сцене не ходит сам: культистов (до 3) расставляет WorldPopulation
        Undo.RecordObject(go, "Cultists");
        go.SetActive(false);
        var states = ctrl.layers[0].stateMachine.states.Length;
        Debug.Log($"[Cultists] Cultist: height {height:F2}, animator states {states}, run {(hasRun ? "yes" : "no")}, hand «{(hand ? hand.name : "-")}», dagger {(cult.daggerVisual ? "yes" : "no")}");
        return prefab;
    }

    /// <summary>Копия кинжала игрока (только меши) в правой руке. Лезвие — вдоль пальцев.</summary>
    static GameObject AttachDagger(Transform hand)
    {
        if (hand == null) return null;
        var old = hand.Find("CultistDagger");
        if (old != null) Undo.DestroyObjectImmediate(old.gameObject);
        var dagger = GameObject.Find("Dagger");
        if (dagger == null) { Debug.LogWarning("[Cultists] No «Dagger» in the scene — the cultist fights without a visible blade."); return null; }

        var holder = new GameObject("CultistDagger").transform;
        Undo.RegisterCreatedObjectUndo(holder.gameObject, "Cultists");
        holder.SetParent(hand, false);
        var inner = new GameObject("Mesh").transform;
        inner.SetParent(holder, false);

        // Меши — в пространстве корня кинжала
        Bounds bladeB = default; bool hasBlade = false;
        foreach (var mf in dagger.GetComponentsInChildren<MeshFilter>())
        {
            var mr = mf.GetComponent<MeshRenderer>();
            if (mr == null || mf.sharedMesh == null) continue;
            var part = new GameObject(mf.name).transform;
            part.SetParent(inner, false);
            Matrix4x4 m = dagger.transform.worldToLocalMatrix * mf.transform.localToWorldMatrix;
            part.localPosition = m.GetColumn(3);
            part.localRotation = m.rotation;
            part.localScale = m.lossyScale;
            part.gameObject.AddComponent<MeshFilter>().sharedMesh = mf.sharedMesh;
            var nr = part.gameObject.AddComponent<MeshRenderer>();
            nr.sharedMaterials = mr.sharedMaterials;
            nr.shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.Off;
            if (mf.name.ToLowerInvariant().Contains("blade"))
            {
                Vector3 c = part.localPosition;
                if (!hasBlade) { bladeB = new Bounds(c, Vector3.zero); hasBlade = true; } else bladeB.Encapsulate(c);
            }
        }
        // Мировой размер — как у кинжала игрока
        Vector3 ds = dagger.transform.lossyScale, hs = hand.lossyScale;
        inner.localScale = new Vector3(ds.x / Mathf.Max(1e-4f, hs.x), ds.y / Mathf.Max(1e-4f, hs.y), ds.z / Mathf.Max(1e-4f, hs.z));
        // Лезвие (от рукояти) — вдоль пальцев (у mixamo это +Y кисти), рукоять в кулаке
        Vector3 bladeDir = hasBlade && bladeB.center.sqrMagnitude > 1e-6f ? bladeB.center.normalized : Vector3.up;
        inner.localRotation = Quaternion.FromToRotation(Vector3.Scale(bladeDir, inner.localScale).normalized, Vector3.forward);
        holder.localRotation = Quaternion.Euler(-90f, 0f, 0f); // forward холдера → +Y кисти
        holder.localPosition = new Vector3(0f, 0.08f / Mathf.Max(1e-4f, hs.y), 0.02f / Mathf.Max(1e-4f, hs.z));
        holder.gameObject.SetActive(false);
        return holder.gameObject;
    }
}
