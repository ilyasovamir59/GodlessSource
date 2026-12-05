using System.Collections.Generic;
using UnityEngine;
using UnityEngine.EventSystems;
using UnityEngine.InputSystem;
using UnityEngine.InputSystem.UI;
using UnityEngine.UI;

/// <summary>
/// Окно инвентаря (I) и торговли с продавцом (E у продавца). Собирается кодом (uGUI, шрифт DoodleCry).
/// Вид: тёмная полупрозрачная панель, чёрные ячейки, светлая рамка выбранной; у продавца карт — ряд «Cards for sale».
///   • сетка ячеек: значок (иконка предмета или цветной жетон), количество; клик — выбрать;
///   • справа — описание выбранного, цена у торговца, кнопки: Eat (еда) или Sell 1 / Sell all (торговля);
///   • пока окно открыто, курсор свободен, игрок стоит; I или Esc — закрыть.
/// </summary>
public class InventoryUI : MonoBehaviour
{
    public static InventoryUI Instance { get; private set; }
    public bool IsOpen => root != null && root.gameObject.activeSelf;

    const int Columns = 6;
    const float SlotSize = 100f, SlotGap = 10f;

    class SlotView
    {
        public Image bg, icon;
        public Outline border;
        public RawImage iconTex;
        public Text count, tag;
    }
    const int SelWeapon = -2, SelHeld = -3, SelCard = -10, MaxCards = 5;
    SlotView weaponSlot, heldSlot;
    readonly List<SlotView> cardSlots = new List<SlotView>();
    readonly List<GameObject> equipWidgets = new List<GameObject>(), cardWidgets = new List<GameObject>();

    // Палитра: тёмное стекло и чёрные ячейки
    static readonly Color PanelColor = new Color(0.015f, 0.015f, 0.02f, 0.62f);
    static readonly Color SlotColor = new Color(0f, 0f, 0f, 0.78f);
    static readonly Color SlotSelColor = new Color(0.12f, 0.12f, 0.13f, 0.9f);
    static readonly Color BorderColor = new Color(0.86f, 0.84f, 0.8f, 0.85f);
    static readonly Color ButtonColor = new Color(0.07f, 0.07f, 0.08f, 0.92f);
    static readonly Color TitleColor = new Color(0.92f, 0.9f, 0.86f);
    static readonly Color LabelColor = new Color(0.75f, 0.73f, 0.7f);

    PlayerCombat player;
    PlayerInventory inv;
    MerchantTrade merchant;
    Font font;
    RectTransform root, grid;
    Text title, coinsText, hint, detailName, detailCategory, detailBody, detailPrice;
    Image detailIcon; RawImage detailIconTex;
    Button primaryBtn, secondaryBtn;
    Text primaryText, secondaryText;
    readonly List<SlotView> slots = new List<SlotView>();
    int selected = -1;
    bool dirty, movedLocked;
    static Sprite circle;

    public void Bind(PlayerCombat p) { player = p; inv = p != null ? p.Inventory : null; }

    void Awake() => Instance = this;
    void OnDestroy()
    {
        if (Instance == this) Instance = null;
        if (inv != null) { inv.OnChanged -= MarkDirty; inv.OnEquipmentChanged -= MarkDirty; }
    }

    void Start()
    {
        if (player == null) Bind(FindFirstObjectByType<PlayerCombat>());
        if (player == null || inv == null) { enabled = false; return; }
        font = GameFont.Get();
        EnsureEventSystem();
        Build();
        inv.OnChanged += MarkDirty;
        inv.OnEquipmentChanged += MarkDirty;
        root.gameObject.SetActive(false);
    }

    void MarkDirty() => dirty = true;

    // ===================== Открыть / закрыть =====================
    public void OpenInventory() { merchant = null; Open(); }
    public void OpenTrade(MerchantTrade m) { merchant = m; Open(); }

