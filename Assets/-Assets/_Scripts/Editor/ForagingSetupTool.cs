using System.Collections.Generic;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;

/// <summary>
/// Tools ▸ World ▸ Setup Foraging:
///   • создаёт/обновляет ассеты предметов (плоды, травы) в Assets/-Assets/Items;
///   • редко (не ближе spacing друг к другу, не больше maxSpots) вешает точки сбора на деревья и кусты сцены
///     (объекты с tree/bush/shrub в имени и деревья террейна); дальние ряды деревьев пропускаются;
///   • убирает тренировочного манекена (CombatSandbox);
///   • добавляет игроку PlayerInventory и PlayerStamina.
/// Повторный запуск пересоздаёт точки (раскладка детерминирована).
/// </summary>
public static class ForagingSetupTool
{
    const string ItemDir = "Assets/-Assets/Items";
    const float Spacing = 32f;
    const int MaxSpots = 26;

    struct Plant { public Vector3 basePos; public float height, width; public bool bush; public string name; }

    [MenuItem("Tools/World/Setup Foraging")]
    public static void SetupAll()
    {
        var items = CreateItems();
        RemoveDummy();
        SetupPlayer();
        int n = PlaceSpots(items);
        AssetDatabase.SaveAssets();
        var scene = EditorSceneManager.GetActiveScene();
        EditorSceneManager.MarkSceneDirty(scene);
        EditorSceneManager.SaveScene(scene);
        Debug.Log($"[Foraging] {n} forage spots placed, {items.Count} items in {ItemDir}. Training dummy removed. Scene saved.");
    }

    // ---------------- Предметы ----------------
    static Dictionary<string, ItemDefinition> CreateItems()
    {
        if (!AssetDatabase.IsValidFolder(ItemDir)) AssetDatabase.CreateFolder("Assets/-Assets", "Items");
        var d = new Dictionary<string, ItemDefinition>();
        d["wild_apples"] = Item("wild_apples", "Wild Apples", ItemCategory.Food,
            "Small sour apples from a wild tree. Hard as stone, but they still fill the belly.",
            new Color(0.62f, 0.2f, 0.12f), 2, heal: 4f, stamina: 20f);
        d["hawthorn"] = Item("hawthorn", "Hawthorn Berries", ItemCategory.Food,
            "Dark red berries. Old women say they keep the heart beating in hard times.",
            new Color(0.55f, 0.06f, 0.08f), 3, heal: 6f, stamina: 5f);
        d["sloes"] = Item("sloes", "Blackthorn Sloes", ItemCategory.Food,
            "Bitter blue berries from a thorny bush. Only the hungry eat them raw.",
            new Color(0.25f, 0.22f, 0.42f), 2, heal: 3f, stamina: 12f);
        d["pale_mushrooms"] = Item("pale_mushrooms", "Pale Mushrooms", ItemCategory.Herb,
            "They grow where the dead lie shallow. Do not eat them. Healers pay well.",
            new Color(0.86f, 0.83f, 0.72f), 5);
        d["grave_moss"] = Item("grave_moss", "Grave Moss", ItemCategory.Herb,
            "Grey moss from old roots. Alchemists grind it for salves against rot.",
            new Color(0.4f, 0.48f, 0.35f), 4);
        return d;
    }

    static ItemDefinition Item(string id, string name, ItemCategory cat, string desc, Color color, int price, float heal = 0f, float stamina = 0f)
    {
        string path = $"{ItemDir}/{id}.asset";
        var it = AssetDatabase.LoadAssetAtPath<ItemDefinition>(path);
        if (it == null) { it = ScriptableObject.CreateInstance<ItemDefinition>(); AssetDatabase.CreateAsset(it, path); }
        it.id = id; it.displayName = name; it.category = cat; it.description = desc; it.color = color;
        it.sellPrice = price; it.healAmount = heal; it.staminaAmount = stamina; it.maxStack = 20;
        EditorUtility.SetDirty(it);
        return it;
    }

