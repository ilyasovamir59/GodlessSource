using System.Linq;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;

/// <summary>
/// Tools ▸ Combat ▸ Setup Doors, Chests And Dagger
///   • двери маленьких домиков (группа «houses», объекты «door*») — компонент Door (E — открыть/закрыть);
///   • сундуки «Chest*» с крышкой «ChestLid» — компонент Chest (E — открыть) + коллайдер;
///   • кинжал «Dagger» кладётся плашмя на землю под собой.
/// Вызывается также из Tools ▸ Combat ▸ Setup Combat.
/// </summary>
public static class WorldInteractionSetupTool
{
    const string DoorOpenSound = "Assets/-Assets/-Sounds/doorsounds/mixkit-door-196.wav";
    const string DoorCloseSound = "Assets/-Assets/-Sounds/doorsounds/mixkit-door-204.wav";

    [MenuItem("Tools/Combat/Setup Doors, Chests And Dagger")]
    static void Menu()
    {
        if (EditorApplication.isPlayingOrWillChangePlaymode) { Debug.LogError("[WorldSetup] Exit Play Mode."); return; }
        SetupAll();
        var scene = EditorSceneManager.GetActiveScene();
        EditorSceneManager.MarkSceneDirty(scene);
        EditorSceneManager.SaveScene(scene);
    }

    public static void SetupAll()
    {
        int doors = SetupDoors();
        int chests = SetupChests();
        bool dagger = PlaceDaggerOnGround();
        Debug.Log($"[WorldSetup] Doors: {doors}, chests: {chests}, dagger on the ground: {(dagger ? "yes" : "no")}.");
    }

    static int SetupDoors()
    {
        var open = AssetDatabase.LoadAssetAtPath<AudioClip>(DoorOpenSound);
        var close = AssetDatabase.LoadAssetAtPath<AudioClip>(DoorCloseSound);
        int count = 0;
        foreach (var houses in AllTransforms().Where(t => t.name.ToLower() == "houses"))
        {
            foreach (var t in houses.GetComponentsInChildren<Transform>(true))
            {
                if (!t.name.ToLower().StartsWith("door")) continue;
                if (t.GetComponent<MeshFilter>() == null) continue;
                var door = t.GetComponent<Door>();
                if (door == null) door = Undo.AddComponent<Door>(t.gameObject);
                Undo.RecordObject(door, "Setup Doors");
                door.openSound = open;
                door.closeSound = close;
                if (t.GetComponent<Collider>() == null)
                    Undo.AddComponent<MeshCollider>(t.gameObject);
                // Дверь двигается — не должна считаться статикой (батчинг/навигация)
                GameObjectUtility.SetStaticEditorFlags(t.gameObject, 0);
                count++;
            }
        }
        return count;
    }

    static int SetupChests()
    {
        var sound = AssetDatabase.LoadAssetAtPath<AudioClip>(DoorCloseSound);
        int count = 0;
        foreach (var root in AllTransforms().Where(t => t.name.StartsWith("Chest") && t.name != "ChestLid"))
        {
            var lid = root.GetComponentsInChildren<Transform>(true).FirstOrDefault(c => c.name == "ChestLid");
            if (lid == null) continue;
            var chest = root.GetComponent<Chest>();
            if (chest == null) chest = Undo.AddComponent<Chest>(root.gameObject);
            Undo.RecordObject(chest, "Setup Chests");
            chest.lid = lid;
            chest.openSound = sound;
            GameObjectUtility.SetStaticEditorFlags(lid.gameObject, 0);

            if (root.GetComponent<BoxCollider>() == null)
            {
                var box = Undo.AddComponent<BoxCollider>(root.gameObject);
                FitBox(box, root);
            }
            count++;
        }
        return count;
    }

    static void FitBox(BoxCollider box, Transform root)
    {
        var rends = root.GetComponentsInChildren<Renderer>();
        if (rends.Length == 0) return;
        bool first = true;
        Bounds local = default;
        foreach (var r in rends)
        {
            var b = r.bounds;
            for (int i = 0; i < 8; i++)
            {
                var corner = new Vector3(i % 2 == 0 ? b.min.x : b.max.x, (i / 2) % 2 == 0 ? b.min.y : b.max.y, i / 4 == 0 ? b.min.z : b.max.z);
                var p = root.InverseTransformPoint(corner);
                if (first) { local = new Bounds(p, Vector3.zero); first = false; }
                else local.Encapsulate(p);
            }
        }
        box.center = local.center;
        box.size = local.size;
    }

    /// <summary>Кладёт кинжал плашмя: длинная ось — горизонтально, самая тонкая — вверх, низ на земле.</summary>
    static bool PlaceDaggerOnGround()
    {
        var dagger = AllTransforms().FirstOrDefault(t => t.name == "Dagger");
        if (dagger == null) return false;
        var mf = dagger.GetComponentInChildren<MeshFilter>();
        if (mf == null || mf.sharedMesh == null) return false;

        Undo.RecordObject(dagger, "Place Dagger");
        Vector3 size = mf.sharedMesh.bounds.size;
        int longest = size.x >= size.y && size.x >= size.z ? 0 : size.y >= size.z ? 1 : 2;
        int thinnest = size.x <= size.y && size.x <= size.z ? 0 : size.y <= size.z ? 1 : 2;
        if (thinnest == longest) thinnest = (longest + 1) % 3;
        Vector3 curLong = mf.transform.TransformDirection(Axis(longest)).normalized;
        Vector3 curThin = mf.transform.TransformDirection(Axis(thinnest)).normalized;

        Vector3 targetLong = Vector3.ProjectOnPlane(curLong, Vector3.up);
        if (targetLong.sqrMagnitude < 1e-4f) targetLong = Vector3.ProjectOnPlane(dagger.forward, Vector3.up);
        if (targetLong.sqrMagnitude < 1e-4f) targetLong = Vector3.forward;
        targetLong.Normalize();
        Vector3 targetThin = Vector3.Dot(curThin, Vector3.up) >= 0f ? Vector3.up : Vector3.down;
        Quaternion delta = Quaternion.LookRotation(targetLong, targetThin) * Quaternion.Inverse(Quaternion.LookRotation(curLong, curThin));
        dagger.rotation = delta * dagger.rotation;

        var rend = dagger.GetComponentInChildren<Renderer>();
        Bounds b = rend.bounds;
        var hits = Physics.RaycastAll(b.center + Vector3.up * 2f, Vector3.down, 10f, ~0, QueryTriggerInteraction.Ignore)
            .Where(h => !h.collider.transform.IsChildOf(dagger))
            .OrderBy(h => h.distance).ToArray();
        if (hits.Length == 0) return false;
        float groundY = hits[0].point.y;
        dagger.position += Vector3.up * (groundY + 0.004f - b.min.y);
        return true;
    }

    static Vector3 Axis(int i) => i == 0 ? Vector3.right : i == 1 ? Vector3.up : Vector3.forward;

    static Transform[] AllTransforms() =>
        Object.FindObjectsByType<Transform>(FindObjectsInactive.Include, FindObjectsSortMode.None);
}
