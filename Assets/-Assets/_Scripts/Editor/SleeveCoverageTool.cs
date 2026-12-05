using System.Collections.Generic;
using System.Linq;
using System.Text;
using UnityEditor;
using UnityEngine;

/// <summary>
/// Tools ▸ Combat ▸ Measure Sleeve Coverage
/// Растеризует рукава и перчатки рук (запечённые меши) в грубую сетку экрана для каждого кадра
/// клипов ножа и для набора смещений рук. Пишет в Temp/sleeve_coverage.txt:
/// максимальную долю экрана под рукавами и минимальную долю под кистями (чтобы руки не пропали совсем).
/// </summary>
public static class SleeveCoverageTool
{
    const string ClipDir = "Assets/-Assets/Animation/Arms/";
    const int GW = 64, GH = 36;

    [MenuItem("Tools/Combat/Measure Sleeve Coverage")]
    public static void Measure()
    {
        var arms = Object.FindFirstObjectByType<PlayerArms>(FindObjectsInactive.Include);
        if (arms == null || arms.armsRoot == null) { Debug.LogError("[SleeveCoverage] No PlayerArms"); return; }
        var cam = arms.controller.playerCamera;
        var clips = new[] { "KnifeIdle", "KnifeHit1", "KnifeHit2" }
            .Select(n => AssetDatabase.LoadAssetAtPath<AnimationClip>(ClipDir + n + ".anim")).Where(c => c != null).ToArray();

        var candidates = new List<(Vector3 pos, Vector3 rot)>();
        foreach (float y in new[] { 0f, -0.03f, -0.06f, -0.09f, -0.12f })
            foreach (float z in new[] { 0f, 0.05f, 0.10f, 0.15f })
                foreach (float pitch in new[] { 0f, 5f, 10f })
                    candidates.Add((new Vector3(0f, y, z), new Vector3(pitch, 0f, 0f)));

        var sb = new StringBuilder();
        sb.AppendLine($"Base: armedPos {arms.armedPositionOffset:F2} armedRot {arms.armedRotationOffset:F1}. Screen share, %: sleeves max / hands min per frame");
        foreach (var cand in candidates)
        {
            sb.Append($"+pos {cand.pos:F2} +pitch {cand.rot.x,4:F0}:");
            foreach (var clip in clips)
            {
                float maxS = 0f, minG = 100f;
                for (int k = 0; k <= 12; k++)
                {
                    var c = Clone(arms, arms.armedPositionOffset + cand.pos, arms.armedRotationOffset + cand.rot);
                    clip.SampleAnimation(c, clip.length * k / 12f);
                    // Как в игре: слой Knife (маска .R) поверх базовой позы rest для остальных костей
                    if (arms.restPoseClip != null)
                    {
                        var right = c.GetComponentsInChildren<Transform>().Where(t => t.name.Contains(".R")).ToArray();
                        var lp = right.Select(t => t.localPosition).ToArray();
                        var lr = right.Select(t => t.localRotation).ToArray();
                        var ls = right.Select(t => t.localScale).ToArray();
                        var rootPos = c.transform.localPosition; var rootRot = c.transform.localRotation;
                        arms.restPoseClip.SampleAnimation(c, 0f);
                        c.transform.localPosition = rootPos; c.transform.localRotation = rootRot;
                        for (int i = 0; i < right.Length; i++)
                        { right[i].localPosition = lp[i]; right[i].localRotation = lr[i]; right[i].localScale = ls[i]; }
                    }
                    Cover(c, cam, out float s, out float g);
                    Object.DestroyImmediate(c);
                    maxS = Mathf.Max(maxS, s); minG = Mathf.Min(minG, g);
                }
                sb.Append($"  {clip.name} {maxS,5:F1}/{minG,4:F1}");
            }
            sb.AppendLine();
        }
        System.IO.File.WriteAllText("Temp/sleeve_coverage.txt", sb.ToString());
        Debug.Log("[SleeveCoverage] Done: Temp/sleeve_coverage.txt");
    }

