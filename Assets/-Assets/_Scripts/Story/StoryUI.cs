using System.Collections.Generic;
using UnityEngine;
using UnityEngine.InputSystem;
using UnityEngine.UI;

/// <summary>
/// Сюжетный интерфейс (uGUI кодом, шрифт DoodleCry):
///   • справа сверху — отслеживаемое задание и его цели;
///   • по центру сверху — «New quest / Quest updated / Quest completed»;
///   • внизу — субтитры (говорят другие, герой немой);
///   • затемнение и кинополосы для катсцен; тень капюшона по краю экрана, когда лицо скрыто;
///   • J — журнал (задания и записки), чтение найденной записки.
/// Ставится Tools ▸ Story ▸ Build Act I.
/// </summary>
public class StoryUI : MonoBehaviour
{
    public static StoryUI Instance { get; private set; }

    PlayerCombat player;
    QuestManager qm;
    Font font;
    RectTransform root, tracker, journal, reader;
    Text trackTitle, trackBody, popupHead, popupTitle, subtitle;
    CanvasGroup trackerGroup, popupGroup, subtitleGroup;
    Image fade, barTop, barBottom, hood;
    float popupUntil, subtitleUntil, letterbox, letterboxTarget, fadeValue, fadeTarget, fadeSpeed = 2f;
    readonly Queue<(string head, string title)> popups = new Queue<(string, string)>();

    // Журнал
    Text jTabQuests, jTabNotes, jTitle, jBody;
    bool showNotes;
    int jSelected;
    readonly List<Button> jButtons = new List<Button>();
    RectTransform jListRoot;
    Text readerTitle, readerBody;
    bool movedLocked;
    int readerOpenedFrame;
    bool dirty = true;

    public bool JournalOpen => journal != null && journal.gameObject.activeSelf;
    public bool ReaderOpen => reader != null && reader.gameObject.activeSelf;
    public bool InCinematic => letterboxTarget > 0f;

    void Awake() => Instance = this;
    void OnDestroy() { if (Instance == this) Instance = null; }

    void Start()
    {
        player = FindFirstObjectByType<PlayerCombat>();
        qm = QuestManager.Instance;
        font = GameFont.Get();
        Build();
        if (qm != null)
        {
            qm.OnQuestEvent += (q, msg) => { popups.Enqueue((msg, q.title)); dirty = true; };
            qm.OnChanged += () => dirty = true;
        }
    }

    // ===================== Публичное =====================
    public void ShowSubtitle(string speaker, string text, float seconds)
    {
        if (subtitle == null) return;
        subtitle.text = string.IsNullOrEmpty(speaker) ? text : $"<color=#d9b27a>{speaker}:</color> {text}";
        subtitleUntil = Time.time + seconds;
    }

    /// <summary>Кинополосы (катсцена) — вкл/выкл.</summary>
    public void SetLetterbox(bool on) => letterboxTarget = on ? 1f : 0f;

    /// <summary>Затемнить (1) или открыть (0) экран за seconds.</summary>
    public void Fade(float to, float seconds)
    {
        fadeTarget = to;
        fadeSpeed = seconds <= 0.01f ? 1000f : 1f / seconds;
        if (seconds <= 0.01f) fadeValue = to;
    }

    public void OpenNote(string title, string text)
    {
        if (reader == null) return;
        readerTitle.text = title;
        readerBody.text = text;
        reader.gameObject.SetActive(true);
        readerOpenedFrame = Time.frameCount;
        LockPlayer(true);
    }

