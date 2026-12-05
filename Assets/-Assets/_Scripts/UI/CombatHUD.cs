using System.Collections.Generic;
using UnityEngine;
using UnityEngine.UI;
using UnityEngine.InputSystem;

/// <summary>
/// Боевой HUD, собирается кодом (uGUI + встроенный шрифт с кириллицей).
///
///   • 6 слотов руки: арт карты (RawImage) + текст поверх зон шаблона:
///     название — в баннере, стоимость — на пламени, урон — на кулаке, блок — на щите,
///     описание — в нижней панели. Все числа живые (ковка, баффы, проклятия).
///   • 1–6: первое нажатие показывает карту крупно слева с описанием, второе — разыгрывает (ПКМ — отмена).
///   • TAB — убрать руку карт вниз (остаётся видна полоска с номерами) / вернуть.
///   • Огонёк (ячейки + прогресс фрагментов), здоровье и блок, стопки колоды,
///     цена смены руки, активные эффекты, прицел, подсказка подбора, вспышки урона.
///
/// Зоны заданы в долях текстуры (0..1, y сверху) — под другой шаблон поменяй константы в Zones.
/// </summary>
public class CombatHUD : MonoBehaviour
{
    [Header("Card size in hand (pixels at 1920x1080)")]
    public Vector2 cardSize = new Vector2(160f, 256f);
    public float cardSpacing = 12f;
    [Tooltip("Pixels of the card visible at the bottom when the hand is hidden (TAB)")]
    public float hiddenPeek = 34f;
    public float handSlideSpeed = 9f;
    public float bottomMargin = 18f;
    [Tooltip("Size of the large preview of the selected card")]
    public Vector2 previewSize = new Vector2(300f, 480f);

    [Header("Colors")]
    public Color inkColor = new Color(0.13f, 0.08f, 0.04f);
    public Color parchmentColor = new Color(0.78f, 0.68f, 0.52f);

    // Зоны шаблона карты (x0, yTop0, x1, yTop1)
    static class Zones
    {
        public static readonly Vector4 Name = new Vector4(0.08f, 0.035f, 0.92f, 0.105f);
        public static readonly Vector4 Cost = new Vector4(0.74f, 0.15f, 0.93f, 0.29f);
        public static readonly Vector4 Damage = new Vector4(0.09f, 0.61f, 0.29f, 0.72f);
        public static readonly Vector4 Block = new Vector4(0.10f, 0.75f, 0.30f, 0.86f);
        public static readonly Vector4 Desc = new Vector4(0.31f, 0.615f, 0.925f, 0.955f);
        public static readonly Vector4 Type = new Vector4(0.08f, 0.885f, 0.30f, 0.955f);
    }

    class Slot
    {
        public RectTransform root, content;
        public RawImage art, crossFist, crossShield;
        public Text name, cost, damage, block, desc, type, key;
        public Image frame, keyBg, highlight;
        public CanvasGroup group;
        public int uid = -1;
        public float shake, appear, lift;
    }

    PlayerCombat player;
    CardCombatController cards;
    Font font;
    Canvas canvas;
    RectTransform handRoot, combatRoot;
    readonly List<Slot> slots = new List<Slot>();
    readonly List<Image> emberPips = new List<Image>();
    Image fragmentFill, hpFill, hpBlockFill, vignette, crosshair, autoDrawFill;
    Text hpText, emberText, pilesText, reloadText, statusText, promptText, messageText, deathText, hintText;
    float vignetteAlpha, messageTime, emberFlash;
    Color vignetteColor;
    bool dirty = true;
    bool handHidden;
    float handSlide, handBaseY;
    Text handTabText;
    Slot preview;
    RectTransform previewRoot, infoRoot;
    CanvasGroup previewGroup;
    Text infoTitle, infoBody, infoHint;
    float previewShow;
    CardInstance previewCard;
    CanvasGroup staminaGroup;
    Image staminaFill;
    // Рисованный HUD (Resources/HUD): огоньки, капля крови, молния, колода — с числами
    readonly List<RawImage> fireIcons = new List<RawImage>();
    Texture2D texFire, texFireGray;
    Text hpNum, staminaNum, deckNum, controlsText;
    RectTransform hudRoot, controlsRoot;
    bool controlsHidden;
    float staminaDenied, staminaAlpha;

    public void Bind(PlayerCombat p)
    {
        player = p;
        cards = p.Cards;
    }

    void Start()
    {
        if (player == null) Bind(FindFirstObjectByType<PlayerCombat>());
        if (player == null) { enabled = false; return; }
        font = GameFont.Get();
        Build();

        player.Health.OnChanged += MarkDirty;
        player.Health.OnDamaged += OnPlayerDamaged;
        player.Health.OnDeath += _ => deathText.gameObject.SetActive(true);
        player.Ember.OnChanged += MarkDirty;
        player.Ember.OnGained += _ => emberFlash = 1f;
        player.Status.OnChanged += MarkDirty;
        player.OnParrySuccess += () => Flash(CombatVfx.HolyColor, 0.35f);
        if (cards != null)
        {
            cards.OnHandChanged += MarkDirty;
            cards.OnPlayFailed += OnPlayFailed;
            cards.OnMessage += ShowMessage;
            cards.Deck.OnReshuffled += () => ShowMessage("Discard shuffled into the draw pile");
        }
        TownLaw.OnNotice += ShowNotice;
        if (player.Stamina != null) player.Stamina.OnDenied += () => staminaDenied = 1f;
        if (player.Inventory != null) player.Inventory.OnItemAdded += (item, n) => ShowMessage(n > 1 ? $"+{n} {item.displayName}" : $"+ {item.displayName}");
    }