    static GameObject Clone(PlayerArms arms, Vector3 posOffset, Vector3 rotOffset)
    {
        var src = arms.armsRoot;
        var clone = Object.Instantiate(src.gameObject, src.parent);
        clone.hideFlags = HideFlags.HideAndDontSave;
        var anim = clone.GetComponent<Animator>();
        if (anim != null) Object.DestroyImmediate(anim);
        var q = Quaternion.Euler(rotOffset);
        clone.transform.localPosition = q * src.localPosition + posOffset;
        clone.transform.localRotation = q * src.localRotation;
        return clone;
    }

    static readonly Mesh baked = new Mesh();
    static readonly bool[] sleeveCells = new bool[GW * GH];
    static readonly bool[] gloveCells = new bool[GW * GH];

    static void Cover(GameObject arms, Camera cam, out float sleeve, out float glove)
    {
        System.Array.Clear(sleeveCells, 0, sleeveCells.Length);
        System.Array.Clear(gloveCells, 0, gloveCells.Length);
        float tanV = Mathf.Tan(cam.fieldOfView * 0.5f * Mathf.Deg2Rad);
        float tanH = tanV * 16f / 9f;
        foreach (var smr in arms.GetComponentsInChildren<SkinnedMeshRenderer>())
        {
            if (!smr.gameObject.activeInHierarchy) continue;
            bool isGlove = smr.name.ToLower().Contains("glove");
            var cells = isGlove ? gloveCells : sleeveCells;
            smr.BakeMesh(baked, false);
            var v = baked.vertices;
            var tris = baked.triangles;
            var p = new Vector2[v.Length];
            var ok = new bool[v.Length];
            Vector3 tp = smr.transform.position; Quaternion tq = smr.transform.rotation;
            for (int i = 0; i < v.Length; i++)
            {
                Vector3 c = cam.transform.InverseTransformPoint(tp + tq * v[i]);
                ok[i] = c.z > cam.nearClipPlane;
                if (ok[i]) p[i] = new Vector2((c.x / (c.z * tanH) * 0.5f + 0.5f) * GW, (c.y / (c.z * tanV) * 0.5f + 0.5f) * GH);
            }
            for (int t = 0; t < tris.Length; t += 3)
            {
                int a = tris[t], b = tris[t + 1], d = tris[t + 2];
                if (!ok[a] || !ok[b] || !ok[d]) continue;
                Raster(p[a], p[b], p[d], cells);
            }
        }
        sleeve = sleeveCells.Count(x => x) * 100f / sleeveCells.Length;
        glove = gloveCells.Count(x => x) * 100f / gloveCells.Length;
    }

    static void Raster(Vector2 a, Vector2 b, Vector2 c, bool[] cells)
    {
        int x0 = Mathf.Max(0, Mathf.FloorToInt(Mathf.Min(a.x, Mathf.Min(b.x, c.x))));
        int x1 = Mathf.Min(GW - 1, Mathf.CeilToInt(Mathf.Max(a.x, Mathf.Max(b.x, c.x))));
        int y0 = Mathf.Max(0, Mathf.FloorToInt(Mathf.Min(a.y, Mathf.Min(b.y, c.y))));
        int y1 = Mathf.Min(GH - 1, Mathf.CeilToInt(Mathf.Max(a.y, Mathf.Max(b.y, c.y))));
        if (x0 > x1 || y0 > y1) return;
        float area = Edge(a, b, c);
        if (Mathf.Abs(area) < 1e-6f) return;
        for (int y = y0; y <= y1; y++)
            for (int x = x0; x <= x1; x++)
            {
                var q = new Vector2(x + 0.5f, y + 0.5f);
                float w0 = Edge(b, c, q), w1 = Edge(c, a, q), w2 = Edge(a, b, q);
                if ((w0 >= 0 && w1 >= 0 && w2 >= 0) || (w0 <= 0 && w1 <= 0 && w2 <= 0))
                    cells[y * GW + x] = true;
            }
    }

    static float Edge(Vector2 a, Vector2 b, Vector2 c) => (c.x - a.x) * (b.y - a.y) - (c.y - a.y) * (b.x - a.x);
}
