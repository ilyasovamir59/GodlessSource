using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;

/// <summary>
/// Tools ▸ Combat ▸ Setup Combat (Player + Dagger + Sandbox)
///   • На Player: Health, StatusController, EmberResource, PlayerCombat, CardCombatController (тестовая колода).
///   • Кинжал «Dagger» в сцене становится подбираемым оружием (MeleeWeapon + WeaponPickup).
///   • Рядом создаётся CombatSandbox: манекен и два простых врага.
/// HUD и 3D-анимация карт создаются автоматически при запуске.
/// Можно запускать повторно — песочница пересоздаётся, настройки компонентов сохраняются.
/// </summary>
public static class CombatSetupTool
{
    const string MatDir = "Assets/-Assets/Cards/Materials";

    [MenuItem("Tools/Combat/Setup Combat (Player + Dagger + Sandbox)")]
    public static void Setup()
    {
        if (EditorApplication.isPlayingOrWillChangePlaymode) { Fail("Exit Play Mode and run again."); return; }
        var fpc = Object.FindFirstObjectByType<FirstPersonController>(FindObjectsInactive.Include);
        if (fpc == null) { Fail("The open scene has no player (FirstPersonController)."); return; }
        var player = fpc.gameObject;

        // 1. Карты
        var deck = AssetDatabase.LoadAssetAtPath<DeckPreset>(CardAssetGenerator.TestDeckPath);
        if (deck == null) deck = CardAssetGenerator.Generate();

        // 2. Компоненты игрока
        var health = GetOrAdd<Health>(player);
        bool freshHealth = health.team != Team.Player;
        Undo.RecordObject(health, "Setup Combat");
        health.team = Team.Player;
        health.grantsEmber = false;
        if (freshHealth) health.maxHealth = 60f;
        GetOrAdd<StatusController>(player);
        GetOrAdd<EmberResource>(player);
        var combat = GetOrAdd<PlayerCombat>(player);
        Undo.RecordObject(combat, "Setup Combat");
        combat.controller = fpc;
        combat.arms = player.GetComponent<PlayerArms>();
        var cards = GetOrAdd<CardCombatController>(player);
        Undo.RecordObject(cards, "Setup Combat");
        if (cards.startingDeck == null) cards.startingDeck = deck;
        combat.cards = cards;
        if (combat.arms != null && (combat.arms.armedPositionOffset == new Vector3(-0.02f, 0.06f, 0.03f)
                                    || combat.arms.armedPositionOffset == new Vector3(-0.02f, 0.05f, 0.08f)
                                    || combat.arms.armedPositionOffset == new Vector3(-0.02f, 0.02f, 0.12f)))
        {
            // Старые значения: рукава заслоняли до 34% кадра в ударе (замер SleeveCoverageTool)
            Undo.RecordObject(combat.arms, "Setup Combat");
            combat.arms.armedPositionOffset = new Vector3(-0.02f, -0.01f, 0.12f);
            combat.arms.armedRotationOffset = new Vector3(1f, 0f, 0f);
            combat.arms.attackPositionOffset = new Vector3(0f, -0.06f, 0f);
            combat.arms.attackRotationOffset = Vector3.zero;
            combat.arms.finisherExtraOffset = new Vector3(0f, -0.03f, 0f);
        }
        if (combat.arms == null)
            Debug.LogWarning("[CombatSetup] Player has no PlayerArms, run Tools > Player > Setup Player first.");

        // 3. Кинжал
        GameObject dagger = FindByName("Dagger");
        Vector3 anchor = player.transform.position;
        Vector3 forward = player.transform.forward;
        if (dagger != null)
        {
            var weapon = GetOrAdd<MeleeWeapon>(dagger);
            Undo.RecordObject(weapon, "Setup Combat");
            weapon.worldScale = dagger.transform.lossyScale.x;
            if (weapon.gripEuler == new Vector3(0f, 0f, 180f) || weapon.gripPosition == new Vector3(-0.018f, 0.062f, 0.025f)) // значения старой версии — сбрасываем на новые
            {
                weapon.gripPosition = new Vector3(-0.005f, 0.055f, 0.025f);
                weapon.gripEuler = Vector3.zero;
            }
            if (weapon.damage == 6f && weapon.finisherDamage == 8f) // старый урон — кинжал стартовый, урон ниже
            {
                weapon.damage = 4f;
                weapon.finisherDamage = 5.5f;
                weapon.damageSpread = 1.5f;
            }
            if (weapon.trailColor.a >= 0.3f) weapon.trailColor = new Color(1f, 0.6f, 0.3f, 0.22f); // старый, слишком яркий след
            GetOrAdd<WeaponPickup>(dagger);
            anchor = dagger.transform.position;
            Vector3 d = dagger.transform.position - player.transform.position; d.y = 0f;
            if (d.sqrMagnitude > 0.01f) forward = d.normalized;
        }
        else Debug.LogWarning("[CombatSetup] No «Dagger» object in the scene, weapon not set up.");

        // 4. Песочница
        var old = FindByName("CombatSandbox");
        if (old != null) Undo.DestroyObjectImmediate(old);
        // Тренировочный манекен на старте больше не ставится (CreateDummy оставлен для отладки)
        // Враги — модели SkeletonWarrior и DeadSoldier из сцены (капсулы-упыри больше не создаются)
        EnemySetupTool.SetupAll();
        // Двери домиков, сундуки, кинжал на земле
        WorldInteractionSetupTool.SetupAll();
        // Звук: библиотека, звуки врагов и игрока, реверберация
        SoundSetupTool.SetupAll();
        LivingWorldSetupTool.SetupAll();

        // 5. Хват кинжала по костям пальцев
        if (dagger != null) KnifeCalibrationTool.Run(false);

        AssetDatabase.SaveAssets();
        EditorSceneManager.MarkSceneDirty(player.scene);
        EditorSceneManager.SaveScene(player.scene);
        Selection.activeGameObject = player;
        Debug.Log("[CombatSetup] Done: combat components on Player, the starter dagger can be picked up (E), sandbox dummy, enemies SkeletonWarrior and DeadSoldier. Scene saved.");
    }

