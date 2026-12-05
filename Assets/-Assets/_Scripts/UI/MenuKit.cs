using System;
using UnityEngine;
using UnityEngine.EventSystems;
using UnityEngine.InputSystem.UI;
using UnityEngine.UI;

/// <summary>
/// Общие детали меню (главное меню, пауза): холст, текст, кнопка, панель настроек.
/// Тексты — только символы шрифта DoodleCry (латиница, цифры, ( ) + , - . : ; = ? ! « »).
/// </summary>
public static class MenuKit
{
    public static readonly Color Ink = new Color(0.95f, 0.9f, 0.8f);
    public static readonly Color Accent = new Color(1f, 0.62f, 0.3f);
    public static readonly Color Panel = new Color(0.04f, 0.03f, 0.03f, 0.88f);

    public static Canvas MakeCanvas(string name, int order, bool dontDestroy = false)
    {
        var go = new GameObject(name, typeof(RectTransform));
        if (dontDestroy) UnityEngine.Object.DontDestroyOnLoad(go);
        var c = go.AddComponent<Canvas>();
        c.renderMode = RenderMode.ScreenSpaceOverlay;
        c.sortingOrder = order;
        var sc = go.AddComponent<CanvasScaler>();
        sc.uiScaleMode = CanvasScaler.ScaleMode.ScaleWithScreenSize;
        sc.referenceResolution = new Vector2(1920f, 1080f);
        sc.matchWidthOrHeight = 0.5f;
        go.AddComponent<GraphicRaycaster>();
        return c;
    }

    public static void EnsureEventSystem()
    {
        if (UnityEngine.Object.FindFirstObjectByType<EventSystem>() != null) return;
        new GameObject("EventSystem", typeof(EventSystem), typeof(InputSystemUIInputModule));
    }

    public static RectTransform Rect(string n, Transform parent)
    {
        var go = new GameObject(n, typeof(RectTransform));
        go.transform.SetParent(parent, false);
        return (RectTransform)go.transform;
    }

    public static void Stretch(RectTransform rt)
    {
        rt.anchorMin = Vector2.zero; rt.anchorMax = Vector2.one;
        rt.offsetMin = rt.offsetMax = Vector2.zero;
    }

    public static void Place(RectTransform rt, Vector2 anchor, Vector2 pos, Vector2 size)
    {
        rt.anchorMin = rt.anchorMax = anchor;
        rt.pivot = new Vector2(0.5f, 0.5f);
        rt.anchoredPosition = pos;
        rt.sizeDelta = size;
    }

    public static Image Img(string n, Transform parent, Color c)
    {
        var img = Rect(n, parent).gameObject.AddComponent<Image>();
        img.color = c;
        img.raycastTarget = false;
        return img;
    }

    public static RawImage Raw(string n, Transform parent, Texture tex)
    {
        var ri = Rect(n, parent).gameObject.AddComponent<RawImage>();
        ri.texture = tex;
        ri.raycastTarget = false;
        return ri;
    }

    public static Text Txt(string n, Transform parent, int size, TextAnchor anchor, Color c)
    {
        var t = Rect(n, parent).gameObject.AddComponent<Text>();
        t.font = GameFont.Get();
        t.fontSize = GameFont.Size(size);
        t.alignment = anchor;
        t.color = c;
        t.raycastTarget = false;
        t.horizontalOverflow = HorizontalWrapMode.Overflow;
        t.verticalOverflow = VerticalWrapMode.Overflow;
        var sh = t.gameObject.AddComponent<Shadow>();
        sh.effectColor = new Color(0f, 0f, 0f, 0.85f);
        sh.effectDistance = new Vector2(2f, -2f);
        return t;
    }

    /// <summary>Текстовая кнопка: подсветка при наведении.</summary>
    public static Button TextButton(string n, Transform parent, string label, int size, Vector2 pos, Vector2 boxSize, Action onClick)
    {
        var bg = Img(n, parent, Color.white);
        bg.raycastTarget = true;
        Place(bg.rectTransform, new Vector2(0.5f, 0.5f), pos, boxSize);
        var b = bg.gameObject.AddComponent<Button>();
        var cb = b.colors;
        cb.normalColor = new Color(1f, 1f, 1f, 0.07f);
        cb.highlightedColor = new Color(1f, 0.6f, 0.3f, 0.35f);
        cb.pressedColor = new Color(1f, 0.45f, 0.2f, 0.55f);
        cb.selectedColor = cb.normalColor;
        cb.colorMultiplier = 1f;
        cb.fadeDuration = 0.08f;
        b.colors = cb;
        b.targetGraphic = bg;
        var t = Txt("Label", bg.rectTransform, size, TextAnchor.MiddleCenter, Ink);
        Stretch(t.rectTransform);
        t.text = label;
        b.onClick.AddListener(() => { onClick?.Invoke(); });
        return b;
    }

