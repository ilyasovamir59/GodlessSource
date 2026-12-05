using System.Collections.Generic;
using System.Linq;
using UnityEditor;
using UnityEditor.Animations;
using UnityEditor.SceneManagement;
using UnityEngine;

/// <summary>
/// Tools ▸ Combat ▸ Setup Enemies (SkeletonWarrior + DeadSoldier)
/// Делает врагов из моделей, стоящих в сцене:
///   • модель кладётся внутрь нового корня «Enemy_<имя>» (без масштаба) — на нём капсула, здоровье, ИИ;
///   • собирается AnimatorController: Idle / Walk / Run по Speed (0/1/2), MoveDir — направление клипа, атаки по триггеру Attack (AttackIndex);
///   • клипы с чужого рига (у скелета есть только бег) копируются «только повороты», чтобы не ломать пропорции.
/// Сами ассеты моделей не меняются.
/// </summary>
public static class EnemySetupTool
{
    public const string OutDir = "Assets/-Assets/Animation/Enemies";
    public const string SoldierDir = "Assets/-Assets/-Models/DeadSoldierMaksim/";
    public const string ZombieDir = "Assets/-Assets/-Models/Zombie/";
    public const string MixDir = "Assets/-Assets/MixamoAnimations/";

    public class Spec
    {
        public string name;
        public float health, damage, walkSpeed, runSpeed, walkAnimSpeed, runAnimSpeed, attackRange;
        public string[] idle, walk, run, attacks;   // пути FBX (первый подходящий клип); run — необязательно
        /// <summary>Необязательно: спокойная походка «как у людей» (вне боя). Тогда в контроллере есть bool Calm.</summary>
        public string[] calmWalk;
    }

    static readonly Spec[] Specs =
    {
        new Spec
        {
            name = "DeadSoldier", health = 45f, damage = 7f, walkSpeed = 1.5f, runSpeed = 0f, walkAnimSpeed = 1.3f, attackRange = 2.1f,
            idle = new[] { SoldierDir + "Idle.fbx" },
            walk = new[] { SoldierDir + "Standing Walk Forward.fbx" },
            attacks = new[] { SoldierDir + "Standing Melee Attack Horizontal.fbx", SoldierDir + "Standing Melee Attack Downward.fbx" },
        },
        new Spec
        {
            // Только свои анимации (папка Zombie): покой, бег Unarmed Run Forward, атака.
            // Шагом не ходит — передвигается трусцой того же бега (медленнее), к далёкому игроку бежит в полную силу.
            // Если своих клипов нет — запасные от солдата.
            name = "SkeletonWarrior", health = 30f, damage = 5f, walkSpeed = 2.2f, runSpeed = 3.2f,
            walkAnimSpeed = 2.6f, runAnimSpeed = 3.4f, attackRange = 1.9f,
            idle = new[] { ZombieDir + "Zombie Idle.fbx", SoldierDir + "Idle.fbx" },
            walk = new[] { ZombieDir + "Unarmed Run Forward.fbx", SoldierDir + "Standing Walk Forward.fbx" },
            run = new[] { ZombieDir + "Unarmed Run Forward.fbx",
                          ZombieDir + "Meshy_AI_Meshy_AI_Zombie_Warrior_Textured_20261203_animated_mixamo_Running.fbx" },
            attacks = new[] { ZombieDir + "Zombie Attack.fbx" },
        },
    };

    [MenuItem("Tools/Combat/Setup Enemies (SkeletonWarrior + DeadSoldier)")]
    public static void SetupMenu()
    {
        if (EditorApplication.isPlayingOrWillChangePlaymode) { Debug.LogError("[EnemySetup] Exit Play Mode."); return; }
        int n = SetupAll();
        var scene = EditorSceneManager.GetActiveScene();
        EditorSceneManager.MarkSceneDirty(scene);
        EditorSceneManager.SaveScene(scene);
        Debug.Log($"[EnemySetup] Done: {n} enemies set up. Scene saved.");
    }