    // Ищем точку на земле, свободную от препятствий; при неудаче пробуем повернуть направление
    static bool TryFindSpot(Vector3 anchor, Vector3 fwd, Vector3 right, float dist, float side, out Vector3 pos)
    {
        float[] angles = { 0f, 25f, -25f, 50f, -50f, 80f, -80f, 120f, -120f, 180f };
        foreach (float a in angles)
        {
            Quaternion q = Quaternion.AngleAxis(a, Vector3.up);
            Vector3 p = anchor + q * (fwd * dist + right * side);
            if (!Physics.Raycast(p + Vector3.up * 6f, Vector3.down, out RaycastHit hit, 20f, ~0, QueryTriggerInteraction.Ignore))
                continue;
            if (Vector3.Angle(hit.normal, Vector3.up) > 30f) continue;
            Vector3 g = hit.point;
            if (Physics.CheckCapsule(g + Vector3.up * 0.5f, g + Vector3.up * 1.6f, 0.4f, ~0, QueryTriggerInteraction.Ignore))
                continue;
            pos = g;
            return true;
        }
        Debug.LogWarning($"[CombatSetup] No free ground spot {dist} m from the dagger, object skipped.");
        pos = default;
        return false;
    }

    static void CreateDummy(Transform parent, Vector3 pos, Vector3 face)
    {
        var root = new GameObject("TrainingDummy");
        root.transform.SetParent(parent, false);
        root.transform.SetPositionAndRotation(pos, Quaternion.LookRotation(Flat(face)));
        var h = root.AddComponent<Health>();
        h.team = Team.Enemy; h.maxHealth = 80f; h.emberOnKill = 1;
        root.AddComponent<StatusController>();

        var visual = new GameObject("Visual").transform; // пивот у земли — качается от основания
        visual.SetParent(root.transform, false);
        var post = Primitive(PrimitiveType.Cylinder, "Post", visual, new Vector3(0f, 0.75f, 0f), new Vector3(0.12f, 0.75f, 0.12f), Mat("Dummy_Wood", new Color(0.32f, 0.22f, 0.14f)));
        Object.DestroyImmediate(post.GetComponent<Collider>());
        var body = Primitive(PrimitiveType.Capsule, "Body", visual, new Vector3(0f, 1.15f, 0f), new Vector3(0.55f, 0.5f, 0.45f), Mat("Dummy_Straw", new Color(0.62f, 0.5f, 0.28f)));
        var head = Primitive(PrimitiveType.Sphere, "Head", visual, new Vector3(0f, 1.82f, 0f), Vector3.one * 0.32f, Mat("Dummy_Straw", new Color(0.62f, 0.5f, 0.28f)));
        Primitive(PrimitiveType.Cube, "Arms", visual, new Vector3(0f, 1.35f, 0f), new Vector3(1.1f, 0.08f, 0.08f), Mat("Dummy_Wood", new Color(0.32f, 0.22f, 0.14f)));
        body.GetComponent<Collider>().isTrigger = false;
        head.GetComponent<Collider>().isTrigger = false;

        var d = root.AddComponent<TrainingDummy>();
        d.visual = visual;
        root.AddComponent<EnemyHealthBar>();
        Undo.RegisterCreatedObjectUndo(root, "Setup Combat");
    }