    void OnDestroy() => TownLaw.OnNotice -= ShowNotice;

    // Важные события мира держатся дольше
    void ShowNotice(string msg)
    {
        if (messageText == null) return;
        ShowMessage(msg);
        messageTime = 4.5f;
    }

    void MarkDirty() => dirty = true;

    // ===================== Построение =====================
    void Build()
    {
        canvas = gameObject.AddComponent<Canvas>();
        canvas.renderMode = RenderMode.ScreenSpaceOverlay;
        canvas.sortingOrder = 50;
        var scaler = gameObject.AddComponent<CanvasScaler>();
        scaler.uiScaleMode = CanvasScaler.ScaleMode.ScaleWithScreenSize;
        scaler.referenceResolution = new Vector2(1920f, 1080f);
        scaler.matchWidthOrHeight = 0.5f;
        var rootRt = (RectTransform)transform;

        vignette = Img("DamageFlash", rootRt, new Color(0, 0, 0, 0));
        Stretch(vignette.rectTransform);
        vignette.raycastTarget = false;

        crosshair = Img("Crosshair", rootRt, new Color(1f, 0.95f, 0.85f, 0.75f));
        Place(crosshair.rectTransform, new Vector2(0.5f, 0.5f), Vector2.zero, new Vector2(4f, 4f));

        promptText = Txt("Prompt", rootRt, 24, TextAnchor.MiddleCenter, new Color(1f, 0.92f, 0.8f));
        Place(promptText.rectTransform, new Vector2(0.5f, 0.5f), new Vector2(0f, -70f), new Vector2(700f, 40f));

        messageText = Txt("Message", rootRt, 22, TextAnchor.MiddleCenter, new Color(1f, 0.85f, 0.6f));
        Place(messageText.rectTransform, new Vector2(0.5f, 1f), new Vector2(0f, -90f), new Vector2(1200f, 40f));

        deathText = Txt("Death", rootRt, 72, TextAnchor.MiddleCenter, new Color(0.75f, 0.08f, 0.05f));
        Place(deathText.rectTransform, new Vector2(0.5f, 0.5f), new Vector2(0f, 60f), new Vector2(1200f, 120f));
        deathText.text = "YOU DIED";
        deathText.gameObject.SetActive(false);

        // Выносливость — видна всегда (под здоровьем), гаснет, когда полна и боя нет
        var stBg = Img("StaminaBg", rootRt, new Color(0f, 0f, 0f, 0.55f));
        Place(stBg.rectTransform, new Vector2(0f, 0f), new Vector2(40f + 170f, bottomMargin + 20f), new Vector2(340f, 9f));
        staminaGroup = stBg.gameObject.AddComponent<CanvasGroup>();
        staminaGroup.alpha = 0f;
        staminaFill = Img("StaminaFill", stBg.rectTransform, new Color(0.78f, 0.74f, 0.45f));
        FillLeft(staminaFill.rectTransform);

        // Всё боевое — в отдельном корне, скрыто до начала боя
        combatRoot = Rect("Combat", rootRt);
        Stretch(combatRoot);

        BuildHand();
        BuildLeftPanel();
        BuildRightPanel();
        BuildPreview();

        statusText = Txt("Status", combatRoot, 18, TextAnchor.MiddleCenter, new Color(1f, 0.85f, 0.55f));
        Place(statusText.rectTransform, new Vector2(0.5f, 0f), new Vector2(0f, bottomMargin + cardSize.y + 40f), new Vector2(1200f, 30f));

        combatRoot.gameObject.SetActive(false);
        BuildDrawnHud(rootRt);
        // Старые полоски и подписи заменены рисованным HUD
        stBg.gameObject.SetActive(false);
        var left = combatRoot.Find("Left"); if (left != null) left.gameObject.SetActive(false);
        pilesText.gameObject.SetActive(false);
        hintText.gameObject.SetActive(false);
    }

    // Рамки рисунков внутри квадратных PNG 1080x1080 (x, y сверху, ширина, высота)
    static readonly Rect FireBox = new Rect(239, 41, 607, 983), BloodBox = new Rect(259, 27, 591, 1022),
                         ThundaBox = new Rect(193, 19, 692, 974), CardsBox = new Rect(41, 5, 1027, 1055);