    void Open()
    {
        if (root == null) return;
        root.gameObject.SetActive(true);
        if (selected >= 0 || selected == -1) selected = inv.slots.Count > 0 ? Mathf.Clamp(selected, 0, inv.slots.Count - 1) : SelWeapon;
        var c = player.Controller;
        if (c != null)
        {
            c.uiOpen = true;
            movedLocked = c.canMove;
            c.canMove = false;
            c.LockCursor(false);
        }
        dirty = true;
    }

    public void Close()
    {
        if (!IsOpen) return;
        root.gameObject.SetActive(false);
        merchant = null;
        var c = player.Controller;
        if (c != null)
        {
            c.uiOpen = false;
            if (movedLocked && !player.Health.IsDead) c.canMove = true;
            if (!player.Health.IsDead) c.LockCursor(true);
        }
    }

    // Клавиши — в LateUpdate: контроллер игрока уже обработал этот кадр и не перехватит Esc
    void LateUpdate()
    {
        if (player == null) return;
        var kb = Keyboard.current;
        bool canOpen = !player.Health.IsDead && (player.Controller == null || !player.Controller.InCutscene);
        if (IsOpen)
        {
            bool far = merchant != null && (merchant.transform.position - player.transform.position).sqrMagnitude > 4.5f * 4.5f;
            if (!canOpen || (kb != null && (kb.iKey.wasPressedThisFrame || kb.escapeKey.wasPressedThisFrame))
                || (merchant != null && (!merchant.Available || far)))
            { Close(); return; }
            if (dirty) { dirty = false; Refresh(); }
        }
        else if (canOpen && kb != null && kb.iKey.wasPressedThisFrame && Cursor.lockState == CursorLockMode.Locked)
            OpenInventory();
    }

