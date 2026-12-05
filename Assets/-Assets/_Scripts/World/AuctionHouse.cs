using System.Collections;
using System.Collections.Generic;
using UnityEngine;
using UnityEngine.InputSystem;
using UnityEngine.UI;

/// <summary>
/// Аукцион редких вещей (эпический меч). После обучения, время от времени, у торговца в городе:
///   • сверху надпись «The auction has begun!», потом строка, где искать;
///   • вокруг торговца толпа — жители, жительницы и рыцари, все смотрят на прилавок;
///   • перед торговцем — доска аукциона: E — записаться и торговаться (окно ставок);
///   • соперники перебивают ставки до своего предела; без ставок 10 секунд — продано.
/// Выиграл — монеты списываются, вещь в сумке. Проиграл или ушёл — следующий аукцион позже.
/// </summary>
public class AuctionHouse : MonoBehaviour
{
    public ItemDefinition item;
    public WorldPopulation population;
    [Tooltip("Seconds after the tutorial before the first auction")]
    public float firstDelay = 120f;
    [Tooltip("Seconds between auctions while the item is not won")]
    public Vector2 repeat = new Vector2(420f, 600f);
    [Tooltip("How long the crowd waits for the hero")]
    public float waitTime = 360f;
    public int startBid = 40;
    public Vector2Int rivalLimit = new Vector2Int(85, 150);
    public int crowd = 9;
    public float goingTime = 10f;

    static readonly string[] Rivals = { "Sir Aldric", "Merchant Volk", "Old Hedda", "Brother Caius", "Lady Morwen" };

    enum State { Idle, Waiting, Bidding, Done }
    State state = State.Idle;
    float next, until, going;
    MerchantTrade seller;
    readonly List<GameObject> crowdList = new List<GameObject>();
    GameObject board;
    Canvas canvas;
    Text banner, subline, title, body, highText, timerText, coinsText;
    RawImage icon;
    GameObject panel;
    Button bid5, bid20;
    int high, rivalMax;
    string highName;
    bool playerHigh, won;
    float nextRival, bannerTime;
    PlayerCombat player;
    FirstPersonController controller;
    TutorialDirector tutorial;
    string town = "";

    void Start()
    {
        player = FindFirstObjectByType<PlayerCombat>();
        controller = FindFirstObjectByType<FirstPersonController>();
        tutorial = FindFirstObjectByType<TutorialDirector>();
        if (population == null) population = FindFirstObjectByType<WorldPopulation>();
        next = -1f;
        BuildUI();
    }

    void Update()
    {
        if (item == null || player == null || won) return;
        float t = Time.time;
        if (state == State.Idle)
        {
            if (tutorial != null && !tutorial.Finished) return;
            if (next < 0f) next = t + firstDelay;
            if (t >= next) Begin();
        }
        else if (state == State.Waiting)
        {
            if (t > until || seller == null || !seller.Available) End(false, "The auction is over. The crowd goes home.");
        }
        else if (state == State.Bidding) TickBidding();

        // Надписи
        if (bannerTime > 0f)
        {
            bannerTime -= Time.deltaTime;
            var c = banner.color; c.a = Mathf.Clamp01(bannerTime); banner.color = c;
        }
        subline.gameObject.SetActive(state == State.Waiting && !TutorialUI.Showing);
    }

    // ---------------- Начало ----------------
    void Begin()
    {
        seller = PickSeller();
        if (seller == null) { next = Time.time + 30f; return; }
        var v = seller.GetComponent<Villager>();
        town = v != null && v.home != null ? v.home.displayName : "town";
        SpawnCrowd();
        state = State.Waiting;
        until = Time.time + waitTime;
        banner.text = "The auction has begun!";
        bannerTime = 6f;
        subline.text = $"Auction in {town}: find the merchant with the crowd. Rare lot: {item.displayName}.";
        TownLaw.Notice($"Auction in {town}: {item.displayName}");
        Debug.Log($"[Auction] Begins in {town} at {seller.name}.");
    }

