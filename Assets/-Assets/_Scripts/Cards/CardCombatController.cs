using System.Collections;
using System.Collections.Generic;
using UnityEngine;
using UnityEngine.InputSystem;

/// <summary>
/// Карты в бою: рука (до 6), розыгрыш (1–6), смена руки (R), автодобор.
///
/// Цикл: Добор → Рука → Сброс; добор пуст — сброс перемешивается.
/// Смена руки: стоит Огоньки (растёт при частой смене), рука уходит в сброс,
/// эфемерные карты изгоняются, липкие остаются, затем добирается новая рука.
///
/// Отладка: U — режим кузницы (следующая цифра улучшает карту в слоте).
/// </summary>
[RequireComponent(typeof(PlayerCombat))]
public class CardCombatController : MonoBehaviour
{
    [Header("Deck")]
    public DeckPreset startingDeck;

    [Header("Hand")]
    public int handLimit = 6;
    public int startingHandSize = 5;
    [Tooltip("Cards drawn after a new hand")]
    public int reloadHandSize = 5;
    [Tooltip("Auto-draw: 1 card every N seconds while the hand is not full (0 = off)")]
    public float autoDrawInterval = 3.5f;

    [Header("New hand (R)")]
    public int reloadBaseCost = 1;
    [Tooltip("How much each further redraw within the window costs extra")]
    public int reloadCostStep = 1;
    public int reloadMaxCost = 3;
    [Tooltip("Window (s) after which the redraw cost resets")]
    public float reloadCostWindow = 12f;

    [Header("Playing")]
    [Tooltip("Pause after effects fire before the next card can be played")]
    public float castRecover = 0.12f;

    public CardDeck Deck { get; } = new CardDeck();
    /// <summary>Все карты игрока (постоянная колода). Кузница меняет именно их.</summary>
    public List<CardInstance> Collection { get; } = new List<CardInstance>();
    public bool InCombat { get; private set; }
    public bool IsCasting => Time.time < castLockUntil;
    public bool ForgeMode { get; private set; }
    public CardInstance CastingCard { get; private set; }
    /// <summary>Выбранная (показанная крупно) карта. Повторное нажатие её клавиши — розыгрыш.</summary>
    public CardInstance SelectedCard { get; private set; }
    /// <summary>Слот выбранной карты в руке или −1.</summary>
    public int SelectedSlot => SelectedCard != null ? Deck.hand.IndexOf(SelectedCard) : -1;
    [Header("Card selection")]
    [Tooltip("First press of 1-6 shows the card large, second press plays it. Disable for instant play.")]
    public bool confirmToPlay = true;
    /// <summary>Рука убрана вниз (TAB): карты нельзя выбрать и рассмотреть.</summary>
    public bool HandHidden { get; private set; }
    public float AutoDrawProgress => autoDrawInterval > 0f ? Mathf.Clamp01(autoDrawTimer / autoDrawInterval) : 0f;

    public int ReloadCost
    {
        get
        {
            int extra = Time.time - lastReloadTime <= reloadCostWindow ? reloadStreak : 0;
            return Mathf.Min(reloadMaxCost, reloadBaseCost + extra * reloadCostStep);
        }
    }

    public event System.Action OnHandChanged;
    public event System.Action<CardInstance> OnCardPlayed;
    public event System.Action<int, string> OnPlayFailed; // слот, причина
    public event System.Action<CardInstance> OnCardDrawn;
    public event System.Action OnReloaded;
    public event System.Action<string> OnMessage;
    public event System.Action<CardInstance> OnSelectionChanged;

    PlayerCombat player;
    CardPlayAnimator animator;
    readonly HashSet<CardInstance> inHandApplied = new HashSet<CardInstance>();
    InputAction[] slotActions;
    InputAction reloadAction, forgeAction, cancelAction, hideAction;
    float castLockUntil, autoDrawTimer, lastReloadTime = -100f;
    int reloadStreak;

