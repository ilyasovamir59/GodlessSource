using UnityEngine;
using UnityEngine.InputSystem;
using UnityEngine.UI;

/// <summary>
/// Пауза в игре: Escape, когда не открыто другое окно (сумка, журнал, колода, обучение) и не идёт катсцена.
/// Время стоит, звук на паузе. Continue, Settings, Main menu, Exit. Создаётся сама в сценах с игроком.
/// </summary>
public class PauseMenu : MonoBehaviour
{
    public static bool Paused { get; private set; }
    public string menuScene = "MainMenuScene";

    FirstPersonController controller;
    Canvas canvas;
    RectTransform panel, settings;
    bool uiWasOpen;
    float prevScale = 1f;

    [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.AfterSceneLoad)]
    static void AutoCreate()
    {
        UnityEngine.SceneManagement.SceneManager.sceneLoaded += (s, m) => TryCreate();
        TryCreate();
    }

    static void TryCreate()
    {
        Paused = false;
        if (FindFirstObjectByType<PauseMenu>() != null) return;
        if (FindFirstObjectByType<FirstPersonController>() == null) return;
        new GameObject("PauseMenu").AddComponent<PauseMenu>();
    }

    void Start()
    {
        controller = FindFirstObjectByType<FirstPersonController>();
        canvas = MenuKit.MakeCanvas("PauseCanvas", 900);
        canvas.transform.SetParent(transform, false);
        var root = (RectTransform)canvas.transform;
        var dim = MenuKit.Img("Dim", root, new Color(0f, 0f, 0f, 0.65f));
        dim.raycastTarget = true;
        MenuKit.Stretch(dim.rectTransform);
        panel = MenuKit.Rect("Panel", root);
        MenuKit.Stretch(panel);
        var sk = MenuKit.Raw("Skull", panel, Resources.Load<Texture2D>("Menu/Skull"));
        MenuKit.Place(sk.rectTransform, new Vector2(0.5f, 0.5f), new Vector2(0f, 250f), new Vector2(260f, 260f));
        sk.color = new Color(1f, 1f, 1f, 0.8f);
        var t = MenuKit.Txt("Title", panel, 64, TextAnchor.MiddleCenter, MenuKit.Accent);
        MenuKit.Place(t.rectTransform, new Vector2(0.5f, 0.5f), new Vector2(0f, 95f), new Vector2(800f, 90f));
        t.text = "Paused";
        MenuKit.TextButton("Continue", panel, "Continue", 36, new Vector2(0f, 0f), new Vector2(340f, 66f), () => SetPaused(false));
        MenuKit.TextButton("Settings", panel, "Settings", 36, new Vector2(0f, -80f), new Vector2(340f, 66f), () => ShowSettings(true));
        MenuKit.TextButton("Menu", panel, "Main menu", 36, new Vector2(0f, -160f), new Vector2(340f, 66f), ToMenu);
        MenuKit.TextButton("Exit", panel, "Exit game", 36, new Vector2(0f, -240f), new Vector2(340f, 66f), Quit);
        canvas.gameObject.SetActive(false);
    }

    void Update()
    {
        var kb = Keyboard.current;
        bool uiOpen = controller != null && controller.uiOpen;
        if (kb != null && kb.escapeKey.wasPressedThisFrame)
        {
            if (Paused)
            {
                if (settings != null && settings.gameObject.activeSelf) ShowSettings(false);
                else SetPaused(false);
            }
            else if (!uiWasOpen && !uiOpen && !TutorialUI.Showing && !LoadingScreen.Busy
                     && (controller == null || !controller.InCutscene)
                     && (InventoryUI.Instance == null || !InventoryUI.Instance.IsOpen))
                SetPaused(true);
        }
        uiWasOpen = uiOpen && !Paused;
    }

    void LateUpdate()
    {
        // Окно, закрывшееся этим же Escape, не должно сразу открыть паузу
        if (!Paused) uiWasOpen = controller != null && controller.uiOpen;
    }

    public void SetPaused(bool on)
    {
        if (Paused == on) return;
        Paused = on;
        canvas.gameObject.SetActive(on);
        if (on) { prevScale = Time.timeScale > 0f ? Time.timeScale : 1f; Time.timeScale = 0f; }
        else Time.timeScale = prevScale;
        AudioListener.pause = on;
        if (controller != null) controller.uiOpen = on;
        Cursor.lockState = on ? CursorLockMode.None : CursorLockMode.Locked;
        Cursor.visible = on;
        if (!on) ShowSettings(false);
        if (on) MenuKit.EnsureEventSystem();
    }

    void ShowSettings(bool on)
    {
        if (on && settings == null) settings = MenuKit.BuildSettings(canvas.transform, () => ShowSettings(false));
        if (settings == null) return;
        settings.gameObject.SetActive(on);
        panel.gameObject.SetActive(!on);
    }

    void ToMenu()
    {
        Paused = false;
        AudioListener.pause = false;
        Time.timeScale = 1f;
        LoadingScreen.Load(menuScene);
    }

    static void Quit()
    {
#if UNITY_EDITOR
        UnityEditor.EditorApplication.isPlaying = false;
#else
        Application.Quit();
#endif
    }

    void OnDestroy()
    {
        if (Paused) { Time.timeScale = 1f; AudioListener.pause = false; Paused = false; }
    }
}
