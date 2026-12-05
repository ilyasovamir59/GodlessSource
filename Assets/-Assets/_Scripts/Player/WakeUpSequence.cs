using UnityEngine;
using UnityEngine.Events;
using UnityEngine.InputSystem;

/// <summary>
/// Проигрывает анимацию пробуждения на Animator игрока, а затем плавно
/// передаёт управление FirstPersonController и PlayerArms.
///
/// Пока идёт анимация, контроллер не трогает трансформы. В конце:
///   1) Animator игрока выключается (поза последнего кадра остаётся),
///   2) игрок ставится на землю под камерой (или в standUpPoint),
///   3) камера за handoffBlendTime плавно «встаёт» в обычную позицию,
///   4) руки плавно переходят из позы пробуждения в rest/ходьбу.
/// </summary>
[DisallowMultipleComponent]
public class WakeUpSequence : MonoBehaviour
{
    [Header("References")]
    public Animator wakeAnimator;
    public FirstPersonController controller;
    public PlayerArms arms;

    [Header("Animation")]
    public bool playOnStart = true;
    [Tooltip("State name in the player Animator")]
    public string wakeStateName = "PlayerWaking";

    [Header("Control handover")]
    [Tooltip("Seconds the camera takes to rise from the wake-up pose to the player pose")]
    public float handoffBlendTime = 1.4f;
    [Tooltip("Seconds the arms take to blend from the wake-up pose to normal")]
    public float armsBlendTime = 0.8f;
    [Tooltip("Optional: where the player ends up standing (position + view direction). " +
             "Empty = stands right under the camera, facing where the camera looked.")]
    public Transform standUpPoint;

    [Header("Skip")]
    public bool skippable = false;

    public UnityEvent onWakeFinished;
    public bool IsPlaying { get; private set; }

    void Reset()
    {
        wakeAnimator = GetComponent<Animator>();
        controller = GetComponent<FirstPersonController>();
        arms = GetComponent<PlayerArms>();
    }

    void Awake()
    {
        if (wakeAnimator == null) wakeAnimator = GetComponent<Animator>();
        if (controller == null) controller = GetComponent<FirstPersonController>();
        if (arms == null) arms = GetComponent<PlayerArms>();
    }

    void Start()
    {
        if (playOnStart) Play();
        else if (wakeAnimator != null) wakeAnimator.enabled = false;
    }

    public void Play()
    {
        if (wakeAnimator == null || wakeAnimator.runtimeAnimatorController == null)
        {
            Debug.LogWarning("[WakeUpSequence] No Animator with a controller, skipping wake-up.", this);
            return;
        }

        controller?.EnterCutscene();
        arms?.EnterCutscene();

        wakeAnimator.enabled = true;
        int hash = Animator.StringToHash(wakeStateName);
        if (wakeAnimator.HasState(0, hash)) wakeAnimator.Play(hash, 0, 0f);
        IsPlaying = true;
    }

    public void Skip()
    {
        if (!IsPlaying) return;
        // Перематываем в конец: поза последнего кадра применится, и в следующем кадре сработает Finish
        var st = wakeAnimator.GetCurrentAnimatorStateInfo(0);
        wakeAnimator.Play(st.fullPathHash, 0, 1f);
    }

    void Update()
    {
        if (!IsPlaying) return;

        if (skippable)
        {
            var kb = Keyboard.current;
            var pad = Gamepad.current;
            if ((kb != null && (kb.spaceKey.wasPressedThisFrame || kb.enterKey.wasPressedThisFrame)) ||
                (pad != null && pad.buttonSouth.wasPressedThisFrame))
                Skip();
        }

        if (wakeAnimator.IsInTransition(0)) return;
        var state = wakeAnimator.GetCurrentAnimatorStateInfo(0);
        // Если клип зациклен, заканчиваем на кадр раньше, чтобы не мелькнул первый кадр
        float lookahead = state.loop && state.length > 0f ? Time.deltaTime / state.length : 0f;
        if (state.normalizedTime + lookahead >= 1f) Finish();
    }

    void Finish()
    {
        IsPlaying = false;
        // Трансформы сохраняют позу последнего кадра — от неё и строим переход
        wakeAnimator.enabled = false;

        arms?.ExitCutscene(armsBlendTime);
        controller?.ExitCutscene(handoffBlendTime, standUpPoint);
        onWakeFinished?.Invoke();
    }
}