    MerchantTrade PickSeller()
    {
        var list = new List<MerchantTrade>();
        foreach (var m in FindObjectsByType<MerchantTrade>(FindObjectsSortMode.None))
        {
            if (m == null || !m.Available) continue;
            var v = m.GetComponent<Villager>();
            if (v != null && v.home != null && v.home.kind == Settlement.Kind.Town) list.Add(m);
        }
        if (list.Count == 0)
            foreach (var m in FindObjectsByType<MerchantTrade>(FindObjectsSortMode.None)) if (m != null && m.Available) list.Add(m);
        return list.Count > 0 ? list[Random.Range(0, list.Count)] : null;
    }

    void SpawnCrowd()
    {
        Vector3 c = seller.transform.position;
        Vector3 fwd = seller.transform.forward; fwd.y = 0f; fwd = fwd.sqrMagnitude > 0.01f ? fwd.normalized : Vector3.forward;
        // Доска аукциона перед торговцем
        board = new GameObject("Auction board");
        board.transform.position = c + fwd * 1.3f;
        board.transform.rotation = Quaternion.LookRotation(-fwd);
        var post = GameObject.CreatePrimitive(PrimitiveType.Cube);
        post.transform.SetParent(board.transform, false);
        post.transform.localScale = new Vector3(0.12f, 1.3f, 0.12f);
        post.transform.localPosition = new Vector3(0f, 0.65f, 0f);
        var plank = GameObject.CreatePrimitive(PrimitiveType.Cube);
        plank.transform.SetParent(board.transform, false);
        plank.transform.localScale = new Vector3(0.9f, 0.6f, 0.06f);
        plank.transform.localPosition = new Vector3(0f, 1.35f, 0f);
        var wood = new Material(Shader.Find("Universal Render Pipeline/Lit"));
        wood.SetColor("_BaseColor", new Color(0.32f, 0.22f, 0.14f));
        post.GetComponent<Renderer>().sharedMaterial = wood;
        plank.GetComponent<Renderer>().sharedMaterial = wood;
        var light = new GameObject("Light").AddComponent<Light>();
        light.transform.SetParent(board.transform, false);
        light.transform.localPosition = new Vector3(0f, 2.3f, 0f);
        light.color = new Color(1f, 0.7f, 0.4f);
        light.range = 9f; light.intensity = 2.2f;
        board.AddComponent<AuctionBoard>().house = this;
        foreach (var col in board.GetComponentsInChildren<Collider>()) col.gameObject.AddComponent<AuctionBoard>().house = this;

        if (population == null) return;
        var prefabs = new List<GameObject>();
        if (population.villagerPrefab != null) prefabs.Add(population.villagerPrefab);
        if (population.femalePrefab != null) prefabs.Add(population.femalePrefab);
        for (int i = 0; i < crowd; i++)
        {
            GameObject prefab = i % 3 == 2 && population.knightPrefab != null ? population.knightPrefab
                              : prefabs.Count > 0 ? prefabs[Random.Range(0, prefabs.Count)] : null;
            if (prefab == null) continue;
            float ang = Mathf.Lerp(-80f, 80f, crowd > 1 ? i / (float)(crowd - 1) : 0.5f) + Random.Range(-8f, 8f);
            Vector3 dir = Quaternion.Euler(0f, ang, 0f) * fwd;
            Vector3 p = c + dir * Random.Range(3f, 4.8f);
            if (Settlement.GroundAt(p, out Vector3 g)) p = g;
            var go = Instantiate(prefab, p, Quaternion.LookRotation(-dir));
            go.name = "Auction crowd";
            // Только стоят и смотрят: без ИИ и навигации
            foreach (var mb in go.GetComponentsInChildren<MonoBehaviour>()) if (!(mb is AnimVariety)) mb.enabled = false;
            var agent = go.GetComponent<UnityEngine.AI.NavMeshAgent>();
            if (agent != null) agent.enabled = false;
            var anim = go.GetComponentInChildren<Animator>();
            if (anim != null) { anim.SetFloat("Speed", 0f); anim.Update(Random.value); }
            crowdList.Add(go);
        }
    }

