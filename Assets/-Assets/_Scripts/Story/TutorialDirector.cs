using System.Collections;
using System.Collections.Generic;
using UnityEngine;

/// <summary>
/// Обучение на поле боя (Акт I). Запускает StoryDirector после пробуждения. Пока оно идёт, мир не заселяется
/// (WorldPopulation.Suppressed), а чужие NPC рядом спрятаны. Колода в начале пуста и закрыта (K не работает).
///   1. Ходьба. Обыск тел (BattlefieldLoot): еда, пусто, монеты, в последнем — кинжал. Он уходит в сумку:
///      герой надевает его сам в инвентаре (I).
///   2. Надел — сразу встают 4 мертвеца. Рука карт убрана и закрыта. С первых трёх падают карты
///      (хорошая, плохая, пустая) и сами летят к герою.
///   3. Последний убит — окно «Tab — поднять руку». Карты приходят в руку, игра заставляет сыграть пустую.
///   4. Сыграл — встают ещё 4. Окна: хорошая карта (сыграть), плохая (сыграть — от неё только хуже). Дальше бой.
///   5. Победа — награда: 2 хорошие карты, колода (K) открывается.
///   6. По дороге к ручью — яблоня: сорвать яблоко и съесть (обучение еде). Затем «Сам по себе», мир оживает.
/// Окна — TutorialUI: игра на паузе, Space — дальше.
/// </summary>
public class TutorialDirector : MonoBehaviour
{
    [Header("Cards")]
    public CardDefinition goodCard;
    public CardDefinition badCard;
    public CardDefinition emptyCard;
    [Tooltip("Given after the second rising")]
    public CardDefinition[] rewardCards = new CardDefinition[0];

    [Header("The dead")]
    public GameObject[] firstWave = new GameObject[0];
    public GameObject[] secondWave = new GameObject[0];
    public float ringRadius = 7f;
    public float riseTime = 1.6f;
    [Tooltip("Damage of the tutorial dead is multiplied by this (the first fight should teach, not kill)")]
    public float firstWaveDamage = 0.6f;
    public float secondWaveDamage = 0.8f;
    [Tooltip("Health of the tutorial dead is multiplied by this: a dagger before any cards must be enough")]
    public float firstWaveHealth = 0.45f;
    public float secondWaveHealth = 0.65f;

    [Header("The road to the stream")]
    public ForageSpot appleTree;
    public Vector3 streamPoint;
    [Tooltip("Other NPCs within this distance are hidden while the tutorial runs")]
    public float quietRadius = 80f;

    [Header("Quest")]
    public string quest = "awakening";
    public string killObjective = "kill", cardsObjective = "cards", deckObjective = "deck", secondObjective = "second";

    /// <summary>Бои обучения позади (можно уходить с поля).</summary>
    public bool FieldDone { get; private set; }
    /// <summary>Обучение закончено целиком.</summary>
    public bool Finished { get; private set; }

    PlayerCombat player;
    CardCombatController cards;
    readonly List<Health> alive = new List<Health>();
    readonly List<GameObject> hidden = new List<GameObject>();
    int firstWaveKills, firstWaveCount, secondWaveKills, secondWaveCount, cardsTaken, cardsDropped;
    bool cardPageShown, applePicked, ateFood, mercyBusy, mercyOn;
    CardDefinition lastPlayed;

    static TutorialUI.Page P(string title, string text) => new TutorialUI.Page(title, text);

    void Awake()
    {
        // Раньше Start у WorldPopulation: мир не заселяется, пока идёт обучение
        WorldPopulation.Suppressed = true;
    }

    void OnDestroy()
    {
        WorldPopulation.Suppressed = false;
        DeckUI.Locked = false;
    }

    public void Begin()
    {
        player = FindFirstObjectByType<PlayerCombat>();
        if (player == null) { Finish(); return; }
        cards = player.GetComponent<CardCombatController>();
        if (cards != null)
        {
            cards.Collection.Clear();       // колоду собирает обучение
            cards.HandLocked = true;
            cards.OnCardPlayed += c => lastPlayed = c != null ? c.definition : null;
        }
        DeckUI.Locked = true;
        if (appleTree != null) appleTree.OnPicked += _ => applePicked = true;
        if (player.Inventory != null) player.Inventory.OnItemUsed += it => { if (it != null && it.Usable) ateFood = true; };
        StartCoroutine(KeepQuiet());
        StartCoroutine(Run());
    }