    // ---------------- Манекен и игрок ----------------
    static void RemoveDummy()
    {
        foreach (var go in Object.FindObjectsByType<GameObject>(FindObjectsInactive.Include, FindObjectsSortMode.None))
            if (go != null && go.scene.IsValid() && go.transform.parent == null && go.name == "CombatSandbox")
                Undo.DestroyObjectImmediate(go);
        foreach (var dmy in Object.FindObjectsByType<TrainingDummy>(FindObjectsInactive.Include, FindObjectsSortMode.None))
            if (dmy != null) Undo.DestroyObjectImmediate(dmy.gameObject);
    }

    static void SetupPlayer()
    {
        var pc = Object.FindFirstObjectByType<PlayerCombat>();
        if (pc == null) return;
        if (pc.GetComponent<PlayerInventory>() == null) Undo.AddComponent<PlayerInventory>(pc.gameObject);
        if (pc.GetComponent<PlayerStamina>() == null) Undo.AddComponent<PlayerStamina>(pc.gameObject);
    }

    // ---------------- Точки сбора ----------------
    static int PlaceSpots(Dictionary<string, ItemDefinition> items)
    {
        var old = GameObject.Find("ForageSpots");
        if (old != null) Undo.DestroyObjectImmediate(old);
        var plants = FindPlants();
        if (plants.Count == 0) { Debug.LogWarning("[Foraging] No trees or bushes found in the scene."); return 0; }

        var root = new GameObject("ForageSpots");
        Undo.RegisterCreatedObjectUndo(root, "Setup Foraging");

        // Детерминированное перемешивание — повторный запуск даёт ту же раскладку
        var rng = new System.Random(1337);
        for (int i = plants.Count - 1; i > 0; i--) { int j = rng.Next(i + 1); var t = plants[i]; plants[i] = plants[j]; plants[j] = t; }

        int cap = Mathf.Clamp(plants.Count / 9, 4, MaxSpots);
        var chosen = new List<Vector3>();
        Vector3 safe = Object.FindFirstObjectByType<PlayerCombat>() is PlayerCombat pc ? pc.transform.position : Vector3.zero;
        int placed = 0;
        // Одно растение недалеко от места пробуждения — чтобы игрок сразу узнал о сборе
        foreach (var p in OrderWithStartFirst(plants, safe))
        {
            if (placed >= cap) break;
            bool tooClose = false;
            foreach (var c in chosen) if ((c - p.basePos).sqrMagnitude < Spacing * Spacing) { tooClose = true; break; }
            if (tooClose) continue;
            chosen.Add(p.basePos);
            CreateSpot(root.transform, p, items, rng);
            placed++;
        }
        return placed;
    }

    // Ближайшее к старту растение (в пределах 60 м) — первым, остальные в перемешанном порядке
    static IEnumerable<Plant> OrderWithStartFirst(List<Plant> plants, Vector3 start)
    {
        int best = -1; float bd = 60f * 60f;
        for (int i = 0; i < plants.Count; i++)
        {
            float d = (plants[i].basePos - start).sqrMagnitude;
            if (d < bd && d > 9f) { bd = d; best = i; }
        }
        if (best >= 0) yield return plants[best];
        for (int i = 0; i < plants.Count; i++) if (i != best) yield return plants[i];
    }

