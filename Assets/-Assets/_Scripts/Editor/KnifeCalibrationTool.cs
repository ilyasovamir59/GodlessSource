using System.Collections.Generic;
using System.Linq;
using System.Text;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;

/// <summary>
/// Tools ▸ Combat ▸ Calibrate Knife Grip
/// Ставит кинжал в кулак по костям пальцев в позе knife_idle:
///   • ось рукояти — через центры согнутых пальцев (мизинец → указательный),
///   • лезвие выходит со стороны большого пальца, кромка смотрит вперёд (к костяшкам),
///   • центр рукояти — в центре «кольца» из суставов пальцев.
/// Результат пишется в MeleeWeapon (gripPosition / gripBladeAxis / gripEdgeAxis) у объекта Dagger.
///
/// Заодно меряет, насколько близко к камере подходят рукава в ударах (Temp/knife_calibration.txt).
/// </summary>
public static class KnifeCalibrationTool
{
    const string ClipDir = "Assets/-Assets/Animation/Arms/";
    static readonly string[] Fingers = { "f_index", "f_middle", "f_ring", "f_pinky" };

    [MenuItem("Tools/Combat/Calibrate Knife Grip")]
    public static void Calibrate() => Run(true);

    public static void Run(bool interactive)
    {
        var arms = Object.FindFirstObjectByType<PlayerArms>(FindObjectsInactive.Include);
        var weapon = Object.FindFirstObjectByType<MeleeWeapon>(FindObjectsInactive.Include);
        var idle = AssetDatabase.LoadAssetAtPath<AnimationClip>(ClipDir + "KnifeIdle.anim");
        if (arms == null || arms.armsRoot == null || weapon == null || idle == null)
        {
            Debug.LogError("[KnifeCalibration] Needs PlayerArms, MeleeWeapon (Dagger) and the KnifeIdle clip, run Setup Player and Setup Combat first.");
            return;
        }

        var sb = new StringBuilder();
        var clone = MakeClone(arms, Vector3.zero, Vector3.zero);
        idle.SampleAnimation(clone, idle.length * 0.5f);
        var bones = clone.GetComponentsInChildren<Transform>().ToDictionary(t => t.name, t => t);
        if (!bones.TryGetValue("hand.R", out var hand)) { Object.DestroyImmediate(clone); Debug.LogError("[KnifeCalibration] No hand.R bone"); return; }

        var fingerCenters = new List<Vector3>();
        var knuckles = new List<Vector3>();
        var middles = new List<Vector3>();
        foreach (var f in Fingers)
        {
            var pts = new List<Vector3>();
            for (int i = 1; i <= 3; i++)
                if (bones.TryGetValue($"{f}.0{i}.R", out var b)) pts.Add(b.position);
            if (pts.Count == 0) continue;
            fingerCenters.Add(Avg(pts));
            knuckles.Add(pts[0]);
            if (pts.Count > 1) middles.Add(pts[1]);
        }
        if (fingerCenters.Count < 2) { Object.DestroyImmediate(clone); Debug.LogError("[KnifeCalibration] Finger bones f_*.0x.R not found"); return; }

        Vector3 center = Avg(fingerCenters);
        Vector3 blade = (fingerCenters[0] - fingerCenters[fingerCenters.Count - 1]).normalized; // мизинец → указательный
        Vector3 edge = Avg(middles) - Avg(knuckles);                                          // к средним фалангам = вперёд
        edge = Vector3.ProjectOnPlane(edge, blade).normalized;
        // Рукоять сидит чуть глубже в кулаке, гарда — у указательного пальца
        Vector3 gripWorld = center + blade * 0.012f;

        Undo.RecordObject(weapon, "Calibrate Knife Grip");
        weapon.gripPosition = hand.InverseTransformDirection(gripWorld - hand.position);
        weapon.gripBladeAxis = hand.InverseTransformDirection(blade);
        weapon.gripEdgeAxis = hand.InverseTransformDirection(edge);
        weapon.gripEuler = Vector3.zero;
        EditorUtility.SetDirty(weapon);
        sb.AppendLine($"grip pos {weapon.gripPosition:F4} blade {weapon.gripBladeAxis:F3} edge {weapon.gripEdgeAxis:F3}");
        Object.DestroyImmediate(clone);

        // --- Рукава у камеры ---
        var cam = arms.controller.playerCamera;
        {
            var c = MakeClone(arms, arms.armedPositionOffset, arms.armedRotationOffset);
            idle.SampleAnimation(c, 0f);
            foreach (var smr in c.GetComponentsInChildren<SkinnedMeshRenderer>(true))
            {
                smr.BakeMesh(baked, false);
                Vector3 mn = Vector3.one * 99, mx = -mn;
                foreach (var v in baked.vertices)
                {
                    var p = cam.transform.InverseTransformPoint(smr.transform.position + smr.transform.rotation * v);
                    mn = Vector3.Min(mn, p); mx = Vector3.Max(mx, p);
                }
                sb.AppendLine($"  smr {smr.name} verts {baked.vertexCount} camspace min {mn:F3} max {mx:F3} active {smr.gameObject.activeInHierarchy}");
            }
            var hb = c.GetComponentsInChildren<Transform>().FirstOrDefault(t => t.name == "hand.R");
            if (hb) sb.AppendLine($"  hand.R cam {cam.transform.InverseTransformPoint(hb.position):F3}");
            Object.DestroyImmediate(c);
        }
        sb.AppendLine("Arm vertices close to the camera (z < 0.12 m, on screen), worst clip frame:");
        var offsets = new[] { Vector3.zero, new Vector3(0, -0.03f, 0.04f), new Vector3(0, -0.05f, 0.08f), new Vector3(0, -0.06f, 0.12f), new Vector3(0.03f, -0.06f, 0.12f), new Vector3(0, -0.08f, 0.16f) };
        foreach (var name in new[] { "KnifeIdle", "KnifeDraw", "KnifeHit1", "KnifeHit2" })
        {
            var clip = AssetDatabase.LoadAssetAtPath<AnimationClip>(ClipDir + name + ".anim");
            if (clip == null) continue;
            sb.Append($"{name,-10}");
            foreach (var extra in offsets)
            {
                int worst = 0; float minZ = 9f; float worstT = 0f;
                for (int k = 0; k <= 20; k++)
                {
                    var c = MakeClone(arms, arms.armedPositionOffset + extra, arms.armedRotationOffset);
                    float t = clip.length * k / 20f;
                    clip.SampleAnimation(c, t);
                    int n = CountNear(c, cam, out float mz);
                    if (n > worst) { worst = n; worstT = k / 20f; }
                    minZ = Mathf.Min(minZ, mz);
                    Object.DestroyImmediate(c);
                }
                sb.Append($" | +{extra:F2}: {worst,4} (t{worstT:F2}, minZ {minZ:F3})");
            }
            sb.AppendLine();
        }
        System.IO.File.WriteAllText("Temp/knife_calibration.txt", sb.ToString());
        EditorSceneManager.MarkSceneDirty(weapon.gameObject.scene);
        if (interactive) EditorSceneManager.SaveScene(weapon.gameObject.scene);
        Debug.Log("[KnifeCalibration] Dagger grip calibrated from the fingers. " + sb.ToString().Split('\n')[0]);
    }