    // ===================== Кадр =====================
    void LateUpdate()
    {
        float dt = Time.unscaledDeltaTime;
        var kb = Keyboard.current;
        bool cinematic = letterboxTarget > 0f;

        // Записка
        if (ReaderOpen && Time.frameCount > readerOpenedFrame)
        {
            if (kb != null && (kb.eKey.wasPressedThisFrame || kb.escapeKey.wasPressedThisFrame || kb.spaceKey.wasPressedThisFrame))
            { reader.gameObject.SetActive(false); LockPlayer(false); }
        }
        else if (ReaderOpen) { }
        // Журнал
        else if (JournalOpen)
        {
            if (kb != null && (kb.jKey.wasPressedThisFrame || kb.escapeKey.wasPressedThisFrame)) { journal.gameObject.SetActive(false); LockPlayer(false); }
            else if (dirty) { dirty = false; RefreshJournal(); }
        }
        else if (kb != null && kb.jKey.wasPressedThisFrame && !cinematic && CanOpen())
        {
            journal.gameObject.SetActive(true);
            LockPlayer(true);
            RefreshJournal();
        }

        if (dirty && !JournalOpen) { dirty = false; RefreshTracker(); }
        else if (dirty) RefreshTracker();

        // Всплывающее сообщение о задании
        if (Time.time >= popupUntil && popups.Count > 0 && !cinematic)
        {
            var p = popups.Dequeue();
            popupHead.text = p.head;
            popupTitle.text = p.title;
            popupUntil = Time.time + 3.6f;
            if (Sfx.Has(SoundKeys.ChestOpen) && p.head != "Quest updated") Sfx.Play2D(SoundKeys.ChestOpen, 0.25f);
        }
        float pa = Mathf.Clamp01((popupUntil - Time.time) / 0.6f) * Mathf.Clamp01((Time.time - (popupUntil - 3.6f)) / 0.3f);
        popupGroup.alpha = (JournalOpen || ReaderOpen || TutorialUI.Showing) ? 0f : pa;   // не просвечивать сквозь журнал и записку
        subtitleGroup.alpha = Mathf.MoveTowards(subtitleGroup.alpha, Time.time < subtitleUntil ? 1f : 0f, dt * 4f);
        trackerGroup.alpha = Mathf.MoveTowards(trackerGroup.alpha, cinematic || qm == null || qm.Tracked == null ? 0f : 1f, dt * 3f);

        letterbox = Mathf.MoveTowards(letterbox, letterboxTarget, dt * 1.6f);
        float h = 120f * (letterbox * letterbox * (3f - 2f * letterbox));
        barTop.rectTransform.sizeDelta = new Vector2(0f, h);
        barBottom.rectTransform.sizeDelta = new Vector2(0f, h);

        fadeValue = Mathf.MoveTowards(fadeValue, fadeTarget, dt * fadeSpeed);
        fade.color = new Color(0f, 0f, 0f, fadeValue);
        fade.gameObject.SetActive(fadeValue > 0.001f);

        float hoodTarget = PlayerDisguise.Active && PlayerDisguise.FaceHidden && !cinematic ? 1f : 0f;
        var hc = hood.color; hc.a = Mathf.MoveTowards(hc.a, hoodTarget * 0.85f, dt * 1.5f); hood.color = hc;
    }

    bool CanOpen()
    {
        if (player == null || player.Health.IsDead) return false;
        if (player.Controller != null && player.Controller.InCutscene) return false;
        if (InventoryUI.Instance != null && InventoryUI.Instance.IsOpen) return false;
        return Cursor.lockState == CursorLockMode.Locked;
    }

    void LockPlayer(bool ui)
    {
        var c = player != null ? player.Controller : null;
        if (c == null) return;
        if (ui)
        {
            c.uiOpen = true;
            movedLocked = c.canMove;
            c.canMove = false;
            c.LockCursor(false);
        }
        else
        {
            c.uiOpen = false;
            if (movedLocked && !player.Health.IsDead) c.canMove = true;
            if (!player.Health.IsDead) c.LockCursor(true);
        }
    }

    // ===================== Трекер =====================
    void RefreshTracker()
    {
        if (qm == null) return;
        var q = qm.Tracked;
        if (q == null) { trackTitle.text = ""; trackBody.text = ""; return; }
        trackTitle.text = q.title;
        trackBody.text = ObjectivesText(q, true);
    }

