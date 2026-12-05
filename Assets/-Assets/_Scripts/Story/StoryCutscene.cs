using System.Collections;
using System.Collections.Generic;
using UnityEngine;
using UnityEngine.Events;
using UnityEngine.InputSystem;

/// <summary>
/// Катсцена от третьего лица (заготовка под анимацию). Игрок отдаёт камеру, руки и оружие прячутся,
/// появляется модель героя (actor), камера идёт по планам (from → to за duration), с кинополосами и затемнением.
/// В конце управление возвращается туда, где игрок стоял. Space / Esc — пропустить.
///
/// Анимации пока нет: актёр стоит в позе, выставленной в сцене. Чтобы анимировать — добавь актёру
/// Animator Controller и укажи actorState: состояние проиграется со старта катсцены.
/// </summary>
public class StoryCutscene : MonoBehaviour
{
    [System.Serializable]
    public class Shot
    {
        public Transform from;
        [Tooltip("Optional: camera glides from 'from' to 'to'")]
        public Transform to;
        public float duration = 3.5f;
        [Tooltip("Optional subtitle or caption during this shot")]
        public string caption = "";
        [Tooltip("Camera keeps looking at the performer's head (position still glides from -> to)")]
        public bool lookAtActor;
        public Vector3 lookOffset = new Vector3(0f, -0.25f, 0f);
        [Tooltip("Sharp turn: the camera swings into this shot from the previous one instead of a cut")]
        public bool whipIn;
        public float whipTime = 0.35f;
        [Tooltip("The shot lasts until Release() is called (duration is then the time limit)")]
        public bool holdUntilReleased;
        [Tooltip("If 0 or more: the shot ends exactly when the performer starts this step (duration is then the time limit + 20 s)")]
        public int untilActorStep = -1;
        [Tooltip("Optional: SendMessage(startMessage) to this object when the shot starts")]
        public MonoBehaviour startTarget;
        public string startMessage = "";
    }

    public Shot[] shots = new Shot[0];
    [Tooltip("Third person hero model (hidden outside the cutscene)")]
    public GameObject actor;
    public Animator actorAnimator;
    public string actorState = "";
    [Tooltip("Optional: the actor walks, stands and kneels by its own steps from the start of the cutscene")]
    public CutsceneActor performer;
    public float fadeTime = 0.7f;
    public bool skippable = true;
    [Tooltip("Hero cannot be hurt during the cutscene")]
    public bool invulnerable = true;
    [Tooltip("Objective completed when the cutscene ends (quest id, objective id)")]
    public string completeQuest = "", completeObjective = "";
    public UnityEvent onFinished;

    public bool IsPlaying { get; private set; }
    public static StoryCutscene Current { get; private set; }

    bool skip, released;

    /// <summary>Закончить план с holdUntilReleased (например, когда закрылась дверь).</summary>
    public void Release() => released = true;

    void Awake()
    {
        if (actor != null) actor.SetActive(false);
    }

    public void Play()
    {
        if (IsPlaying || Current != null) return;
        StartCoroutine(Run());
    }