    // ===================== Построение =====================
    void Build()
    {
        var canvas = gameObject.AddComponent<Canvas>();
        canvas.renderMode = RenderMode.ScreenSpaceOverlay;
        canvas.sortingOrder = 60;
        var scaler = gameObject.AddComponent<CanvasScaler>();
        scaler.uiScaleMode = CanvasScaler.ScaleMode.ScaleWithScreenSize;
        scaler.referenceResolution = new Vector2(1920f, 1080f);
        scaler.matchWidthOrHeight = 0.5f;
        gameObject.AddComponent<GraphicRaycaster>();

        root = Rect("Window", transform);
        Stretch(root);
        var dim = Img("Dim", root, new Color(0f, 0f, 0f, 0.3f));
        Stretch(dim.rectTransform);
        dim.raycastTarget = true;

        float gridW = Columns * SlotSize + (Columns - 1) * SlotGap;
        var panel = Img("Panel", root, PanelColor);
        Place(panel.rectTransform, new Vector2(0.5f, 0.5f), Vector2.zero, new Vector2(gridW + 470f, 790f));
        var prt = panel.rectTransform;
        var edge = Img("Edge", prt, new Color(1f, 1f, 1f, 0.14f));
        edge.rectTransform.anchorMin = new Vector2(0f, 1f); edge.rectTransform.anchorMax = Vector2.one;
        edge.rectTransform.pivot = new Vector2(0.5f, 1f); edge.rectTransform.sizeDelta = new Vector2(0f, 3f);
        edge.rectTransform.anchoredPosition = Vector2.zero;

        title = Txt("Title", prt, 30, TextAnchor.MiddleLeft, TitleColor);
        TopLeft(title.rectTransform, new Vector2(30f, -14f), new Vector2(700f, 50f));
        coinsText = Txt("Coins", prt, 24, TextAnchor.MiddleRight, new Color(1f, 0.82f, 0.35f));
        coinsText.rectTransform.anchorMin = coinsText.rectTransform.anchorMax = new Vector2(1f, 1f);
        coinsText.rectTransform.pivot = new Vector2(1f, 0.5f);
        coinsText.rectTransform.anchoredPosition = new Vector2(-30f, -38f);
        coinsText.rectTransform.sizeDelta = new Vector2(400f, 50f);

        grid = Rect("Grid", prt);
        grid.anchorMin = grid.anchorMax = new Vector2(0f, 1f);
        grid.pivot = new Vector2(0f, 1f);
        grid.anchoredPosition = new Vector2(30f, -80f);
        grid.sizeDelta = new Vector2(gridW, 4 * SlotSize + 3 * SlotGap);
        int count = inv.slotCount;
        for (int i = 0; i < count; i++)
        {
            int index = i;
            slots.Add(BuildSlot("Slot" + i, grid, new Vector2((i % Columns) * (SlotSize + SlotGap), -(i / Columns) * (SlotSize + SlotGap)), () => { selected = index; dirty = true; }));
        }

        // Снаряжение: оружие (Q) и предмет в руке (фонарь)
        var wLabel = Txt("WeaponLabel", prt, 20, TextAnchor.MiddleLeft, LabelColor);
        TopLeft(wLabel.rectTransform, new Vector2(30f, -522f), new Vector2(250f, 30f));
        wLabel.text = "Weapon";
        var hLabel = Txt("HeldLabel", prt, 20, TextAnchor.MiddleLeft, LabelColor);
        TopLeft(hLabel.rectTransform, new Vector2(320f, -522f), new Vector2(250f, 30f));
        hLabel.text = "In hand";
        weaponSlot = BuildSlot("WeaponSlot", prt, new Vector2(30f, -560f), () => { selected = SelWeapon; dirty = true; });
        heldSlot = BuildSlot("HeldSlot", prt, new Vector2(30f + 290f, -560f), () => { selected = SelHeld; dirty = true; });
        var wHint = Txt("WeaponHint", prt, 16, TextAnchor.MiddleLeft, new Color(1f, 1f, 1f, 0.5f));
        TopLeft(wHint.rectTransform, new Vector2(30f + SlotSize + 14f, -585f), new Vector2(170f, 50f));
        wHint.text = "Q - draw\nor put away";
        var hHint = Txt("HeldHint", prt, 16, TextAnchor.MiddleLeft, new Color(1f, 1f, 1f, 0.5f));
        TopLeft(hHint.rectTransform, new Vector2(320f + SlotSize + 14f, -585f), new Vector2(230f, 50f));
        hHint.text = "Pick a lantern in the bag\nand press Hold";
        equipWidgets.AddRange(new[] { wLabel.gameObject, hLabel.gameObject, wHint.gameObject, hHint.gameObject, weaponSlot.bg.gameObject, heldSlot.bg.gameObject });

        // Карты у продавца: на месте снаряжения (в торговле оно не нужно)
        var cLabel = Txt("CardsLabel", prt, 20, TextAnchor.MiddleLeft, LabelColor);
        TopLeft(cLabel.rectTransform, new Vector2(30f, -522f), new Vector2(500f, 30f));
        cLabel.text = "For sale";
        cardWidgets.Add(cLabel.gameObject);
        for (int i = 0; i < MaxCards; i++)
        {
            int index = i;
            var cs = BuildSlot("CardSlot" + i, prt, new Vector2(30f + i * (SlotSize + SlotGap), -560f), () => { selected = SelCard - index; dirty = true; });
            Place(cs.icon.rectTransform, new Vector2(0.5f, 0.5f), new Vector2(0f, 4f), new Vector2(64f, 86f));
            cardSlots.Add(cs);
            cardWidgets.Add(cs.bg.gameObject);
        }
        foreach (var w in cardWidgets) w.SetActive(false);

        // Описание
        var det = Rect("Details", prt);
        det.anchorMin = det.anchorMax = new Vector2(0f, 1f);
        det.pivot = new Vector2(0f, 1f);
        det.anchoredPosition = new Vector2(30f + gridW + 30f, -80f);
        det.sizeDelta = new Vector2(380f, 580f);
        var detBg = Img("Bg", det, new Color(0f, 0f, 0f, 0.4f));
        Stretch(detBg.rectTransform);

        detailIcon = Img("Icon", det, Color.white);
        detailIcon.sprite = Circle();
        TopLeft(detailIcon.rectTransform, new Vector2(20f, -20f), new Vector2(80f, 80f));
        detailIconTex = RawImg("IconTex", detailIcon.rectTransform);
        detailName = Txt("Name", det, 26, TextAnchor.MiddleLeft, TitleColor);
        TopLeft(detailName.rectTransform, new Vector2(115f, -15f), new Vector2(255f, 60f));
        detailName.resizeTextForBestFit = true; detailName.resizeTextMinSize = 10; detailName.resizeTextMaxSize = detailName.fontSize;
        detailName.verticalOverflow = VerticalWrapMode.Truncate;
        detailCategory = Txt("Category", det, 17, TextAnchor.MiddleLeft, new Color(0.79f, 0.7f, 0.56f));
        TopLeft(detailCategory.rectTransform, new Vector2(115f, -75f), new Vector2(255f, 26f));
        detailBody = Txt("Body", det, 18, TextAnchor.UpperLeft, new Color(0.93f, 0.88f, 0.8f));
        TopLeft(detailBody.rectTransform, new Vector2(20f, -125f), new Vector2(340f, 250f));
        detailBody.lineSpacing = 1.05f;
        detailPrice = Txt("Price", det, 19, TextAnchor.MiddleLeft, new Color(1f, 0.82f, 0.35f));
        TopLeft(detailPrice.rectTransform, new Vector2(20f, -370f), new Vector2(340f, 30f));

        primaryBtn = Btn("Primary", det, new Vector2(20f, -430f), new Vector2(165f, 60f), out primaryText);
        secondaryBtn = Btn("Secondary", det, new Vector2(195f, -430f), new Vector2(165f, 60f), out secondaryText);
        primaryBtn.onClick.AddListener(OnPrimary);
        secondaryBtn.onClick.AddListener(OnSecondary);

        hint = Txt("Hint", prt, 16, TextAnchor.MiddleLeft, new Color(1f, 1f, 1f, 0.45f));
        hint.rectTransform.anchorMin = hint.rectTransform.anchorMax = new Vector2(0f, 0f);
        hint.rectTransform.pivot = new Vector2(0f, 0.5f);
        hint.rectTransform.anchoredPosition = new Vector2(30f, 28f);
        hint.rectTransform.sizeDelta = new Vector2(900f, 30f);
    }

