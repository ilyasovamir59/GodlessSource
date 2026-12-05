using System.Collections.Generic;
using UnityEngine;

/// <summary>
/// Живой мир: заселяет поселения жителями, продавцами и рыцарями, логова — стаями монстров (2–6),
/// пополняет убыль вдали от игрока и время от времени отправляет стаи в набег на дороги.
/// Настраивается Tools ▸ World ▸ Setup Living World.
/// </summary>
public class WorldPopulation : MonoBehaviour
{
    [System.Serializable]
    public class PropEntry
    {
        public GameObject prefab;
        [Tooltip("Largest side of the item, m")]
        public float size = 0.4f;
    }

    [Header("Templates")]
    public GameObject villagerPrefab;
    public GameObject knightPrefab;
    [Tooltip("Lantern hung at the knight's hip at night (prefab with a Light)")]
    public GameObject knightLanternPrefab;
    public GameObject[] monsterPrefabs = new GameObject[0];

    [Header("Cultists")]
    public GameObject cultistPrefab;
    [Tooltip("Church on the hill — the cultists' base")]
    public Transform church;
    [Tooltip("The black-robed leader: material and size")]
    public Material cultistLeaderMaterial;
    public float cultistLeaderScale = 1.12f;
    [Tooltip("Cultists on the whole map")]
    public int maxCultists = 3;
    public float cultistRespawnDelay = 240f;

    [Header("Church bell")]
    [Tooltip("Tolls now and then, heard over the whole kingdom")]
    public AudioClip bellClip;

    [Header("Villager looks")]
    [Tooltip("Random material for each villager (different textures of the man model)")]
    public Material[] villagerMaterials = new Material[0];

    [Header("Women")]
    [Tooltip("Woman villager (weaker, keeps to her village)")]
    public GameObject femalePrefab;
    [Tooltip("Random material for each woman (textures of the woman model)")]
    public Material[] femaleMaterials = new Material[0];
    [Tooltip("Share of women among villagers")]
    [Range(0f, 1f)] public float femaleShare = 0.4f;
    [Tooltip("In a town (the big kingdom) a woman often walks at her man's side")]
    [Range(0f, 1f)] public float escortChance = 0.45f;

    [Header("Carried items")]
    [Header("Merchants")]
    [Tooltip("Cards some merchants sell")]
    public CardDefinition[] merchantCards = new CardDefinition[0];
    [Tooltip("Rare goods (the longsword): sold by a few merchants only")]
    public ItemDefinition[] rareGoods = new ItemDefinition[0];
    public int rareGoodsMerchants = 2;
    [Range(0f, 1f)] public float cardMerchantChance = 0.5f;
    public Vector2Int cardsPerMerchant = new Vector2Int(2, 4);

    public PropEntry[] props = new PropEntry[0];
    [Range(0f, 1f)] public float propChance = 0.55f;
    [Range(0f, 1f)] public float shyChance = 0.45f;

    [Header("Packs")]
    [Tooltip("Monsters keep to few big packs in their lairs, not everywhere")]
    public Vector2Int packSize = new Vector2Int(4, 7);
    [Tooltip("Seconds between raids on the roads")]
    public Vector2 raidInterval = new Vector2(300f, 540f);
    public float raidDuration = 150f;

    [Header("Respawn")]
    [Tooltip("New creatures appear no closer to the player than this, and never where the player can see")]
    public float spawnAwayFromPlayer = 60f;
    public float respawnCheck = 20f;
    public float packRespawnDelay = 300f;
    public int maxActors = 90;

    readonly Dictionary<Transform, float> merchantDeadSince = new Dictionary<Transform, float>();
    readonly Dictionary<Transform, Villager> merchants = new Dictionary<Transform, Villager>();
    readonly Dictionary<Settlement, float> packLostSince = new Dictionary<Settlement, float>();
    readonly List<MonsterPack> packList = new List<MonsterPack>();
    Transform player;
    float nextCheck, nextRaid, cultistLostSince = -1f;

    /// <summary>Где игрок просыпается — стаи там не селятся.</summary>
    public static Vector3 SafePoint { get; private set; }
    public static bool HasSafePoint { get; private set; }

    void Awake() { KnightBonus = 0; }