    void BuildDrawnHud(RectTransform rootRt)
    {
        texFire = Resources.Load<Texture2D>("HUD/Fire");
        texFireGray = Resources.Load<Texture2D>("HUD/FireGray");
        hudRoot = Rect("DrawnHud", rootRt);
        Stretch(hudRoot);
        var ink = new Color(0.96f, 0.91f, 0.82f);

        for (int i = 0; i < 10; i++)
            fireIcons.Add(Icon("Fire" + i, hudRoot, texFireGray, FireBox, new Vector2(0f, 0f), new Vector2(22f + i * 49f, 92f), 74f));

        Icon("Blood", hudRoot, Resources.Load<Texture2D>("HUD/Blood"), BloodBox, new Vector2(0f, 0f), new Vector2(26f, 8f), 82f);
        hpNum = BigNum("HpNumber", ink, new Vector2(0f, 0f), new Vector2(84f, 10f), TextAnchor.LowerLeft);

        Icon("Cards", hudRoot, Resources.Load<Texture2D>("HUD/Cards"), CardsBox, new Vector2(1f, 0f), new Vector2(-10f, 4f), 178f);
        deckNum = BigNum("DeckNumber", ink, new Vector2(1f, 0f), new Vector2(-160f, 10f), TextAnchor.LowerRight);
        Icon("Thunda", hudRoot, Resources.Load<Texture2D>("HUD/Thunda"), ThundaBox, new Vector2(1f, 0f), new Vector2(-232f, 16f), 166f);
        staminaNum = BigNum("StaminaNumber", ink, new Vector2(1f, 0f), new Vector2(-345f, 10f), TextAnchor.LowerRight);

        // Управление — слева сверху (H скрывает)
        controlsRoot = Rect("Controls", rootRt);
        controlsRoot.anchorMin = controlsRoot.anchorMax = controlsRoot.pivot = new Vector2(0f, 1f);
        controlsRoot.anchoredPosition = new Vector2(18f, -18f);
        controlsRoot.sizeDelta = new Vector2(330f, 330f);
        var bg = Img("Bg", controlsRoot, new Color(0f, 0f, 0f, 0.45f));
        Stretch(bg.rectTransform);
        controlsText = Txt("Text", controlsRoot, 17, TextAnchor.UpperLeft, new Color(0.96f, 0.91f, 0.82f, 0.9f));
        Stretch(controlsText.rectTransform);
        controlsText.rectTransform.offsetMin = new Vector2(12f, 8f);
        controlsText.rectTransform.offsetMax = new Vector2(-8f, -8f);
        controlsText.text = string.Join("\n", new[] { "WASD - move    Shift - run", "Space - jump    E - interact", "LMB - strike    Q - knife", "1-6 - play a card", "TAB - hide cards    R - new hand", "I - bag    J - journal    K - deck", "H - hide this" });
    }

    Text BigNum(string n, Color c, Vector2 anchor, Vector2 pos, TextAnchor align)
    {
        var t = Txt(n, hudRoot, 46, align, c);
        var rt = t.rectTransform;
        rt.anchorMin = rt.anchorMax = rt.pivot = anchor;
        rt.anchoredPosition = pos;
        rt.sizeDelta = new Vector2(220f, 80f);
        t.horizontalOverflow = HorizontalWrapMode.Overflow;
        Outline(t, new Color(0f, 0f, 0f, 0.9f), 2f);
        return t;
    }

    RawImage Icon(string n, Transform parent, Texture2D tex, Rect box, Vector2 anchor, Vector2 pos, float height)
    {
        var rt = Rect(n, parent);
        var ri = rt.gameObject.AddComponent<RawImage>();
        ri.texture = tex;
        ri.raycastTarget = false;
        const float S = 1080f;
        ri.uvRect = new Rect(box.x / S, 1f - (box.y + box.height) / S, box.width / S, box.height / S);
        rt.anchorMin = rt.anchorMax = rt.pivot = anchor;
        rt.anchoredPosition = pos;
        rt.sizeDelta = new Vector2(height * box.width / box.height, height);
        if (tex == null) ri.color = new Color(0f, 0f, 0f, 0f);
        return ri;
    }

    void UpdateDrawnHud()
    {
        if (hudRoot == null) return;
        bool show = !player.Health.IsDead && (player.Controller == null || !player.Controller.InCutscene);
        if (hudRoot.gameObject.activeSelf != show) hudRoot.gameObject.SetActive(show);
        if (Keyboard.current != null && Keyboard.current.hKey.wasPressedThisFrame) controlsHidden = !controlsHidden;
        bool showControls = show && !controlsHidden && !TutorialUI.Showing;
        if (controlsRoot.gameObject.activeSelf != showControls) controlsRoot.gameObject.SetActive(showControls);
        if (!show) return;

        var e = player.Ember;
        for (int i = 0; i < fireIcons.Count; i++)
        {
            bool lit = i < e.Current;
            var ic = fireIcons[i];
            ic.texture = lit ? texFire : texFireGray;
            Color c = i < e.maxEmber ? Color.white : new Color(1f, 1f, 1f, 0.3f);
            if (lit && emberFlash > 0f) c = Color.Lerp(c, new Color(1f, 0.8f, 0.5f), emberFlash);
            ic.color = c;
        }
        var h = player.Health;
        int hp = Mathf.CeilToInt(h.Current), block = Mathf.CeilToInt(h.Block);
        hpNum.text = block > 0 ? $"{hp} <color=#A8C8E8>+{block}</color>" : hp.ToString();
        var st = player.Stamina;
        staminaNum.text = st != null ? Mathf.CeilToInt(st.Current).ToString() : "0";
        staminaNum.color = st != null && (st.Exhausted || staminaDenied > 0.1f) ? new Color(0.9f, 0.3f, 0.2f) : new Color(0.96f, 0.91f, 0.82f);
        deckNum.text = cards != null && cards.Deck != null ? cards.Deck.drawPile.Count.ToString() : "0";
    }

