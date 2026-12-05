using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;

/// <summary>
/// Tools ▸ World ▸ Setup Equipment:
///   • предметы снаряжения в Assets/-Assets/Items: dagger (оружие, слот Weapon) и lantern (инструмент, слот In hand);
///   • префаб фонаря в руке (модель Lantern.obj + тёплый точечный свет), ручка — в начале координат, сам висит вниз;
///   • фонарю в сцене (объект Lantern в доме) — ItemPickup: E — взять в сумку;
///   • кинжалу в сцене — ссылка на предмет; WorldPopulation — фонарь рыцарям на ночь.
/// Вызывается и из Setup Living World.
/// </summary>
public static class EquipmentSetupTool
{
    const string ItemDir = "Assets/-Assets/Items";
    const string PrefabDir = "Assets/-Assets/Prefabs/Items";
    const string LanternModel = "Assets/-Assets/-Models/Lantern/Lantern.obj";
    const string LanternMaterial = "Assets/-Assets/-Models/Lantern/Materials/Lantern_Texture.mat";

    [MenuItem("Tools/World/Setup Equipment")]
    public static void SetupMenu()
    {
        var pop = Object.FindFirstObjectByType<WorldPopulation>();
        SetupAll(pop);
        var scene = EditorSceneManager.GetActiveScene();
        EditorSceneManager.MarkSceneDirty(scene);
        EditorSceneManager.SaveScene(scene);
    }

    public static void SetupAll(WorldPopulation pop)
    {
        if (!AssetDatabase.IsValidFolder(ItemDir)) AssetDatabase.CreateFolder("Assets/-Assets", "Items");
        if (!AssetDatabase.IsValidFolder("Assets/-Assets/Prefabs")) AssetDatabase.CreateFolder("Assets/-Assets", "Prefabs");
        if (!AssetDatabase.IsValidFolder(PrefabDir)) AssetDatabase.CreateFolder("Assets/-Assets/Prefabs", "Items");

        var lanternPrefab = BuildLanternPrefab();

        var dagger = Item("dagger", "Dagger", ItemCategory.Weapon,
            "A short blade. Quick, quiet and cruel. It does not shine, and no one hears it.",
            new Color(0.62f, 0.64f, 0.68f), 8);
        var lantern = Item("lantern", "Lantern", ItemCategory.Tool,
            "An old oil lantern with a warm, shaking flame. Hold it to see in the dark. The night is long here.",
            new Color(1f, 0.7f, 0.3f), 12);
        lantern.heldPrefab = lanternPrefab;
        EditorUtility.SetDirty(lantern);

        // Кинжал в сцене — его предмет; префаб оружия, если кинжал — экземпляр префаба
        int daggers = 0;
        foreach (var wp in Object.FindObjectsByType<WeaponPickup>(FindObjectsInactive.Include, FindObjectsSortMode.None))
        {
            Undo.RecordObject(wp, "Equipment");
            wp.item = dagger;
            EditorUtility.SetDirty(wp);
            var src = PrefabUtility.GetCorrespondingObjectFromSource(wp.GetComponent<MeleeWeapon>());
            if (src != null && dagger.weaponPrefab == null) { dagger.weaponPrefab = src; EditorUtility.SetDirty(dagger); }
            daggers++;
        }

        // Фонарь в доме — взять в сумку
        int lanterns = 0;
        foreach (var t in Object.FindObjectsByType<Transform>(FindObjectsInactive.Include, FindObjectsSortMode.None))
        {
            if (t.name != "Lantern" || t.GetComponentInParent<Actor>() != null) continue;
            var pick = t.GetComponent<ItemPickup>() ?? Undo.AddComponent<ItemPickup>(t.gameObject);
            Undo.RecordObject(pick, "Equipment");
            pick.item = lantern;
            pick.count = 1;
            EditorUtility.SetDirty(pick);
            lanterns++;
        }

        if (pop != null)
        {
            Undo.RecordObject(pop, "Equipment");
            pop.knightLanternPrefab = lanternPrefab;
            EditorUtility.SetDirty(pop);
        }
        AssetDatabase.SaveAssets();
        Debug.Log($"[Equipment] Items dagger and lantern. Lanterns to pick up in the scene: {lanterns}, daggers: {daggers}. Knight lantern {(pop != null && lanternPrefab != null ? "OK" : "MISSING")}.");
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

    /// <summary>Фонарь ~0.3 м: ручка в начале координат, корпус висит ниже, внутри — тёплый свет.</summary>
    static GameObject BuildLanternPrefab()
    {
        var model = AssetDatabase.LoadAssetAtPath<GameObject>(LanternModel);
        if (model == null) { Debug.LogWarning("[Equipment] No model " + LanternModel); return null; }
        var root = new GameObject("Lantern Held");
        var m = (GameObject)PrefabUtility.InstantiatePrefab(model);
        PrefabUtility.UnpackPrefabInstance(m, PrefabUnpackMode.Completely, InteractionMode.AutomatedAction);
        m.name = "Model";
        m.transform.SetParent(root.transform, false);
        Bounds b = Bounds(m);
        float size = Mathf.Max(b.size.x, b.size.y, b.size.z);
        float k = size > 1e-4f ? 0.3f / size : 1f;
        m.transform.localScale *= k;
        b = Bounds(m);
        m.transform.localPosition -= new Vector3(b.center.x, b.max.y, b.center.z);
        foreach (var c in m.GetComponentsInChildren<Collider>()) Object.DestroyImmediate(c);
        // Текстура фонаря (материал Lantern_Texture: цвет + светящееся стекло)
        var mat = AssetDatabase.LoadAssetAtPath<Material>(LanternMaterial);
        if (mat == null) Debug.LogWarning("[Equipment] No material " + LanternMaterial);
        foreach (var r in m.GetComponentsInChildren<Renderer>())
        {
            r.shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.Off;
            if (mat != null)
            {
                var mats = new Material[Mathf.Max(1, r.sharedMaterials.Length)];
                for (int i = 0; i < mats.Length; i++) mats[i] = mat;
                r.sharedMaterials = mats;
            }
        }

        var lightGo = new GameObject("Flame");
        lightGo.transform.SetParent(root.transform, false);
        lightGo.transform.localPosition = new Vector3(0f, -b.size.y * 0.55f, 0f);
        var l = lightGo.AddComponent<Light>();
        l.type = LightType.Point;
        l.color = new Color(1f, 0.66f, 0.32f);
        l.intensity = 2.2f;
        l.range = 9f;
        l.shadows = LightShadows.None;

        string path = PrefabDir + "/Lantern Held.prefab";
        var prefab = PrefabUtility.SaveAsPrefabAsset(root, path);
        Object.DestroyImmediate(root);
        return prefab;
    }

    static Bounds Bounds(GameObject go)
    {
        var rs = go.GetComponentsInChildren<Renderer>();
        if (rs.Length == 0) return new Bounds(go.transform.position, Vector3.zero);
        Bounds b = rs[0].bounds;
        foreach (var r in rs) b.Encapsulate(r.bounds);
        return b;
    }
}