    /// <summary>Возвращает число настроенных врагов.</summary>
    public static int SetupAll()
    {
        if (!AssetDatabase.IsValidFolder(OutDir)) AssetDatabase.CreateFolder("Assets/-Assets/Animation", "Enemies");
        int count = 0;
        foreach (var spec in Specs)
            if (SetupOne(spec)) count++;
        AssetDatabase.SaveAssets();
        ContentUpdateTool.AnimationVariety();   // + удар левой рукой (Bash) из MixamoAnimations
        return count;
    }

    static bool SetupOne(Spec spec)
    {
        GameObject model = FindModel(spec.name);
        if (model == null) { Debug.LogWarning($"[EnemySetup] «{spec.name}» not in the scene, skipped."); return false; }

        // 1. Корень без масштаба
        Transform root = model.transform.parent;
        if (root == null || root.name != "Enemy_" + spec.name)
        {
            var go = new GameObject("Enemy_" + spec.name);
            Undo.RegisterCreatedObjectUndo(go, "Setup Enemies");
            go.transform.SetParent(model.transform.parent, false);
            Vector3 pos = model.transform.position;
            if (Physics.Raycast(pos + Vector3.up * 2f, Vector3.down, out RaycastHit hit, 6f, ~0, QueryTriggerInteraction.Ignore)
                && hit.collider.transform.root != model.transform.root)
                pos.y = hit.point.y;
            Vector3 fwd = model.transform.forward; fwd.y = 0f;
            go.transform.SetPositionAndRotation(pos, fwd.sqrMagnitude > 0.01f ? Quaternion.LookRotation(fwd) : Quaternion.identity);
            Undo.SetTransformParent(model.transform, go.transform, "Setup Enemies");
            root = go.transform;
        }
        var rootGo = root.gameObject;

        // Коллайдеры модели мешали бы капсуле и попаданиям
        foreach (var col in model.GetComponentsInChildren<Collider>()) Undo.DestroyObjectImmediate(col);

        // 2. Капсула по габаритам
        var rends = model.GetComponentsInChildren<Renderer>();
        Bounds b = rends.Length > 0 ? rends[0].bounds : new Bounds(root.position + Vector3.up, Vector3.one);
        foreach (var r in rends) b.Encapsulate(r.bounds);
        float height = Mathf.Clamp(b.max.y - root.position.y, 1.75f, 2.6f); // не ниже игрока — иначе удар из глаз проходит поверх
        var cc = Get<CharacterController>(rootGo);
        cc.height = height;
        cc.radius = Mathf.Clamp(Mathf.Min(b.size.x, b.size.z) * 0.35f, 0.3f, 0.45f);
        cc.center = new Vector3(0f, height * 0.5f + cc.skinWidth, 0f);
        cc.stepOffset = 0.35f;

        var health = Get<Health>(rootGo);
        health.team = Team.Enemy; health.maxHealth = spec.health; health.emberOnKill = 1; health.grantsEmber = true;
        Get<StatusController>(rootGo);
        var enemy = Get<SimpleMeleeEnemy>(rootGo);
        Get<EnemyHealthBar>(rootGo);

        // 3. Animator
        var animator = Get<Animator>(model);
        var ctrl = BuildController(spec, model.transform, out float attackLen, out bool hasRun);
        Undo.RecordObject(animator, "Setup Enemies");
        animator.runtimeAnimatorController = ctrl;
        animator.applyRootMotion = false;
        animator.cullingMode = AnimatorCullingMode.AlwaysAnimate;
        if (PrefabUtility.IsPartOfPrefabInstance(animator)) PrefabUtility.RecordPrefabInstancePropertyModifications(animator);

        Undo.RecordObject(enemy, "Setup Enemies");
        enemy.animator = animator;
        enemy.attackVariants = ctrl.layers[0].stateMachine.states.Count(s => s.state.name.StartsWith("Attack"));
        enemy.hipsBone = model.GetComponentsInChildren<Transform>().FirstOrDefault(t => t.name.EndsWith("Hips"));
        enemy.damage = spec.damage;
        enemy.walkSpeed = spec.walkSpeed;
        enemy.runSpeed = spec.runSpeed > 0f && hasRun ? spec.runSpeed : 0f;
        enemy.animWalkSpeed = spec.walkAnimSpeed;
        enemy.animRunSpeed = spec.runAnimSpeed > 0f ? spec.runAnimSpeed : spec.runSpeed;
        enemy.attackRange = spec.attackRange;
        if (attackLen > 0f)
        {
            // Удар приходится примерно на 45% клипа атаки, остаток — восстановление
            enemy.windupTime = Mathf.Clamp(attackLen * 0.45f, 0.5f, 1.3f);
            enemy.recoverTime = Mathf.Clamp(attackLen * 0.55f, 0.5f, 1.6f);
        }
        EditorUtility.SetDirty(rootGo);
        Debug.Log($"[EnemySetup] {spec.name}: capsule h={height:F2}, HP {spec.health}, attacks {enemy.attackVariants}, hips «{(enemy.hipsBone ? enemy.hipsBone.name : "—")}»");
        return true;
    }