    SlotView BuildSlot(string name, RectTransform parent, Vector2 pos, UnityEngine.Events.UnityAction onClick)
    {
        var v = new SlotView();
        v.bg = Img(name, parent, SlotColor);
        v.bg.raycastTarget = true;
        var rt = v.bg.rectTransform;
        rt.anchorMin = rt.anchorMax = new Vector2(0f, 1f);
        rt.pivot = new Vector2(0f, 1f);
        rt.sizeDelta = new Vector2(SlotSize, SlotSize);
        rt.anchoredPosition = pos;
        var b = v.bg.gameObject.AddComponent<Button>();
        b.targetGraphic = v.bg;
        var colors = b.colors; colors.highlightedColor = new Color(1.25f, 1.15f, 1f); colors.pressedColor = new Color(0.8f, 0.75f, 0.7f); b.colors = colors;
        b.onClick.AddListener(onClick);

        // Рамка выбранной ячейки
        v.border = v.bg.gameObject.AddComponent<Outline>();
        v.border.effectColor = BorderColor;
        v.border.effectDistance = new Vector2(3f, -3f);
        v.border.enabled = false;
        v.icon = Img("Icon", rt, Color.white);
        v.icon.sprite = Circle();
        Place(v.icon.rectTransform, new Vector2(0.5f, 0.5f), new Vector2(0f, 6f), new Vector2(62f, 62f));
        v.iconTex = RawImg("IconTex", v.icon.rectTransform);
        v.count = Txt("Count", rt, 18, TextAnchor.LowerRight, new Color(1f, 0.92f, 0.8f));
        v.count.rectTransform.anchorMin = Vector2.zero; v.count.rectTransform.anchorMax = Vector2.one;
        v.count.rectTransform.offsetMin = new Vector2(4f, 2f); v.count.rectTransform.offsetMax = new Vector2(-7f, -4f);
        v.tag = Txt("Tag", rt, 14, TextAnchor.UpperLeft, new Color(1f, 0.8f, 0.4f));
        v.tag.rectTransform.anchorMin = Vector2.zero; v.tag.rectTransform.anchorMax = Vector2.one;
        v.tag.rectTransform.offsetMin = new Vector2(6f, 2f); v.tag.rectTransform.offsetMax = new Vector2(-4f, -4f);
        return v;
    }