    void Awake()
    {
        player = GetComponent<PlayerCombat>();
        Deck.handLimit = handLimit;
        Deck.OnChanged += () => OnHandChanged?.Invoke();
        if (startingDeck != null) Collection.AddRange(startingDeck.Build());

        slotActions = new InputAction[6];
        for (int i = 0; i < 6; i++)
        {
            slotActions[i] = new InputAction("Card" + (i + 1), InputActionType.Button, $"<Keyboard>/{i + 1}");
            slotActions[i].AddBinding($"<Keyboard>/numpad{i + 1}");
        }
        reloadAction = new InputAction("ReloadHand", InputActionType.Button, "<Keyboard>/r");
        reloadAction.AddBinding("<Gamepad>/buttonNorth");
        forgeAction = new InputAction("DebugForge", InputActionType.Button, "<Keyboard>/u");
        cancelAction = new InputAction("CancelCard", InputActionType.Button, "<Mouse>/rightButton");
        cancelAction.AddBinding("<Gamepad>/buttonEast");
        hideAction = new InputAction("HideHand", InputActionType.Button, "<Keyboard>/tab");
    }

    void OnEnable()
    {
        foreach (var a in slotActions) a.Enable();
        reloadAction.Enable(); forgeAction.Enable(); cancelAction.Enable(); hideAction.Enable();
    }

    void OnDisable()
    {
        foreach (var a in slotActions) a.Disable();
        reloadAction.Disable(); forgeAction.Disable(); cancelAction.Disable(); hideAction.Disable();
    }

    void OnDestroy()
    {
        foreach (var a in slotActions) a?.Dispose();
        reloadAction?.Dispose(); forgeAction?.Dispose(); cancelAction?.Dispose(); hideAction?.Dispose();
    }

    CardContext Ctx(CardInstance c) => new CardContext(c, player, this);

    // ---------- Бой ----------
    public void BeginCombat()
    {
        if (Collection.Count == 0)
        {
            Debug.LogWarning("[Cards] The deck is empty. Assign startingDeck (Tools > Cards > Generate Cards).", this);
        }
        ClearHandPassives();
        Deck.handLimit = handLimit;
        Deck.Init(Sealed.Count == 0 ? Collection : Collection.FindAll(c => !Sealed.Contains(c)));
        InCombat = true;
        autoDrawTimer = 0f;
        reloadStreak = 0;
        Draw(startingHandSize);
    }

    public void EndCombat()
    {
        ClearHandPassives();
        InCombat = false;
        Deck.Init(new CardInstance[0]);
    }

    void Update()
    {
        if (!InCombat || player.Health.IsDead) { if (SelectedCard != null) Select(null); return; }
        // Выбранная карта ушла из руки (смена руки, изгнание, розыгрыш) — снимаем выбор
        if (SelectedCard != null && !Deck.hand.Contains(SelectedCard)) Select(null);

        // Автодобор
        if (autoDrawInterval > 0f && Deck.hand.Count < handLimit && (Deck.drawPile.Count + Deck.discardPile.Count) > 0)
        {
            autoDrawTimer += Time.deltaTime;
            if (autoDrawTimer >= autoDrawInterval) { autoDrawTimer = 0f; Draw(1); }
        }
        else autoDrawTimer = 0f;

        if (HandLocked) { if (!HandHidden) SetHandHidden(true); }
        else if (hideAction.WasPressedThisFrame()) SetHandHidden(!HandHidden);

        bool canInput = Cursor.lockState == CursorLockMode.Locked && player.Controller != null
                        && !player.Controller.InCutscene && !player.Status.HasFlag(StatusFlag.Stunned);
        if (!canInput) return;

        if (forgeAction.WasPressedThisFrame())
        {
            ForgeMode = !ForgeMode;
            OnMessage?.Invoke(ForgeMode ? "Forge (debug): press 1-6 to upgrade a card" : "Forge closed");
        }

        for (int i = 0; i < slotActions.Length; i++)
        {
            if (!slotActions[i].WasPressedThisFrame()) continue;
            if (HandLocked) continue;
            if (HandHidden) { OnMessage?.Invoke("TAB - show cards"); continue; } // убранную руку не смотрим и не играем
            if (ForgeMode) DebugUpgrade(i);
            else if (!confirmToPlay) TryPlay(i);
            else PressSlot(i);
        }

        if (cancelAction.WasPressedThisFrame() && SelectedCard != null) Select(null);

        if (reloadAction.WasPressedThisFrame()) TryReload();
    }

    // ---------- Добор ----------
    public int Draw(int count)
    {
        int drawn = 0;
        for (int i = 0; i < count; i++)
        {
            var c = Deck.DrawOne();
            if (c == null) break;
            drawn++;
            EnterHand(c);
            var ctx = Ctx(c);
            foreach (var e in c.definition.effects)
                if (e != null && e.IsActiveFor(c)) e.OnDrawn(ctx);
            OnCardDrawn?.Invoke(c);
        }
        return drawn;
    }