    IEnumerator Run()
    {
        // ---- 1. Ходьба ----
        yield return new WaitForSeconds(0.6f);
        TutorialUI.Show(P("Walking",
            "Your legs remember how to walk, even if you do not remember how you died.\n\n" +
            "W A S D - walk\nShift - run\nSpace - jump\nC - crouch\nMouse - look around"));
        yield return TutorialUI.WaitClosed();

        // ---- Обыск тел ----
        yield return new WaitForSeconds(0.4f);
        TutorialUI.Show(P("Searching the dead",
            "The fallen around you no longer need what they carried. You might.\n\n" +
            "Look at a body and press E to search it. The prompt in the middle of the screen tells you what you can do.\n" +
            "Some carry food, some carry coins, some carry nothing at all.\n\n" +
            "Bodies you have not searched yet are marked by a faint ember glow.\n" +
            "Search them and find a weapon."));
        var loot = FindFirstObjectByType<BattlefieldLoot>();
        while (player.Weapon == null && (loot == null || !loot.DaggerFound)) yield return null;
        yield return TutorialUI.WaitClosed();

        // ---- Кинжал в сумке: надеть самому ----
        if (player.Weapon == null)
        {
            yield return new WaitForSeconds(0.8f);
            TutorialUI.Show(P("A weapon",
                "The dagger is in your bag now. A blade in a bag will not save you.\n\n" +
                "I - open your bag\nSelect the dagger and press Equip.\n\n" +
                "Everything you carry is kept in the bag: food, clothes, light and weapons."));
            yield return TutorialUI.WaitClosed();
            while (player.Weapon == null) yield return null;
        }
        // Окно сумки закрыто — и сразу поднимаются мертвецы
        while (player.Controller != null && player.Controller.uiOpen) yield return null;

        // ---- 2. Первая волна ----
        yield return new WaitForSeconds(0.25f);
        TownLaw.Notice("The ground stirs...");
        SetMercy(true);   // в боях обучения герой не умирает: при последнем ударе — передышка
        firstWaveCount = Rise(firstWave, firstWaveDamage, firstWaveHealth, OnFirstWaveDeath);
        yield return new WaitForSeconds(riseTime + 0.2f);
        TutorialUI.Show(P("They rise",
            "Your return has woken the dead around you. They do not know you. They know only hunger.\n\n" +
            "Left mouse button - strike with the dagger. Two strikes in a row make a combo, the second one finishes with a short lunge.\n" +
            "Q - sheathe or draw the dagger.\n\n" +
            "Every strike that lands gives you Ember: the fire at the bottom of the screen. You have only 3 flames for now."));
        yield return TutorialUI.WaitClosed();

        // ---- 3. Убить четверых, карты прилетают сами ----
        while (firstWaveKills < firstWaveCount || cardsTaken < cardsDropped) yield return null;
        yield return new WaitForSeconds(1.0f);

        // ---- Рука карт ----
        if (cards != null)
        {
            cards.HandLocked = false;
            cards.SetHandHidden(true);
            cards.UnsealToHand();
        }
        TutorialUI.Show(P("Your hand",
            "The cards you took are in your hand, but your hand is lowered.\n\n" +
            "Press Tab to raise your hand. Tab again lowers it."));
        yield return TutorialUI.WaitClosed();
        while (cards != null && cards.HandHidden) yield return null;
        yield return new WaitForSeconds(0.3f);

        // ---- Сыграть пустую карту ----
        Force(emptyCard, $"Play «{Name(emptyCard)}» first");
        TutorialUI.Show(
            P("Cards",
              "Cards are your strength beyond the blade. Each card costs Ember, the number in its corner.\n\n" +
              "1 to 6 - show a card. Press the same key again to play it.\n" +
              "Right mouse button - put the card back.\n" +
              "R - draw a new hand (costs Ember)."),
            P("Empty cards",
              $"«{Name(emptyCard)}» is an empty card. It does nothing, it only takes up a place in your hand.\n" +
              "The more empty cards in your deck, the less often you draw the good ones.\n\n" +
              $"Play «{Name(emptyCard)}» now to free its place."));
        yield return TutorialUI.WaitClosed();
        yield return WaitPlayed(emptyCard);
        QuestManager.Instance?.CompleteObjective(quest, deckObjective);

        // ---- 4. Вторая волна: хорошая и плохая карты ----
        yield return new WaitForSeconds(0.6f);
        TownLaw.Notice("More of them rise...");
        secondWaveCount = Rise(secondWave, secondWaveDamage, secondWaveHealth, h =>
        {
            secondWaveKills++;
            QuestManager.Instance?.Progress(quest, secondObjective);
        });
        yield return new WaitForSeconds(riseTime + 0.2f);
        Force(goodCard, $"Play «{Name(goodCard)}»");
        TutorialUI.Show(P("Good cards",
            $"«{Name(goodCard)}» is a good card: {Desc(goodCard)}\n\n" +
            "Strong cards like this one are what keeps you standing. Play it now, then strike."));
        yield return TutorialUI.WaitClosed();
        yield return WaitPlayed(goodCard);

        yield return new WaitForSeconds(2.5f);
        Force(badCard, $"Play «{Name(badCard)}»");
        TutorialUI.Show(P("Bad cards",
            $"«{Name(badCard)}» is a curse. While it is in your hand, your dagger strikes weaker.\n\n" +
            "A curse only makes things worse. The dead often carry such things.\n" +
            "Playing it costs Ember and gives nothing, but it leaves your hand. Get rid of it now."));
        yield return TutorialUI.WaitClosed();
        yield return WaitPlayed(badCard);
        if (cards != null) cards.PlayFilter = null;

        while (secondWaveKills < secondWaveCount) yield return null;
        yield return new WaitForSeconds(1.2f);

        // ---- 5. Награда ----
        var names = new List<string>();
        if (cards != null)
            foreach (var c in rewardCards)
                if (c != null) { cards.AddCard(c); names.Add($"«{c.displayName}»"); TownLaw.Notice("+ " + c.displayName); }
        DeckUI.Locked = false;
        FieldDone = true;
        SetMercy(false);
        TutorialUI.Show(P("Reward",
            (names.Count > 0 ? "For surviving the dead you receive good cards: " + string.Join(" and ", names) + ". They are in your deck now.\n\n"
                             : "") +
            "K - open your deck and look at every card you own.\n\n" +
            "Each slain monster makes your Ember a little stronger. In time you will hold more than 3 flames."));
        yield return TutorialUI.WaitClosed();

        // ---- 6. Дорога к ручью: яблоня ----
        yield return new WaitForSeconds(1.5f);
        TutorialUI.Show(P("The road",
            "Your mouth is dry and your skin is cold. Somewhere close, water is running.\n\n" +
            "A trodden path leads away from the field, past the church, down to the river behind it. There is no other way: follow the path and the little lights along it.\n\nJ - journal: your quests and notes."));
        yield return TutorialUI.WaitClosed();

        if (appleTree != null)
        {
            while (!applePicked && !NearStream() && Dist(appleTree.transform.position) > 10f) yield return null;
            if (!applePicked && !NearStream())
            {
                TutorialUI.Show(P("Food",
                    "An old apple tree grows by the road. Its fruit is small and sour, but it is food.\n\n" +
                    "Look at the tree and press E to pick the apples."));
                yield return TutorialUI.WaitClosed();
            }
            while (!applePicked && !NearStream()) yield return null;
            if (applePicked)
            {
                yield return new WaitForSeconds(0.6f);
                TutorialUI.Show(P("Eating",
                    "Food heals your wounds and gives back strength.\n\n" +
                    "I - open your bag\nSelect the apples and press Eat."));
                yield return TutorialUI.WaitClosed();
                while (!ateFood && !NearStream()) yield return null;
                while (player.Controller != null && player.Controller.uiOpen) yield return null;
            }
        }

        // ---- Конец ----
        yield return new WaitForSeconds(0.6f);
        TutorialUI.Show(P("On your own",
            "No one will teach you anymore. The world is cruel, and it will not wait for you.\n\n" +
            "I - bag\nJ - journal: quests and notes\nK - deck\n\n" +
            "Look around, read what the dead left behind, and find your own way."));
        yield return TutorialUI.WaitClosed();
        Finish();
    }

