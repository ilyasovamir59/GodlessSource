using System.Collections;
using UnityEngine;
using UnityEngine.InputSystem;
using UnityEngine.SceneManagement;

/// <summary>
/// Центр боевой системы игрока: связывает здоровье, статусы, Огонёк, оружие и карты.
///
///   ЛКМ — удар кинжалом (когда курсор захвачен; если нож убран — достаёт его),
///   Q — убрать/достать кинжал, E — подобрать оружие.
///   Карты (1–6, R) обрабатывает CardCombatController.
///
/// Бой начинается, когда игрок берёт оружие (IsArmed): заполняется рука, враги начинают охоту.
/// </summary>
[RequireComponent(typeof(Health), typeof(StatusController), typeof(EmberResource))]
[DisallowMultipleComponent]
public class PlayerCombat : MonoBehaviour
{
    [Header("References (found automatically)")]
    public FirstPersonController controller;
    public PlayerArms arms;
    public CardCombatController cards;
    [Tooltip("Name of the hand bone the weapon attaches to")]
    public string handBoneName = "hand.R";

    [Header("Parry")]
    public float parryStun = 2f;
    public int parryEmber = 1;

    [Header("Death")]
    public float reloadDelay = 3f;

    public Health Health { get; private set; }
    public StatusController Status { get; private set; }
    public EmberResource Ember { get; private set; }
    public PlayerStamina Stamina { get; private set; }
    public PlayerInventory Inventory { get; private set; }
    public FirstPersonController Controller => controller;
    public PlayerArms Arms => arms;
    public CardCombatController Cards => cards;
    public MeleeWeapon Weapon { get; private set; }
    public bool IsArmed => Weapon != null;
    /// <summary>Кинжал в руке и готов (не убран и не в процессе смены).</summary>
    public bool IsWeaponReady => Weapon != null && Weapon.IsDrawn && Time.time >= sheathBusyUntil;
    public bool InCombat { get; private set; }
    public Transform View => controller != null && controller.playerCamera != null
        ? controller.playerCamera.transform : transform;

    /// <summary>Подсказка взаимодействия для HUD (пусто — нет).</summary>
    public string CurrentPrompt { get; private set; } = "";

    public event System.Action OnArmed;
    public event System.Action<Health> OnKill;
    public event System.Action OnParrySuccess;
    /// <summary>Кинжал достают (true) или убирают (false) — для звука.</summary>
    public event System.Action<bool> OnSheathChanged;

    InputAction attackAction, interactAction, sheathAction;
    float sheathBusyUntil;
    Coroutine sheathRoutine;
    Transform socket;
    WeaponPickup focusedPickup;
    WeaponPickup[] pickups;
    float nextPickupScan;
    Interactable focusedInteractable;
    readonly RaycastHit[] interactHits = new RaycastHit[8];

    void Awake()
    {
        Health = GetComponent<Health>();
        Status = GetComponent<StatusController>();
        Ember = GetComponent<EmberResource>();
        if (controller == null) controller = GetComponent<FirstPersonController>();
        if (arms == null) arms = GetComponent<PlayerArms>();
        if (cards == null) cards = GetComponent<CardCombatController>();
        Stamina = GetComponent<PlayerStamina>();
        if (Stamina == null) Stamina = gameObject.AddComponent<PlayerStamina>();
        Inventory = GetComponent<PlayerInventory>();
        if (Inventory == null) Inventory = gameObject.AddComponent<PlayerInventory>();
        if (GetComponent<HeldItemView>() == null) gameObject.AddComponent<HeldItemView>();
        Health.team = Team.Player;
        Health.grantsEmber = false;

        attackAction = new InputAction("Attack", InputActionType.Button, "<Mouse>/leftButton");
        attackAction.AddBinding("<Gamepad>/rightTrigger");
        interactAction = new InputAction("Interact", InputActionType.Button, "<Keyboard>/e");
        interactAction.AddBinding("<Gamepad>/buttonWest");
        sheathAction = new InputAction("Sheath", InputActionType.Button, "<Keyboard>/q");
        sheathAction.AddBinding("<Gamepad>/buttonNorth");
    }

    void OnEnable()
    {
        attackAction.Enable(); interactAction.Enable(); sheathAction.Enable();
        Health.OnParried += HandleParried;
        Health.OnDamaged += HandleDamaged;
        Health.OnDeath += HandleDeath;
    }

    void OnDisable()
    {
        attackAction.Disable(); interactAction.Disable(); sheathAction.Disable();
        Health.OnParried -= HandleParried;
        Health.OnDamaged -= HandleDamaged;
        Health.OnDeath -= HandleDeath;
    }

