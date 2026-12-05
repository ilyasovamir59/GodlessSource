using System.Collections;
using UnityEngine;

/// <summary>
/// Модель героя в катсцене: выполняет шаги по порядку — идёт, стоит или плавно принимает позу
/// (например, на коленях у воды). Анимации собраны из поз, запечённых сборщиком сцены прямо на этой модели:
/// ходьба — цикл из четырёх ключей (левая нога вперёд, правая проходит, правая вперёд, левая проходит)
/// с покачиванием корпуса; стойка — руки опущены, лёгкое дыхание; поза — на коленях.
/// Шаги запускает StoryCutscene (поле performer) в начале катсцены.
/// </summary>
public class CutsceneActor : MonoBehaviour
{
    public enum StepKind { Walk, Idle, Pose }

    [System.Serializable]
    public class Step
    {
        public StepKind kind;
        [Tooltip("Walk: start and end on the ground")]
        public Vector3 from, to;
        [Tooltip("Walk: 0 = distance and walk speed decide. Idle and Pose: seconds")]
        public float duration = 1f;
    }

    public Step[] steps = new Step[0];
    public float walkSpeed = 1.2f;
    [Tooltip("Metres per full walk cycle (two steps)")]
    public float strideLength = 1.45f;
    public float bob = 0.035f;
    [Tooltip("Not used for walking any more (kept for old scenes)")]
    public Animator animator;

    [Header("Baked poses (local rotations of poseBones)")]
    public Transform[] poseBones = new Transform[0];
    public Quaternion[] standRotations = new Quaternion[0];
    public Quaternion[] walkA = new Quaternion[0], walkPassR = new Quaternion[0], walkB = new Quaternion[0], walkPassL = new Quaternion[0];
    [Tooltip("Pose step: knees give way first (half crouch, leaning forward), then he drops")]
    public Quaternion[] buckleRotations = new Quaternion[0];
    [Tooltip("Pose step target (kneeling)")]
    public Vector3[] posePositions = new Vector3[0];
    public Quaternion[] poseRotations = new Quaternion[0];
    public Vector3 posePosition;
    public Quaternion poseRotation = Quaternion.identity;

    Transform head;
    Vector3[] bindPositions;
    public Transform Head
    {
        get
        {
            if (head == null) head = FindDeep(transform, "Head");
            return head != null ? head : transform;
        }
    }

    public bool Busy { get; private set; }
    /// <summary>Номер выполняемого шага (катсцена может переключать планы по нему).</summary>
    public int CurrentStep { get; private set; } = -1;
    int N => poseBones.Length;
    bool HasWalk => walkA.Length == N && walkB.Length == N && walkPassR.Length == N && walkPassL.Length == N && N > 0;

    public void Perform()
    {
        StopAllCoroutines();
        if (animator != null) animator.enabled = false;
        if (bindPositions == null)
        {
            bindPositions = new Vector3[N];
            for (int i = 0; i < N; i++) if (poseBones[i] != null) bindPositions[i] = poseBones[i].localPosition;
        }
        StartCoroutine(Run());
    }

    IEnumerator Run()
    {
        Busy = true;
        for (int i = 0; i < steps.Length; i++)
        {
            var s = steps[i];
            CurrentStep = i;
            if (s == null) continue;
            switch (s.kind)
            {
                case StepKind.Walk: yield return Walk(s); break;
                case StepKind.Idle: yield return Idle(s); break;
                case StepKind.Pose: yield return Pose(s); break;
            }
        }
        CurrentStep = steps.Length;
        Busy = false;
    }

    IEnumerator Walk(Step s)
    {
        Vector3 a = Ground(s.from), b = Ground(s.to);
        Vector3 dir = b - a; dir.y = 0f;
        float dist = dir.magnitude;
        float time = s.duration > 0f ? s.duration : dist / Mathf.Max(0.1f, walkSpeed);
        if (dir.sqrMagnitude > 1e-4f) transform.rotation = Quaternion.LookRotation(dir);
        transform.position = a;
        RestorePositions();
        var start = Capture();
        float t = 0f;
        while (t < time)
        {
            t += Time.deltaTime;
            float k = Mathf.Clamp01(t / time);
            float travelled = dist * k;
            float phase = travelled / Mathf.Max(0.3f, strideLength);
            // Начало: из прежней позы в шаг; конец: шаг затухает в стойку
            float inW = Mathf.Clamp01(t / 0.3f);
            float outW = Mathf.Clamp01((time - t) / 0.35f);
            ApplyWalk(phase, start, inW, outW);
            float lift = bob * Mathf.Pow(Mathf.Sin(phase * Mathf.PI * 2f), 2f) * Mathf.Min(inW, outW);
            transform.position = Ground(Vector3.Lerp(a, b, k)) + Vector3.up * (lift - bob * 0.5f * Mathf.Min(inW, outW));
            yield return null;
        }
        transform.position = b;
    }