    void BuildHand()
    {
        handRoot = Rect("Hand", combatRoot);
        float total = cardSize.x * 6 + cardSpacing * 5;
        Place(handRoot, new Vector2(0.5f, 0f), new Vector2(0f, bottomMargin + cardSize.y * 0.5f), new Vector2(total, cardSize.y));
        handBaseY = handRoot.anchoredPosition.y;
        handTabText = Txt("HandTab", combatRoot, 15, TextAnchor.MiddleCenter, new Color(1f, 0.85f, 0.6f, 0f));
        Place(handTabText.rectTransform, new Vector2(0.5f, 0f), new Vector2(0f, hiddenPeek + 18f), new Vector2(400f, 24f));
        handTabText.text = "TAB - show cards";

        for (int i = 0; i < 6; i++)
        {
            var s = new Slot();
            s.root = Rect("Slot" + (i + 1), handRoot);
            s.root.anchorMin = s.root.anchorMax = new Vector2(0f, 0.5f);
            s.root.pivot = new Vector2(0.5f, 0.5f);
            s.root.sizeDelta = cardSize;
            s.root.anchoredPosition = new Vector2(cardSize.x * 0.5f + i * (cardSize.x + cardSpacing), 0f);

            s.frame = Img("EmptyFrame", s.root, new Color(1f, 0.9f, 0.7f, 0.08f));
            Stretch(s.frame.rectTransform);

            s.highlight = Img("Selected", s.root, new Color(1f, 0.75f, 0.35f, 0f));
            Place(s.highlight.rectTransform, new Vector2(0.5f, 0.5f), Vector2.zero, cardSize + new Vector2(10f, 10f));
            BuildCardVisual(s, s.root, cardSize);

            s.keyBg = Img("KeyBg", s.root, new Color(0.08f, 0.05f, 0.03f, 0.85f));
            Place(s.keyBg.rectTransform, new Vector2(0.5f, 1f), new Vector2(0f, 12f), new Vector2(26f, 22f));
            s.key = Txt("Key", s.keyBg.rectTransform, 16, TextAnchor.MiddleCenter, new Color(1f, 0.85f, 0.6f));
            Stretch(s.key.rectTransform);
            s.key.text = (i + 1).ToString();
            slots.Add(s);
        }
    }

    void BuildLeftPanel()
    {
        var panel = Rect("Left", combatRoot);
        Place(panel, new Vector2(0f, 0f), new Vector2(40f + 190f, bottomMargin + 80f), new Vector2(380f, 140f));

        // Огонёк
        emberText = Txt("EmberLabel", panel, 20, TextAnchor.MiddleLeft, new Color(1f, 0.7f, 0.35f));
        Place(emberText.rectTransform, new Vector2(0f, 1f), new Vector2(190f, -14f), new Vector2(380f, 28f));
        for (int i = 0; i < 10; i++)
        {
            var pip = Img("Ember" + i, panel, Color.gray);
            Place(pip.rectTransform, new Vector2(0f, 1f), new Vector2(14f + i * 34f, -48f), new Vector2(22f, 22f));
            pip.rectTransform.localRotation = Quaternion.Euler(0f, 0f, 45f);
            emberPips.Add(pip);
        }
        var fragBg = Img("FragmentBg", panel, new Color(0f, 0f, 0f, 0.5f));
        Place(fragBg.rectTransform, new Vector2(0f, 1f), new Vector2(170f, -74f), new Vector2(340f, 6f));
        fragmentFill = Img("FragmentFill", fragBg.rectTransform, CombatVfx.EmberColor);
        FillLeft(fragmentFill.rectTransform);

        // Здоровье
        var hpBg = Img("HpBg", panel, new Color(0f, 0f, 0f, 0.6f));
        Place(hpBg.rectTransform, new Vector2(0f, 1f), new Vector2(170f, -104f), new Vector2(340f, 22f));
        hpFill = Img("HpFill", hpBg.rectTransform, new Color(0.62f, 0.08f, 0.06f));
        FillLeft(hpFill.rectTransform);
        hpBlockFill = Img("BlockFill", hpBg.rectTransform, new Color(0.65f, 0.78f, 0.92f, 0.85f));
        FillLeft(hpBlockFill.rectTransform);
        hpBlockFill.rectTransform.anchorMin = new Vector2(0f, 0.7f);
        hpText = Txt("HpText", hpBg.rectTransform, 16, TextAnchor.MiddleCenter, Color.white);
        Stretch(hpText.rectTransform);
    }

    void BuildRightPanel()
    {
        var panel = Rect("Right", combatRoot);
        Place(panel, new Vector2(1f, 0f), new Vector2(-40f - 190f, bottomMargin + 80f), new Vector2(380f, 140f));

        pilesText = Txt("Piles", panel, 18, TextAnchor.MiddleRight, new Color(0.95f, 0.88f, 0.75f));
        Place(pilesText.rectTransform, new Vector2(1f, 1f), new Vector2(-190f, -14f), new Vector2(380f, 28f));

        var drawBg = Img("AutoDrawBg", panel, new Color(0f, 0f, 0f, 0.5f));
        Place(drawBg.rectTransform, new Vector2(1f, 1f), new Vector2(-110f, -40f), new Vector2(220f, 5f));
        autoDrawFill = Img("AutoDrawFill", drawBg.rectTransform, new Color(0.95f, 0.88f, 0.75f, 0.8f));
        FillLeft(autoDrawFill.rectTransform);

        reloadText = Txt("Reload", panel, 18, TextAnchor.MiddleRight, new Color(1f, 0.75f, 0.45f));
        Place(reloadText.rectTransform, new Vector2(1f, 1f), new Vector2(-190f, -66f), new Vector2(380f, 28f));

        hintText = Txt("Hint", panel, 14, TextAnchor.MiddleRight, new Color(1f, 1f, 1f, 0.45f));
        Place(hintText.rectTransform, new Vector2(1f, 1f), new Vector2(-190f, -100f), new Vector2(420f, 40f));
        hintText.text = "LMB - strike    Q - knife    TAB - hide cards\n1-6 - cards    R - new hand    U - forge (debug)";
    }