    void Start()
    {
        var pc = FindFirstObjectByType<PlayerCombat>();
        if (pc != null) { player = pc.transform; SafePoint = player.position; HasSafePoint = true; }
        // Пока идёт обучение (Акт I) мир не заселяется — люди и чудовища появятся после него
        if (Suppressed) { populatePending = true; return; }
        Populate();
    }

    /// <summary>Пока true — мир не заселяется, не пополняется и не устраивает набегов (обучение).</summary>
    public static bool Suppressed;
    /// <summary>Сколько рыцарей сверх обычного ходит по каждому поселению (после сожжённой деревни — больше).</summary>
    public static int KnightBonus;
    [Header("More monsters")]
    [Tooltip("Extra packs per lair at night: monsters leave their lairs in the dark")]
    public int nightExtraPacks = 1;
    [Tooltip("Extra monsters in each pack")]
    public int extraPerPack = 1;
    [Tooltip("Respawn delay and raid interval multiplier (less = more monsters)")]
    [Range(0.2f, 1f)] public float monsterPace = 0.6f;
    bool IsNight => DayNightCycle.Instance != null && DayNightCycle.Instance.IsNight;
    bool populatePending;

    void Populate()
    {
        int v = 0, k = 0, m = 0, p = 0;
        foreach (var s in Settlement.All.ToArray())
        {
            if (s.IsLair)
            {
                for (int i = 0; i < s.packs; i++) if (SpawnPack(s, 40f) != null) p++;
                continue;
            }
            foreach (var post in s.merchantPoints)
                if (post != null && SpawnMerchant(s, post) != null) m++;
            for (int i = 0; i < s.villagers; i++) if (SpawnVillager(s, 0f) != null) v++;
            for (int i = 0; i < s.knights; i++) if (SpawnKnight(s, 0f) != null) k++;
        }
        Cultist.Church = church;
        if (bellClip != null && church != null)
        {
            var bell = church.GetComponent<ChurchBell>();
            if (bell == null) bell = church.gameObject.AddComponent<ChurchBell>();
            bell.clip = bellClip;
            bell.church = church;
        }
        int c = 0;
        for (int i = 0; i < maxCultists; i++) if (SpawnCultist(40f, false) != null) c++;
        nextCheck = Time.time + respawnCheck;
        nextRaid = Time.time + Random.Range(raidInterval.x, raidInterval.y) * 0.5f;
        var doors = new System.Text.StringBuilder();
        foreach (var s in Settlement.All)
        {
            if (!s.IsHome) continue;
            int n = 0; foreach (var d in Door.All) if (d != null && s.Contains(d.Center, 10f)) n++;
            doors.Append($" {s.displayName}: {n};");
        }
        Debug.Log($"[World] Population: {v} villagers, {m} merchants, {k} knights, {p} monster packs, {c} cultists in {Settlement.All.Count} zones. Doors:{doors}");
    }

    void Update()
    {
        if (Suppressed) return;
        if (populatePending) { populatePending = false; Populate(); return; }
        if (Time.time >= nextCheck) { nextCheck = Time.time + respawnCheck; Replenish(); }
        if (Time.time >= nextRaid) { nextRaid = Time.time + Random.Range(raidInterval.x, raidInterval.y) * monsterPace * (IsNight ? 0.5f : 1f); StartRaid(); }
    }

