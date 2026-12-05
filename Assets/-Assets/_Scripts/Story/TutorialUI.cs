using System.Collections;
using System.Collections.Generic;
using UnityEngine;
using UnityEngine.InputSystem;
using UnityEngine.UI;

/// <summary>
/// Окно обучения: игра останавливается (timeScale 0), поверх затемнение и пергамент с заголовком и текстом,
/// внизу «Space - continue». Несколько страниц подряд листаются пробелом.
/// Пока окно открыто — герой не двигается, не бьёт и не играет карты.
/// Создаётся само при первом вызове Show.
/// </summary>
public class TutorialUI : MonoBehaviour
{
    public struct Page
    {
        public string title, text;
        public Page(string title, string text) { this.title = title; this.text = text; }
    }

    public static TutorialUI Instance { get; private set; }
    public static bool Showing => Instance != null && Instance.showing;

    readonly Queue<Page> queue = new Queue<Page>();
    bool showing;
    float openedAt, savedScale = 1f;
    CanvasGroup group;
    RectTransform panel;
    Text title, body, hint, pageText;
    Font font;
    PlayerCombat player;
    CardCombatController cards;
    bool savedCanMove, savedCanLook, cardsWereEnabled, combatWasEnabled;
    int pageIndex, pageCount;

    public static TutorialUI Ensure()
    {
        if (Instance != null) return Instance;
        var go = new GameObject("TutorialUI", typeof(RectTransform));
        return go.AddComponent<TutorialUI>();
    }

    /// <summary>Показать страницы (по одной на пробел). Если окно уже открыто — добавятся в конец.</summary>
    public static void Show(params Page[] pages)
    {
        var ui = Ensure();
        foreach (var p in pages) ui.queue.Enqueue(p);
        if (!ui.showing) ui.Open();
        else ui.pageCount += pages.Length;
    }

    /// <summary>Для корутин: ждать, пока игрок не дочитает все страницы.</summary>
    public static IEnumerator WaitClosed()
    {
        while (Showing) yield return null;
    }

    void Awake()
    {
        Instance = this;
        font = GameFont.Get();
        Build();
        group.alpha = 0f;
        gameObject.SetActive(true);
    }

    void OnDestroy()
    {
        if (Instance == this) Instance = null;
        if (showing) Time.timeScale = 1f;
    }

    void Open()
    {
        if (queue.Count == 0) return;
        player = FindFirstObjectByType<PlayerCombat>();
        cards = player != null ? player.GetComponent<CardCombatController>() : null;
        showing = true;
        pageIndex = 0;
        pageCount = queue.Count;
        Lock(true);
        Next();
    }

    void Next()
    {
        var p = queue.Dequeue();
        pageIndex++;
        title.text = p.title;
        body.text = p.text;
        // Длинный текст — окно растёт вниз, чтобы текст не налезал на подсказку
        body.rectTransform.sizeDelta = new Vector2(760f, 270f);
        float h = Mathf.Max(270f, body.preferredHeight + 12f);
        body.rectTransform.sizeDelta = new Vector2(760f, h);
        panel.sizeDelta = new Vector2(860f, 440f + (h - 270f));
        pageText.text = pageCount > 1 ? $"{pageIndex} of {pageCount}" : "";
        hint.text = queue.Count > 0 ? "Space - next" : "Space - continue";
        openedAt = Time.unscaledTime;
        if (Sfx.Has(SoundKeys.ChestOpen)) Sfx.Play2D(SoundKeys.ChestOpen, 0.25f);
    }

    void Close()
    {
        showing = false;
        Lock(false);
        Time.timeScale = savedScale;
    }

    void Lock(bool on)
    {
        var c = player != null ? player.Controller : null;
        if (on)
        {
            if (c != null) { savedCanMove = c.canMove; savedCanLook = c.canLook; c.canMove = false; c.canLook = false; }
            if (cards != null) { cardsWereEnabled = cards.enabled; cards.enabled = false; }
            if (player != null) { combatWasEnabled = player.enabled; player.enabled = false; }
        }
        else
        {
            if (c != null && savedCanMove && (player == null || !player.Health.IsDead)) c.canMove = true;
            if (c != null && savedCanLook) c.canLook = true;
            if (cards != null && cardsWereEnabled) cards.enabled = true;
            if (player != null && combatWasEnabled) player.enabled = true;
        }
    }

    void Update()
    {
        float target = showing ? 1f : 0f;
        group.alpha = Mathf.MoveTowards(group.alpha, target, Time.unscaledDeltaTime * 6f);
        group.blocksRaycasts = showing;
        if (!showing) return;

        Time.timeScale = 0f;   // и поверх замедлений от ударов
        float k = Mathf.Clamp01((Time.unscaledTime - openedAt) / 0.25f);
        panel.localScale = Vector3.one * Mathf.Lerp(0.94f, 1f, k * k * (3f - 2f * k));

        var kb = Keyboard.current;
        // Небольшая задержка, чтобы окно не пролистнули случайным нажатием
        if (kb == null || Time.unscaledTime - openedAt < 0.35f) return;
        if (kb.spaceKey.wasPressedThisFrame || kb.enterKey.wasPressedThisFrame)
        {
            if (queue.Count > 0) Next();
            else Close();
        }
    }

