using System.Linq;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;

/// <summary>
/// Жительница: модель Character_Female_01 (mixamo-риг → Humanoid), те же анимации, что у жителей-мужчин,
/// три текстуры на выбор. Слабее мужчин (меньше здоровья, чаще убегает), почти не выходит за границы своей деревни;
/// в городе (большом королевстве) нередко ходит рядом со своим мужчиной.
/// Вызывается из Setup Living World, либо отдельно: Tools ▸ World ▸ Setup Women.
/// </summary>
public static class FemaleVillagerSetupTool
{
    const string ModelPath = "Assets/-Assets/-Models/NPC/Character_Female_01.fbx";
    const string MaterialDir = "Assets/-Assets/-Models/NPC/Materials";
    const string PrefabPath = "Assets/-Assets/Prefabs/NPC/VillagerWoman.prefab";
    const string ControllerPath = "Assets/-Assets/Animation/NPC/Villager.controller";
    const float Height = 1.55f;

    [MenuItem("Tools/World/Setup Women")]
    static void Menu()
    {
        if (EditorApplication.isPlayingOrWillChangePlaymode) { Debug.LogError("[World] Exit Play Mode."); return; }
        var pop = Object.FindFirstObjectByType<WorldPopulation>();
        if (pop == null) { Debug.LogError("[World] No WorldPopulation in the scene: run Setup Living World."); return; }
        Apply(pop);
        var scene = EditorSceneManager.GetActiveScene();
        EditorSceneManager.MarkSceneDirty(scene);
        EditorSceneManager.SaveScene(scene);
    }

    /// <summary>Мужские материалы — все в папке, кроме женских (у моделей разная развёртка).</summary>
    public static bool IsFemaleMaterial(string path) => System.IO.Path.GetFileName(path).StartsWith("Character_Female");

    public static void Apply(WorldPopulation pop)
    {
        var prefab = BuildPrefab();
        Undo.RecordObject(pop, "Women");
        pop.femalePrefab = prefab;
        pop.femaleMaterials = AssetDatabase.FindAssets("t:Material", new[] { MaterialDir })
            .Select(AssetDatabase.GUIDToAssetPath).Where(IsFemaleMaterial).OrderBy(p => p)
            .Select(AssetDatabase.LoadAssetAtPath<Material>).Where(m => m != null).ToArray();
        // У мужчин не должно оказаться женских текстур
        pop.villagerMaterials = (pop.villagerMaterials ?? new Material[0])
            .Where(m => m != null && !IsFemaleMaterial(AssetDatabase.GetAssetPath(m))).ToArray();
        EditorUtility.SetDirty(pop);
        Debug.Log($"[World] Women: prefab {(prefab ? "OK" : "MISSING")}, looks {pop.femaleMaterials.Length}, share {pop.femaleShare:0.##}, with their men in towns {pop.escortChance:0.##}. Men looks {pop.villagerMaterials.Length}.");
    }

    static GameObject BuildPrefab()
    {
        var imp = (ModelImporter)AssetImporter.GetAtPath(ModelPath);
        if (imp == null) { Debug.LogError("[World] " + ModelPath + " not found."); return null; }
        if (imp.animationType != ModelImporterAnimationType.Human || imp.avatarSetup != ModelImporterAvatarSetup.CreateFromThisModel)
        {
            imp.animationType = ModelImporterAnimationType.Human;
            imp.avatarSetup = ModelImporterAvatarSetup.CreateFromThisModel;
            imp.SaveAndReimport();
        }
        var avatar = AssetDatabase.LoadAllAssetsAtPath(ModelPath).OfType<Avatar>().FirstOrDefault();
        if (avatar == null || !avatar.isValid || !avatar.isHuman)
            Debug.LogError("[World] Character_Female_01: Humanoid avatar is not valid — she will not animate.");
        var ctrl = AssetDatabase.LoadAssetAtPath<RuntimeAnimatorController>(ControllerPath);
        if (ctrl == null) Debug.LogWarning("[World] Villager.controller not found: run Setup Living World first.");

        var src = AssetDatabase.LoadAssetAtPath<GameObject>(ModelPath);
        var model = (GameObject)PrefabUtility.InstantiatePrefab(src);
        model.transform.position = new Vector3(0f, 1000f, 0f);
        var root = LivingWorldSetupTool.WrapModel(model, "NPC_VillagerWoman");
        LivingWorldSetupTool.FitHeight(model, root, Height);

        var cc = LivingWorldSetupTool.Get<CharacterController>(root.gameObject);
        cc.height = Height; cc.radius = 0.27f; cc.center = new Vector3(0f, Height * 0.5f + cc.skinWidth, 0f); cc.stepOffset = 0.35f; cc.slopeLimit = 50f;
        var health = LivingWorldSetupTool.Get<Health>(root.gameObject);
        health.team = Team.Neutral; health.maxHealth = 12f; health.grantsEmber = false; health.emberOnKill = 0;
        LivingWorldSetupTool.Get<Actor>(root.gameObject).faction = Faction.Villager;
        LivingWorldSetupTool.Get<VillagerAudio>(root.gameObject);
        var v = LivingWorldSetupTool.Get<Villager>(root.gameObject);
        v.female = true;
        v.leaveHomeChance = 0.12f;          // чаще всего за границы деревни не выходит
        v.fleeChance = 0.8f;                // слабее: чаще убегает
        v.fleeChanceArmed = 1f;
        v.threatRange = 15f;
        v.fearRange = 9f;
        v.walkSpeed = 1.15f;
        v.runSpeed = 3.3f;
        v.activityWeights = new[] { 0.26f, 0.26f, 0.2f, 0.08f, 0.02f, 0.18f };   // бродит, рынок, разговоры, путь, сбор, в дом
        v.animWalkSpeed = 1.3f;
        v.animRunSpeed = 3.4f;

        var animator = LivingWorldSetupTool.Get<Animator>(model);
        if (avatar != null) animator.avatar = avatar;
        animator.runtimeAnimatorController = ctrl;
        animator.applyRootMotion = false;
        v.animator = animator;

        var mat = AssetDatabase.LoadAssetAtPath<Material>(MaterialDir + "/Character_Female_01.mat");
        if (mat != null)
            foreach (var r in model.GetComponentsInChildren<Renderer>())
                r.sharedMaterials = Enumerable.Repeat(mat, r.sharedMaterials.Length).ToArray();

        System.IO.Directory.CreateDirectory(System.IO.Path.GetDirectoryName(PrefabPath));
        var prefab = PrefabUtility.SaveAsPrefabAsset(root.gameObject, PrefabPath);
        Object.DestroyImmediate(root.gameObject);
        Debug.Log($"[World] Woman villager prefab saved: avatar {(avatar != null && avatar.isHuman ? "humanoid OK" : "INVALID")}, controller {(ctrl ? "OK" : "-")}.");
        return prefab;
    }
}