    // ===================== Обновление =====================
    void Refresh()
    {
        bool trade = merchant != null;
        title.text = trade ? $"Trade - {merchant.merchantName}" : "Inventory";
        coinsText.text = $"Coins: {inv.coins}";
        bool cardsShop = trade && merchant.SellsCards;
        primaryBtn.interactable = true;
        hint.text = cardsShop ? "Sell your goods or buy something below.    Esc - leave"
                  : trade ? "Click an item, then sell it.    Esc - leave" : "Click an item to see it.    I or Esc - close";
        foreach (var w in equipWidgets) w.SetActive(!cardsShop);
        foreach (var w in cardWidgets) w.SetActive(cardsShop);
        if (!cardsShop && selected <= SelCard) selected = -1;
        if (cardsShop)
        {
            for (int i = 0; i < cardSlots.Count; i++)
            {
                var v = cardSlots[i];
                var good = ShopItem(i);
                if (good != null)
                {
                    v.bg.gameObject.SetActive(true);
                    v.icon.gameObject.SetActive(true);
                    SetIcon(v.icon, v.iconTex, good);
                    v.count.text = merchant.BuyPrice(good).ToString();
                    v.tag.text = "";
                    bool selGood = selected == SelCard - i;
                    v.border.enabled = selGood;
                    v.bg.color = selGood ? SlotSelColor : SlotColor;
                    continue;
                }
                var card = ShopCard(i);
                v.bg.gameObject.SetActive(card != null);
                if (card == null) continue;
                v.icon.gameObject.SetActive(true);
                bool art = card.art != null;
                v.iconTex.gameObject.SetActive(art);
                if (art) { v.iconTex.texture = card.art; v.icon.color = new Color(0f, 0f, 0f, 0f); }
                else v.icon.color = new Color(0.8f, 0.78f, 0.72f);
                v.icon.sprite = art ? null : Circle();
                v.count.text = merchant.CardPrice(card).ToString();
                v.tag.text = "";
                bool selCard = selected == SelCard - i;
                v.border.enabled = selCard;
                v.bg.color = selCard ? SlotSelColor : SlotColor;
            }
            int ci = SelCard - selected;
            if (selected <= SelCard && ci >= ShopCount) selected = inv.slots.Count > 0 ? 0 : (ShopCount > 0 ? SelCard : SelWeapon);
        }
        if (selected >= inv.slots.Count) selected = inv.slots.Count > 0 ? inv.slots.Count - 1 : SelWeapon;
        if (selected == -1) selected = inv.slots.Count > 0 ? 0 : SelWeapon;

        for (int i = 0; i < slots.Count; i++)
        {
            var v = slots[i];
            var st = i < inv.slots.Count ? inv.slots[i] : null;
            bool has = st != null && st.item != null;
            v.icon.gameObject.SetActive(has);
            v.count.text = has && st.count > 1 ? st.count.ToString() : "";
            if (has) SetIcon(v.icon, v.iconTex, st.item);
            v.border.enabled = i == selected && has;
            v.bg.color = i == selected && has ? SlotSelColor : SlotColor;
            v.tag.text = has && FirstStackOf(st.item) == i ? (inv.Held == st.item ? "in hand" : inv.Worn == st.item ? "worn" : "") : "";
        }
        ShowEquip(weaponSlot, inv.Weapon, selected == SelWeapon);
        ShowEquip(heldSlot, inv.Held, selected == SelHeld);

        if (selected <= SelCard && cardsShop) { RefreshCardDetails(); return; }
        if (selected == SelWeapon || selected == SelHeld) { RefreshEquipDetails(trade); return; }

        var sel = selected >= 0 && selected < inv.slots.Count ? inv.slots[selected] : null;
        bool any = sel != null && sel.item != null;
        detailIcon.gameObject.SetActive(any);
        if (!any)
        {
            detailName.text = inv.slots.Count == 0 ? "Empty" : "";
            detailCategory.text = "";
            detailBody.text = inv.slots.Count == 0 ? "Nothing in the bag yet. Look at trees and bushes: some of them bear fruit." : "";
            detailPrice.text = "";
            primaryBtn.gameObject.SetActive(false);
            secondaryBtn.gameObject.SetActive(false);
            return;
        }
        var item = sel.item;
        int total = inv.Count(item);
        SetIcon(detailIcon, detailIconTex, item);
        detailName.text = item.displayName;
        detailCategory.text = $"{item.CategoryName}    x{total}";
        var sb = new System.Text.StringBuilder(item.description);
        if (item.healAmount > 0f) sb.Append($"\n\nRestores {item.healAmount:0} health");
        if (item.staminaAmount > 0f) sb.Append(item.healAmount > 0f ? $" and {item.staminaAmount:0} stamina" : $"\n\nRestores {item.staminaAmount:0} stamina");
        detailBody.text = sb.ToString();

        if (trade)
        {
            int price = merchant.PriceOf(item);
            detailPrice.text = $"The merchant pays {price} each";
            primaryBtn.gameObject.SetActive(true);
            secondaryBtn.gameObject.SetActive(total > 1);
            primaryText.text = $"Sell 1 (+{price})";
            secondaryText.text = $"Sell all (+{price * total})";
        }
        else
        {
            detailPrice.text = $"Worth {item.sellPrice} coins";
            secondaryBtn.gameObject.SetActive(false);
            if (item.Holdable)
            {
                primaryBtn.gameObject.SetActive(true);
                primaryText.text = inv.Held == item ? "Put away" : "Hold";
            }
            else if (item.Wearable)
            {
                primaryBtn.gameObject.SetActive(true);
                primaryText.text = inv.Worn == item ? "Take off" : "Wear";
            }
            else if (player.CanEquipItem(item))
            {
                primaryBtn.gameObject.SetActive(true);
                primaryText.text = "Equip";
            }
            else
            {
                primaryBtn.gameObject.SetActive(item.Usable);
                primaryText.text = "Eat";
            }
        }
    }