    void EnterHand(CardInstance c)
    {
        if (!inHandApplied.Add(c)) return;
        var ctx = Ctx(c);
        foreach (var e in c.definition.effects)
            if (e != null && e.IsActiveFor(c)) e.OnEnterHand(ctx);
    }

    void LeaveHand(CardInstance c)
    {
        if (!inHandApplied.Remove(c)) return;
        var ctx = Ctx(c);
        foreach (var e in c.definition.effects)
            if (e != null) e.OnLeaveHand(ctx);
    }

    void ClearHandPassives()
    {
        foreach (var c in new List<CardInstance>(inHandApplied)) LeaveHand(c);
        inHandApplied.Clear();
    }

    // ---------- Розыгрыш ----------
    /// <summary>Нажатие клавиши слота: первое — показать карту, второе по той же — разыграть.</summary>
    public void PressSlot(int slot)
    {
        if (slot < 0 || slot >= Deck.hand.Count) { Fail(slot, "Empty slot"); return; }
        var card = Deck.hand[slot];
        if (SelectedCard != card) { Select(card); return; }
        if (TryPlay(slot)) Select(null);
    }

    /// <summary>Убрать руку вниз (выбранная карта закрывается) или вернуть.</summary>
    public void SetHandHidden(bool hidden)
    {
        HandHidden = hidden;
        if (hidden && SelectedCard != null) Select(null);
    }

    public void Select(CardInstance card)
    {
        if (SelectedCard == card) return;
        SelectedCard = card;
        OnSelectionChanged?.Invoke(card);
    }

    public bool TryPlay(int slot)
    {
        if (slot < 0 || slot >= Deck.hand.Count) { Fail(slot, "Empty slot"); return false; }
        var card = Deck.hand[slot];
        if (!card.IsPlayable) { Fail(slot, "This card cannot be played"); return false; }
        if (PlayFilter != null && !PlayFilter(card)) { Fail(slot, PlayFilterMessage); return false; }
        if (IsCasting) { Fail(slot, ""); return false; }
        if (player.Weapon != null && player.Weapon.IsAttacking) { Fail(slot, ""); return false; }
        if (!player.Ember.CanSpend(card.Cost)) { Fail(slot, "Not enough Ember"); return false; }

        player.Ember.Spend(card.Cost);
        LeaveHand(card);
        Deck.TakeFromHand(card);
        CastingCard = card;

        float delay = Mathf.Max(0.05f, card.definition.releaseDelay);
        castLockUntil = Time.time + delay + castRecover;
        if (animator == null) animator = player.GetComponentInChildren<CardPlayAnimator>();
        if (animator != null) animator.Play(card, delay);
        if (player.Arms != null && card.definition.castStyle == CardCastStyle.LeftHandPush) player.Arms.PlayCast(0.77f / Mathf.Max(0.2f, delay + 0.3f));

        StartCoroutine(Resolve(card, delay));
        return true;
    }

    IEnumerator Resolve(CardInstance card, float delay)
    {
        yield return new WaitForSeconds(delay);
        CastingCard = null;
        if (player.Health.IsDead) yield break;

        var ctx = Ctx(card);
        foreach (var e in card.definition.effects)
        {
            if (e == null || !e.IsActiveFor(card)) continue;
            try { e.Execute(ctx); }
            catch (System.Exception ex) { Debug.LogException(ex, this); }
        }

        if (card.Has(CardKeywords.Exhaust)) Deck.exhaustPile.Add(card);
        else Deck.discardPile.Add(card);
        OnHandChanged?.Invoke();
        OnCardPlayed?.Invoke(card);
    }

    void Fail(int slot, string reason)
    {
        OnPlayFailed?.Invoke(slot, reason);
    }

