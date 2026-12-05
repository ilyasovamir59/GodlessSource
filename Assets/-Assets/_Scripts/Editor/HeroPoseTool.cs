using System.Linq;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;

/// <summary>
/// Снять текущую позу героя у ручья со сцены и сделать её конечной позой катсцены.
/// Поставь модель «Hero (cutscene actor)» как нужно (кости и место) и запусти Tools ▸ Story ▸ Capture Hero Kneel Pose.
/// Поза сохраняется в ассет и переживает Rebuild Act I.
/// </summary>
public static class HeroPoseTool
{
    public const string KneelPath = "Assets/-Assets/Story/HeroKneelPose.asset";
    const string ActorName = "Hero (cutscene actor)";

    [MenuItem("Tools/Story/Capture Hero Kneel Pose")]
    static void Capture()
    {
        if (EditorApplication.isPlayingOrWillChangePlaymode) { Debug.LogError("[Story] Exit Play Mode first."); return; }
        CaptureFromScene(true);
    }

    /// <summary>Снять позу «Hero (cutscene actor)» со сцены в ассет; updateActor — заодно сделать её целью катсцены и сохранить сцену.</summary>
    public static bool CaptureFromScene(bool updateActor)
    {
        var actor = Object.FindObjectsByType<CutsceneActor>(FindObjectsInactive.Include, FindObjectsSortMode.None).FirstOrDefault(a => a.name == ActorName);
        if (actor == null || actor.poseBones == null || actor.poseBones.Length == 0)
        {
            if (updateActor) Debug.LogError($"[Story] «{ActorName}» with baked bones is not in the scene.");
            return false;
        }
        var parent = actor.transform.parent;

        var data = AssetDatabase.LoadAssetAtPath<HeroPoseData>(KneelPath);
        if (data == null)
        {
            data = ScriptableObject.CreateInstance<HeroPoseData>();
            System.IO.Directory.CreateDirectory(System.IO.Path.GetDirectoryName(KneelPath));
            AssetDatabase.CreateAsset(data, KneelPath);
        }
        var bones = actor.poseBones.Where(t => t != null).ToArray();
        float maxDiff = 0f;
        for (int i = 0; i < actor.poseBones.Length && i < actor.poseRotations.Length; i++)
            if (actor.poseBones[i] != null) maxDiff = Mathf.Max(maxDiff, Quaternion.Angle(actor.poseBones[i].localRotation, actor.poseRotations[i]));

        data.boneNames = bones.Select(t => t.name).ToArray();
        data.rotations = bones.Select(t => t.localRotation).ToArray();
        data.positions = bones.Select(t => t.localPosition).ToArray();
        data.rootLocalPosition = parent != null ? parent.InverseTransformPoint(actor.transform.position) : actor.transform.position;
        data.rootLocalRotation = parent != null ? Quaternion.Inverse(parent.rotation) * actor.transform.rotation : actor.transform.rotation;
        EditorUtility.SetDirty(data);
        AssetDatabase.SaveAssets();
        if (!updateActor) { Debug.Log($"[Story] Hero kneel pose taken from the scene ({bones.Length} bones)."); return true; }

        // И сразу — в сам актёр, без пересборки
        Undo.RecordObject(actor, "Capture hero pose");
        actor.posePositions = actor.poseBones.Select(t => t != null ? t.localPosition : Vector3.zero).ToArray();
        actor.poseRotations = actor.poseBones.Select(t => t != null ? t.localRotation : Quaternion.identity).ToArray();
        actor.posePosition = actor.transform.position;
        actor.poseRotation = actor.transform.rotation;
        EditorUtility.SetDirty(actor);
        EditorSceneManager.MarkSceneDirty(actor.gameObject.scene);
        EditorSceneManager.SaveScene(actor.gameObject.scene);
        Debug.Log($"[Story] Hero kneel pose captured: {bones.Length} bones, differs from the old one by up to {maxDiff:0}°. Saved to {KneelPath}.");
        return true;
    }

    /// <summary>Поставить сохранённую позу на модель (для сборщика). false — позы нет.</summary>
    public static bool ApplyKneel(CutsceneActor actor)
    {
        var data = AssetDatabase.LoadAssetAtPath<HeroPoseData>(KneelPath);
        if (data == null || actor == null || data.boneNames.Length == 0) return false;
        var byName = actor.GetComponentsInChildren<Transform>(true).GroupBy(t => t.name).ToDictionary(g => g.Key, g => g.First());
        int n = 0;
        for (int i = 0; i < data.boneNames.Length; i++)
        {
            if (!byName.TryGetValue(data.boneNames[i], out var t)) continue;
            t.localRotation = data.rotations[i];
            if (i < data.positions.Length) t.localPosition = data.positions[i];
            n++;
        }
        var parent = actor.transform.parent;
        actor.transform.SetPositionAndRotation(parent != null ? parent.TransformPoint(data.rootLocalPosition) : data.rootLocalPosition,
                                               parent != null ? parent.rotation * data.rootLocalRotation : data.rootLocalRotation);
        Debug.Log($"[Story] Saved hero kneel pose applied ({n} of {data.boneNames.Length} bones).");
        return n > 0;
    }
}