    void OnDestroy()
    {
        attackAction?.Dispose(); interactAction?.Dispose(); sheathAction?.Dispose();
    }

    void Start()
    {
        if (FindFirstObjectByType<CombatHUD>() == null)
            new GameObject("CombatHUD").AddComponent<CombatHUD>().Bind(this);
        if (FindFirstObjectByType<InventoryUI>() == null)
            new GameObject("InventoryUI").AddComponent<InventoryUI>().Bind(this);
        if (GetComponent<PlayerAudio>() == null) gameObject.AddComponent<PlayerAudio>();
        if (GetComponentInChildren<CardPlayAnimator>() == null && controller != null && controller.playerCamera != null)
            controller.playerCamera.gameObject.AddComponent<CardPlayAnimator>();
    }

    bool CanAct =>
        !Health.IsDead && controller != null && !controller.InCutscene && controller.ControlWeight > 0.9f
        && Cursor.lockState == CursorLockMode.Locked && !Status.HasFlag(StatusFlag.Stunned);

    void Update()
    {
        if (controller != null)
            controller.externalSpeedMultiplier = Status.GetMultiplier(StatType.MoveSpeed)
                * (Weapon != null && Weapon.IsEquipped ? Mathf.Max(0.1f, Weapon.moveSpeedMul) : 1f);

        UpdatePickupFocus();
        if (!CanAct) return;

        bool casting = cards != null && cards.IsCasting;
        if (attackAction.WasPressedThisFrame() && Weapon != null && !casting)
        {
            if (!Weapon.IsDrawn) SetWeaponDrawn(true);
            else if (Time.time >= sheathBusyUntil) Weapon.TryAttack();
        }

        if (sheathAction.WasPressedThisFrame() && Weapon != null && !casting)
            SetWeaponDrawn(!Weapon.IsDrawn);

        if (interactAction.WasPressedThisFrame())
        {
            if (focusedPickup != null)
            {
                var item = focusedPickup.item != null ? focusedPickup.item : DefaultDaggerItem();
                Equip(focusedPickup.Weapon);
                Inventory.SetWeapon(item);
            }
            else if (focusedInteractable != null) focusedInteractable.Interact(this);
        }
    }

    void UpdatePickupFocus()
    {
        focusedPickup = null;
        focusedInteractable = null;
        CurrentPrompt = "";
        if (Health.IsDead || (controller != null && controller.InCutscene)) return;

        if (Time.time >= nextPickupScan)
        {
            pickups = FindObjectsByType<WeaponPickup>(FindObjectsSortMode.None);
            nextPickupScan = Time.time + 1f;
        }
        if (pickups != null)
        foreach (var p in pickups)
        {
            if (p == null || !p.enabled || (Weapon != null && p.Weapon == Weapon)) continue;
            if (!p.CanBePickedBy(View)) continue;
            focusedPickup = p;
            CurrentPrompt = p.prompt;
            break;
        }
        if (focusedPickup == null) UpdateInteractableFocus();
    }

    /// <summary>Двери, сундуки и прочее: луч из камеры, ближайшее попадание (кроме самого игрока).</summary>
    void UpdateInteractableFocus()
    {
        focusedInteractable = null;
        Transform view = View;
        int n = Physics.RaycastNonAlloc(view.position, view.forward, interactHits, 3.5f, ~0, QueryTriggerInteraction.Ignore);
        float best = float.MaxValue;
        RaycastHit nearest = default;
        for (int i = 0; i < n; i++)
        {
            var h = interactHits[i];
            if (h.collider.transform.IsChildOf(transform)) continue;
            if (h.distance < best) { best = h.distance; nearest = h; }
        }
        Interactable it = null;
        if (best != float.MaxValue)
        {
            it = nearest.collider.GetComponentInParent<Interactable>();
            if (it != null && (!it.CanInteract || nearest.distance > it.maxDistance)) it = null;
        }
        // Плоды на деревьях и кустах — без коллайдеров: по направлению взгляда, но не сквозь стену
        if (it == null) it = ForageSpot.FindFocused(view, best);
        if (it == null) return;
        focusedInteractable = it;
        CurrentPrompt = it.Prompt;
    }

    // ---------- Оружие ----------
    public void Equip(MeleeWeapon weapon)
    {
        if (weapon == null || Weapon == weapon) return;
        if (Weapon != null) Destroy(Weapon.gameObject); // пока одно оружие
        Weapon = weapon;
        Weapon.Equip(this, GetSocket(), View);
        if (arms != null) arms.SetArmed(true);
        OnArmed?.Invoke();
        BeginCombat();
    }