    void Finish()
    {
        SetMercy(false);
        FieldDone = true;
        Finished = true;
        if (cards != null) { cards.HandLocked = false; cards.PlayFilter = null; }
        DeckUI.Locked = false;
        WorldPopulation.Suppressed = false;
        foreach (var go in hidden) if (go != null) go.SetActive(true);
        hidden.Clear();
    }

    // ---------- Бои обучения не заканчиваются смертью и перезапуском всей сцены ----------
    void SetMercy(bool on)
    {
        if (player == null || player.Health == null || mercyOn == on) return;
        mercyOn = on;
        player.Health.floor = on ? 1f : 0f;
        if (on) player.Health.OnFloorReached += OnMercy;
        else player.Health.OnFloorReached -= OnMercy;
    }

    void OnMercy()
    {
        if (!mercyBusy && isActiveAndEnabled) StartCoroutine(Mercy());
    }

    IEnumerator Mercy()
    {
        mercyBusy = true;
        var h = player.Health;
        if (h.Status != null) h.Status.SetFlag(StatusFlag.Invulnerable, 4f);
        yield return new WaitForSeconds(0.35f);
        TutorialUI.Show(P("Not yet",
            "Your knees give way and the dark reaches for you again. The ember in your chest flares and will not let you go. Not here. Not yet.\n\n" +
            "Your wounds close a little. Do not stand still: strike, step back, and do not let them surround you.\n" +
            "Food in your bag heals too: I, then Eat."));
        yield return TutorialUI.WaitClosed();
        h.Heal(h.maxHealth * 0.6f);
        if (h.Status != null) h.Status.SetFlag(StatusFlag.Invulnerable, 2f);
        mercyBusy = false;
    }

