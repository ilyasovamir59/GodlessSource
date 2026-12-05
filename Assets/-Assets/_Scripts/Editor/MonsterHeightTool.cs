using UnityEditor;
using UnityEngine;

/// <summary>
/// Рост монстров (префабы Monster_DeadSoldier и Monster_SkeletonWarrior): масштаб корня префаба,
/// модели (FBX) не меняются. Были 1.2–1.3 м (карлики), 1.75 оказалось выше героя; теперь чуть ниже его глаз (1.65).
/// Вызывается из Setup Living World (после пересохранения префабов из сцены) или Tools ▸ World ▸ Monster Height.
/// </summary>
public static class MonsterHeightTool
{
    const string PrefabDir = "Assets/-Assets/Prefabs/NPC";
    public static readonly (string name, float height)[] Targets =
    {
        ("Monster_DeadSoldier", 1.6f),
        ("Monster_SkeletonWarrior", 1.56f),
    };

    [MenuItem("Tools/World/Monster Height")]
    static void Menu()
    {
        if (EditorApplication.isPlayingOrWillChangePlaymode) { Debug.LogError("[World] Exit Play Mode."); return; }
        Apply();
    }

    public static void Apply()
    {
        foreach (var (name, target) in Targets)
        {
            string path = $"{PrefabDir}/{name}.prefab";
            if (AssetDatabase.LoadAssetAtPath<GameObject>(path) == null) { Debug.LogWarning("[World] " + path + " not found."); continue; }
            var root = PrefabUtility.LoadPrefabContents(path);
            root.transform.position = Vector3.zero;
            float h = LivingWorldSetupTool.HeadHeight(root.transform, root.transform);
            if (h > 0.3f && Mathf.Abs(h - target) > 0.02f)
            {
                float k = target / h;
                root.transform.localScale *= k;   // вместе с коллайдером; дальность удара — за ростом
                var e = root.GetComponent<SimpleMeleeEnemy>();
                if (e != null) e.attackRange *= Mathf.Sqrt(k);   // руки длиннее, но не вдвое
                PrefabUtility.SaveAsPrefabAsset(root, path);
                Debug.Log($"[World] {name}: height {h:F2} -> {target:F2} (scale x{k:F2}, attack range {(e != null ? e.attackRange : 0f):F2}).");
            }
            else Debug.Log($"[World] {name}: height {h:F2}, already right.");
            PrefabUtility.UnloadPrefabContents(root);
        }
        AssetDatabase.SaveAssets();
    }
}