    /// <summary>
    /// Надеть оружие из сумки (предмет с weaponPrefab): прежнее оружие кладётся в сумку.
    /// Пока оружие одно (кинжал) — заготовка под новые виды.
    /// </summary>
    /// <summary>Готовые оружия для предметов без weaponPrefab (например, кинжал из сцены, найденный на теле).</summary>
    public static readonly System.Collections.Generic.Dictionary<ItemDefinition, MeleeWeapon> ReadyWeapons
        = new System.Collections.Generic.Dictionary<ItemDefinition, MeleeWeapon>();

    public bool CanEquipItem(ItemDefinition item) => item != null && item.IsWeapon
        && (item.weaponPrefab != null || (ReadyWeapons.TryGetValue(item, out var r) && r != null));

    public bool EquipItem(ItemDefinition item)
    {
        if (!CanEquipItem(item) || Inventory.Count(item) <= 0) return false;
        var old = Inventory.Weapon;
        MeleeWeapon w;
        if (item.weaponPrefab != null) w = Instantiate(item.weaponPrefab);
        else { w = ReadyWeapons[item]; ReadyWeapons.Remove(item); }
        w.gameObject.SetActive(true);
        var pick = w.GetComponent<WeaponPickup>();
        if (pick != null) pick.enabled = false;
        Inventory.Remove(item, 1);
        // Прежнее оружие без префаба (кинжал из сцены) не уничтожаем — его можно надеть снова
        if (old != null && old.weaponPrefab == null && Weapon != null && Weapon != w)
        {
            Weapon.Unequip();
            ReadyWeapons[old] = Weapon;
            Weapon = null;
        }
        Equip(w);   // прежнее оружие Equip уничтожит
        if (old != null) Inventory.Add(old, 1, false);
        Inventory.SetWeapon(item);
        return true;
    }

    static ItemDefinition defaultDagger;
    static ItemDefinition DefaultDaggerItem()
    {
        if (defaultDagger != null) return defaultDagger;
        defaultDagger = ScriptableObject.CreateInstance<ItemDefinition>();
        defaultDagger.id = "dagger"; defaultDagger.displayName = "Dagger"; defaultDagger.category = ItemCategory.Weapon;
        defaultDagger.description = "A short blade. Quick, quiet and cruel.";
        defaultDagger.color = new Color(0.62f, 0.64f, 0.68f); defaultDagger.maxStack = 1;
        return defaultDagger;
    }

    /// <summary>Убрать (false) или достать (true) кинжал. Бой и рука карт сохраняются.</summary>
    public void SetWeaponDrawn(bool drawn)
    {
        if (Weapon == null || Weapon.IsDrawn == drawn || Time.time < sheathBusyUntil || Weapon.IsAttacking) return;
        // Достаёт оружие — фонарь из рук обратно в сумку
        if (drawn && Inventory != null && Inventory.Held != null) Inventory.SetHeld(null);
        if (sheathRoutine != null) StopCoroutine(sheathRoutine);
        sheathRoutine = StartCoroutine(SheathRoutine(drawn));
        OnSheathChanged?.Invoke(drawn);
    }

    IEnumerator SheathRoutine(bool drawn)
    {
        if (arms != null) arms.SetArmed(drawn);
        if (drawn)
        {
            // knife_draw: рука тянется к поясу и вытаскивает нож — показываем его, когда рука у ножен
            float len = arms != null ? arms.drawClipLength : 0.4f;
            sheathBusyUntil = Time.time + len * 0.7f;
            yield return new WaitForSeconds(len * 0.25f);
            Weapon.SetDrawn(true);
        }
        else
        {
            float len = arms != null ? arms.HolsterDuration : 0.35f;
            sheathBusyUntil = Time.time + len;
            Weapon.SetDrawn(false); // сразу перестаёт бить; визуально — прячем, когда рука дошла до ножен
            Weapon.SetVisible(true);
            yield return new WaitForSeconds(len * 0.75f);
            Weapon.SetVisible(false);
        }
        sheathRoutine = null;
    }

    Transform GetSocket()
    {
        if (socket != null) return socket;
        Transform hand = null;
        Transform searchRoot = arms != null && arms.armsRoot != null ? arms.armsRoot : View;
        foreach (var t in searchRoot.GetComponentsInChildren<Transform>(true))
            if (t.name == handBoneName) { hand = t; break; }
        if (hand == null)
        {
            Debug.LogWarning($"[PlayerCombat] Bone '{handBoneName}' not found, the weapon is attached to the camera.", this);
            hand = View;
        }
        socket = hand.Find("KnifeSocket");
        if (socket == null)
        {
            socket = new GameObject("KnifeSocket").transform;
            socket.SetParent(hand, false);
        }
        return socket;
    }