    static string Name(CardDefinition c) => c != null ? c.displayName : "This card";
    string Desc(CardDefinition c)
    {
        if (c == null) return "it helps you in battle.";
        string d = new CardInstance(c).BuildDescription(player != null ? player.Status : null, false);
        return string.IsNullOrEmpty(d) ? "it helps you in battle." : d;
    }

    float Dist(Vector3 p) { Vector3 d = player.transform.position - p; d.y = 0f; return d.magnitude; }
    bool NearStream() => streamPoint != Vector3.zero && Dist(streamPoint) < 14f;

    // ---------- Вынужденный розыгрыш ----------
    void Force(CardDefinition def, string message)
    {
        if (cards == null || def == null) return;
        cards.PlayFilter = c => c != null && c.definition == def;
        cards.PlayFilterMessage = message;
        EnsureReady(def);
        lastPlayed = null;
    }

    /// <summary>Карта в руке и на неё хватает Огонька — иначе обучение застрянет.</summary>
    void EnsureReady(CardDefinition def)
    {
        if (cards == null || def == null || !cards.InCombat) return;
        bool inHand = false;
        foreach (var c in cards.Deck.hand) if (c.definition == def) { inHand = true; break; }
        if (!inHand) cards.AddCard(def, false, false, true);
        int cost = def.cost;
        if (player.Ember != null && !player.Ember.CanSpend(cost)) player.Ember.Gain(cost - player.Ember.Current);
        if (cards.HandHidden) cards.SetHandHidden(false);
    }

    IEnumerator WaitPlayed(CardDefinition def)
    {
        if (cards == null || def == null) yield break;
        float check = 0f;
        while (lastPlayed != def)
        {
            check += Time.deltaTime;
            if (check > 1f) { check = 0f; if (cards.CastingCard == null || cards.CastingCard.definition != def) EnsureReady(def); }
            yield return null;
        }
    }

    // ---------- Тишина вокруг: чужие NPC не мешают обучению ----------
    IEnumerator KeepQuiet()
    {
        var wait = new WaitForSeconds(1f);
        var self = player.GetComponent<Actor>();
        while (!Finished)
        {
            for (int i = Actor.All.Count - 1; i >= 0; i--)
            {
                var a = Actor.All[i];
                if (a == null || a == self || !a.gameObject.activeInHierarchy) continue;
                if (a.transform.root == transform.root) continue;                 // сюжетные (мальчик и т. п.)
                var h = a.GetComponent<Health>();
                if (h != null && alive.Contains(h)) continue;                     // мертвецы обучения
                if (Dist(a.transform.position) > quietRadius) continue;
                hidden.Add(a.gameObject);
                a.gameObject.SetActive(false);
            }
            yield return wait;
        }
    }

