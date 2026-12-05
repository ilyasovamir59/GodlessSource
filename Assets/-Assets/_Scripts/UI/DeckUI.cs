using System.Collections.Generic;
using UnityEngine;
using UnityEngine.InputSystem;
using UnityEngine.UI;

/// <summary>
/// Просмотр колоды (K): все карты героя сеткой — арт, название, стоимость, описание, тип.
/// Запечатанные карты (CardCombatController.Sealed) показаны тёмными с пометкой: в бою их пока нет.
/// Внизу — сколько карт в доборе, в руке и в сбросе текущего боя.
/// </summary>
public class DeckUI : MonoBehaviour
{
    public static DeckUI Instance { get; private set; }
    public static bool IsOpen => Instance != null && Instance.open;
    /// <summary>Пока true — колода не открывается (начало обучения).</summary>
    public static bool Locked;
    /// <summary>true — открыли, false — закрыли.</summary>
    public static event System.Action<bool> OnToggled;

    public Color inkColor = new Color(0.13f, 0.08f, 0.04f);

    // Зоны шаблона карты (как в CombatHUD): x0, yTop0, x1, yTop1
    static readonly Vector4 ZName = new Vector4(0.08f, 0.035f, 0.92f, 0.105f);
    static readonly Vector4 ZCost = new Vector4(0.74f, 0.15f, 0.93f, 0.29f);
    static readonly Vector4 ZDesc = new Vector4(0.31f, 0.615f, 0.925f, 0.955f);
    static readonly Vector4 ZType = new Vector4(0.08f, 0.885f, 0.30f, 0.955f);

    class Cell
    {
        public RectTransform root;
        public RawImage art, crossFist, crossShield;
        public Text name, cost, desc, type, seal;
        public Image sealBg;
    }

    PlayerCombat player;
    CardCombatController cards;
    Font font;
    bool open, movedLocked;
    CanvasGroup group;
    RectTransform grid;
    Text header, footer;
    readonly List<Cell> cells = new List<Cell>();

    void Awake()
    {
        Instance = this;
        font = GameFont.Get();
        Build();
        group.alpha = 0f;
        grid.gameObject.SetActive(false);
    }

    void OnDestroy() { if (Instance == this) Instance = null; }

    void Start()
    {
        player = FindFirstObjectByType<PlayerCombat>();
        cards = player != null ? player.GetComponent<CardCombatController>() : null;
    }

    void Update()
    {
        var kb = Keyboard.current;
        if (kb != null && !TutorialUI.Showing)
        {
            if (open && (kb.kKey.wasPressedThisFrame || kb.escapeKey.wasPressedThisFrame)) SetOpen(false);
            else if (!open && kb.kKey.wasPressedThisFrame && CanOpen()) SetOpen(true);
        }
        group.alpha = Mathf.MoveTowards(group.alpha, open ? 1f : 0f, Time.unscaledDeltaTime * 8f);
        if (!open && group.alpha <= 0f && grid.gameObject.activeSelf) grid.gameObject.SetActive(false);
    }

    bool CanOpen()
    {
        if (Locked || player == null || cards == null || player.Health.IsDead) return false;
        var c = player.Controller;
        if (c != null && (c.InCutscene || c.uiOpen)) return false;   // другое окно уже открыто
        return Cursor.lockState == CursorLockMode.Locked;
    }

    public void SetOpen(bool value)
    {
        if (open == value) return;
        open = value;
        var c = player != null ? player.Controller : null;
        if (open)
        {
            Refresh();
            grid.gameObject.SetActive(true);
            if (c != null) { c.uiOpen = true; movedLocked = c.canMove; c.canMove = false; c.LockCursor(false); }
        }
        else if (c != null)
        {
            c.uiOpen = false;
            if (movedLocked && !player.Health.IsDead) c.canMove = true;
            c.LockCursor(true);
        }
        // Рука и полоски боя не должны просвечивать поверх колоды
        var hud = FindFirstObjectByType<CombatHUD>();
        var hudCanvas = hud != null ? hud.GetComponent<Canvas>() : null;
        if (hudCanvas != null && !(c != null && c.InCutscene)) hudCanvas.enabled = !open;
        OnToggled?.Invoke(open);
    }