    string ObjectivesText(QuestDefinition q, bool compact)
    {
        var sb = new System.Text.StringBuilder();
        var vis = qm.VisibleObjectives(q);
        bool completed = qm.State(q.id) == QuestState.Completed;
        foreach (int i in vis)
        {
            var o = q.objectives[i];
            int p = qm.ObjectiveProgress(q.id, i);
            bool done = completed || p >= o.count;
            if (compact && done && vis.Count > 2 && i < vis[vis.Count - 1] - 1) continue;   // на экране — без давно сделанного
            string count = o.count > 1 ? $"  {Mathf.Min(p, o.count)} of {o.count}" : "";
            string opt = o.optional ? " (optional)" : "";
            sb.AppendLine(done ? $"<color=#8a8070>+ {o.text}{opt}</color>" : $"- {o.text}{opt}{count}");
        }
        return sb.ToString().TrimEnd();
    }

    // ===================== Журнал =====================
    void RefreshJournal()
    {
        if (qm == null) return;
        jTabQuests.color = showNotes ? new Color(1f, 1f, 1f, 0.45f) : new Color(1f, 0.85f, 0.6f);
        jTabNotes.color = showNotes ? new Color(1f, 0.85f, 0.6f) : new Color(1f, 1f, 1f, 0.45f);
        foreach (var b in jButtons) Destroy(b.gameObject);
        jButtons.Clear();

        var entries = new List<(string label, System.Action show)>();
        if (!showNotes)
        {
            foreach (var q in qm.Listed(QuestState.Active))
            {
                var qq = q;
                entries.Add(((q.main ? "" : "(side) ") + q.title, () => ShowQuest(qq)));
            }
            foreach (var q in qm.Listed(QuestState.Completed))
            {
                var qq = q;
                entries.Add(($"<color=#7d7365>{q.title}</color>", () => ShowQuest(qq)));
            }
        }
        else
        {
            foreach (var n in qm.Notes)
            {
                var nn = n;
                entries.Add((n.title, () => { jTitle.text = nn.title; jBody.text = nn.text; }));
            }
        }
        if (entries.Count == 0)
        {
            jTitle.text = showNotes ? "No notes" : "No quests";
            jBody.text = showNotes ? "Letters and papers you find on the fallen are kept here." : "";
            return;
        }
        jSelected = Mathf.Clamp(jSelected, 0, entries.Count - 1);
        for (int i = 0; i < entries.Count; i++)
        {
            int idx = i;
            var e = entries[i];
            var b = Btn("Entry" + i, jListRoot, new Vector2(0f, -i * 46f), new Vector2(380f, 42f), out Text label, false);
            label.text = e.label;
            label.alignment = TextAnchor.MiddleLeft;
            label.rectTransform.offsetMin = new Vector2(12f, 0f);
            b.GetComponent<Image>().color = i == jSelected ? new Color(0.36f, 0.22f, 0.11f, 0.95f) : new Color(0.16f, 0.11f, 0.075f, 0.9f);
            b.onClick.AddListener(() => { jSelected = idx; dirty = true; });
            jButtons.Add(b);
        }
        entries[jSelected].show();
    }

    void ShowQuest(QuestDefinition q)
    {
        bool done = qm.State(q.id) == QuestState.Completed;
        jTitle.text = q.title + (done ? "   (completed)" : "");
        var sb = new System.Text.StringBuilder(q.description);
        if (done && !string.IsNullOrEmpty(q.completedText)) sb.Append("\n\n").Append(q.completedText);
        sb.Append("\n\n").Append(ObjectivesText(q, false));
        if (q.rewardCoins > 0) sb.Append($"\n\nReward: {q.rewardCoins} coins");
        jBody.text = sb.ToString();
    }