    // ===================== Кадр =====================
    void Update()
    {
        if (player == null) return;
        float dt = Time.unscaledDeltaTime;

        bool combat = player.InCombat && (InventoryUI.Instance == null || !InventoryUI.Instance.IsOpen); // окно инвентаря закрывает руку
        if (combatRoot.gameObject.activeSelf != combat) { combatRoot.gameObject.SetActive(combat); dirty = true; }

        promptText.text = player.CurrentPrompt;
        crosshair.enabled = !player.Health.IsDead && (player.Controller == null || !player.Controller.InCutscene);

        // Вспышка урона
        vignetteAlpha = Mathf.MoveTowards(vignetteAlpha, 0f, dt * 1.6f);
        var vc = vignetteColor; vc.a = vignetteAlpha;
        vignette.color = vc;

        if (messageTime > 0f)
        {
            messageTime -= dt;
            var mc = messageText.color; mc.a = Mathf.Clamp01(messageTime * 2f);
            messageText.color = mc;
        }

        UpdateStamina(dt, combat);
        emberFlash = Mathf.MoveTowards(emberFlash, 0f, dt * 3f);
        UpdateDrawnHud();

        if (!combat) return;
        if (dirty) { Refresh(); dirty = false; }
        Animate(dt);
        UpdateHandSlide(dt);
        UpdatePreview(dt);

        statusText.text = player.Status.Describe();
        reloadText.text = $"R - new hand ({cards?.ReloadCost} Ember)";
        reloadText.color = cards != null && player.Ember.CanSpend(cards.ReloadCost)
            ? new Color(1f, 0.75f, 0.45f) : new Color(0.6f, 0.4f, 0.35f);
        if (cards != null) autoDrawFill.rectTransform.anchorMax = new Vector2(cards.AutoDrawProgress, 1f);

        UpdateEmber();
    }

    void Refresh()
    {
        // Здоровье
        var h = player.Health;
        hpFill.rectTransform.anchorMax = new Vector2(h.Normalized, 1f);
        hpBlockFill.rectTransform.anchorMax = new Vector2(Mathf.Clamp01(h.Block / Mathf.Max(1f, h.maxHealth)), 1f);
        hpText.text = h.Block > 0f
            ? $"{Mathf.CeilToInt(h.Current)} of {h.maxHealth:0}   +{Mathf.CeilToInt(h.Block)} block"
            : $"{Mathf.CeilToInt(h.Current)} of {h.maxHealth:0}";

        if (cards == null) return;
        var deck = cards.Deck;
        pilesText.text = $"Draw {deck.drawPile.Count}   Discard {deck.discardPile.Count}   Exhausted {deck.exhaustPile.Count}";

        for (int i = 0; i < slots.Count; i++)
        {
            var s = slots[i];
            CardInstance c = i < deck.hand.Count ? deck.hand[i] : null;
            s.content.gameObject.SetActive(c != null);
            s.keyBg.gameObject.SetActive(c != null);
            if (c == null) { s.uid = -1; continue; }
            if (s.uid != c.uid) { s.uid = c.uid; s.appear = 1f; }
            FillSlot(s, c);
        }
    }

    void FillSlot(Slot s, CardInstance c)
    {
        if (s == null || c == null || c.definition == null) return;
        var stats = player.Status;
        s.art.texture = c.definition.art;
        s.name.text = c.Name;
        s.name.color = c.upgraded ? new Color(0.1f, 0.35f, 0.08f) : inkColor;

        bool playable = c.IsPlayable;
        bool affordable = player.Ember.CanSpend(c.Cost);
        s.cost.text = playable ? c.Cost.ToString() : "-";
        s.cost.color = !affordable ? new Color(0.65f, 0.08f, 0.05f)
                     : c.Cost < c.definition.cost ? new Color(0.1f, 0.4f, 0.08f) : inkColor;

        s.damage.text = c.TryGetFirstOfKind(CardValueKind.Damage, stats, out float dmg) ? Mathf.RoundToInt(dmg).ToString() : "";
        s.block.text = c.TryGetFirstOfKind(CardValueKind.Block, stats, out float blk) ? Mathf.RoundToInt(blk).ToString() : "";
        s.desc.text = c.BuildDescription(stats);
        s.type.text = TypeName(c.Type);

        Color tint = c.Type == CardType.Curse ? new Color(0.82f, 0.7f, 0.9f)
                   : c.Type == CardType.Junk ? new Color(0.85f, 0.85f, 0.82f) : Color.white;
        if (cards.ForgeMode) tint = CardForge.CanUpgrade(c) ? new Color(1f, 0.92f, 0.6f) : tint * 0.6f;
        s.art.color = affordable ? tint : tint * new Color(0.6f, 0.6f, 0.6f, 1f);

        // Новый шаблон: название нарисовано, числа на кулаке и щите, описание внизу во всю ширину
        bool titled = c.definition.titledArt;
        s.name.enabled = !titled;
        s.type.enabled = !titled;
        CardFace.SetZone(s.damage.rectTransform, titled ? CardFace.Fist : Zones.Damage);
        CardFace.SetZone(s.block.rectTransform, titled ? CardFace.Shield : Zones.Block);
        CardFace.SetZone(s.desc.rectTransform, titled ? CardFace.Desc : Zones.Desc);
        CardFace.ApplyCrosses(c.definition, s.crossFist, s.crossShield, s.art.color);
    }