    static GameObject MakeClone(PlayerArms arms, Vector3 posOffset, Vector3 rotOffset)
    {
        var src = arms.armsRoot;
        var clone = Object.Instantiate(src.gameObject, src.parent);
        clone.hideFlags = HideFlags.HideAndDontSave;
        var anim = clone.GetComponent<Animator>();
        if (anim != null) Object.DestroyImmediate(anim);
        // Та же формула, что в PlayerArms.ApplySway (без sway)
        var q = Quaternion.Euler(rotOffset);
        clone.transform.localPosition = q * src.localPosition + posOffset;
        clone.transform.localRotation = q * src.localRotation;
        clone.transform.localScale = src.localScale;
        return clone;
    }

    static readonly Mesh baked = new Mesh();

    static int CountNear(GameObject arms, Camera cam, out float minZ)
    {
        minZ = 9f;
        int n = 0;
        float tanV = Mathf.Tan(cam.fieldOfView * 0.5f * Mathf.Deg2Rad) * 1.05f;
        float tanH = tanV * (16f / 9f);
        foreach (var smr in arms.GetComponentsInChildren<SkinnedMeshRenderer>())
        {
            smr.BakeMesh(baked, false);
            Vector3 tp = smr.transform.position; Quaternion tq = smr.transform.rotation;
            foreach (var v in baked.vertices)
            {
                Vector3 w = tp + tq * v;
                Vector3 c = cam.transform.InverseTransformPoint(w);
                if (c.z <= cam.nearClipPlane) continue;
                if (Mathf.Abs(c.x) > c.z * tanH || Mathf.Abs(c.y) > c.z * tanV) continue;
                minZ = Mathf.Min(minZ, c.z);
                if (c.z < 0.12f) n++;
            }
        }
        return n;
    }

    static Vector3 Avg(List<Vector3> pts)
    {
        Vector3 s = Vector3.zero;
        foreach (var p in pts) s += p;
        return s / Mathf.Max(1, pts.Count);
    }
}