    // ===================== Настройки =====================
    /// <summary>Панель настроек: строки «название  « значение »». onBack — кнопка Back (и Escape).</summary>
    public static RectTransform BuildSettings(Transform parent, Action onBack)
    {
        GameSettings.Load();
        var root = Rect("Settings", parent);
        Stretch(root);
        var dim = Img("Dim", root, new Color(0f, 0f, 0f, 0.6f));
        dim.raycastTarget = true;
        Stretch(dim.rectTransform);
        var panel = Img("Panel", root, Panel);
        Place(panel.rectTransform, new Vector2(0.5f, 0.5f), Vector2.zero, new Vector2(900f, 760f));
        var title = Txt("Title", panel.rectTransform, 44, TextAnchor.MiddleCenter, Accent);
        Place(title.rectTransform, new Vector2(0.5f, 1f), new Vector2(0f, -55f), new Vector2(800f, 70f));
        title.text = "Settings";

        float y = 230f;
        void Row(string label, Func<string> value, Action<int> change)
        {
            var l = Txt(label, panel.rectTransform, 26, TextAnchor.MiddleLeft, Ink);
            Place(l.rectTransform, new Vector2(0.5f, 0.5f), new Vector2(-200f, y), new Vector2(400f, 50f));
            l.text = label;
            var v = Txt(label + " value", panel.rectTransform, 26, TextAnchor.MiddleCenter, Accent);
            Place(v.rectTransform, new Vector2(0.5f, 0.5f), new Vector2(230f, y), new Vector2(260f, 50f));
            v.text = value();
            TextButton(label + " less", panel.rectTransform, "«", 30, new Vector2(70f, y), new Vector2(56f, 48f), () => { change(-1); v.text = value(); GameSettings.Apply(); GameSettings.Save(); });
            TextButton(label + " more", panel.rectTransform, "»", 30, new Vector2(390f, y), new Vector2(56f, 48f), () => { change(1); v.text = value(); GameSettings.Apply(); GameSettings.Save(); });
            y -= 62f;
        }
        string Bar(int v) => v.ToString() + " - 10";
        Row("Master volume", () => Bar(GameSettings.Master), d => GameSettings.Master = Mathf.Clamp(GameSettings.Master + d, 0, 10));
        Row("Music", () => Bar(GameSettings.Music), d => GameSettings.Music = Mathf.Clamp(GameSettings.Music + d, 0, 10));
        Row("Sounds", () => Bar(GameSettings.Sounds), d => GameSettings.Sounds = Mathf.Clamp(GameSettings.Sounds + d, 0, 10));
        Row("Graphics", () =>
        {
            var names = QualitySettings.names;
            int q = Mathf.Clamp(GameSettings.Quality < 0 ? QualitySettings.GetQualityLevel() : GameSettings.Quality, 0, names.Length - 1);
            return Clean(names[q]);
        }, d =>
        {
            int q = GameSettings.Quality < 0 ? QualitySettings.GetQualityLevel() : GameSettings.Quality;
            GameSettings.Quality = Mathf.Clamp(q + d, 0, QualitySettings.names.Length - 1);
        });
        Row("Resolution", () =>
        {
            var res = GameSettings.Resolutions;
            if (GameSettings.Resolution < 0 || GameSettings.Resolution >= res.Length) return Screen.width + " x " + Screen.height;
            return res[GameSettings.Resolution].width + " x " + res[GameSettings.Resolution].height;
        }, d =>
        {
            var res = GameSettings.Resolutions;
            if (res.Length == 0) return;
            int cur = GameSettings.Resolution;
            if (cur < 0) { cur = res.Length - 1; for (int i = 0; i < res.Length; i++) if (res[i].width == Screen.width && res[i].height == Screen.height) cur = i; }
            GameSettings.Resolution = Mathf.Clamp(cur + d, 0, res.Length - 1);
        });
        Row("Fullscreen", () => GameSettings.Fullscreen ? "On" : "Off", d => GameSettings.Fullscreen = !GameSettings.Fullscreen);
        Row("VSync", () => GameSettings.VSync ? "On" : "Off", d => GameSettings.VSync = !GameSettings.VSync);
        Row("Mouse", () => GameSettings.Sensitivity.ToString(), d => GameSettings.Sensitivity = Mathf.Clamp(GameSettings.Sensitivity + d, 1, 25));

        TextButton("Back", panel.rectTransform, "Back", 34, new Vector2(0f, -320f), new Vector2(260f, 64f), () => onBack?.Invoke());
        return root;
    }

    /// <summary>Только символы шрифта: имена уровней качества вроде «Very High» оставляем, прочее убираем.</summary>
    static string Clean(string s)
    {
        var sb = new System.Text.StringBuilder();
        foreach (char c in s) if (char.IsLetterOrDigit(c) || c == ' ' || c == '-' || c == '.') sb.Append(c);
        return sb.ToString();
    }
}