    void BuildPreview()
    {
        previewRoot = Rect("CardPreview", combatRoot);
        Place(previewRoot, new Vector2(0f, 0.5f), new Vector2(40f + previewSize.x * 0.5f, 70f), previewSize + new Vector2(previewSize.x + 400f, 0f));
        previewRoot.pivot = new Vector2(0.5f, 0.5f);
        previewGroup = previewRoot.gameObject.AddComponent<CanvasGroup>();
        previewGroup.alpha = 0f;
        previewGroup.blocksRaycasts = false;
        // Корень шире карты: слева карта, справа панель описания
        previewRoot.pivot = new Vector2(0f, 0.5f);
        previewRoot.anchoredPosition = new Vector2(40f, 70f);

        var cardRt = Rect("Card", previewRoot);
        cardRt.anchorMin = cardRt.anchorMax = new Vector2(0f, 0.5f);
        cardRt.pivot = new Vector2(0f, 0.5f);
        cardRt.sizeDelta = previewSize;
        cardRt.anchoredPosition = Vector2.zero;
        var shadow = Img("Shadow", cardRt, new Color(0f, 0f, 0f, 0.45f));
        Place(shadow.rectTransform, new Vector2(0.5f, 0.5f), new Vector2(6f, -8f), previewSize + new Vector2(8f, 8f));
        preview = new Slot { root = cardRt };
        BuildCardVisual(preview, cardRt, previewSize);

        infoRoot = Rect("Info", previewRoot);
        infoRoot.anchorMin = infoRoot.anchorMax = new Vector2(0f, 0.5f);
        infoRoot.pivot = new Vector2(0f, 0.5f);
        infoRoot.sizeDelta = new Vector2(380f, previewSize.y * 0.8f);
        infoRoot.anchoredPosition = new Vector2(previewSize.x + 18f, 0f);
        var bg = Img("Bg", infoRoot, new Color(0.05f, 0.035f, 0.025f, 0.82f));
        Stretch(bg.rectTransform);
        var edge = Img("Edge", infoRoot, new Color(1f, 0.7f, 0.35f, 0.6f));
        edge.rectTransform.anchorMin = new Vector2(0f, 0f); edge.rectTransform.anchorMax = new Vector2(0f, 1f);
        edge.rectTransform.pivot = new Vector2(0f, 0.5f); edge.rectTransform.sizeDelta = new Vector2(3f, 0f);
        edge.rectTransform.anchoredPosition = Vector2.zero;

        infoTitle = Txt("Title", infoRoot, 28, TextAnchor.UpperLeft, new Color(1f, 0.85f, 0.6f));
        Inset(infoTitle.rectTransform, 22f, 18f, 22f, -1f, 70f);
        infoTitle.fontStyle = FontStyle.Bold;
        infoTitle.supportRichText = true;
        infoBody = Txt("Body", infoRoot, 20, TextAnchor.UpperLeft, new Color(0.95f, 0.9f, 0.82f));
        Inset(infoBody.rectTransform, 22f, 96f, 22f, 70f, -1f);
        infoBody.supportRichText = true;
        infoBody.lineSpacing = 1.1f;
        infoHint = Txt("Hint", infoRoot, 17, TextAnchor.LowerLeft, new Color(1f, 0.75f, 0.45f));
        Inset(infoHint.rectTransform, 22f, -1f, 22f, 16f, 50f);
        infoHint.supportRichText = true;
    }

    // Отступы внутри родителя: left, top, right, bottom; height > 0 — фиксированная высота от top или bottom
    static void Inset(RectTransform rt, float left, float top, float right, float bottom, float height)
    {
        if (top >= 0f && bottom >= 0f)
        {
            rt.anchorMin = Vector2.zero; rt.anchorMax = Vector2.one;
            rt.offsetMin = new Vector2(left, bottom); rt.offsetMax = new Vector2(-right, -top);
        }
        else if (top >= 0f)
        {
            rt.anchorMin = new Vector2(0f, 1f); rt.anchorMax = Vector2.one; rt.pivot = new Vector2(0.5f, 1f);
            rt.offsetMin = new Vector2(left, -top - height); rt.offsetMax = new Vector2(-right, -top);
        }
        else
        {
            rt.anchorMin = Vector2.zero; rt.anchorMax = new Vector2(1f, 0f); rt.pivot = new Vector2(0.5f, 0f);
            rt.offsetMin = new Vector2(left, bottom); rt.offsetMax = new Vector2(-right, bottom + height);
        }
    }