    IEnumerator Run()
    {
        var pc = FindFirstObjectByType<PlayerCombat>();
        if (pc == null || pc.Controller == null || shots.Length == 0) yield break;
        IsPlaying = true;
        Current = this;
        skip = false;
        var fpc = pc.Controller;
        var ui = StoryUI.Instance;
        Transform cam = pc.View;

        // Затемнение, пока камера уходит
        ui?.Fade(1f, fadeTime);
        if (invulnerable) pc.Status.SetFlag(StatusFlag.Invulnerable, 600f);
        if (pc.Weapon != null && pc.Weapon.IsDrawn) pc.SetWeaponDrawn(false);
        yield return Wait(fadeTime, false);

        // Где стоял игрок — туда вернётся
        var stand = new GameObject("CutsceneStandPoint").transform;
        stand.SetPositionAndRotation(fpc.transform.position, Quaternion.Euler(0f, fpc.transform.eulerAngles.y, 0f));
        Vector3 camLocalPos = cam.localPosition;
        Quaternion camLocalRot = cam.localRotation;

        fpc.EnterCutscene();
        pc.Arms?.EnterCutscene();
        var hidden = HideFirstPerson(pc);
        var hud = FindFirstObjectByType<CombatHUD>();
        var hudCanvas = hud != null ? hud.GetComponent<Canvas>() : null;
        if (hudCanvas != null) hudCanvas.enabled = false;

        if (actor != null) actor.SetActive(true);
        if (actorAnimator != null && actorAnimator.runtimeAnimatorController != null && !string.IsNullOrEmpty(actorState))
        {
            actorAnimator.enabled = true;
            actorAnimator.Play(actorState, 0, 0f);
        }
        if (performer != null) performer.Perform();
        ui?.SetLetterbox(true);
        released = false;
        Place(cam, shots[0].from, shots[0].from, 0f);
        if (shots[0].lookAtActor) Aim(cam, shots[0], 1f);
        ui?.Fade(0f, fadeTime);

        for (int i = 0; i < shots.Length && !skip; i++)
        {
            var s = shots[i];
            if (s.from == null) continue;
            if (!string.IsNullOrEmpty(s.caption)) ui?.ShowSubtitle("", s.caption, s.duration);
            if (s.startTarget != null && !string.IsNullOrEmpty(s.startMessage))
                s.startTarget.SendMessage(s.startMessage, SendMessageOptions.DontRequireReceiver);
            Vector3 prevPos = cam.position;
            Quaternion prevRot = cam.rotation;
            if (s.lookAtActor)
            {
                Place(cam, s.from, s.to != null ? s.to : s.from, 0f);
                Aim(cam, s, 1f);
                cam.SetPositionAndRotation(prevPos, prevRot);
            }
            float t = 0f;
            bool byActor = s.untilActorStep >= 0 && performer != null;
            while ((byActor ? (performer.CurrentStep < s.untilActorStep && performer.Busy && t < s.duration + 20f)
                            : (t < s.duration || (s.holdUntilReleased && !released && t < s.duration + 30f))) && !skip)
            {
                if (s.holdUntilReleased && released && t >= 0.5f) break;
                t += Time.deltaTime;
                Place(cam, s.from, s.to != null ? s.to : s.from, Mathf.Clamp01(t / s.duration));
                if (s.lookAtActor) Aim(cam, s, Time.deltaTime * 6f);
                if (s.whipIn && t < s.whipTime)
                {
                    // Резкий поворот: камера быстро «перебрасывается» из прошлого плана
                    float w = Mathf.Clamp01(t / s.whipTime);
                    float e = 1f - (1f - w) * (1f - w) * (1f - w);
                    cam.SetPositionAndRotation(Vector3.Lerp(prevPos, cam.position, e), Quaternion.Slerp(prevRot, cam.rotation, e));
                }
                if (skippable && SkipPressed()) skip = true;
                yield return null;
            }
            if (s.holdUntilReleased) released = false;
        }
        if (performer != null) performer.StopAllCoroutines();

        // Возврат
        ui?.Fade(1f, fadeTime * 0.8f);
        yield return Wait(fadeTime * 0.8f, false);
        ui?.SetLetterbox(false);
        if (actor != null) actor.SetActive(false);
        foreach (var r in hidden) if (r != null) r.enabled = true;
        if (hudCanvas != null) hudCanvas.enabled = true;
        cam.localPosition = camLocalPos;
        cam.localRotation = camLocalRot;
        fpc.ExitCutscene(0.05f, stand);
        pc.Arms?.ExitCutscene(0.3f);
        Destroy(stand.gameObject);
        yield return null;
        ui?.Fade(0f, fadeTime);
        if (invulnerable) pc.Status.ClearFlag(StatusFlag.Invulnerable);

        IsPlaying = false;
        Current = null;
        if (!string.IsNullOrEmpty(completeQuest) && QuestManager.Instance != null) QuestManager.Instance.CompleteObjective(completeQuest, completeObjective);
        onFinished?.Invoke();
    }

    static bool SkipPressed()
    {
        var kb = Keyboard.current;
        return kb != null && (kb.spaceKey.wasPressedThisFrame || kb.escapeKey.wasPressedThisFrame);
    }

    IEnumerator Wait(float seconds, bool canSkip)
    {
        float t = 0f;
        while (t < seconds) { t += Time.deltaTime; if (canSkip && SkipPressed()) skip = true; yield return null; }
    }

    Quaternion aimRot = Quaternion.identity;
    void Aim(Transform cam, Shot s, float blend)
    {
        if (performer == null) return;
        Vector3 to = performer.Head.position + s.lookOffset - cam.position;
        if (to.sqrMagnitude < 1e-4f) return;
        var want = Quaternion.LookRotation(to);
        aimRot = blend >= 1f ? want : Quaternion.Slerp(aimRot, want, Mathf.Clamp01(blend));
        cam.rotation = aimRot;
    }

    static void Place(Transform cam, Transform a, Transform b, float k)
    {
        float e = k * k * (3f - 2f * k);
        cam.SetPositionAndRotation(Vector3.Lerp(a.position, b.position, e), Quaternion.Slerp(a.rotation, b.rotation, e));
    }

    /// <summary>Руки, оружие и предмет в руке не должны попасть в кадр от третьего лица.</summary>
    static List<Renderer> HideFirstPerson(PlayerCombat pc)
    {
        var list = new List<Renderer>();
        void Hide(Transform root)
        {
            if (root == null) return;
            foreach (var r in root.GetComponentsInChildren<Renderer>())
                if (r.enabled) { r.enabled = false; list.Add(r); }
        }
        Hide(pc.View);
        if (pc.Arms != null) Hide(pc.Arms.armsRoot);
        if (pc.Weapon != null) Hide(pc.Weapon.transform);
        foreach (var r in pc.GetComponentsInChildren<Renderer>()) if (r.enabled) { r.enabled = false; list.Add(r); }
        return list;
    }

    void OnDrawGizmosSelected()
    {
        Gizmos.color = Color.cyan;
        foreach (var s in shots)
        {
            if (s.from != null) { Gizmos.DrawWireSphere(s.from.position, 0.15f); Gizmos.DrawRay(s.from.position, s.from.forward * 0.6f); }
            if (s.to != null && s.from != null) Gizmos.DrawLine(s.from.position, s.to.position);
        }
    }
}