    // ---------------- Пополнение ----------------
    void Replenish()
    {
        if (Actor.All.Count >= maxActors) return;
        // Культисты: убитых сменяют новые (выходят из церкви, когда игрок не видит)
        if (AliveCultists() < maxCultists)
        {
            if (cultistLostSince < 0f) cultistLostSince = Time.time;
            else if (Time.time - cultistLostSince > cultistRespawnDelay && SpawnCultist(spawnAwayFromPlayer, false) != null) cultistLostSince = -1f;
        }
        else cultistLostSince = -1f;
        packList.RemoveAll(x => x == null);
        foreach (var s in Settlement.All)
        {
            if (s.IsLair)
            {
                int packs = 0;
                foreach (var pk in packList) if (pk.lair == s && pk.Alive > 0) packs++;
                int want = s.packs + (IsNight ? nightExtraPacks : 0);
                if (packs >= want) { packLostSince.Remove(s); continue; }
                if (!packLostSince.TryGetValue(s, out float since)) { packLostSince[s] = Time.time; continue; }
                // Ночью новая стая выходит быстро
                if (Time.time - since < packRespawnDelay * monsterPace * (IsNight && packs >= s.packs ? 0.25f : 1f)) continue;
                if (SpawnPack(s, spawnAwayFromPlayer) != null) packLostSince.Remove(s);
                continue;
            }
            int villagers = 0, knights = 0;
            foreach (var v in Villager.All) if (!v.IsDead && v.role == Villager.Role.Commoner && v.home == s) villagers++;
            foreach (var a in Actor.All)
                if (a.faction == Faction.Guard && a.IsAlive) { var g = a.GetComponent<GuardPatrol>(); if (g != null && g.home == s) knights++; }
            if (villagers < s.villagers) SpawnVillager(s, spawnAwayFromPlayer);
            if (knights < s.knights + (s.knights > 0 ? KnightBonus : 0)) SpawnKnight(s, spawnAwayFromPlayer);
            foreach (var post in s.merchantPoints)
            {
                if (post == null) continue;
                if (merchants.TryGetValue(post, out var mv) && mv != null && !mv.IsDead) { merchantDeadSince.Remove(post); continue; }
                if (!merchantDeadSince.TryGetValue(post, out float dead)) { merchantDeadSince[post] = Time.time; continue; }
                if (Time.time - dead > 90f && HiddenFromPlayer(post.position, spawnAwayFromPlayer)) SpawnMerchant(s, post);
            }
        }
    }

    bool FarFromPlayer(Vector3 p, float dist) => player == null || (p - player.position).sqrMagnitude > dist * dist;

    /// <summary>Игрок не увидит появления: далеко И (вне поля зрения ИЛИ за препятствием).</summary>
    bool HiddenFromPlayer(Vector3 p, float dist)
    {
        if (player == null) return true;
        if (!FarFromPlayer(p, dist)) return false;
        var cam = Camera.main;
        if (cam == null) return true;
        Vector3 eye = cam.transform.position;
        Vector3 target = p + Vector3.up * 1.3f;
        Vector3 to = target - eye;
        float d = to.magnitude;
        if (d > 160f) return true;                                   // за туманом
        // Запас по углу — чтобы не появлялись на краю экрана при повороте головы
        if (Vector3.Angle(cam.transform.forward, to) > cam.fieldOfView * cam.aspect * 0.5f + 35f) return true;
        // В поле зрения: годится, только если точку что-то закрывает (дом, холм, деревья)
        int n = Physics.RaycastNonAlloc(eye, to / d, losHits, d - 0.5f, ~0, QueryTriggerInteraction.Ignore);
        for (int i = 0; i < n; i++)
            if (losHits[i].collider.GetComponentInParent<Actor>() == null) return true;
        return false;
    }
    static readonly RaycastHit[] losHits = new RaycastHit[8];

    bool SpawnPoint(Settlement s, float awayFromPlayer, out Vector3 p, float fill = 0.85f)
    {
        for (int i = 0; i < 20; i++)
            if (s.RandomPoint(out p, fill) && HiddenFromPlayer(p, awayFromPlayer)) return true;
        p = s.Center;
        return false;
    }

    // ---------------- Создание ----------------
    Villager SpawnVillager(Settlement s, float away)
    {
        if (femalePrefab != null && Random.value < femaleShare)
        {
            // В крупном городе женщина нередко идёт рядом со своим мужчиной; в деревне — сама по себе
            if (s.kind == Settlement.Kind.Town && Random.value < escortChance)
            {
                var man = SpawnMan(s, away);
                if (man != null) { SpawnWoman(s, man.transform.position + man.transform.right * 1f, man); return man; }
            }
            if (SpawnPoint(s, away, out Vector3 wp)) return SpawnWoman(s, wp, null);
            return null;
        }
        return SpawnMan(s, away);
    }