    static void CreateSpot(Transform root, Plant p, Dictionary<string, ItemDefinition> items, System.Random rng)
    {
        double r = rng.NextDouble();
        ItemDefinition item; float look, radius; Vector2Int amount;
        if (p.bush)
        {
            item = r < 0.6 ? items["hawthorn"] : items["sloes"];
            look = Mathf.Clamp(p.height * 0.55f, 0.4f, 1.4f);
            radius = Mathf.Clamp(p.width * 0.5f, 0.6f, 1.4f);
            amount = new Vector2Int(2, 4);
        }
        else if (r < 0.6)
        {
            item = items["wild_apples"];
            look = Mathf.Clamp(p.height * 0.3f, 1.4f, 2.2f);
            radius = 1.2f;
            amount = new Vector2Int(1, 3);
        }
        else
        {
            item = r < 0.82 ? items["pale_mushrooms"] : items["grave_moss"];
            look = 0.35f;   // у корней
            radius = 0.9f;
            amount = new Vector2Int(1, 2);
        }
        var go = new GameObject($"Forage_{item.displayName.Replace(" ", "")}");
        go.transform.SetParent(root, false);
        go.transform.position = p.basePos;
        var s = go.AddComponent<ForageSpot>();
        s.item = item;
        s.lookHeight = look;
        s.radius = radius;
        s.amount = amount;
        s.maxDistance = p.bush ? 2.8f : 3.2f;
    }

    static List<Plant> FindPlants()
    {
        var list = new List<Plant>();
        var seen = new HashSet<GameObject>();
        foreach (var r in Object.FindObjectsByType<Renderer>(FindObjectsSortMode.None))
        {
            if (r == null || !r.enabled || !r.gameObject.activeInHierarchy) continue;
            // Корень растения: внешний префаб, иначе ближайший предок с «деревом» в имени
            GameObject plant = PrefabUtility.GetOutermostPrefabInstanceRoot(r.gameObject);
            if (plant == null || !IsPlantName(plant.name))
            {
                plant = null;
                for (var t = r.transform; t != null; t = t.parent)
                    if (IsPlantName(t.name)) { plant = t.gameObject; break; }
            }
            if (plant == null || !seen.Add(plant)) continue;
            Bounds b = default; bool has = false;
            foreach (var rr in plant.GetComponentsInChildren<Renderer>())
            {
                if (!rr.enabled) continue;
                if (!has) { b = rr.bounds; has = true; } else b.Encapsulate(rr.bounds);
            }
            if (!has) continue;
            float w = Mathf.Max(b.size.x, b.size.z);
            if (b.size.y < 0.4f || w > 25f || b.size.y > 40f) continue; // контейнеры с целыми рощами и мусор
            string ln = plant.name.ToLowerInvariant();
            bool bush = ln.Contains("bush") || ln.Contains("shrub") || ln.Contains("berry") || b.size.y < 2.5f;
            Vector3 basePos = new Vector3(b.center.x, b.min.y, b.center.z);
            if (!bush) basePos = new Vector3(plant.transform.position.x, b.min.y, plant.transform.position.z); // ствол — у пивота
            list.Add(new Plant { basePos = basePos, height = b.size.y, width = w, bush = bush, name = plant.name });
        }

        // Деревья террейна
        foreach (var terrain in Terrain.activeTerrains)
        {
            var td = terrain.terrainData;
            if (td == null) continue;
            var protos = td.treePrototypes;
            foreach (var inst in td.treeInstances)
            {
                if (inst.prototypeIndex < 0 || inst.prototypeIndex >= protos.Length) continue;
                var prefab = protos[inst.prototypeIndex].prefab;
                string ln = prefab != null ? prefab.name.ToLowerInvariant() : "tree";
                if (ln.Contains("far") || ln.Contains("row")) continue;
                Vector3 pos = terrain.transform.position + Vector3.Scale(inst.position, td.size);
                float h = 6f * inst.heightScale;
                bool bush = ln.Contains("bush") || ln.Contains("shrub") || ln.Contains("berry");
                if (bush) h = 1.4f * inst.heightScale;
                list.Add(new Plant { basePos = pos, height = h, width = bush ? 1.6f : 4f, bush = bush, name = prefab != null ? prefab.name : "TerrainTree" });
            }
        }
        return list;
    }

    static bool IsPlantName(string n)
    {
        string l = n.ToLowerInvariant();
        if (l.Contains("far") || l.Contains("row") || l == "trees" || l.Contains("street")) return false;
        return l.Contains("tree") || l.Contains("bush") || l.Contains("shrub") || l.Contains("berry");
    }
}