    // ---------------- Торги ----------------
    public string BoardPrompt => state == State.Waiting ? $"(E) Sign up for the auction: {item.displayName}" : "";

    public void Join()
    {
        if (state != State.Waiting) return;
        state = State.Bidding;
        high = startBid;
        highName = Rivals[Random.Range(0, Rivals.Length)];
        playerHigh = false;
        rivalMax = Random.Range(rivalLimit.x, rivalLimit.y + 1);
        going = goingTime;
        nextRival = Time.time + 3f;
        panel.SetActive(true);
        if (controller != null) controller.uiOpen = true;
        Cursor.lockState = CursorLockMode.None; Cursor.visible = true;
        MenuKit.EnsureEventSystem();
        Refresh();
    }

    void TickBidding()
    {
        going -= Time.deltaTime;
        if (!playerHigh || Time.time < nextRival) { }
        if (playerHigh && Time.time >= nextRival && high < rivalMax)
        {
            // Соперник перебивает (чем выше цена, тем реже)
            float chance = Mathf.Lerp(0.95f, 0.45f, Mathf.InverseLerp(startBid, rivalMax, high));
            if (Random.value < chance)
            {
                high = Mathf.Min(rivalMax, high + Random.Range(1, 4) * 5);
                highName = Rivals[Random.Range(0, Rivals.Length)];
                playerHigh = false;
                going = Mathf.Max(going, goingTime * 0.8f);
            }
            nextRival = Time.time + Random.Range(2.5f, 5f);
        }
        var kb = Keyboard.current;
        if (kb != null && kb.escapeKey.wasPressedThisFrame) { Leave(); return; }
        if (going <= 0f)
        {
            if (playerHigh) Win();
            else End(false, $"Sold to {highName} for {high} coins.");
            return;
        }
        Refresh();
    }

    void Bid(int step)
    {
        int b = high + step;
        if (player.Inventory == null || player.Inventory.coins < b) return;
        high = b;
        highName = "You";
        playerHigh = true;
        going = Mathf.Max(going, goingTime);
        nextRival = Time.time + Random.Range(1.5f, 3.5f);
        Refresh();
    }

    void Refresh()
    {
        if (!panel.activeSelf) return;
        int coins = player.Inventory != null ? player.Inventory.coins : 0;
        highText.text = $"Highest bid: {high} coins - {highName}";
        coinsText.text = $"Your coins: {coins}";
        int secs = Mathf.CeilToInt(Mathf.Max(0f, going));
        timerText.text = secs > 6 ? $"Time: {secs}" : secs > 3 ? "Going once..." : "Going twice...";
        bid5.interactable = coins >= high + 5;
        bid20.interactable = coins >= high + 20;
    }

    void Win()
    {
        var inv = player.Inventory;
        if (inv == null || inv.coins < high) { End(false, "You could not pay. The lot goes to another."); return; }
        inv.AddCoins(-high);
        inv.Add(item, 1, false);
        won = true;
        End(true, $"Sold to you! {item.displayName} is in your bag - equip it (I).");
    }

    void Leave() => End(false, "You walk away from the auction.");

    void End(bool success, string msg)
    {
        if (panel.activeSelf)
        {
            panel.SetActive(false);
            if (controller != null) controller.uiOpen = false;
            Cursor.lockState = CursorLockMode.Locked; Cursor.visible = false;
        }
        TownLaw.Notice(msg);
        state = success ? State.Done : State.Idle;
        next = Time.time + Random.Range(repeat.x, repeat.y);
        StartCoroutine(Disperse());
    }

    IEnumerator Disperse()
    {
        yield return new WaitForSeconds(6f);
        foreach (var g in crowdList) if (g != null) Destroy(g);
        crowdList.Clear();
        if (board != null) Destroy(board);
    }