    void Refresh()
    {
        var list = new List<CardInstance>(cards.Collection);
        // Сначала играемые, потом запечатанные; внутри — по типу и имени
        list.Sort((a, b) =>
        {
            int sa = cards.Sealed.Contains(a) ? 1 : 0, sb = cards.Sealed.Contains(b) ? 1 : 0;
            if (sa != sb) return sa - sb;
            if (a.Type != b.Type) return a.Type.CompareTo(b.Type);
            return string.CompareOrdinal(a.Name, b.Name);
        });

        // Размер карт подбирается так, чтобы вся колода влезла на экран
        int n = Mathf.Max(1, list.Count);
        Vector2 area = new Vector2(1680f, 820f);
        float best = 60f; int cols = 1;
        for (int cc = 1; cc <= 12; cc++)
        {
            int rows = Mathf.CeilToInt(n / (float)cc);
            float w = Mathf.Min((area.x - (cc - 1) * 14f) / cc, ((area.y - (rows - 1) * 14f) / rows) / 1.6f);
            if (w > best) { best = w; cols = cc; }
        }
        best = Mathf.Min(best, 190f);
        Vector2 size = new Vector2(best, best * 1.6f);

        while (cells.Count < list.Count) cells.Add(BuildCell());
        int rowsUsed = Mathf.CeilToInt(n / (float)cols);
        float totalW = cols * size.x + (cols - 1) * 14f;
        float totalH = rowsUsed * size.y + (rowsUsed - 1) * 14f;
        for (int i = 0; i < cells.Count; i++)
        {
            var cell = cells[i];
            bool on = i < list.Count;
            cell.root.gameObject.SetActive(on);
            if (!on) continue;
            int r = i / cols, col = i % cols;
            int inRow = Mathf.Min(cols, list.Count - r * cols);
            float rowW = inRow * size.x + (inRow - 1) * 14f;
            cell.root.sizeDelta = size;
            cell.root.anchoredPosition = new Vector2(-rowW * 0.5f + size.x * 0.5f + col * (size.x + 14f),
                                                     totalH * 0.5f - size.y * 0.5f - r * (size.y + 14f));
            Fill(cell, list[i], size.x / 160f);
        }

        int sealedCount = cards.Sealed.Count;
        header.text = $"Deck   {list.Count} cards" + (sealedCount > 0 ? $"   ({sealedCount} sealed)" : "");
        var d = cards.Deck;
        footer.text = cards.InCombat
            ? $"In battle:  draw pile {d.drawPile.Count}   hand {d.hand.Count}   discard {d.discardPile.Count}        K or Esc - close"
            : "K or Esc - close";
    }

    void Fill(Cell cell, CardInstance c, float k)
    {
        bool sealedCard = cards.Sealed.Contains(c);
        cell.art.texture = c.definition.art;
        Color tint = c.Type == CardType.Curse ? new Color(0.82f, 0.7f, 0.9f)
                   : c.Type == CardType.Junk ? new Color(0.85f, 0.85f, 0.82f) : Color.white;
        cell.art.color = sealedCard ? tint * new Color(0.55f, 0.55f, 0.55f, 1f) : tint;
        cell.name.text = c.Name;
        cell.name.fontSize = GameFont.Size(Mathf.RoundToInt(15 * k));
        cell.cost.text = c.IsPlayable ? c.Cost.ToString() : "-";
        cell.cost.fontSize = GameFont.Size(Mathf.RoundToInt(26 * k));
        cell.desc.text = c.BuildDescription(player.Status);
        cell.desc.resizeTextMaxSize = GameFont.Size(Mathf.RoundToInt(12 * k));
        cell.desc.fontSize = cell.desc.resizeTextMaxSize;
        cell.type.text = c.Type == CardType.Attack ? "Attack" : c.Type == CardType.Defense ? "Defense" : c.Type == CardType.Junk ? "Junk" : "Curse";
        cell.type.fontSize = GameFont.Size(Mathf.RoundToInt(8 * k));
        bool titled = c.definition.titledArt;
        cell.name.enabled = !titled;
        cell.type.enabled = !titled;
        CardFace.SetZone(cell.desc.rectTransform, titled ? CardFace.Desc : ZDesc);
        CardFace.ApplyCrosses(c.definition, cell.crossFist, cell.crossShield, cell.art.color);
        cell.seal.gameObject.SetActive(sealedCard);
        cell.sealBg.gameObject.SetActive(sealedCard);
        cell.seal.fontSize = GameFont.Size(Mathf.RoundToInt(13 * k));
    }