    // GetComponent в редакторе может вернуть «фальшивый null», поэтому без ??
    static T Get<T>(GameObject go) where T : Component
    {
        var c = go.GetComponent<T>();
        return c != null ? c : Undo.AddComponent<T>(go);
    }

    static GameObject FindModel(string name)
    {
        foreach (var go in Object.FindObjectsByType<Transform>(FindObjectsInactive.Include, FindObjectsSortMode.None))
            if (go.name == name && go.gameObject.scene.IsValid()) return go.gameObject;
        return null;
    }

    // ---------- Контроллер ----------
    public static AnimatorController BuildController(Spec spec, Transform model, out float attackLen, out bool hasRun)
    {
        string path = $"{OutDir}/{spec.name}.controller";
        var ctrl = FreshController(path);
        ctrl.AddParameter("Speed", AnimatorControllerParameterType.Float);
        ctrl.AddParameter(new AnimatorControllerParameter { name = "MoveDir", type = AnimatorControllerParameterType.Float, defaultFloat = 1f });
        ctrl.AddParameter("Attack", AnimatorControllerParameterType.Trigger);
        ctrl.AddParameter("AttackIndex", AnimatorControllerParameterType.Int);
        var sm = ctrl.layers[0].stateMachine;

        var idle = PickClip(spec.idle, model, spec.name + "_Idle", true);
        var walk = PickClip(spec.walk, model, spec.name + "_Walk", true);
        if (idle == null) idle = walk;
        if (walk == null) walk = idle;
        var run = spec.run != null ? PickClip(spec.run, model, spec.name + "_Run", true) : null;
        hasRun = run != null;

        var tree = new BlendTree { name = "Locomotion", blendParameter = "Speed", useAutomaticThresholds = false };
        AssetDatabase.AddObjectToAsset(tree, ctrl);
        if (idle != null) tree.AddChild(idle, 0f);
        if (walk != null) tree.AddChild(walk, 1f);
        if (run != null) tree.AddChild(run, 2f);
        var loco = sm.AddState("Locomotion", new Vector3(300, 0));
        loco.motion = tree;
        // MoveDir = -1 — отход назад: клипы проигрываются задом наперёд
        loco.speedParameter = "MoveDir";
        loco.speedParameterActive = true;
        sm.defaultState = loco;

        // Спокойное состояние: обычная человеческая походка, в бою — боевая стойка (параметр Calm)
        var calmWalk = spec.calmWalk != null ? PickClip(spec.calmWalk, model, spec.name + "_CalmWalk", true) : null;
        if (calmWalk != null)
        {
            ctrl.AddParameter(new AnimatorControllerParameter { name = "Calm", type = AnimatorControllerParameterType.Bool, defaultBool = true });
            var calmTree = new BlendTree { name = "CalmLocomotion", blendParameter = "Speed", useAutomaticThresholds = false };
            AssetDatabase.AddObjectToAsset(calmTree, ctrl);
            if (idle != null) calmTree.AddChild(idle, 0f);
            calmTree.AddChild(calmWalk, 1f);
            if (run != null) calmTree.AddChild(run, 2f);
            var calm = sm.AddState("CalmLocomotion", new Vector3(300, -120));
            calm.motion = calmTree;
            calm.speedParameter = "MoveDir";
            calm.speedParameterActive = true;
            sm.defaultState = calm;
            var toCalm = loco.AddTransition(calm);
            toCalm.AddCondition(AnimatorConditionMode.If, 0f, "Calm");
            toCalm.hasExitTime = false; toCalm.duration = 0.4f; toCalm.hasFixedDuration = true;
            var toFight = calm.AddTransition(loco);
            toFight.AddCondition(AnimatorConditionMode.IfNot, 0f, "Calm");
            toFight.hasExitTime = false; toFight.duration = 0.3f; toFight.hasFixedDuration = true;
        }

        attackLen = 0f;
        for (int i = 0; i < spec.attacks.Length; i++)
        {
            var clip = PickClip(new[] { spec.attacks[i] }, model, $"{spec.name}_Attack{i + 1}", false);
            if (clip == null) continue;
            attackLen = attackLen <= 0f ? clip.length : Mathf.Min(attackLen, clip.length);
            var st = sm.AddState("Attack" + (i + 1), new Vector3(300 + i * 220, 160));
            st.motion = clip;
            var t = sm.AddAnyStateTransition(st);
            t.AddCondition(AnimatorConditionMode.If, 0f, "Attack");
            t.AddCondition(AnimatorConditionMode.Equals, i, "AttackIndex");
            t.duration = 0.12f; t.hasFixedDuration = true; t.canTransitionToSelf = false;
            var back = st.AddTransition(loco);
            back.hasExitTime = true; back.exitTime = 0.9f; back.duration = 0.2f; back.hasFixedDuration = true;
        }
        EditorUtility.SetDirty(ctrl);
        return ctrl;
    }