    void OnFirstWaveDeath(Health h)
    {
        firstWaveKills++;
        QuestManager.Instance?.Progress(quest, killObjective);
        CardDefinition drop = firstWaveKills == 1 ? goodCard : firstWaveKills == 2 ? badCard : firstWaveKills == 3 ? emptyCard : null;
        if (drop == null) return;
        Vector3 p = h != null ? h.transform.position : player.transform.position;
        if (!Settlement.GroundAt(p, out p)) p = h.transform.position;
        cardsDropped++;
        var pick = CardPickup.Spawn(drop, p, true);
        pick.onTaken = _ =>
        {
            cardsTaken++;
            QuestManager.Instance?.Progress(quest, cardsObjective);
        };
        if (!cardPageShown)
        {
            cardPageShown = true;
            StartCoroutine(CardPageLater());
        }
    }

    IEnumerator CardPageLater()
    {
        yield return new WaitForSeconds(1.6f);
        yield return TutorialUI.WaitClosed();
        TutorialUI.Show(P("Cards of the dead",
            "Something fell from the body and flew to you: a card. The dead carry them, as the living carry coins.\n\n" +
            "Some cards are good, some are bad, some are empty.\n" +
            "You can not use them yet. Finish the fight first."));
    }

    // ---------- Подъём мертвецов из земли ----------
    int Rise(GameObject[] prefabs, float damageMul, float healthMul, System.Action<Health> onDeath)
    {
        int n = 0;
        if (prefabs == null) return 0;
        Vector3 c = player.transform.position;
        float start = Random.Range(0f, 360f);
        for (int i = 0; i < prefabs.Length; i++)
        {
            if (prefabs[i] == null) continue;
            float ang = start + i * 360f / prefabs.Length + Random.Range(-15f, 15f);
            Vector3 p = c + Quaternion.Euler(0f, ang, 0f) * Vector3.forward * (ringRadius + Random.Range(-1f, 1f));
            if (!Settlement.GroundAt(p, out p)) continue;
            StartCoroutine(RiseOne(prefabs[i], p, i * 0.3f, damageMul, healthMul, onDeath));
            n++;
        }
        return n;
    }

    IEnumerator RiseOne(GameObject prefab, Vector3 ground, float delay, float damageMul, float healthMul, System.Action<Health> onDeath)
    {
        yield return new WaitForSeconds(delay);
        Vector3 face = player.transform.position - ground; face.y = 0f;
        var go = Instantiate(prefab, ground + Vector3.down * 1.7f, Quaternion.LookRotation(face.sqrMagnitude > 0.01f ? face : Vector3.forward));
        go.name = "Risen Dead";
        go.SetActive(true);
        var h = go.GetComponent<Health>();
        var enemy = go.GetComponent<SimpleMeleeEnemy>();
        var cc = go.GetComponent<CharacterController>();
        if (enemy != null) { enemy.damage *= damageMul; enemy.enabled = false; }
        if (cc != null) cc.enabled = false;
        if (h != null)
        {
            if (healthMul > 0f && !Mathf.Approximately(healthMul, 1f)) { h.maxHealth = Mathf.Max(1f, Mathf.Round(h.maxHealth * healthMul)); h.Revive(1f); }
            alive.Add(h);
            h.OnDeath += _ => { alive.Remove(h); onDeath?.Invoke(h); };
        }
        if (Sfx.Has(SoundKeys.ChestOpen)) Sfx.Play(SoundKeys.ChestOpen, ground, 0.6f, 0.45f, 2f, 20f);

        // Выбирается из земли, чуть покачиваясь
        float t = 0f;
        while (t < riseTime)
        {
            t += Time.deltaTime;
            float k = Mathf.Clamp01(t / riseTime);
            float e = 1f - (1f - k) * (1f - k);
            go.transform.position = ground + Vector3.down * (1.7f * (1f - e));
            go.transform.rotation = Quaternion.LookRotation(face.sqrMagnitude > 0.01f ? face : Vector3.forward) * Quaternion.Euler(Mathf.Sin(k * 9f) * 8f * (1f - k), 0f, Mathf.Sin(k * 7f) * 6f * (1f - k));
            yield return null;
        }
        go.transform.position = ground;
        if (cc != null) cc.enabled = true;
        if (enemy != null)
        {
            enemy.enabled = true;
            // Start врага (он сбрасывает состояние в Idle) должен пройти раньше, чем мы натравим его на героя,
            // иначе мертвец застревает «в бою, но стоя» и не нападает первым
            yield return null;
            yield return null;
            if (enemy == null || h == null || h.IsDead) yield break;
            var actor = player.GetComponent<Actor>();
            if (actor != null) enemy.Assist(actor);
        }
    }
}