    Villager SpawnWoman(Settlement s, Vector3 pos, Villager man)
    {
        if (Settlement.GroundAt(pos, out Vector3 g)) pos = g;
        var go = Instantiate(femalePrefab, pos, man != null ? man.transform.rotation : Quaternion.Euler(0f, Random.Range(0f, 360f), 0f));
        go.name = man != null ? "Villager (woman, with her man)" : "Villager (woman)";
        NpcVoice.Attach(go);   // голос: приветствия, ворчание, угрозы рыцарей
        var v = go.GetComponent<Villager>();
        if (v == null) { Destroy(go); return null; }
        RandomLook(go, femaleMaterials);
        v.home = s;
        v.role = Villager.Role.Commoner;
        v.female = true;
        v.escort = man;
        v.shy = Random.value < Mathf.Min(1f, shyChance + 0.25f);
        v.walkSpeed *= Random.Range(0.85f, 1.05f);
        if (man == null && Random.value < propChance) GiveProp(v);
        return v;
    }

    Villager SpawnMan(Settlement s, float away)
    {
        if (villagerPrefab == null || !SpawnPoint(s, away, out Vector3 pos)) return null;
        var go = Instantiate(villagerPrefab, pos, Quaternion.Euler(0f, Random.Range(0f, 360f), 0f));
        go.name = "Villager";
        NpcVoice.Attach(go);   // голос: приветствия, ворчание, угрозы рыцарей
        var v = go.GetComponent<Villager>();
        if (v == null) { Destroy(go); return null; }
        RandomLook(go);
        v.home = s;
        v.role = Villager.Role.Commoner;
        v.shy = Random.value < shyChance;
        v.walkSpeed *= Random.Range(0.85f, 1.12f);
        if (Random.value < propChance) GiveProp(v);
        return v;
    }

    Villager SpawnMerchant(Settlement s, Transform post)
    {
        if (villagerPrefab == null) return null;
        Vector3 pos = Settlement.GroundAt(post.position, out Vector3 g) ? g : post.position;
        var go = Instantiate(villagerPrefab, pos, Quaternion.identity);
        go.name = "Merchant";
        NpcVoice.Attach(go);   // голос: приветствия, ворчание, угрозы рыцарей
        var v = go.GetComponent<Villager>();
        if (v == null) { Destroy(go); return null; }
        RandomLook(go);
        v.home = s;
        v.role = Villager.Role.Merchant;
        v.post = post;
        var trade = go.GetComponent<MerchantTrade>() ?? go.AddComponent<MerchantTrade>();
        // Некоторые торговцы продают карты: свой небольшой набор
        if (merchantCards != null && merchantCards.Length > 0 && Random.value < cardMerchantChance)
        {
            var pool = new List<CardDefinition>(merchantCards);
            pool.RemoveAll(c => c == null);
            int count = Random.Range(cardsPerMerchant.x, cardsPerMerchant.y + 1);
            trade.cardsForSale.Clear();
            for (int i = 0; i < count && pool.Count > 0; i++)
            {
                int k = Random.Range(0, pool.Count);
                trade.cardsForSale.Add(pool[k]);
                pool.RemoveAt(k);
            }
            trade.merchantName = "Card seller";
        }
        // Редкий товар (меч): только у пары торговцев одновременно
        if (rareGoods != null)
            foreach (var rare in rareGoods)
            {
                if (rare == null) continue;
                int have = 0;
                foreach (var mt in FindObjectsByType<MerchantTrade>(FindObjectsSortMode.None))
                    if (mt != trade && mt.itemsForSale.Contains(rare) && mt.Available) have++;
                if (have >= rareGoodsMerchants) continue;
                trade.itemsForSale.Add(rare);
                if (trade.merchantName == "Merchant") trade.merchantName = "Weapon trader";
            }
        merchants[post] = v;
        merchantDeadSince.Remove(post);
        return v;
    }

    GameObject SpawnKnight(Settlement s, float away)
    {
        if (knightPrefab == null || !SpawnPoint(s, away, out Vector3 pos)) return null;
        var go = Instantiate(knightPrefab, pos, Quaternion.Euler(0f, Random.Range(0f, 360f), 0f));
        go.name = "Knight";
        NpcVoice.Attach(go);   // голос: приветствия, ворчание, угрозы рыцарей
        var gp = go.GetComponent<GuardPatrol>();
        if (gp != null) gp.home = s;
        if (knightLanternPrefab != null)
        {
            var kl = go.GetComponent<KnightLantern>() ?? go.AddComponent<KnightLantern>();
            kl.lanternPrefab = knightLanternPrefab;
        }
        return go;
    }