    /// <summary>Берёт первый клип из FBX. Если риг чужой — копия только с поворотами костей.</summary>
    internal static AnimationClip PickClip(string[] fbxPaths, Transform model, string outName, bool loop)
    {
        foreach (var fbx in fbxPaths)
        {
            var src = AssetDatabase.LoadAllAssetsAtPath(fbx).OfType<AnimationClip>()
                .FirstOrDefault(c => !c.name.StartsWith("__preview__"));
            if (src == null) continue;
            var bindings = AnimationUtility.GetCurveBindings(src).Where(bd => bd.type == typeof(Transform)).ToArray();
            if (bindings.Length == 0) continue;
            int found = bindings.Count(bd => FindPath(model, bd.path) != null);
            float match = found / (float)bindings.Length;
            if (match < 0.6f)
            {
                Debug.LogWarning($"[EnemySetup] {outName}: clip from {System.IO.Path.GetFileName(fbx)} matches the rig by {match:P0}, skipped.");
                continue;
            }
            bool ownRig = IsOwnRig(fbx, model);
            var clip = new AnimationClip { name = outName, frameRate = src.frameRate };
            // Свой риг, но другой экспорт: высота таза в клипе не совпадает с моделью (у скелета 0.33 против 0.95) —
            // тело уходит под землю. Сдвигаем кривую таза к высоте модели, относительное движение сохраняется.
            float hipsYOffset = 0f;
            if (ownRig)
            {
                var hb = bindings.FirstOrDefault(x => x.path.EndsWith("Hips") && x.propertyName == "m_LocalPosition.y");
                var hipsT = hb.path != null ? FindPath(model, hb.path) : null;
                if (hipsT != null)
                {
                    var hc = AnimationUtility.GetEditorCurve(src, hb);
                    // Петли — по среднему, атаки — по первому кадру (стойка перед ударом)
                    float mean = hc.keys.Length == 0 ? hipsT.localPosition.y : loop ? hc.keys.Average(k => k.value) : hc.keys[0].value;
                    float bind = hipsT.localPosition.y;
                    if (Mathf.Abs(bind - mean) > Mathf.Abs(bind) * 0.2f) hipsYOffset = bind - mean; // только явное расхождение экспорта
                    Debug.Log($"[EnemySetup] {outName}: hips in clip {mean:F3}, model {bind:F3} → offset {hipsYOffset:F3}");
                }
            }
            foreach (var bd in bindings)
            {
                var target = FindPath(model, bd.path);
                if (target == null) continue;
                // Чужой риг: только повороты, позиции костей (и таза) — свои, иначе пропорции поплывут
                if (!ownRig && !bd.propertyName.StartsWith("m_LocalRotation") && !bd.propertyName.StartsWith("localEulerAngles")) continue;
                // Свой риг: масштаб не трогаем
                if (bd.propertyName.StartsWith("m_LocalScale")) continue;
                var curve = AnimationUtility.GetEditorCurve(src, bd);
                if (hipsYOffset != 0f && bd.path.EndsWith("Hips") && bd.propertyName == "m_LocalPosition.y")
                {
                    var keys = curve.keys;
                    for (int k = 0; k < keys.Length; k++) keys[k].value += hipsYOffset;
                    curve.keys = keys;
                }
                var nb = EditorCurveBinding.FloatCurve(ResolvePath(model, target), typeof(Transform), bd.propertyName);
                AnimationUtility.SetEditorCurve(clip, nb, curve);
            }
            var s = AnimationUtility.GetAnimationClipSettings(clip);
            s.loopTime = loop;
            AnimationUtility.SetAnimationClipSettings(clip, s);
            clip.EnsureQuaternionContinuity();
            string path = $"{OutDir}/{outName}.anim";
            return SaveClipInPlace(clip, path);
        }
        return null;
    }