    int FirstStackOf(ItemDefinition item)
    {
        for (int i = 0; i < inv.slots.Count; i++) if (inv.slots[i].item == item) return i;
        return -1;
    }

    void ShowEquip(SlotView v, ItemDefinition item, bool sel)
    {
        v.icon.gameObject.SetActive(item != null);
        if (item != null) SetIcon(v.icon, v.iconTex, item);
        v.count.text = "";
        v.tag.text = "";
        v.border.enabled = sel;
        v.bg.color = sel ? SlotSelColor : SlotColor;
    }

    // Прилавок: сначала предметы продавца, за ними карты
    int ShopItemCount => merchant != null && merchant.itemsForSale != null ? merchant.itemsForSale.Count : 0;
    int ShopCount => merchant == null ? 0 : ShopItemCount + merchant.cardsForSale.Count;
    ItemDefinition ShopItem(int i) => i >= 0 && i < ShopItemCount ? merchant.itemsForSale[i] : null;
    CardDefinition ShopCard(int i) { i -= ShopItemCount; return merchant != null && i >= 0 && i < merchant.cardsForSale.Count ? merchant.cardsForSale[i] : null; }

    CardDefinition SelectedCard() => merchant != null && selected <= SelCard ? ShopCard(SelCard - selected) : null;
    ItemDefinition SelectedShopItem() => merchant != null && selected <= SelCard ? ShopItem(SelCard - selected) : null;

