using System.Linq;
using UnityEditor;
using UnityEditor.Animations;
using UnityEditor.SceneManagement;
using UnityEngine;

/// <summary>
/// Tools ▸ Player ▸ Setup Player (Wake + Arms)
/// Собирает Animator рук (rest ↔ ходьба), выключает зацикливание у пробуждения
/// и добавляет на Player компоненты WakeUpSequence и PlayerArms со всеми ссылками.
/// Можно запускать повторно — всё пересоздаётся/обновляется.
/// </summary>
public static class PlayerSetupTool
{
    const string ArmsFbxPath = "Assets/-Assets/-Models/PlayerModels/arms_rig_sleeves_gloves.fbx";
    const string WalkClipPath = "Assets/-Assets/Animation/PlayerHandsWalk.anim";
    const string WakeClipPath = "Assets/-Assets/Animation/PlayerWaking.anim";
    const string ArmsControllerPath = "Assets/-Assets/Animation/PlayerArms.controller";
    const string RestRotClipPath = "Assets/-Assets/Animation/PlayerArmsRest.anim";
    const string ArmsClipsDir = "Assets/-Assets/Animation/Arms";

    [MenuItem("Tools/Player/Setup Player (Wake + Arms)")]
    public static void Setup()
    {
        if (EditorApplication.isPlayingOrWillChangePlaymode) { Fail("Exit Play Mode and run again."); return; }
        var fpc = Object.FindFirstObjectByType<FirstPersonController>(FindObjectsInactive.Include);
        if (fpc == null) { Fail("The open scene has no object with FirstPersonController."); return; }

        GameObject player = fpc.gameObject;
        Camera cam = fpc.playerCamera != null ? fpc.playerCamera : player.GetComponentInChildren<Camera>(true);
        if (cam == null) { Fail("No camera found on the player."); return; }

        Animator armsAnimator = cam.GetComponentsInChildren<Animator>(true).FirstOrDefault(a => a.gameObject != player);
        if (armsAnimator == null)
        {
            // Animator нет — добавляем его на корень модели рук (прямой ребёнок камеры со SkinnedMeshRenderer)
            var smr = cam.GetComponentsInChildren<SkinnedMeshRenderer>(true).FirstOrDefault();
            if (smr == null) { Fail("No arms model (SkinnedMeshRenderer) found under the camera."); return; }
            Transform armsRoot = smr.transform;
            while (armsRoot.parent != null && armsRoot.parent != cam.transform) armsRoot = armsRoot.parent;
            armsAnimator = Undo.AddComponent<Animator>(armsRoot.gameObject);
            Debug.Log("[PlayerSetup] Added Animator to " + armsRoot.name);
        }

        AnimationClip rest = AssetDatabase.LoadAllAssetsAtPath(ArmsFbxPath)
            .OfType<AnimationClip>()
            .Where(c => !c.name.StartsWith("__preview__"))
            .FirstOrDefault(c => c.name == "rest" || c.name.EndsWith("|rest"));
        if (rest == null) { Fail("No rest clip found in " + ArmsFbxPath + "."); return; }

        // Клип rest из FBX и клип ходьбы записаны в разных единицах (у ArmsRig масштаб 1 против 100).
        // При смешивании позиции и масштаб интерполируются раздельно — сетку рук растягивает.
        // Поэтому делаем копию rest только с поворотами костей: позиции/масштаб остаются как в сцене.
        rest = BuildRotationOnlyClip(rest, RestRotClipPath);

        AnimationClip walk = AssetDatabase.LoadAssetAtPath<AnimationClip>(WalkClipPath);
        if (walk == null) { Fail("Walk clip not found: " + WalkClipPath); return; }

        // 1. Пробуждение проигрывается один раз
        var wake = AssetDatabase.LoadAssetAtPath<AnimationClip>(WakeClipPath);
        if (wake != null)
        {
            var s = AnimationUtility.GetAnimationClipSettings(wake);
            if (s.loopTime)
            {
                s.loopTime = false;
                AnimationUtility.SetAnimationClipSettings(wake, s);
                EditorUtility.SetDirty(wake);
            }
        }

        // 2. Контроллер рук: Locomotion = blend tree rest(0) ↔ walk(1), скорость = AnimSpeed
        if (AssetDatabase.LoadAssetAtPath<Object>(ArmsControllerPath) != null)
            AssetDatabase.DeleteAsset(ArmsControllerPath);
        var ctrl = AnimatorController.CreateAnimatorControllerAtPath(ArmsControllerPath);
        ctrl.AddParameter("Speed", AnimatorControllerParameterType.Float);
        ctrl.AddParameter("AnimSpeed", AnimatorControllerParameterType.Float);
        var ps = ctrl.parameters;
        foreach (var p in ps) if (p.name == "AnimSpeed") p.defaultFloat = 1f;
        ctrl.parameters = ps;

        var state = ctrl.CreateBlendTreeInController("Locomotion", out BlendTree tree, 0);
        tree.name = "Locomotion";
        tree.blendType = BlendTreeType.Simple1D;
        tree.blendParameter = "Speed";
        tree.useAutomaticThresholds = false;
        tree.AddChild(rest, 0f);
        tree.AddChild(walk, 1f);
        state.speedParameterActive = true;
        state.speedParameter = "AnimSpeed";
        state.writeDefaultValues = true;
        ctrl.layers[0].stateMachine.defaultState = state;
        EditorUtility.SetDirty(tree);

        // 2b. Нож (правая рука) и розыгрыш карт (левая рука) — отдельные слои с масками
        if (!BuildCombatLayers(ctrl, armsAnimator.transform, out float[] hitLengths, out float drawLen, out float castLen))
            return;
        EditorUtility.SetDirty(ctrl);

        Undo.RecordObject(armsAnimator, "Setup Player");
        armsAnimator.runtimeAnimatorController = ctrl;
        armsAnimator.applyRootMotion = false;
        PrefabUtility.RecordPrefabInstancePropertyModifications(armsAnimator);

        // 3. Компоненты на Player
        var arms = player.GetComponent<PlayerArms>();
        if (arms == null) arms = Undo.AddComponent<PlayerArms>(player);
        Undo.RecordObject(arms, "Setup Player");
        arms.controller = fpc;
        arms.armsAnimator = armsAnimator;
        arms.armsRoot = armsAnimator.transform;
        arms.restPoseClip = rest;
        arms.attackClipLengths = hitLengths;
        arms.drawClipLength = drawLen;
        arms.castClipLength = castLen;

        var playerAnimator = player.GetComponent<Animator>();
        if (playerAnimator != null)
        {
            var seq = player.GetComponent<WakeUpSequence>();
            if (seq == null) seq = Undo.AddComponent<WakeUpSequence>(player);
            Undo.RecordObject(seq, "Setup Player");
            seq.wakeAnimator = playerAnimator;
            seq.controller = fpc;
            seq.arms = arms;
            playerAnimator.applyRootMotion = false;
        }
        else Debug.LogWarning("[PlayerSetup] Player has no Animator, wake-up not set up.");

        if (fpc.playerCamera == null) { Undo.RecordObject(fpc, "Setup Player"); fpc.playerCamera = cam; }

        AssetDatabase.SaveAssets();
        EditorSceneManager.MarkSceneDirty(player.scene);
        EditorSceneManager.SaveScene(player.scene);
        Selection.activeGameObject = player;
        Debug.Log("[PlayerSetup] Done: PlayerArms.controller (rest/walk, Knife and LeftHand layers), WakeUpSequence and PlayerArms on Player. Scene saved.");
    }

