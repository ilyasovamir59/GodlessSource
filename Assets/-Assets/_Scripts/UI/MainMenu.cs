using System;
using UnityEngine;
using UnityEngine.EventSystems;
using UnityEngine.UI;

/// <summary>
/// Главное меню (MainMenuScene). Всё собирается кодом:
///   • название GODLESS, перед ним — череп (чуть закрывает название), плавно покачивается;
///   • перед черепом — три карты: Settings (слева), Play (в центре), Exit (справа);
///     при наведении карта плавно выходит вперёд, выпрямляется и меняет рисунок (Start2, Settings2, Exit2);
///   • Play — экран загрузки и Акт I, Settings — панель настроек, Exit — выход.
/// Рисунки — Resources/Menu. Музыка — MusicDirector (трек меню).
/// </summary>
public class MainMenu : MonoBehaviour
{
    public string gameScene = "StoryScene_Act1";
    [Tooltip("Dark veil over the 3D scene behind the menu")]
    [Range(0f, 1f)] public float veil = 0.55f;

    RectTransform skull, title, settingsRoot, cardsRoot;
    Canvas canvas;

    void Start()
    {
        Time.timeScale = 1f;
        Cursor.lockState = CursorLockMode.None;
        Cursor.visible = true;
        MenuKit.EnsureEventSystem();
        canvas = MenuKit.MakeCanvas("MainMenuCanvas", 100);
        var root = (RectTransform)canvas.transform;

        var v = MenuKit.Img("Veil", root, new Color(0.02f, 0.015f, 0.015f, veil));
        MenuKit.Stretch(v.rectTransform);

        // Название — за черепом
        var t = MenuKit.Txt("Title", root, 170, TextAnchor.MiddleCenter, new Color(0.93f, 0.88f, 0.78f));
        title = t.rectTransform;
        MenuKit.Place(title, new Vector2(0.5f, 1f), new Vector2(0f, -150f), new Vector2(1400f, 240f));
        t.text = "GODLESS";
        var o = t.gameObject.AddComponent<Outline>();
        o.effectColor = new Color(0f, 0f, 0f, 0.9f);
        o.effectDistance = new Vector2(4f, -4f);

        // Череп — перед названием, за картами
        var sk = MenuKit.Raw("Skull", root, Resources.Load<Texture2D>("Menu/Skull"));
        skull = sk.rectTransform;
        MenuKit.Place(skull, new Vector2(0.5f, 0.5f), new Vector2(0f, 90f), new Vector2(620f, 620f));

        // Карты
        cardsRoot = MenuKit.Rect("Cards", root);
        MenuKit.Stretch(cardsRoot);
        var size = new Vector2(275f, 440f);
        Card("Settings", new Vector2(-300f, -315f), -11f, size, () => ShowSettings(true));
        Card("Exit", new Vector2(300f, -315f), 11f, size, Quit);
        Card("Start", new Vector2(0f, -270f), 0f, size * 1.08f, Play);   // последняя — поверх остальных

        var hint = MenuKit.Txt("Version", root, 18, TextAnchor.LowerRight, new Color(1f, 1f, 1f, 0.35f));
        MenuKit.Place(hint.rectTransform, new Vector2(1f, 0f), new Vector2(-150f, 30f), new Vector2(280f, 30f));
        hint.text = "Fantasy Gamejam 2026";

        MusicDirector.Ensure();
        if (!introShown) { introShown = true; StartCoroutine(Intro()); }
    }