    // ===================== Построение =====================
    void Build()
    {
        var canvas = gameObject.AddComponent<Canvas>();
        canvas.renderMode = RenderMode.ScreenSpaceOverlay;
        canvas.sortingOrder = 80;
        var scaler = gameObject.AddComponent<CanvasScaler>();
        scaler.uiScaleMode = CanvasScaler.ScaleMode.ScaleWithScreenSize;
        scaler.referenceResolution = new Vector2(1920f, 1080f);
        scaler.matchWidthOrHeight = 0.5f;
        gameObject.AddComponent<GraphicRaycaster>();
        group = gameObject.AddComponent<CanvasGroup>();

        var dim = Img("Dim", transform, new Color(0f, 0f, 0f, 0.55f));
        Stretch(dim.rectTransform);

        panel = Rect("Panel", transform);
        panel.anchorMin = panel.anchorMax = new Vector2(0.5f, 0.5f);
        panel.sizeDelta = new Vector2(860f, 440f);
        panel.anchoredPosition = new Vector2(0f, 40f);
        var bg = Img("Bg", panel, new Color(0.09f, 0.065f, 0.045f, 0.97f));
        Stretch(bg.rectTransform);
        var parch = Img("Parchment", panel, new Color(0.76f, 0.66f, 0.5f, 1f));
        Stretch(parch.rectTransform);
        parch.rectTransform.offsetMin = new Vector2(10f, 10f);
        parch.rectTransform.offsetMax = new Vector2(-10f, -10f);
        var line = Img("Line", panel, new Color(0.35f, 0.22f, 0.12f, 0.8f));
        line.rectTransform.anchorMin = new Vector2(0.08f, 1f); line.rectTransform.anchorMax = new Vector2(0.92f, 1f);
        line.rectTransform.sizeDelta = new Vector2(0f, 2f);
        line.rectTransform.anchoredPosition = new Vector2(0f, -86f);

        var ink = new Color(0.16f, 0.09f, 0.04f);
        title = Txt("Title", panel, 34, TextAnchor.MiddleCenter, ink);
        Place(title.rectTransform, new Vector2(0f, -22f), new Vector2(780f, 60f));
        body = Txt("Body", panel, 21, TextAnchor.UpperLeft, ink);
        Place(body.rectTransform, new Vector2(0f, -104f), new Vector2(760f, 270f));
        body.lineSpacing = 1.1f;
        hint = Txt("Hint", panel, 18, TextAnchor.MiddleRight, new Color(0.3f, 0.18f, 0.08f));
        hint.rectTransform.anchorMin = hint.rectTransform.anchorMax = new Vector2(1f, 0f);
        hint.rectTransform.pivot = new Vector2(1f, 0f);
        hint.rectTransform.sizeDelta = new Vector2(400f, 40f);
        hint.rectTransform.anchoredPosition = new Vector2(-36f, 22f);
        pageText = Txt("Page", panel, 16, TextAnchor.MiddleLeft, new Color(0.3f, 0.18f, 0.08f, 0.8f));
        pageText.rectTransform.anchorMin = pageText.rectTransform.anchorMax = new Vector2(0f, 0f);
        pageText.rectTransform.pivot = new Vector2(0f, 0f);
        pageText.rectTransform.sizeDelta = new Vector2(300f, 40f);
        pageText.rectTransform.anchoredPosition = new Vector2(36f, 22f);
    }

    RectTransform Rect(string n, Transform parent)
    {
        var go = new GameObject(n, typeof(RectTransform));
        go.transform.SetParent(parent, false);
        return (RectTransform)go.transform;
    }

    Image Img(string n, Transform parent, Color c)
    {
        var img = Rect(n, parent).gameObject.AddComponent<Image>();
        img.color = c;
        return img;
    }

    Text Txt(string n, Transform parent, int size, TextAnchor anchor, Color c)
    {
        var t = Rect(n, parent).gameObject.AddComponent<Text>();
        t.font = font;
        t.fontSize = GameFont.Size(size);
        t.alignment = anchor;
        t.color = c;
        t.supportRichText = true;
        t.horizontalOverflow = HorizontalWrapMode.Wrap;
        t.verticalOverflow = VerticalWrapMode.Overflow;
        t.raycastTarget = false;
        return t;
    }

    static void Place(RectTransform rt, Vector2 top, Vector2 size)
    {
        rt.anchorMin = rt.anchorMax = new Vector2(0.5f, 1f);
        rt.pivot = new Vector2(0.5f, 1f);
        rt.sizeDelta = size;
        rt.anchoredPosition = top;
    }

    static void Stretch(RectTransform rt)
    {
        rt.anchorMin = Vector2.zero; rt.anchorMax = Vector2.one;
        rt.offsetMin = rt.offsetMax = Vector2.zero;
    }
}