    // ---------- Слои ножа и карт ----------
    static bool BuildCombatLayers(AnimatorController ctrl, Transform armsRoot,
        out float[] hitLengths, out float drawLen, out float castLen)
    {
        hitLengths = null; drawLen = castLen = 0f;
        var fbxClips = AssetDatabase.LoadAllAssetsAtPath(ArmsFbxPath).OfType<AnimationClip>()
            .Where(c => !c.name.StartsWith("__preview__")).ToArray();
        AnimationClip Find(string n) => fbxClips.FirstOrDefault(c => c.name == n || c.name.EndsWith("|" + n));

        var srcDraw = Find("knife_draw");
        var srcIdle = Find("knife_idle");
        var srcHit1 = Find("knife_hit_01");
        var srcHit2 = Find("knife_hit_02");
        var srcPush = Find("push.L");
        if (srcDraw == null || srcIdle == null || srcHit1 == null || srcHit2 == null || srcPush == null)
        {
            Fail("Clips knife_draw / knife_idle / knife_hit_01 / knife_hit_02 / push.L not found in the arms model.");
            return false;
        }

        if (!AssetDatabase.IsValidFolder(ArmsClipsDir))
            AssetDatabase.CreateFolder("Assets/-Assets/Animation", "Arms");
        var draw = CopyClip(srcDraw, "KnifeDraw", false);
        var idle = CopyClip(srcIdle, "KnifeIdle", true);
        var hit1 = CopyClip(srcHit1, "KnifeHit1", false);
        var hit2 = CopyClip(srcHit2, "KnifeHit2", false);
        var push = CopyClip(srcPush, "CastPush", false);
        var holster = BuildReversedClip(draw, "KnifeHolster");
        hitLengths = new[] { hit1.length, hit2.length };
        drawLen = draw.length;
        castLen = push.length;

        ctrl.AddParameter("AttackSpeed", AnimatorControllerParameterType.Float);
        var ps = ctrl.parameters;
        foreach (var p in ps) if (p.name == "AttackSpeed") p.defaultFloat = 1f;
        ctrl.parameters = ps;

        var rightMask = BuildMask(armsRoot, ".R", "ArmsMask_Right");
        var leftMask = BuildMask(armsRoot, ".L", "ArmsMask_Left");

        // Слой Knife
        var knife = AddLayer(ctrl, "Knife", rightMask);
        var kEmpty = AddState(knife, "Empty", null, new Vector3(250, 0));
        var kDraw = AddState(knife, "KnifeDraw", draw, new Vector3(250, 80));
        var kIdle = AddState(knife, "KnifeIdle", idle, new Vector3(500, 80));
        var kHit1 = AddState(knife, "KnifeHit1", hit1, new Vector3(500, 180));
        var kHit2 = AddState(knife, "KnifeHit2", hit2, new Vector3(750, 180));
        var kHolster = AddState(knife, "KnifeHolster", holster, new Vector3(0, 80));
        kHolster.speedParameterActive = true;
        kHolster.speedParameter = "AttackSpeed";
        kHit1.speedParameterActive = kHit2.speedParameterActive = true;
        kHit1.speedParameter = kHit2.speedParameter = "AttackSpeed";
        knife.defaultState = kEmpty;
        ExitTo(kDraw, kIdle, 0.9f, 0.1f);
        ExitTo(kHit1, kIdle, 0.85f, 0.15f);
        ExitTo(kHit2, kIdle, 0.85f, 0.18f);

        // Слой LeftHand
        var left = AddLayer(ctrl, "LeftHand", leftMask);
        var lEmpty = AddState(left, "Empty", null, new Vector3(250, 0));
        var lCast = AddState(left, "CastPush", push, new Vector3(250, 100));
        left.defaultState = lEmpty;
        ExitTo(lCast, lEmpty, 0.95f, 0.1f);
        return true;
    }