    // Заставка студии: чёрный экран, плавно появляется и гаснет «SoulFear» (один раз за запуск; клик или клавиша — пропустить)
    static bool introShown;
    [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.SubsystemRegistration)] static void ResetIntro() => introShown = false;

    System.Collections.IEnumerator Intro()
    {
        var c = MenuKit.MakeCanvas("Intro", 2000);
        var black = MenuKit.Img("Black", c.transform, Color.black);
        black.raycastTarget = true;
        MenuKit.Stretch(black.rectTransform);
        var t = MenuKit.Txt("Studio", c.transform, 110, TextAnchor.MiddleCenter, new Color(0.93f, 0.88f, 0.78f, 0f));
        MenuKit.Place(t.rectTransform, new Vector2(0.5f, 0.5f), Vector2.zero, new Vector2(1600f, 220f));
        t.text = "SoulFear";
        var g = c.gameObject.AddComponent<CanvasGroup>();
        bool Skip()
        {
            var kb = UnityEngine.InputSystem.Keyboard.current;
            var ms = UnityEngine.InputSystem.Mouse.current;
            return (kb != null && kb.anyKey.wasPressedThisFrame) || (ms != null && ms.leftButton.wasPressedThisFrame);
        }
        float[] phase = { 0.6f, 1.6f, 1.6f, 1.2f };   // пауза, появление, держится, исчезновение
        bool skipped = false;
        for (int p = 0; p < phase.Length && !skipped; p++)
            for (float k = 0f; k < 1f && !skipped; k += Time.unscaledDeltaTime / phase[p])
            {
                float a = p == 0 ? 0f : p == 1 ? k * k * (3f - 2f * k) : p == 2 ? 1f : 1f - k * k * (3f - 2f * k);
                t.color = new Color(0.93f, 0.88f, 0.78f, a);
                t.rectTransform.localScale = Vector3.one * (0.96f + 0.06f * ((p - 1 + k) / 3f));
                if (Skip()) skipped = true;
                yield return null;
            }
        t.color = new Color(0.93f, 0.88f, 0.78f, 0f);
        // Чёрный экран плавно открывает меню
        for (float k = 1f; k > 0f; k -= Time.unscaledDeltaTime / 1f) { g.alpha = k; yield return null; }
        Destroy(c.gameObject);
    }

    void Card(string tex, Vector2 pos, float tilt, Vector2 size, Action click)
    {
        var ri = MenuKit.Raw(tex, cardsRoot, Resources.Load<Texture2D>("Menu/" + tex));
        ri.raycastTarget = true;
        MenuKit.Place(ri.rectTransform, new Vector2(0.5f, 0.5f), pos, size);
        var c = ri.gameObject.AddComponent<MenuCard>();
        c.normal = ri.texture;
        c.hover = Resources.Load<Texture2D>("Menu/" + tex + "2");
        c.basePos = pos;
        c.baseTilt = tilt;
        c.onClick = click;
    }

    void Update()
    {
        float tm = Time.unscaledTime;
        if (skull != null)
        {
            skull.anchoredPosition = new Vector2(Mathf.Sin(tm * 0.45f) * 22f, 90f + Mathf.Sin(tm * 0.9f) * 8f);
            skull.localRotation = Quaternion.Euler(0f, 0f, Mathf.Sin(tm * 0.6f) * 3f);
        }
        if (title != null) title.anchoredPosition = new Vector2(0f, -150f + Mathf.Sin(tm * 0.5f + 1f) * 3f);
        var kb = UnityEngine.InputSystem.Keyboard.current;
        if (settingsRoot != null && settingsRoot.gameObject.activeSelf && kb != null && kb.escapeKey.wasPressedThisFrame) ShowSettings(false);
    }

    void Play()
    {
        if (LoadingScreen.Busy) return;
        LoadingScreen.Load(gameScene);
    }

    void ShowSettings(bool on)
    {
        if (settingsRoot == null) settingsRoot = MenuKit.BuildSettings(canvas.transform, () => ShowSettings(false));
        settingsRoot.gameObject.SetActive(on);
        settingsRoot.SetAsLastSibling();
    }

    static void Quit()
    {
#if UNITY_EDITOR
        UnityEditor.EditorApplication.isPlaying = false;
#else
        Application.Quit();
#endif
    }
}

/// <summary>Карта-кнопка меню: при наведении плавно выходит вперёд, выпрямляется и меняет рисунок.</summary>
public class MenuCard : MonoBehaviour, IPointerEnterHandler, IPointerExitHandler, IPointerClickHandler
{
    public Texture normal, hover;
    public Vector2 basePos;
    public float baseTilt;
    public Action onClick;
    bool over;
    float k, press;
    RawImage img;
    RectTransform rt;
    int baseIndex;

    void Start()
    {
        img = GetComponent<RawImage>();
        rt = (RectTransform)transform;
        baseIndex = transform.GetSiblingIndex();
    }

    public void OnPointerEnter(PointerEventData e)
    {
        over = true;
        transform.SetAsLastSibling();
        if (hover != null) img.texture = hover;
        if (Sfx.Has("card.draw")) Sfx.Play2D("card.draw", 0.5f);
    }

    public void OnPointerExit(PointerEventData e)
    {
        over = false;
        img.texture = normal;
    }

    public void OnPointerClick(PointerEventData e)
    {
        press = 1f;
        if (Sfx.Has("card.play")) Sfx.Play2D("card.play", 0.8f);
        onClick?.Invoke();
    }

    void Update()
    {
        float dt = Time.unscaledDeltaTime;
        k = Mathf.MoveTowards(k, over ? 1f : 0f, dt * 4.5f);
        press = Mathf.MoveTowards(press, 0f, dt * 4f);
        float e = k * k * (3f - 2f * k);
        rt.anchoredPosition = basePos + new Vector2(0f, 70f * e + Mathf.Sin(Time.unscaledTime * 2f + basePos.x) * 3f * (1f - e));
        rt.localRotation = Quaternion.Euler(0f, 0f, Mathf.Lerp(baseTilt, 0f, e) + Mathf.Sin(Time.unscaledTime * 9f) * 0.6f * e);
        rt.localScale = Vector3.one * (1f + 0.14f * e - 0.05f * press);
        // Ушёл курсор — карта возвращается на своё место в стопке (центральная остаётся сверху)
        if (!over && k <= 0f && transform.GetSiblingIndex() != baseIndex) transform.SetSiblingIndex(baseIndex);
    }
}