    /// <summary>
    /// Пустой контроллер по пути. Существующий очищается НА МЕСТЕ: если удалить и создать заново, GUID останется прежним,
    /// а префабы в памяти редактора продолжат держать уничтоженный объект — у заспавненных NPC контроллер окажется пустым.
    /// </summary>
    public static AnimatorController FreshController(string path)
    {
        var ctrl = AssetDatabase.LoadAssetAtPath<AnimatorController>(path);
        if (ctrl == null) { AssetDatabase.DeleteAsset(path); return AnimatorController.CreateAnimatorControllerAtPath(path); }
        foreach (var sub in AssetDatabase.LoadAllAssetsAtPath(path))
            if (sub != null && sub != ctrl) Object.DestroyImmediate(sub, true);
        ctrl.parameters = new AnimatorControllerParameter[0];
        var sm = new AnimatorStateMachine { name = "Base Layer", hideFlags = HideFlags.HideInHierarchy };
        AssetDatabase.AddObjectToAsset(sm, ctrl);
        ctrl.layers = new[] { new AnimatorControllerLayer { name = "Base Layer", stateMachine = sm, defaultWeight = 1f } };
        EditorUtility.SetDirty(ctrl);
        return ctrl;
    }

    /// <summary>Сохраняет клип по пути; существующий ассет перезаписывается на месте (ссылки на него остаются живыми).</summary>
    public static AnimationClip SaveClipInPlace(AnimationClip clip, string path)
    {
        var old = AssetDatabase.LoadAssetAtPath<AnimationClip>(path);
        if (old == null) { AssetDatabase.DeleteAsset(path); AssetDatabase.CreateAsset(clip, path); return clip; }
        EditorUtility.CopySerialized(clip, old);
        old.name = System.IO.Path.GetFileNameWithoutExtension(path);
        EditorUtility.SetDirty(old);
        Object.DestroyImmediate(clip);
        return old;
    }

    static bool IsOwnRig(string fbxPath, Transform model)
    {
        var src = PrefabUtility.GetCorrespondingObjectFromOriginalSource(model.gameObject);
        string modelPath = src != null ? AssetDatabase.GetAssetPath(src) : "";
        if (modelPath == fbxPath) return true;
        // Клипы из той же папки (один экспорт mixamo) считаем своим ригом
        return !string.IsNullOrEmpty(modelPath) &&
               System.IO.Path.GetDirectoryName(modelPath) == System.IO.Path.GetDirectoryName(fbxPath);
    }

    // Путь клипа может начинаться с другого имени корня — ищем по хвосту пути
    static Transform FindPath(Transform model, string path)
    {
        if (string.IsNullOrEmpty(path)) return null;
        var t = model.Find(path);
        if (t != null) return t;
        string leaf = path.Substring(path.LastIndexOf('/') + 1);
        return model.GetComponentsInChildren<Transform>(true).FirstOrDefault(x => x.name == leaf);
    }

    static string ResolvePath(Transform model, Transform target) => AnimationUtility.CalculateTransformPath(target, model);
}