    void RefreshCardDetails()
    {
        var good = SelectedShopItem();
        if (good != null)
        {
            secondaryBtn.gameObject.SetActive(false);
            detailIcon.gameObject.SetActive(true);
            SetIcon(detailIcon, detailIconTex, good);
            detailName.text = good.displayName;
            detailCategory.text = good.CategoryName;
            detailBody.text = good.description + (good.IsWeapon ? "\n\nAfter buying: equip it in the bag." : "");
            int gp = merchant.BuyPrice(good);
            bool canPay = inv.coins >= gp;
            detailPrice.text = $"Price: {gp} coins";
            primaryBtn.gameObject.SetActive(true);
            primaryBtn.interactable = canPay;
            primaryText.text = canPay ? $"Buy (-{gp})" : "Not enough coins";
            return;
        }
        var card = SelectedCard();
        secondaryBtn.gameObject.SetActive(false);
        detailIcon.gameObject.SetActive(card != null);
        if (card == null) { detailName.text = ""; detailCategory.text = ""; detailBody.text = ""; detailPrice.text = ""; primaryBtn.gameObject.SetActive(false); return; }
        bool art = card.art != null;
        detailIconTex.gameObject.SetActive(art);
        if (art) { detailIconTex.texture = card.art; detailIcon.color = new Color(0f, 0f, 0f, 0f); }
        else detailIcon.color = new Color(0.8f, 0.78f, 0.72f);
        detailName.text = card.displayName;
        detailCategory.text = $"{card.type} card    cost {card.cost}";
        string body;
        try { body = new CardInstance(card).BuildDescription(player.Status, true); }
        catch { body = card.description; }
        detailBody.text = body + "\n\nGoes into your deck.";
        int price = merchant.CardPrice(card);
        bool afford = inv.coins >= price;
        detailPrice.text = $"Price: {price} coins";
        primaryBtn.gameObject.SetActive(true);
        primaryBtn.interactable = afford;
        primaryText.text = afford ? $"Buy (-{price})" : "Not enough coins";
    }

    void RefreshEquipDetails(bool trade)
    {
        bool weapon = selected == SelWeapon;
        var item = weapon ? inv.Weapon : inv.Held;
        detailPrice.text = "";
        secondaryBtn.gameObject.SetActive(false);
        detailIcon.gameObject.SetActive(item != null);
        if (item == null)
        {
            detailName.text = weapon ? "No weapon" : "Hands free";
            detailCategory.text = weapon ? "Weapon slot" : "In hand";
            detailBody.text = weapon
                ? "You carry no weapon. Find one in the world and take it with E."
                : "Nothing in the left hand. Choose a lantern in the bag and press Hold: it lights the way at night.";
            primaryBtn.gameObject.SetActive(false);
            return;
        }
        SetIcon(detailIcon, detailIconTex, item);
        detailName.text = item.displayName;
        detailCategory.text = weapon ? "Weapon    equipped" : $"{item.CategoryName}    in hand";
        bool drawn = player.Weapon != null && player.Weapon.IsDrawn;
        detailBody.text = item.description + (weapon
            ? (drawn ? "\n\nIn your hand now. Q - put it away." : "\n\nOn your belt. Q - draw it.")
            : "\n\nHeld in the left hand. Drawing the weapon with Q puts it back into the bag.");
        primaryBtn.gameObject.SetActive(!weapon && !trade);
        primaryText.text = "Put away";
    }

    void OnPrimary()
    {
        if (selected <= SelCard)
        {
            var good = SelectedShopItem();
            if (good != null && merchant != null) merchant.BuyItem(player, good);
            var card = SelectedCard();
            if (card != null && merchant != null) merchant.BuyCard(player, card);
            dirty = true;
            return;
        }
        primaryBtn.interactable = true;
        if (selected == SelHeld) { inv.SetHeld(null); dirty = true; return; }
        var item = SelectedItem();
        if (item == null) return;
        if (merchant != null) merchant.Sell(inv, item, 1);
        else if (item.Holdable)
        {
            if (inv.Held == item) inv.SetHeld(null);
            else
            {
                // Взять фонарь — оружие убирается на пояс
                if (player.Weapon != null && player.Weapon.IsDrawn) player.SetWeaponDrawn(false);
                inv.SetHeld(item);
            }
        }
        else if (item.Wearable) inv.SetWorn(inv.Worn == item ? null : item);
        else if (player.CanEquipItem(item)) player.EquipItem(item);
        else inv.Use(item);
        dirty = true;
    }