    // ---------- Смена руки ----------
    public bool TryReload()
    {
        if (IsCasting) return false;
        int cost = ReloadCost;
        if (!player.Ember.CanSpend(cost)) { OnMessage?.Invoke($"A new hand costs {cost} Ember"); OnPlayFailed?.Invoke(-1, "Not enough Ember"); return false; }
        if (Deck.drawPile.Count + Deck.discardPile.Count == 0 && Deck.hand.Count == 0) return false;

        player.Ember.Spend(cost);
        reloadStreak = Time.time - lastReloadTime <= reloadCostWindow ? reloadStreak + 1 : 1;
        lastReloadTime = Time.time;

        foreach (var c in new List<CardInstance>(Deck.hand))
        {
            if (c.Has(CardKeywords.Sticky)) continue;   // липкие (Оковы) остаются
            LeaveHand(c);
            if (c.Has(CardKeywords.Ethereal)) Deck.MoveToExhaust(c);
            else Deck.MoveToDiscard(c);
        }
        int need = Mathf.Max(0, reloadHandSize - Deck.hand.Count);
        Draw(need);
        autoDrawTimer = 0f;
        OnReloaded?.Invoke();
        return true;
    }

    // ---------- Сервис для эффектов ----------
    /// <summary>Изгнать первую карту заданного типа из руки (Впитать+). true — нашли.</summary>
    public bool ExhaustFirstInHand(CardType type)
    {
        foreach (var c in Deck.hand)
        {
            if (c.Type != type) continue;
            LeaveHand(c);
            Deck.MoveToExhaust(c);
            CombatVfx.Flash(player.View.position + player.View.forward * 0.6f, 0.3f, CombatVfx.CurseColor, 0.3f);
            return true;
        }
        return false;
    }

    /// <summary>Добавить карту в колоду (награда, проклятие от врага). toHand — сразу в руку.</summary>
    public CardInstance AddCard(CardDefinition def, bool upgraded = false, bool permanent = true, bool toHand = false)
    {
        var c = new CardInstance(def, upgraded);
        if (permanent) Collection.Add(c);
        if (InCombat)
        {
            if (toHand && Deck.hand.Count < handLimit) { Deck.hand.Add(c); EnterHand(c); }
            else Deck.discardPile.Add(c);
            OnHandChanged?.Invoke();
        }
        return c;
    }

    /// <summary>Запечатанные карты: уже в колоде (видны в просмотре колоды), но в бой не идут, пока их не распечатают.</summary>
    public readonly HashSet<CardInstance> Sealed = new HashSet<CardInstance>();

    /// <summary>Рука убрана и закрыта: Tab и 1-6 не работают (обучение).</summary>
    [System.NonSerialized] public bool HandLocked;
    /// <summary>Если задан — разыграть можно только карты, которые он пропускает (обучение).</summary>
    public System.Predicate<CardInstance> PlayFilter;
    [System.NonSerialized] public string PlayFilterMessage = "Not now";

    /// <summary>Распечатать карты сразу в руку (что не влезло — в сброс).</summary>
    public void UnsealToHand()
    {
        if (Sealed.Count == 0) return;
        foreach (var c in Sealed)
        {
            if (!InCombat) break;
            if (Deck.hand.Count < handLimit)
            {
                Deck.hand.Add(c);
                EnterHand(c);
                var ctx = Ctx(c);
                foreach (var e in c.definition.effects)
                    if (e != null && e.IsActiveFor(c)) e.OnDrawn(ctx);
                OnCardDrawn?.Invoke(c);
            }
            else Deck.discardPile.Add(c);
        }
        Sealed.Clear();
        OnHandChanged?.Invoke();
        OnCollectionChanged?.Invoke();
    }
    public event System.Action OnCollectionChanged;

    public CardInstance AddSealed(CardDefinition def)
    {
        var c = new CardInstance(def);
        Collection.Add(c);
        Sealed.Add(c);
        OnCollectionChanged?.Invoke();
        return c;
    }

    /// <summary>Распечатать все: карты уходят в сброс текущего боя и дальше играются как обычные.</summary>
    public void UnsealAll()
    {
        if (Sealed.Count == 0) return;
        if (InCombat) foreach (var c in Sealed) Deck.discardPile.Add(c);
        Sealed.Clear();
        OnHandChanged?.Invoke();
        OnCollectionChanged?.Invoke();
    }

    void DebugUpgrade(int slot)
    {
        if (slot >= Deck.hand.Count) return;
        var c = Deck.hand[slot];
        string change = CardForge.DescribeUpgrade(c);
        if (CardForge.Upgrade(c))
        {
            // Переприменяем пассивы — числа могли поменяться
            LeaveHand(c); EnterHand(c);
            OnMessage?.Invoke($"Upgraded: {c.Name}. {change}");
            OnHandChanged?.Invoke();
        }
        else OnMessage?.Invoke($"{c.Name} cannot be upgraded");
    }
}