    // ---------- Бой ----------
    public void BeginCombat()
    {
        if (InCombat) return;
        InCombat = true;
        Ember.ResetForCombat();
        if (cards != null) cards.BeginCombat();
    }

    public void EndCombat()
    {
        if (!InCombat) return;
        InCombat = false;
        if (cards != null) cards.EndCombat();
        Status.ClearAll();
    }

    /// <summary>Урон от карты/эффекта игрока — с учётом убийств, Огонька за убийство и отбрасывания.</summary>
    public DamageResult DealDamage(Health target, float amount, Vector3 direction, float knockback = 0f,
        float stun = 0f, DamageKind kind = DamageKind.Card)
    {
        if (target == null || target.IsDead) return new DamageResult { ignored = true };
        direction.y = 0f;
        if (direction.sqrMagnitude < 0.001f) direction = transform.forward;
        direction.Normalize();
        var info = new DamageInfo
        {
            amount = amount, source = gameObject, sourceTeam = Health.team, kind = kind,
            point = TargetQuery.Center(target), direction = direction, knockback = knockback, stun = stun,
        };
        var result = target.TakeDamage(info);
        if (result.ignored) return result;

        if (knockback > 0f || stun > 0f)
        {
            var kb = target.GetComponentInParent<IKnockbackReceiver>();
            if (kb != null) kb.ApplyKnockback(direction * knockback, stun);
        }
        CombatVfx.Flash(info.point, 0.25f, CombatVfx.EmberColor, 0.2f);
        if (result.killed) NotifyKill(target);
        return result;
    }

    /// <summary>Вызывается при любом убийстве игроком (кинжал, карты).</summary>
    public void NotifyKill(Health target)
    {
        Ember.RegisterKill(target);
        // «Клеймо ереси»: убийство помеченной цели тянет карту
        if (target.Status != null && target.Status.HasFlag(StatusFlag.Marked) && cards != null)
            cards.Draw(1);
        OnKill?.Invoke(target);
    }

    void HandleParried(DamageInfo info)
    {
        if (info.source != null)
        {
            var attacker = info.source.GetComponentInParent<Health>();
            if (attacker != null && attacker.Status != null) attacker.Status.SetFlag(StatusFlag.Stunned, parryStun);
            var kb = info.source.GetComponentInParent<IKnockbackReceiver>();
            Vector3 dir = info.source.transform.position - transform.position; dir.y = 0f;
            if (kb != null) kb.ApplyKnockback(dir.normalized * 4f, parryStun);
            CombatVfx.Flash(Vector3.Lerp(View.position, TargetQuery.Center(attacker != null ? attacker : Health), 0.5f),
                0.6f, CombatVfx.HolyColor, 0.3f);
        }
        Ember.Gain(parryEmber);
        HitStop.Do(0.12f);
        controller.Shake(0.8f, 0.15f);
        OnParrySuccess?.Invoke();
    }

    void HandleDamaged(DamageInfo info, DamageResult result)
    {
        if (result.dealt > 0f) controller.Shake(Mathf.Clamp(result.dealt * 0.12f, 0.4f, 1.6f), 0.2f);
        else if (result.blocked > 0f) controller.Shake(0.3f, 0.1f);
    }

    void HandleDeath(DamageInfo info)
    {
        Debug.Log($"[PlayerCombat] Player died: {info.amount:0.#} damage ({info.kind}) from {(info.source != null ? info.source.name : "?")}", this);
        controller.canMove = false;
        controller.canLook = false;
        controller.PlayDeathFall();   // при любой смерти камера тяжело падает
        if (Weapon != null) Weapon.SetVisible(false);
        if (arms != null && arms.armsRoot != null) arms.armsRoot.gameObject.SetActive(false); // руки не падают вместе с камерой
        StartCoroutine(ReloadAfterDeath());
    }

    IEnumerator ReloadAfterDeath()
    {
        yield return new WaitForSecondsRealtime(reloadDelay);
        Time.timeScale = 1f;
        var scene = SceneManager.GetActiveScene();
        if (scene.buildIndex >= 0) { SceneManager.LoadScene(scene.buildIndex); yield break; }
#if UNITY_EDITOR
        // Сцены нет в Build Settings — в редакторе грузим по пути
        UnityEditor.SceneManagement.EditorSceneManager.LoadSceneInPlayMode(scene.path,
            new LoadSceneParameters(LoadSceneMode.Single));
#endif
    }
}