    // ===================== Построение =====================
    void Build()
    {
        var canvas = gameObject.AddComponent<Canvas>();
        canvas.renderMode = RenderMode.ScreenSpaceOverlay;
        canvas.sortingOrder = 55;
        var scaler = gameObject.AddComponent<CanvasScaler>();
        scaler.uiScaleMode = CanvasScaler.ScaleMode.ScaleWithScreenSize;
        scaler.referenceResolution = new Vector2(1920f, 1080f);
        scaler.matchWidthOrHeight = 0.5f;
        gameObject.AddComponent<GraphicRaycaster>();
        root = (RectTransform)transform;

        // Тень капюшона: тёмный край сверху и по бокам
        hood = Img("Hood", root, new Color(0f, 0f, 0f, 0f));
        hood.sprite = HoodSprite();
        Stretch(hood.rectTransform);

        // Трекер
        tracker = Rect("Tracker", root);
        tracker.anchorMin = tracker.anchorMax = new Vector2(1f, 1f);
        tracker.pivot = new Vector2(1f, 1f);
        tracker.anchoredPosition = new Vector2(-36f, -150f);
        tracker.sizeDelta = new Vector2(460f, 300f);
        trackerGroup = tracker.gameObject.AddComponent<CanvasGroup>();
        trackerGroup.alpha = 0f;
        trackTitle = Txt("Title", tracker, 22, TextAnchor.UpperRight, new Color(1f, 0.85f, 0.6f));
        TopLeft(trackTitle.rectTransform, Vector2.zero, new Vector2(460f, 36f));
        trackBody = Txt("Body", tracker, 17, TextAnchor.UpperRight, new Color(0.93f, 0.88f, 0.8f));
        TopLeft(trackBody.rectTransform, new Vector2(0f, -40f), new Vector2(460f, 260f));
        trackBody.lineSpacing = 1.1f;

        // Всплывающее
        var popup = Rect("Popup", root);
        popup.anchorMin = popup.anchorMax = new Vector2(0.5f, 1f);
        popup.pivot = new Vector2(0.5f, 1f);
        popup.anchoredPosition = new Vector2(0f, -150f);
        popup.sizeDelta = new Vector2(1000f, 110f);
        popupGroup = popup.gameObject.AddComponent<CanvasGroup>();
        popupGroup.alpha = 0f;
        popupHead = Txt("Head", popup, 18, TextAnchor.UpperCenter, new Color(0.85f, 0.7f, 0.5f));
        TopLeft(popupHead.rectTransform, Vector2.zero, new Vector2(1000f, 30f));
        popupTitle = Txt("Title", popup, 34, TextAnchor.UpperCenter, new Color(1f, 0.88f, 0.65f));
        TopLeft(popupTitle.rectTransform, new Vector2(0f, -32f), new Vector2(1000f, 70f));

        // Кинополосы и затемнение
        barTop = Img("BarTop", root, Color.black);
        barTop.rectTransform.anchorMin = new Vector2(0f, 1f); barTop.rectTransform.anchorMax = Vector2.one;
        barTop.rectTransform.pivot = new Vector2(0.5f, 1f); barTop.rectTransform.sizeDelta = Vector2.zero;
        barBottom = Img("BarBottom", root, Color.black);
        barBottom.rectTransform.anchorMin = Vector2.zero; barBottom.rectTransform.anchorMax = new Vector2(1f, 0f);
        barBottom.rectTransform.pivot = new Vector2(0.5f, 0f); barBottom.rectTransform.sizeDelta = Vector2.zero;

        // Субтитры
        var sub = Rect("Subtitles", root);
        sub.anchorMin = sub.anchorMax = new Vector2(0.5f, 0f);
        sub.pivot = new Vector2(0.5f, 0f);
        sub.anchoredPosition = new Vector2(0f, 150f);
        sub.sizeDelta = new Vector2(1300f, 90f);
        subtitleGroup = sub.gameObject.AddComponent<CanvasGroup>();
        subtitleGroup.alpha = 0f;
        subtitle = Txt("Text", sub, 24, TextAnchor.LowerCenter, new Color(1f, 0.97f, 0.9f));
        Stretch(subtitle.rectTransform);

        fade = Img("Fade", root, new Color(0f, 0f, 0f, 0f));
        Stretch(fade.rectTransform);
        fade.gameObject.SetActive(false);

        BuildJournal();
        BuildReader();
    }