    static AnimationClip CopyClip(AnimationClip src, string name, bool loop)
    {
        string path = $"{ArmsClipsDir}/{name}.anim";
        var clip = AssetDatabase.LoadAssetAtPath<AnimationClip>(path);
        bool isNew = clip == null;
        if (isNew) clip = new AnimationClip();
        EditorUtility.CopySerialized(src, clip);
        clip.name = name;
        var s = AnimationUtility.GetAnimationClipSettings(clip);
        s.loopTime = loop;
        AnimationUtility.SetAnimationClipSettings(clip, s);
        if (isNew) AssetDatabase.CreateAsset(clip, path);
        else EditorUtility.SetDirty(clip);
        return clip;
    }

    /// <summary>Копия клипа, проигрываемая задом наперёд (knife_draw → убирание ножа).</summary>
    static AnimationClip BuildReversedClip(AnimationClip src, string name)
    {
        string path = $"{ArmsClipsDir}/{name}.anim";
        var clip = AssetDatabase.LoadAssetAtPath<AnimationClip>(path);
        bool isNew = clip == null;
        if (isNew) clip = new AnimationClip();
        clip.ClearCurves();
        clip.name = name;
        clip.frameRate = src.frameRate;
        float len = src.length;
        foreach (var b in AnimationUtility.GetCurveBindings(src))
        {
            var curve = AnimationUtility.GetEditorCurve(src, b);
            var keys = curve.keys;
            var rev = new Keyframe[keys.Length];
            for (int i = 0; i < keys.Length; i++)
            {
                var k = keys[keys.Length - 1 - i];
                rev[i] = new Keyframe(len - k.time, k.value, -k.outTangent, -k.inTangent);
            }
            AnimationUtility.SetEditorCurve(clip, b, new AnimationCurve(rev));
        }
        var s = AnimationUtility.GetAnimationClipSettings(clip);
        s.loopTime = false;
        AnimationUtility.SetAnimationClipSettings(clip, s);
        if (isNew) AssetDatabase.CreateAsset(clip, path);
        else EditorUtility.SetDirty(clip);
        return clip;
    }