    /// <summary>Цикл ходьбы: A → проход правой → B → проход левой → A.</summary>
    void ApplyWalk(float phase, Quaternion[] start, float inW, float outW)
    {
        if (!HasWalk) return;
        float p = Mathf.Repeat(phase, 1f) * 4f;
        int seg = Mathf.FloorToInt(p) % 4;
        float f = p - Mathf.Floor(p);
        f = f * f * (3f - 2f * f);
        Quaternion[] k0, k1;
        switch (seg)
        {
            case 0: k0 = walkA; k1 = walkPassR; break;
            case 1: k0 = walkPassR; k1 = walkB; break;
            case 2: k0 = walkB; k1 = walkPassL; break;
            default: k0 = walkPassL; k1 = walkA; break;
        }
        bool stand = standRotations.Length == N;
        for (int i = 0; i < N; i++)
        {
            if (poseBones[i] == null) continue;
            var q = Quaternion.Slerp(k0[i], k1[i], f);
            if (stand && outW < 1f) q = Quaternion.Slerp(standRotations[i], q, outW);
            if (inW < 1f) q = Quaternion.Slerp(start[i], q, inW);
            poseBones[i].localRotation = q;
        }
    }

    IEnumerator Idle(Step s)
    {
        RestorePositions();
        var start = Capture();
        float t = 0f, time = Mathf.Max(0f, s.duration);
        bool stand = standRotations.Length == N;
        Transform spine = FindDeep(transform, "Spine1");
        int spineIndex = spine != null ? System.Array.IndexOf(poseBones, spine) : -1;
        while (t < time)
        {
            t += Time.deltaTime;
            float w = Mathf.Clamp01(t / 0.4f);
            for (int i = 0; i < N && stand; i++)
            {
                if (poseBones[i] == null) continue;
                var q = Quaternion.Slerp(start[i], standRotations[i], w * w * (3f - 2f * w));
                // Дыхание: еле заметный наклон грудной клетки
                if (i == spineIndex) q = q * Quaternion.Euler(Mathf.Sin(t * 1.6f) * 1.5f, 0f, 0f);
                poseBones[i].localRotation = q;
            }
            yield return null;
        }
    }

    IEnumerator Pose(Step s)
    {
        if (buckleRotations.Length == N && poseRotations.Length == N && N > 0) { yield return Collapse(); yield break; }
        int n = Mathf.Min(N, Mathf.Min(posePositions.Length, poseRotations.Length));
        var p0 = new Vector3[n];
        var r0 = new Quaternion[n];
        for (int i = 0; i < n; i++)
            if (poseBones[i] != null) { p0[i] = poseBones[i].localPosition; r0[i] = poseBones[i].localRotation; }
        Vector3 rootP = transform.position;
        Quaternion rootR = transform.rotation;
        float time = Mathf.Max(0.05f, s.duration), t = 0f;
        while (t < time)
        {
            t += Time.deltaTime;
            float k = Mathf.Clamp01(t / time);
            float e = k * k * (3f - 2f * k);
            for (int i = 0; i < n; i++)
            {
                if (poseBones[i] == null) continue;
                poseBones[i].localPosition = Vector3.Lerp(p0[i], posePositions[i], e);
                poseBones[i].localRotation = Quaternion.Slerp(r0[i], poseRotations[i], e);
            }
            // Сначала опускается корпус, поворот — сразу
            transform.SetPositionAndRotation(Vector3.Lerp(rootP, posePosition, e), Quaternion.Slerp(rootR, poseRotation, Mathf.Clamp01(k * 2f)));
            yield return null;
        }
    }