    void BuildJournal()
    {
        journal = Rect("Journal", root);
        Stretch(journal);
        var dim = Img("Dim", journal, new Color(0f, 0f, 0f, 0.3f));
        Stretch(dim.rectTransform);
        dim.raycastTarget = true;
        var panel = Img("Panel", journal, new Color(0.015f, 0.015f, 0.02f, 0.65f));
        Place(panel.rectTransform, new Vector2(0.5f, 0.5f), Vector2.zero, new Vector2(1240f, 760f));
        var prt = panel.rectTransform;
        var edge = Img("Edge", prt, new Color(1f, 0.7f, 0.35f, 0.5f));
        edge.rectTransform.anchorMin = new Vector2(0f, 1f); edge.rectTransform.anchorMax = Vector2.one;
        edge.rectTransform.pivot = new Vector2(0.5f, 1f); edge.rectTransform.sizeDelta = new Vector2(0f, 3f);

        var t1 = Btn("TabQuests", prt, new Vector2(30f, -18f), new Vector2(180f, 50f), out jTabQuests, true);
        jTabQuests.text = "Quests";
        t1.onClick.AddListener(() => { showNotes = false; jSelected = 0; dirty = true; });
        var t2 = Btn("TabNotes", prt, new Vector2(220f, -18f), new Vector2(180f, 50f), out jTabNotes, true);
        jTabNotes.text = "Notes";
        t2.onClick.AddListener(() => { showNotes = true; jSelected = 0; dirty = true; });

        jListRoot = Rect("List", prt);
        TopLeft(jListRoot, new Vector2(30f, -90f), new Vector2(380f, 600f));

        var det = Img("Details", prt, new Color(0f, 0f, 0f, 0.3f));
        TopLeft(det.rectTransform, new Vector2(440f, -90f), new Vector2(770f, 620f));
        jTitle = Txt("Title", det.rectTransform, 28, TextAnchor.UpperLeft, new Color(1f, 0.88f, 0.65f));
        TopLeft(jTitle.rectTransform, new Vector2(24f, -18f), new Vector2(720f, 50f));
        jBody = Txt("Body", det.rectTransform, 19, TextAnchor.UpperLeft, new Color(0.93f, 0.88f, 0.8f));
        TopLeft(jBody.rectTransform, new Vector2(24f, -80f), new Vector2(720f, 520f));
        jBody.lineSpacing = 1.1f;

        var hint = Txt("Hint", prt, 16, TextAnchor.MiddleLeft, new Color(1f, 1f, 1f, 0.45f));
        hint.rectTransform.anchorMin = hint.rectTransform.anchorMax = Vector2.zero;
        hint.rectTransform.pivot = new Vector2(0f, 0.5f);
        hint.rectTransform.anchoredPosition = new Vector2(30f, 26f);
        hint.rectTransform.sizeDelta = new Vector2(900f, 30f);
        hint.text = "Journal.    J or Esc - close";
        journal.gameObject.SetActive(false);
    }

    void BuildReader()
    {
        reader = Rect("NoteReader", root);
        Stretch(reader);
        var dim = Img("Dim", reader, new Color(0f, 0f, 0f, 0.55f));
        Stretch(dim.rectTransform);
        dim.raycastTarget = true;
        var paper = Img("Paper", reader, new Color(0.78f, 0.7f, 0.55f, 0.98f));
        Place(paper.rectTransform, new Vector2(0.5f, 0.5f), Vector2.zero, new Vector2(760f, 700f));
        readerTitle = Txt("Title", paper.rectTransform, 28, TextAnchor.UpperCenter, new Color(0.22f, 0.13f, 0.07f));
        TopLeft(readerTitle.rectTransform, new Vector2(40f, -36f), new Vector2(680f, 50f));
        readerTitle.GetComponent<Shadow>().enabled = false;
        readerBody = Txt("Body", paper.rectTransform, 21, TextAnchor.UpperLeft, new Color(0.18f, 0.11f, 0.06f));
        TopLeft(readerBody.rectTransform, new Vector2(50f, -110f), new Vector2(660f, 520f));
        readerBody.lineSpacing = 1.15f;
        readerBody.GetComponent<Shadow>().enabled = false;
        var hint = Txt("Hint", paper.rectTransform, 15, TextAnchor.MiddleCenter, new Color(0.25f, 0.16f, 0.1f, 0.8f));
        hint.rectTransform.anchorMin = hint.rectTransform.anchorMax = new Vector2(0.5f, 0f);
        hint.rectTransform.anchoredPosition = new Vector2(0f, 30f);
        hint.rectTransform.sizeDelta = new Vector2(600f, 30f);
        hint.GetComponent<Shadow>().enabled = false;
        hint.text = "E - put it away.  Kept in the journal (J)";
        reader.gameObject.SetActive(false);
    }