    void OnSecondary()
    {
        var item = SelectedItem();
        if (item == null || merchant == null) return;
        merchant.Sell(inv, item, inv.Count(item));
        dirty = true;
    }

    ItemDefinition SelectedItem() => selected >= 0 && selected < inv.slots.Count ? inv.slots[selected].item : null;

    static void SetIcon(Image img, RawImage tex, ItemDefinition item)
    {
        bool hasTex = item.icon != null;
        tex.gameObject.SetActive(hasTex);
        if (hasTex) { tex.texture = item.icon; img.color = new Color(0f, 0f, 0f, 0f); }
        else img.color = item.color;
    }

    // ===================== Утилиты =====================
    static void EnsureEventSystem()
    {
        if (FindFirstObjectByType<EventSystem>() != null) return;
        var go = new GameObject("EventSystem", typeof(EventSystem), typeof(InputSystemUIInputModule));
        DontDestroyOnLoad(go);
    }

    /// <summary>Круглый жетон с бликом — значок предмета без своей иконки.</summary>
    static Sprite Circle()
    {
        if (circle != null) return circle;
        const int n = 64;
        var t = new Texture2D(n, n, TextureFormat.RGBA32, false) { wrapMode = TextureWrapMode.Clamp };
        var px = new Color[n * n];
        Vector2 c = new Vector2(n * 0.5f - 0.5f, n * 0.5f - 0.5f), hl = c + new Vector2(-n * 0.14f, n * 0.16f);
        for (int y = 0; y < n; y++)
            for (int x = 0; x < n; x++)
            {
                float d = Vector2.Distance(new Vector2(x, y), c) / (n * 0.5f);
                float a = Mathf.Clamp01((1f - d) * n * 0.5f);
                float shade = Mathf.Lerp(1f, 0.55f, Mathf.Clamp01(d * d));
                float gloss = Mathf.Clamp01(1f - Vector2.Distance(new Vector2(x, y), hl) / (n * 0.18f)) * 0.5f;
                float edge = d > 0.86f ? 0.6f : 1f;
                float v = Mathf.Clamp01(shade * edge + gloss);
                px[y * n + x] = new Color(v, v, v, a);
            }
        t.SetPixels(px);
        t.Apply();
        circle = Sprite.Create(t, new Rect(0, 0, n, n), new Vector2(0.5f, 0.5f), 100f);
        return circle;
    }

    Button Btn(string n, RectTransform parent, Vector2 topLeft, Vector2 size, out Text label)
    {
        var img = Img(n, parent, ButtonColor);
        img.raycastTarget = true;
        var rt = img.rectTransform;
        rt.anchorMin = rt.anchorMax = new Vector2(0f, 1f);
        rt.pivot = new Vector2(0f, 1f);
        rt.anchoredPosition = topLeft;
        rt.sizeDelta = size;
        var b = img.gameObject.AddComponent<Button>();
        b.targetGraphic = img;
        var colors = b.colors; colors.highlightedColor = new Color(1.3f, 1.2f, 1f); colors.pressedColor = new Color(0.75f, 0.7f, 0.65f); b.colors = colors;
        label = Txt("Label", rt, 19, TextAnchor.MiddleCenter, TitleColor);
        var ol = img.gameObject.AddComponent<Outline>();
        ol.effectColor = new Color(1f, 1f, 1f, 0.18f); ol.effectDistance = new Vector2(1f, -1f);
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

    RawImage RawImg(string n, Transform parent)
    {
        var r = Rect(n, parent).gameObject.AddComponent<RawImage>();
        r.raycastTarget = false;
        Stretch(r.rectTransform);
        r.gameObject.SetActive(false);
        return r;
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