    /// <summary>Усталое падение на колени: ноги подгибаются → тяжело падает на колени → оседает, голова падает.</summary>
    IEnumerator Collapse()
    {
        var r0 = Capture();
        var p0 = CapturePositions();
        bool hasPos = posePositions.Length == N;
        var pMid = new Vector3[N];
        for (int i = 0; i < N; i++) pMid[i] = hasPos ? Vector3.Lerp(p0[i], posePositions[i], 0.4f) : p0[i];
        Vector3 rootP = transform.position;
        Quaternion rootR = transform.rotation;
        Vector3 halfP = Vector3.Lerp(rootP, posePosition, 0.35f);
        Transform spine = FindDeep(transform, "Spine1"), headBone = FindDeep(transform, "Head");
        int si = spine != null ? System.Array.IndexOf(poseBones, spine) : -1;
        int hi = headBone != null ? System.Array.IndexOf(poseBones, headBone) : -1;

        // 1. Колени подгибаются, корпус клонится вперёд
        yield return Blend(r0, buckleRotations, p0, pMid, rootP, halfP, rootR, poseRotation, 0.42f, k => 1f - (1f - k) * (1f - k));
        // 2. Падает на колени — с ускорением, чуть «пробивает» вниз от удара
        yield return Blend(buckleRotations, poseRotations, pMid, hasPos ? posePositions : pMid, halfP, posePosition + Vector3.down * 0.035f, poseRotation, poseRotation, 0.2f, k => k * k);
        // 3. Оседает: корпус чуть пружинит, голова опускается — и замирает ровно в заданной позе
        float t = 0f;
        while (t < 0.7f)
        {
            t += Time.deltaTime;
            float k = Mathf.Clamp01(t / 0.7f);
            float settle = Mathf.Sin(k * Mathf.PI);
            transform.position = posePosition + Vector3.down * 0.035f * (1f - k);
            for (int i = 0; i < N; i++) if (poseBones[i] != null) poseBones[i].localRotation = poseRotations[i];
            if (si >= 0) poseBones[si].localRotation = poseRotations[si] * Quaternion.Euler(7f * settle, 0f, 0f);
            if (hi >= 0) poseBones[hi].localRotation = poseRotations[hi] * Quaternion.Euler(10f * settle, 0f, 0f);
            yield return null;
        }
        ApplyPose();
    }

    /// <summary>Ровно конечная поза (кости, их положение, место).</summary>
    void ApplyPose()
    {
        bool hasPos = posePositions.Length == N;
        for (int i = 0; i < N; i++)
        {
            if (poseBones[i] == null) continue;
            if (i < poseRotations.Length) poseBones[i].localRotation = poseRotations[i];
            if (hasPos) poseBones[i].localPosition = posePositions[i];
        }
        transform.SetPositionAndRotation(posePosition, poseRotation);
    }

    IEnumerator Blend(Quaternion[] a, Quaternion[] b, Vector3[] la, Vector3[] lb, Vector3 pa, Vector3 pb, Quaternion ra, Quaternion rb, float time, System.Func<float, float> ease)
    {
        float t = 0f;
        while (t < time)
        {
            t += Time.deltaTime;
            float e = ease(Mathf.Clamp01(t / time));
            for (int i = 0; i < N; i++)
            {
                if (poseBones[i] == null) continue;
                poseBones[i].localRotation = Quaternion.Slerp(a[i], b[i], e);
                if (la != null && lb != null) poseBones[i].localPosition = Vector3.Lerp(la[i], lb[i], e);
            }
            transform.SetPositionAndRotation(Vector3.Lerp(pa, pb, e), Quaternion.Slerp(ra, rb, e));
            yield return null;
        }
    }

    Vector3[] CapturePositions()
    {
        var r = new Vector3[N];
        for (int i = 0; i < N; i++) r[i] = poseBones[i] != null ? poseBones[i].localPosition : Vector3.zero;
        return r;
    }

    Quaternion[] Capture()
    {
        var r = new Quaternion[N];
        for (int i = 0; i < N; i++) r[i] = poseBones[i] != null ? poseBones[i].localRotation : Quaternion.identity;
        return r;
    }

    void RestorePositions()
    {
        if (bindPositions == null) return;
        for (int i = 0; i < N; i++) if (poseBones[i] != null) poseBones[i].localPosition = bindPositions[i];
    }

    static Vector3 Ground(Vector3 p)
    {
        var terrain = Terrain.activeTerrain;
        if (terrain != null) p.y = terrain.SampleHeight(p) + terrain.transform.position.y;
        return p;
    }

    static Transform FindDeep(Transform t, string name)
    {
        if (t.name == name || t.name.EndsWith(":" + name)) return t;
        foreach (Transform c in t)
        {
            var r = FindDeep(c, name);
            if (r != null) return r;
        }
        return null;
    }
}