    void UpdatePreview(float dt)
    {
        var sel = cards != null ? cards.SelectedCard : null;
        if (sel != null) previewCard = sel;
        previewShow = Mathf.MoveTowards(previewShow, sel != null ? 1f : 0f, dt * (sel != null ? 8f : 6f));
        float e = 1f - (1f - previewShow) * (1f - previewShow);
        previewGroup.alpha = e;
        previewRoot.anchoredPosition = new Vector2(40f - (1f - e) * 60f, 70f);
        if (previewShow <= 0f || previewCard == null) return;

        var c = previewCard;
        FillSlot(preview, c);
        int slot = cards.SelectedSlot;
        string typeLine = $"<size=18><color=#C9B48F>{TypeName(c.Type)}</color></size>";
        infoTitle.text = $"{c.Name}\n{typeLine}";
        var sb = new System.Text.StringBuilder();
        sb.Append(c.IsPlayable ? $"Cost: <b>{c.Cost}</b> Ember\n\n" : "\n");
        sb.Append(c.BuildDescription(player.Status));
        if (CardForge.CanUpgrade(c))
            sb.Append("\n\n<size=22><color=#9C8C70>Upgrade: ").Append(CardForge.DescribeUpgrade(c)).Append("</color></size>");
        infoBody.text = sb.ToString();

        string key = slot >= 0 ? (slot + 1).ToString() : "?";
        if (!c.IsPlayable) infoHint.text = "<color=#C0504A>This card cannot be played</color>\nRMB - close";
        else if (!player.Ember.CanSpend(c.Cost)) infoHint.text = $"<color=#C0504A>Not enough Ember ({player.Ember.Current} of {c.Cost})</color>\nRMB - close";
        else infoHint.text = $"Press <b>{key}</b> again to play\nRMB - cancel";
    }

    /// <summary>Арт + тексты в зонах шаблона. Общий для слотов руки и крупного показа.</summary>
    void BuildCardVisual(Slot s, RectTransform parent, Vector2 size)
    {
        s.content = Rect("Card", parent);
        Stretch(s.content);
        s.group = s.content.gameObject.AddComponent<CanvasGroup>();

        var artGo = new GameObject("Art", typeof(RectTransform));
        artGo.transform.SetParent(s.content, false);
        s.art = artGo.AddComponent<RawImage>();
        s.art.raycastTarget = false;
        Stretch(s.art.rectTransform);
        s.crossFist = CardFace.MakeCross(s.content, "CrossFist", CardFace.Fist);
        s.crossShield = CardFace.MakeCross(s.content, "CrossShield", CardFace.Shield);

        float k = size.x / 160f;
        s.name = ZoneText(s.content, "Name", Zones.Name, Mathf.RoundToInt(14 * k), TextAnchor.MiddleCenter, inkColor, FontStyle.Bold);
        s.name.resizeTextForBestFit = true; s.name.resizeTextMinSize = 8; s.name.resizeTextMaxSize = Mathf.RoundToInt(15 * k);
        s.cost = ZoneText(s.content, "Cost", Zones.Cost, Mathf.RoundToInt(26 * k), TextAnchor.MiddleCenter, inkColor, FontStyle.Bold);
        Outline(s.cost, parchmentColor, 1.5f);
        s.cost.rectTransform.anchoredPosition = new Vector2(0f, -4f * k);
        s.damage = ZoneText(s.content, "Damage", Zones.Damage, Mathf.RoundToInt(22 * k), TextAnchor.MiddleCenter, new Color(0.45f, 0.05f, 0.03f), FontStyle.Bold);
        Outline(s.damage, parchmentColor, 2f);
        s.block = ZoneText(s.content, "Block", Zones.Block, Mathf.RoundToInt(22 * k), TextAnchor.MiddleCenter, new Color(0.08f, 0.18f, 0.35f), FontStyle.Bold);
        Outline(s.block, parchmentColor, 2f);
        s.desc = ZoneText(s.content, "Description", Zones.Desc, Mathf.RoundToInt(11 * k), TextAnchor.UpperLeft, inkColor, FontStyle.Normal);
        s.desc.resizeTextForBestFit = true; s.desc.resizeTextMinSize = 7; s.desc.resizeTextMaxSize = Mathf.RoundToInt(12 * k);
        s.desc.lineSpacing = 0.9f;
        s.type = ZoneText(s.content, "Type", Zones.Type, Mathf.RoundToInt(8 * k), TextAnchor.MiddleCenter, new Color(0.3f, 0.2f, 0.12f), FontStyle.Italic);
    }

    static string TypeName(CardType t)
    {
        switch (t)
        {
            case CardType.Attack: return "Attack";
            case CardType.Defense: return "Defense";
            case CardType.Junk: return "Junk";
            default: return "Curse";
        }
    }

    void Animate(float dt)
    {
        for (int i = 0; i < slots.Count; i++)
        {
            var s = slots[i];
            s.appear = Mathf.MoveTowards(s.appear, 0f, dt * 5f);
            s.shake = Mathf.MoveTowards(s.shake, 0f, dt * 4f);
            float x = Mathf.Sin(Time.unscaledTime * 60f) * 8f * s.shake;
            float y = -s.appear * s.appear * 60f;
            bool casting = cards.IsCasting;
            bool selected = i == cards.SelectedSlot;
            s.lift = Mathf.MoveTowards(s.lift, selected ? 1f : 0f, dt * 7f);
            y += s.lift * 26f;
            var hc = s.highlight.color; hc.a = s.lift * (0.65f + 0.2f * Mathf.Sin(Time.unscaledTime * 6f));
            s.highlight.color = hc;
            s.highlight.rectTransform.anchoredPosition = new Vector2(0f, y);
            s.content.anchoredPosition = new Vector2(x, y);
            s.keyBg.rectTransform.anchoredPosition = new Vector2(0f, 12f + y);
            s.group.alpha = (1f - s.appear * 0.8f) * (casting ? 0.75f : 1f);
        }
    }