    // ===================== Построение =====================
    void Build()
    {
        var canvas = gameObject.AddComponent<Canvas>();
        canvas.renderMode = RenderMode.ScreenSpaceOverlay;
        canvas.sortingOrder = 65;
        var scaler = gameObject.AddComponent<CanvasScaler>();
        scaler.uiScaleMode = CanvasScaler.ScaleMode.ScaleWithScreenSize;
        scaler.referenceResolution = new Vector2(1920f, 1080f);
        scaler.matchWidthOrHeight = 0.5f;
        group = gameObject.AddComponent<CanvasGroup>();
        group.blocksRaycasts = false;

        var dim = Img("Dim", transform, new Color(0.01f, 0.01f, 0.015f, 0.62f));   // тёмное стекло, как у инвентаря
        Stretch(dim.rectTransform);

        header = Txt("Header", transform, 34, TextAnchor.MiddleCenter, new Color(0.92f, 0.9f, 0.86f));
        header.rectTransform.anchorMin = header.rectTransform.anchorMax = new Vector2(0.5f, 1f);
        header.rectTransform.pivot = new Vector2(0.5f, 1f);
        header.rectTransform.sizeDelta = new Vector2(1400f, 70f);
        header.rectTransform.anchoredPosition = new Vector2(0f, -28f);

        footer = Txt("Footer", transform, 18, TextAnchor.MiddleCenter, new Color(0.72f, 0.7f, 0.67f));
        footer.rectTransform.anchorMin = footer.rectTransform.anchorMax = new Vector2(0.5f, 0f);
        footer.rectTransform.pivot = new Vector2(0.5f, 0f);
        footer.rectTransform.sizeDelta = new Vector2(1600f, 50f);
        footer.rectTransform.anchoredPosition = new Vector2(0f, 26f);

        grid = Rect("Grid", transform);
        grid.anchorMin = grid.anchorMax = new Vector2(0.5f, 0.5f);
        grid.sizeDelta = Vector2.zero;
        grid.anchoredPosition = new Vector2(0f, -5f);
    }

    Cell BuildCell()
    {
        var cell = new Cell();
        cell.root = Rect("Card", grid);
        cell.root.anchorMin = cell.root.anchorMax = new Vector2(0.5f, 0.5f);
        var artGo = new GameObject("Art", typeof(RectTransform));
        artGo.transform.SetParent(cell.root, false);
        cell.art = artGo.AddComponent<RawImage>();
        cell.art.raycastTarget = false;
        Stretch(cell.art.rectTransform);
        cell.crossFist = CardFace.MakeCross(cell.root, "CrossFist", CardFace.Fist);
        cell.crossShield = CardFace.MakeCross(cell.root, "CrossShield", CardFace.Shield);
        cell.name = ZoneText(cell.root, "Name", ZName, 15, TextAnchor.MiddleCenter, inkColor, FontStyle.Bold);
        cell.cost = ZoneText(cell.root, "Cost", ZCost, 26, TextAnchor.MiddleCenter, inkColor, FontStyle.Bold);
        var o = cell.cost.gameObject.AddComponent<Outline>();
        o.effectColor = new Color(0.78f, 0.68f, 0.52f); o.effectDistance = new Vector2(1.5f, -1.5f);
        cell.desc = ZoneText(cell.root, "Description", ZDesc, 12, TextAnchor.UpperLeft, inkColor, FontStyle.Normal);
        cell.desc.lineSpacing = 0.9f;
        cell.type = ZoneText(cell.root, "Type", ZType, 8, TextAnchor.MiddleCenter, new Color(0.3f, 0.2f, 0.12f), FontStyle.Italic);

        cell.sealBg = Img("SealBg", cell.root, new Color(0.08f, 0.04f, 0.03f, 0.85f));
        cell.sealBg.rectTransform.anchorMin = new Vector2(0f, 0.42f);
        cell.sealBg.rectTransform.anchorMax = new Vector2(1f, 0.56f);
        cell.sealBg.rectTransform.offsetMin = cell.sealBg.rectTransform.offsetMax = Vector2.zero;
        cell.seal = Txt("Seal", cell.sealBg.transform, 13, TextAnchor.MiddleCenter, new Color(1f, 0.75f, 0.45f));
        Stretch(cell.seal.rectTransform);
        cell.seal.text = "Sealed";
        return cell;
    }

    Text ZoneText(RectTransform parent, string n, Vector4 zone, int size, TextAnchor anchor, Color c, FontStyle style)
    {
        var t = Txt(n, parent, size, anchor, c);
        var rt = t.rectTransform;
        rt.anchorMin = new Vector2(zone.x, 1f - zone.w);
        rt.anchorMax = new Vector2(zone.z, 1f - zone.y);
        rt.offsetMin = rt.offsetMax = Vector2.zero;
        t.fontStyle = style;
        t.resizeTextForBestFit = true;
        t.resizeTextMaxSize = t.fontSize;
        t.resizeTextMinSize = 6;
        t.verticalOverflow = VerticalWrapMode.Truncate;
        return t;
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
        img.raycastTarget = false;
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

    static void Stretch(RectTransform rt)
    {
        rt.anchorMin = Vector2.zero; rt.anchorMax = Vector2.one;
        rt.offsetMin = rt.offsetMax = Vector2.zero;
    }
}