    MonsterPack SpawnPack(Settlement lair, float away)
    {
        if (monsterPrefabs == null || monsterPrefabs.Length == 0) return null;
        if (!SpawnPoint(lair, away, out Vector3 center, 0.8f)) return null;
        var pack = new GameObject($"MonsterPack ({lair.displayName})").AddComponent<MonsterPack>();
        pack.transform.position = center;
        pack.lair = lair;
        int n = Random.Range(packSize.x, packSize.y + 1) + extraPerPack;
        for (int i = 0; i < n; i++)
        {
            var prefab = monsterPrefabs[Random.Range(0, monsterPrefabs.Length)];
            if (prefab == null) continue;
            Vector2 r = Random.insideUnitCircle * 4.5f;
            Vector3 p = center + new Vector3(r.x, 0f, r.y);
            if (!Settlement.GroundAt(p, out p)) p = center + Vector3.up * 0.1f;
            var go = Instantiate(prefab, p, Quaternion.Euler(0f, Random.Range(0f, 360f), 0f));
            go.name = prefab.name;
            var e = go.GetComponent<SimpleMeleeEnemy>();
            if (e != null) pack.members.Add(e);
        }
        if (pack.members.Count == 0) { Destroy(pack.gameObject); return null; }
        packList.Add(pack);
        return pack;
    }

    /// <summary>Разные мужчины: случайная текстура модели жителя.</summary>
    void RandomLook(GameObject go) => RandomLook(go, villagerMaterials);

    static void RandomLook(GameObject go, Material[] mats0)
    {
        if (mats0 == null || mats0.Length == 0) return;
        var mat = mats0[Random.Range(0, mats0.Length)];
        if (mat == null) return;
        foreach (var r in go.GetComponentsInChildren<SkinnedMeshRenderer>())
        {
            var mats = r.sharedMaterials;
            for (int i = 0; i < mats.Length; i++) mats[i] = mat;
            r.sharedMaterials = mats;
        }
    }

    void GiveProp(Villager v)
    {
        if (props == null || props.Length == 0) return;
        var entry = props[Random.Range(0, props.Length)];
        if (entry == null || entry.prefab == null) return;
        Transform hand = null;
        var anim = v.GetComponentInChildren<Animator>();
        if (anim != null && anim.isHuman) hand = anim.GetBoneTransform(Random.value < 0.7f ? HumanBodyBones.RightHand : HumanBodyBones.LeftHand);
        if (hand == null)
            foreach (var t in v.GetComponentsInChildren<Transform>())
                if (t.name.ToLowerInvariant().Contains("hand_r") || t.name.EndsWith("RightHand")) { hand = t; break; }
        CarryProp.Attach(entry.prefab, hand, v.transform, entry.size);
    }

    // ---------------- Культисты ----------------
    static int AliveCultists()
    {
        int n = 0;
        foreach (var c in Cultist.All) if (c != null && !c.IsDead && !c.transient) n++;
        return n;
    }

    /// <summary>Зов к церкви: недостающие до maxCultists выходят из церкви (по одному, через ворота) и сразу ополчаются. Возвращает, сколько выйдет.</summary>
    public int SummonCultists()
    {
        int n = Mathf.Max(0, maxCultists - AliveCultists());
        return n > 0 ? SummonFromChurch(n, false) : 0;
    }

    /// <summary>
    /// Культисты выходят из глубины церкви: ворота открываются, они по одному появляются внутри (не на виду у входа)
    /// и выходят наружу, уже ополчившись. leader — первым выходит главный в чёрном (если его нет в живых).
    /// onSpawn — каждому вышедшему (засада у церкви их считает). Возвращает, сколько выйдет.
    /// </summary>
    public int SummonFromChurch(int count, bool leader, System.Action<Cultist> onSpawn = null)
    {
        if (cultistPrefab == null || count <= 0) return 0;
        StartCoroutine(SummonRoutine(count, leader, onSpawn));
        return count;
    }