    static Sprite hoodSprite;
    static Sprite HoodSprite()
    {
        if (hoodSprite != null) return hoodSprite;
        const int w = 128, h = 72;
        var t = new Texture2D(w, h, TextureFormat.RGBA32, false) { wrapMode = TextureWrapMode.Clamp };
        var px = new Color[w * h];
        for (int y = 0; y < h; y++)
            for (int x = 0; x < w; x++)
            {
                float u = x / (w - 1f), v = y / (h - 1f);
                float top = Mathf.Clamp01((v - 0.72f) / 0.28f);
                float side = Mathf.Clamp01((Mathf.Abs(u - 0.5f) * 2f - 0.78f) / 0.22f) * Mathf.Clamp01(v * 1.4f);
                float a = Mathf.Clamp01(top * top + side * side * 0.8f);
                px[y * w + x] = new Color(0f, 0f, 0f, a);
            }
        t.SetPixels(px);
        t.Apply();
        hoodSprite = Sprite.Create(t, new Rect(0, 0, w, h), new Vector2(0.5f, 0.5f), 100f);
        return hoodSprite;
    }

    // ===================== Утилиты =====================
    Button Btn(string n, RectTransform parent, Vector2 topLeft, Vector2 size, out Text label, bool center)
    {
        var img = Img(n, parent, new Color(0.42f, 0.24f, 0.11f, 0.95f));
        img.raycastTarget = true;
        TopLeft(img.rectTransform, topLeft, size);
        var b = img.gameObject.AddComponent<Button>();
        b.targetGraphic = img;
        var colors = b.colors; colors.highlightedColor = new Color(1.3f, 1.2f, 1f); colors.pressedColor = new Color(0.75f, 0.7f, 0.65f); b.colors = colors;
        label = Txt("Label", img.rectTransform, 19, center ? TextAnchor.MiddleCenter : TextAnchor.MiddleLeft, new Color(1f, 0.9f, 0.75f));
        Stretch(label.rectTransform);
        label.resizeTextForBestFit = true; label.resizeTextMinSize = 10; label.resizeTextMaxSize = label.fontSize;
        label.verticalOverflow = VerticalWrapMode.Truncate;
        return b;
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
        var rt = Rect(n, parent);
        var t = rt.gameObject.AddComponent<Text>();
        t.font = font;
        t.fontSize = GameFont.Size(size);
        t.alignment = anchor;
        t.color = c;
        t.supportRichText = true;
        t.raycastTarget = false;
        t.horizontalOverflow = HorizontalWrapMode.Wrap;
        t.verticalOverflow = VerticalWrapMode.Overflow;
        var sh = rt.gameObject.AddComponent<Shadow>();
        sh.effectColor = new Color(0f, 0f, 0f, 0.85f);
        sh.effectDistance = new Vector2(1.5f, -1.5f);
        return t;
    }

    static void TopLeft(RectTransform rt, Vector2 topLeft, Vector2 size)
    {
        rt.anchorMin = rt.anchorMax = new Vector2(0f, 1f);
        rt.pivot = new Vector2(0f, 1f);
        rt.sizeDelta = size;
        rt.anchoredPosition = topLeft;
    }

    static void Stretch(RectTransform rt)
    {
        rt.anchorMin = Vector2.zero; rt.anchorMax = Vector2.one;
        rt.offsetMin = rt.offsetMax = Vector2.zero;
    }

    static void Place(RectTransform rt, Vector2 anchor, Vector2 pos, Vector2 size)
    {
        rt.anchorMin = rt.anchorMax = anchor;
        rt.pivot = new Vector2(0.5f, 0.5f);
        rt.anchoredPosition = pos;
        rt.sizeDelta = size;
    }
}