    static AvatarMask BuildMask(Transform root, string token, string name)
    {
        string path = $"{ArmsClipsDir}/{name}.mask";
        var mask = AssetDatabase.LoadAssetAtPath<AvatarMask>(path);
        bool isNew = mask == null;
        if (isNew) mask = new AvatarMask();
        var all = root.GetComponentsInChildren<Transform>(true);
        mask.transformCount = all.Length;
        int active = 0;
        for (int i = 0; i < all.Length; i++)
        {
            string p = AnimationUtility.CalculateTransformPath(all[i], root);
            bool on = all[i].name.Contains(token);
            mask.SetTransformPath(i, p);
            mask.SetTransformActive(i, on);
            if (on) active++;
        }
        if (isNew) AssetDatabase.CreateAsset(mask, path);
        else EditorUtility.SetDirty(mask);
        Debug.Log($"[PlayerSetup] Mask {name}: {active} bones with '{token}'");
        return mask;
    }

    static AnimatorStateMachine AddLayer(AnimatorController ctrl, string name, AvatarMask mask)
    {
        ctrl.AddLayer(name);
        var layers = ctrl.layers;
        int i = layers.Length - 1;
        layers[i].avatarMask = mask;
        layers[i].defaultWeight = 0f;
        layers[i].blendingMode = AnimatorLayerBlendingMode.Override;
        ctrl.layers = layers;
        return ctrl.layers[i].stateMachine;
    }

    static AnimatorState AddState(AnimatorStateMachine sm, string name, Motion motion, Vector3 pos)
    {
        var st = sm.AddState(name, pos);
        st.motion = motion;
        st.writeDefaultValues = false; // пустое состояние не трогает кости — слой «прозрачен»
        return st;
    }

    static void ExitTo(AnimatorState from, AnimatorState to, float exitTime, float duration)
    {
        var t = from.AddTransition(to);
        t.hasExitTime = true;
        t.exitTime = exitTime;
        t.duration = duration;
        t.hasFixedDuration = true;
    }

    static AnimationClip BuildRotationOnlyClip(AnimationClip src, string path)
    {
        var clip = new AnimationClip { name = System.IO.Path.GetFileNameWithoutExtension(path), frameRate = src.frameRate };
        int copied = 0;
        foreach (var b in AnimationUtility.GetCurveBindings(src))
        {
            if (b.type != typeof(Transform)) continue;
            bool isRot = b.propertyName.StartsWith("m_LocalRotation") || b.propertyName.StartsWith("localEulerAngles");
            if (!isRot) continue;
            if (!b.path.Contains("/")) continue; // сам ArmsRig (и корень) не трогаем — у него своя система координат
            AnimationUtility.SetEditorCurve(clip, b, AnimationUtility.GetEditorCurve(src, b));
            copied++;
        }
        var settings = AnimationUtility.GetAnimationClipSettings(clip);
        settings.loopTime = true;
        AnimationUtility.SetAnimationClipSettings(clip, settings);

        if (AssetDatabase.LoadAssetAtPath<Object>(path) != null) AssetDatabase.DeleteAsset(path);
        AssetDatabase.CreateAsset(clip, path);
        Debug.Log($"[PlayerSetup] {path}: copied {copied} rotation curves from {src.name}");
        return clip;
    }

    static void Fail(string msg)
    {
        Debug.LogError("[PlayerSetup] " + msg);
        EditorUtility.DisplayDialog("Setup Player", msg, "OK");
    }
}