    static GameObject Primitive(PrimitiveType type, string name, Transform parent, Vector3 localPos, Vector3 scale, Material mat)
    {
        var go = GameObject.CreatePrimitive(type);
        go.name = name;
        go.transform.SetParent(parent, false);
        go.transform.localPosition = localPos;
        go.transform.localScale = scale;
        go.GetComponent<Renderer>().sharedMaterial = mat;
        return go;
    }

    static Material Mat(string name, Color color, bool emissive = false)
    {
        if (!AssetDatabase.IsValidFolder("Assets/-Assets/Cards")) AssetDatabase.CreateFolder("Assets/-Assets", "Cards");
        if (!AssetDatabase.IsValidFolder(MatDir)) AssetDatabase.CreateFolder("Assets/-Assets/Cards", "Materials");
        string path = $"{MatDir}/{name}.mat";
        var m = AssetDatabase.LoadAssetAtPath<Material>(path);
        if (m != null) return m;
        var shader = Shader.Find("Universal Render Pipeline/Lit");
        m = new Material(shader) { name = name };
        m.SetColor("_BaseColor", color);
        m.SetFloat("_Smoothness", 0.15f);
        if (emissive)
        {
            m.EnableKeyword("_EMISSION");
            m.SetColor("_EmissionColor", color * 3f);
            m.globalIlluminationFlags = MaterialGlobalIlluminationFlags.None;
        }
        AssetDatabase.CreateAsset(m, path);
        return m;
    }

    static Vector3 Flat(Vector3 v)
    {
        v.y = 0f;
        return v.sqrMagnitude > 0.001f ? v.normalized : Vector3.forward;
    }

    static T GetOrAdd<T>(GameObject go) where T : Component
    {
        var c = go.GetComponent<T>();
        return c != null ? c : Undo.AddComponent<T>(go);
    }

    static GameObject FindByName(string name)
    {
        foreach (var t in Object.FindObjectsByType<Transform>(FindObjectsInactive.Include, FindObjectsSortMode.None))
            if (t.name == name && t.parent == null) return t.gameObject;
        foreach (var t in Object.FindObjectsByType<Transform>(FindObjectsInactive.Include, FindObjectsSortMode.None))
            if (t.name == name) return t.gameObject;
        return null;
    }

    static void Fail(string msg)
    {
        Debug.LogError("[CombatSetup] " + msg);
        EditorUtility.DisplayDialog("Setup Combat", msg, "OK");
    }
}