    void UpdateHandSlide(float dt)
    {
        handHidden = cards != null && cards.HandHidden;   // TAB обрабатывает CardCombatController
        handSlide = Mathf.Lerp(handSlide, handHidden ? 1f : 0f, 1f - Mathf.Exp(-handSlideSpeed * dt));
        // Убранная рука уезжает вниз за край экрана, торчит только верх карт (названия и номера)
        float hiddenY = hiddenPeek - cardSize.y * 0.5f;
        handRoot.anchoredPosition = new Vector2(0f, Mathf.Lerp(handBaseY, hiddenY, handSlide * handSlide * (3f - 2f * handSlide)));
        var c = handTabText.color; c.a = Mathf.Clamp01(handSlide * 1.5f - 0.5f) * 0.8f;
        handTabText.color = c;
    }

    void UpdateStamina(float dt, bool combat)
    {
        var st = player.Stamina;
        if (st == null || staminaFill == null) return;
        float k = st.Normalized;
        staminaFill.rectTransform.anchorMax = new Vector2(k, 1f);
        staminaDenied = Mathf.MoveTowards(staminaDenied, 0f, dt * 2.5f);
        Color baseCol = st.Exhausted ? new Color(0.6f, 0.38f, 0.25f) : new Color(0.78f, 0.74f, 0.45f);
        staminaFill.color = Color.Lerp(baseCol, new Color(0.9f, 0.15f, 0.08f), staminaDenied);
        bool show = combat || k < 0.999f || staminaDenied > 0f;
        staminaAlpha = Mathf.MoveTowards(staminaAlpha, show ? 1f : 0f, dt * (show ? 4f : 0.8f));
        staminaGroup.alpha = staminaAlpha;
    }

    void UpdateEmber()
    {
        var e = player.Ember;
        emberText.text = $"Ember  {e.Current} of {e.maxEmber}";
        for (int i = 0; i < emberPips.Count; i++)
        {
            bool active = i < e.maxEmber;
            emberPips[i].gameObject.SetActive(active);
            if (!active) continue;
            bool lit = i < e.Current;
            Color c = lit ? CombatVfx.EmberColor : new Color(0.15f, 0.1f, 0.08f, 0.8f);
            if (lit && emberFlash > 0f) c = Color.Lerp(c, Color.white, emberFlash * 0.6f);
            emberPips[i].color = c;
        }
        fragmentFill.rectTransform.anchorMax = new Vector2(e.FragmentProgress, 1f);
    }

    // ===================== События =====================
    void OnPlayerDamaged(DamageInfo info, DamageResult r)
    {
        if (r.dealt > 0f) Flash(new Color(0.6f, 0f, 0f), Mathf.Clamp(r.dealt / 20f, 0.25f, 0.6f));
        else if (r.blocked > 0f) Flash(new Color(0.5f, 0.7f, 1f), 0.2f);
    }

    void OnPlayFailed(int slot, string reason)
    {
        if (slot >= 0 && slot < slots.Count) slots[slot].shake = 1f;
        if (!string.IsNullOrEmpty(reason)) ShowMessage(reason);
    }

    void Flash(Color c, float alpha)
    {
        vignetteColor = c;
        vignetteAlpha = Mathf.Max(vignetteAlpha, alpha);
    }

    void ShowMessage(string msg)
    {
        messageText.text = msg;
        messageTime = 2.2f;
    }

    // ===================== Утилиты UI =====================
    RectTransform Rect(string n, Transform parent)
    {
        var go = new GameObject(n, typeof(RectTransform));
        go.transform.SetParent(parent, false);
        return (RectTransform)go.transform;
    }

    Image Img(string n, Transform parent, Color c)
    {
        var rt = Rect(n, parent);
        var img = rt.gameObject.AddComponent<Image>();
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
        sh.effectColor = new Color(0f, 0f, 0f, 0.8f);
        sh.effectDistance = new Vector2(1.5f, -1.5f);
        return t;
    }

    Text ZoneText(RectTransform parent, string n, Vector4 zone, int size, TextAnchor anchor, Color c, FontStyle style)
    {
        var rt = Rect(n, parent);
        rt.anchorMin = new Vector2(zone.x, 1f - zone.w);
        rt.anchorMax = new Vector2(zone.z, 1f - zone.y);
        rt.offsetMin = rt.offsetMax = Vector2.zero;
        var t = rt.gameObject.AddComponent<Text>();
        t.font = font;
        t.fontSize = GameFont.Size(size);
        t.fontStyle = style;
        // Длинные описания ужимаются, а не обрезаются
        t.resizeTextForBestFit = true;
        t.resizeTextMaxSize = t.fontSize;
        t.resizeTextMinSize = Mathf.Max(6, Mathf.RoundToInt(t.fontSize * 0.55f));
        t.alignment = anchor;
        t.color = c;
        t.supportRichText = true;
        t.raycastTarget = false;
        t.horizontalOverflow = HorizontalWrapMode.Wrap;
        t.verticalOverflow = VerticalWrapMode.Truncate;
        return t;
    }

    static void Outline(Text t, Color c, float d)
    {
        var o = t.gameObject.AddComponent<UnityEngine.UI.Outline>();
        o.effectColor = c;
        o.effectDistance = new Vector2(d, -d);
    }

    static void Stretch(RectTransform rt)
    {
        rt.anchorMin = Vector2.zero; rt.anchorMax = Vector2.one;
        rt.offsetMin = rt.offsetMax = Vector2.zero;
    }

    static void FillLeft(RectTransform rt)
    {
        rt.anchorMin = Vector2.zero; rt.anchorMax = Vector2.one;
        rt.pivot = new Vector2(0f, 0.5f);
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