    // ---------------- Интерфейс ----------------
    void BuildUI()
    {
        canvas = MenuKit.MakeCanvas("AuctionCanvas", 400);
        canvas.transform.SetParent(transform, false);
        var root = (RectTransform)canvas.transform;
        banner = MenuKit.Txt("Banner", root, 64, TextAnchor.MiddleCenter, new Color(1f, 0.75f, 0.35f, 0f));
        MenuKit.Place(banner.rectTransform, new Vector2(0.5f, 1f), new Vector2(0f, -110f), new Vector2(1400f, 100f));
        banner.gameObject.AddComponent<Outline>().effectColor = new Color(0f, 0f, 0f, 0.9f);
        subline = MenuKit.Txt("Subline", root, 22, TextAnchor.MiddleCenter, new Color(1f, 0.85f, 0.6f, 0.9f));
        MenuKit.Place(subline.rectTransform, new Vector2(0.5f, 1f), new Vector2(0f, -40f), new Vector2(1400f, 36f));
        subline.gameObject.SetActive(false);

        var p = MenuKit.Img("Panel", root, MenuKit.Panel);
        p.raycastTarget = true;
        MenuKit.Place(p.rectTransform, new Vector2(0.5f, 0.5f), Vector2.zero, new Vector2(820f, 560f));
        panel = p.gameObject;
        var pr = p.rectTransform;
        title = MenuKit.Txt("Title", pr, 44, TextAnchor.MiddleCenter, MenuKit.Accent);
        MenuKit.Place(title.rectTransform, new Vector2(0.5f, 1f), new Vector2(0f, -45f), new Vector2(760f, 60f));
        title.text = "Auction";
        icon = MenuKit.Raw("Icon", pr, item != null ? item.icon : null);
        MenuKit.Place(icon.rectTransform, new Vector2(0.5f, 1f), new Vector2(-280f, -170f), new Vector2(150f, 150f));
        var name = MenuKit.Txt("Name", pr, 32, TextAnchor.MiddleLeft, MenuKit.Ink);
        MenuKit.Place(name.rectTransform, new Vector2(0.5f, 1f), new Vector2(90f, -115f), new Vector2(540f, 44f));
        name.text = item != null ? item.displayName : "";
        body = MenuKit.Txt("Body", pr, 20, TextAnchor.UpperLeft, new Color(0.85f, 0.8f, 0.72f));
        body.horizontalOverflow = HorizontalWrapMode.Wrap;
        MenuKit.Place(body.rectTransform, new Vector2(0.5f, 1f), new Vector2(90f, -205f), new Vector2(540f, 130f));
        body.text = item != null ? item.description : "";
        highText = MenuKit.Txt("High", pr, 28, TextAnchor.MiddleCenter, MenuKit.Ink);
        MenuKit.Place(highText.rectTransform, new Vector2(0.5f, 0.5f), new Vector2(0f, -50f), new Vector2(760f, 40f));
        timerText = MenuKit.Txt("Timer", pr, 26, TextAnchor.MiddleCenter, MenuKit.Accent);
        MenuKit.Place(timerText.rectTransform, new Vector2(0.5f, 0.5f), new Vector2(0f, -95f), new Vector2(760f, 40f));
        coinsText = MenuKit.Txt("Coins", pr, 22, TextAnchor.MiddleCenter, new Color(1f, 0.85f, 0.4f));
        MenuKit.Place(coinsText.rectTransform, new Vector2(0.5f, 0.5f), new Vector2(0f, -135f), new Vector2(760f, 34f));
        bid5 = MenuKit.TextButton("Bid5", pr, "Bid +5", 30, new Vector2(-230f, -210f), new Vector2(200f, 60f), () => Bid(5));
        bid20 = MenuKit.TextButton("Bid20", pr, "Bid +20", 30, new Vector2(0f, -210f), new Vector2(200f, 60f), () => Bid(20));
        MenuKit.TextButton("Leave", pr, "Leave", 30, new Vector2(230f, -210f), new Vector2(200f, 60f), Leave);
        panel.SetActive(false);
    }
}

/// <summary>Доска аукциона: E — записаться.</summary>
public class AuctionBoard : Interactable
{
    public AuctionHouse house;
    void Awake() { maxDistance = 3.2f; }
    public override string Prompt => house != null ? house.BoardPrompt : "";
    public override void Interact(PlayerCombat player) { if (house != null) house.Join(); }
}