    System.Collections.IEnumerator SummonRoutine(int count, bool leader, System.Action<Cultist> onSpawn)
    {
        var cg = ChurchGathering.Instance;
        bool inside = cg != null && cg.InsidePoint(out _, out _);
        if (inside && cg.gate != null && !cg.gate.IsOpen) { cg.gate.Open(); yield return new WaitForSeconds(1.4f); }
        bool leaderAlive = false;
        foreach (var c in Cultist.All) if (c != null && !c.IsDead && c.IsLeader) leaderAlive = true;
        for (int i = 0; i < count; i++)
        {
            Cultist cu = null;
            if (inside && cg.InsidePoint(out Vector3 p, out Vector3 outward))
            {
                Vector3 across = Vector3.Cross(Vector3.up, outward);
                Vector3 pos = p + across * ((i % 3) - 1) * 0.55f;
                var go = Instantiate(cultistPrefab, pos, Quaternion.LookRotation(outward));
                go.name = "Cultist";
                go.SetActive(true);
                cu = go.GetComponent<Cultist>();
            }
            else cu = SpawnCultist(0f, true);
            if (cu == null) break;
            if (leader && !leaderAlive && i == 0) { cu.MakeLeader(cultistLeaderMaterial, cultistLeaderScale); leaderAlive = true; }
            cu.BecomeHostile(Cultist.Response.Random);
            onSpawn?.Invoke(cu);
            yield return new WaitForSeconds(0.9f);
        }
    }

    Cultist SpawnCultist(float away, bool atChurch)
    {
        if (cultistPrefab == null || AliveCultists() >= maxCultists) return null;
        Vector3 center = church != null ? church.position : (Settlement.All.Count > 0 ? Settlement.All[0].Center : transform.position);
        Vector3 pos = center;
        bool ok = false;
        for (int i = 0; i < 20 && !ok; i++)
        {
            // Из церкви выходят только по зову; обычно культисты появляются где угодно: города, деревни, заброшки
            if (atChurch)
            {
                Vector2 r = Random.insideUnitCircle * 7f;
                if (!Settlement.GroundAt(center + new Vector3(r.x, 0f, r.y), out pos)) continue;
            }
            else if (!Cultist.RandomPlace(out pos)) continue;
            bool crowded = false;
            foreach (var other in Cultist.All) if (other != null && !other.IsDead && (other.transform.position - pos).sqrMagnitude < 40f * 40f) crowded = true;
            if (crowded && i < 15) continue;   // разные места — не кучей
            ok = atChurch || HiddenFromPlayer(pos, away);
        }
        if (!ok) return null;
        var go = Instantiate(cultistPrefab, pos, Quaternion.Euler(0f, Random.Range(0f, 360f), 0f));
        go.name = "Cultist";
        go.SetActive(true);
        return go.GetComponent<Cultist>();
    }

    // ---------------- Набеги ----------------
    void StartRaid()
    {
        packList.RemoveAll(x => x == null);
        var candidates = packList.FindAll(x => !x.IsRaiding && x.Alive > 0);
        if (candidates.Count == 0) return;
        var pack = candidates[Random.Range(0, candidates.Count)];
        // Точка на дороге между двумя поселениями, ближе к логову стаи
        Settlement a = null, b = null;
        foreach (var s in Settlement.All)
        {
            if (!s.IsHome) continue;
            if (a == null || (s.Center - pack.Center).sqrMagnitude < (a.Center - pack.Center).sqrMagnitude) { b = a; a = s; }
            else if (b == null || (s.Center - pack.Center).sqrMagnitude < (b.Center - pack.Center).sqrMagnitude) b = s;
        }
        if (a == null) return;
        Vector3 target = b != null ? Vector3.Lerp(a.Center, b.Center, Random.Range(0.25f, 0.75f)) : a.Center;
        // Не в само поселение — к окраине
        if (a.Contains(target, 5f)) target = Vector3.Lerp(pack.Center, target, 0.7f);
        if (!Settlement.GroundAt(target, out Vector3 g)) return;
        pack.Raid(g, raidDuration);
        Debug.Log($"[World] A monster pack ({pack.Alive}) goes raiding near {g:F0}.");
    }
}
