using System.Collections.Generic;
using UnityEditor;
using UnityEngine;

/// <summary>
/// Tools ▸ Cards ▸ Generate Cards
/// Создаёт/обновляет 20 карт (CardDefinition) и две колоды: StarterDeck и TestDeck_AllCards.
/// Повторный запуск перезаписывает данные карт, не ломая ссылки на ассеты.
/// Пока у всех карт одна текстура — Cards/Pierce.png.
/// </summary>
public static class CardAssetGenerator
{
    const string Root = "Assets/-Assets/Cards";
    const string DefDir = Root + "/Definitions";
    const string DeckDir = Root + "/Decks";
    const string ArtPath = "Assets/-Assets/-Textures/Cards/Pierce.png";
    public const string TestDeckPath = DeckDir + "/TestDeck_AllCards.asset";
    public const string StarterDeckPath = DeckDir + "/StarterDeck.asset";

    static Texture2D art;

    [MenuItem("Tools/Cards/Generate Cards (20) + Decks")]
    public static void GenerateMenu()
    {
        Generate();
        EditorUtility.DisplayDialog("Cards", "Created 20 cards and the StarterDeck / TestDeck_AllCards decks in " + Root, "OK");
    }

    public static DeckPreset Generate()
    {
        EnsureFolder("Assets/-Assets", "Cards");
        EnsureFolder(Root, "Definitions");
        EnsureFolder(Root, "Decks");
        art = AssetDatabase.LoadAssetAtPath<Texture2D>(ArtPath);
        if (art == null) Debug.LogWarning("[Cards] Art not found: " + ArtPath);

        var V = new System.Func<string, float, float, CardValueKind, CardValue>((k, b, u, kind) => new CardValue(k, b, u, kind));
        const CardValueKind D = CardValueKind.Damage, B = CardValueKind.Block, P = CardValueKind.Plain,
            Pc = CardValueKind.Percent, S = CardValueKind.Seconds;

        // ===================== АТАКА =====================
        var slash = Card("01_Slash", "Cleave", CardType.Attack, 1, -1, CardKeywords.None,
            "Wide swing: {damage} damage to everyone in front of you. Knocks back.", null,
            new[] { V("damage", 9, 13, D) },
            new DamageConeEffect { damageKey = "damage", range = 3f, angle = 110f, knockback = 3f });

        var smolder = Card("02_SmolderingBlade", "Smoldering Blade", CardType.Attack, 1, -1, CardKeywords.None,
            "Next {hits} dagger hits: +{bonus} damage and +1 Ember fragment each.", null,
            new[] { V("hits", 3, 4, P), V("bonus", 5, 7, P) },
            new WeaponChargeEffect { charge = ChargeType.EmpoweredHit, countKey = "hits", valueKey = "bonus" });

        var lunge = Card("03_Lunge", "Lunge", CardType.Attack, 1, 0, CardKeywords.None,
            "Dash {distance} m through enemies: {damage} damage to everyone in the way. Invulnerable while dashing.", null,
            new[] { V("damage", 8, 10, D), V("distance", 5, 5, P) },
            new DashEffect { distanceKey = "distance", damageKey = "damage", duration = 0.18f });

        var wave = Card("04_AshWave", "Ash Wave", CardType.Attack, 2, -1, CardKeywords.None,
            "A wave of ash over {range} m: {damage} damage to everyone in its path, knocks back.", null,
            new[] { V("damage", 14, 20, D), V("range", 14, 14, P) },
            new WaveEffect { damageKey = "damage", rangeKey = "range" });

        var execute = Card("05_Execution", "Execution", CardType.Attack, 2, 1, CardKeywords.None,
            "Your next dagger hit within 6s kills a target at or below {threshold} health and refunds 1 Ember. Otherwise +{bonus} damage.", null,
            new[] { V("threshold", 0.3f, 0.4f, Pc), V("bonus", 10, 10, P) },
            new WeaponChargeEffect { charge = ChargeType.ExecuteHit, countKey = "", count = 1, valueKey = "threshold", duration = 6f });

        var flurry = Card("06_Flurry", "Flurry", CardType.Attack, 1, -1, CardKeywords.None,
            "Dagger attack speed +{bonus} for {duration}.", null,
            new[] { V("bonus", 0.4f, 0.5f, Pc), V("duration", 5, 7, S) },
            new StatBuffEffect { stat = StatType.AttackSpeed, valueKey = "bonus", durationKey = "duration" });

        var brand = Card("07_BrandOfHeresy", "Brand of Heresy", CardType.Attack, 1, -1, CardKeywords.None,
            "Brands the targeted enemy for {duration}: it takes {bonus} more damage. Killing a branded enemy draws a card.", null,
            new[] { V("bonus", 0.4f, 0.6f, Pc), V("duration", 8, 8, S) },
            new MarkTargetEffect { bonusKey = "bonus", durationKey = "duration" });

        var echo = Card("08_HollowEcho", "Hollow Echo", CardType.Attack, 1, -1, CardKeywords.None,
            "{damage} damage in a cone, plus {perJunk} for each Junk card in your discard and exhaust piles.", null,
            new[] { V("damage", 3, 3, D), V("perJunk", 3, 5, P) },
            new DamagePerJunkEffect { baseKey = "damage", perJunkKey = "perJunk" });

        var ashes = Card("09_SacrificialAsh", "Sacrificial Ash", CardType.Attack, 0, -1, CardKeywords.Exhaust,
            "Lose {hpCost} health. Gain {ember} Ember.", null,
            new[] { V("hpCost", 5, 3, P), V("ember", 2, 2, P) },
            new LoseHealthEffect { amountKey = "hpCost" }, new GainEmberEffect { amountKey = "ember" });

        // ===================== ЗАЩИТА =====================
        var faith = Card("10_ShieldOfFaith", "Shield of Faith", CardType.Defense, 1, -1, CardKeywords.None,
            "Gain {block} block for {duration}.", null,
            new[] { V("block", 10, 15, B), V("duration", 6, 6, S) },
            new BlockEffect { blockKey = "block", durationKey = "duration" });

        var parry = Card("11_Parry", "Parry", CardType.Defense, 1, 0, CardKeywords.None,
            "Parry window {window}. A parried blow stuns the enemy for 2s and grants 1 Ember.", null,
            new[] { V("window", 0.45f, 0.6f, S) },
            new ParryEffect { windowKey = "window" });

        var repel = Card("12_Repulsion", "Repulsion", CardType.Defense, 1, -1, CardKeywords.None,
            "Pushes away everyone within {radius} m: {damage} damage and a short stun.", null,
            new[] { V("damage", 3, 6, D), V("radius", 4, 5, P) },
            new DamageAreaEffect { damageKey = "damage", radiusKey = "radius", knockback = 7f, stun = 0.6f });

        var step = Card("13_ShadowStep", "Shadow Step", CardType.Defense, 1, -1, CardKeywords.None,
            "Dodge {distance} m in your movement direction. Invulnerable.",
            "Dodge {distance} m in your movement direction. Invulnerable. Your next dagger hit is a crit (x2).",
            new[] { V("distance", 4, 4, P) },
            new DashEffect { distanceKey = "distance", damageKey = "", duration = 0.15f, extraInvulnerability = 0.25f, useMoveInput = true },
            new WeaponChargeEffect { condition = EffectCondition.OnlyUpgraded, charge = ChargeType.CritHit, countKey = "", count = 1, valueKey = "" });

        var penance = Card("14_Penance", "Penance", CardType.Defense, 2, -1, CardKeywords.Exhaust,
            "Restore {heal} health.", null,
            new[] { V("heal", 8, 12, P) },
            new HealEffect { amountKey = "heal" });

        // ===================== ХЛАМ =====================
        var absorb = Card("15_Absorb", "Absorb", CardType.Junk, 0, -1, CardKeywords.None,
            "Does nothing.",
            "Exhausts a Curse from your hand. If there are none, gain an Ember fragment.",
            new CardValue[0],
            new ExhaustCurseFromHandEffect { condition = EffectCondition.OnlyUpgraded, fallbackFragments = 1f });

        var prayer = Card("16_HollowPrayer", "Hollow Prayer", CardType.Junk, 0, -1, CardKeywords.Ethereal,
            "Does nothing.",
            "Draw {draw} card.",
            new[] { V("draw", 1, 1, P) },
            new DrawCardsEffect { condition = EffectCondition.OnlyUpgraded, countKey = "draw" });

        // ===================== ПРОКЛЯТИЯ =====================
        var tremor = Card("17_Tremor", "Trembling Hands", CardType.Curse, 1, -1, CardKeywords.Exhaust,
            "While in hand: dagger damage {penalty}. Play it to get rid of it.", null,
            new[] { V("penalty", -0.25f, -0.25f, Pc) },
            new WhileInHandStatEffect { stat = StatType.MeleeDamage, valueKey = "penalty" });

        var rot = Card("18_Rot", "Rot", CardType.Curse, 1, -1, CardKeywords.Exhaust,
            "While in hand: Ember from hits {penalty}. Play it to get rid of it.", null,
            new[] { V("penalty", -0.5f, -0.5f, Pc) },
            new WhileInHandStatEffect { stat = StatType.EmberGain, valueKey = "penalty" });

        var shackles = Card("19_Shackles", "Shackles", CardType.Curse, 2, -1, CardKeywords.Sticky | CardKeywords.Exhaust,
            "While in hand: movement speed {penalty}.", null,
            new[] { V("penalty", -0.15f, -0.15f, Pc) },
            new WhileInHandStatEffect { stat = StatType.MoveSpeed, valueKey = "penalty" });

        var debt = Card("20_BloodDebt", "Blood Debt", CardType.Curse, 0, -1, CardKeywords.Exhaust,
            "When you draw this card, lose {hpCost} health.", null,
            new[] { V("hpCost", 3, 3, P) },
            new OnDrawLoseHealthEffect { amountKey = "hpCost" });

        foreach (var c in new[] { tremor, rot, shackles, debt }) { c.canUpgrade = false; c.castStyle = CardCastStyle.Quick; c.releaseDelay = 0.15f; }
        foreach (var c in new[] { absorb, prayer }) c.releaseDelay = 0.18f;
        foreach (var c in new[] { lunge, step, parry }) c.releaseDelay = 0.12f; // реактивные карты — быстрее
        foreach (var c in new[] { tremor, rot, shackles, debt, absorb, prayer, lunge, step, parry }) EditorUtility.SetDirty(c);

        // ===================== КОЛОДЫ =====================
        var all = new[] { slash, smolder, lunge, wave, execute, flurry, brand, echo, ashes, faith,
                          parry, repel, step, penance, absorb, prayer, tremor, rot, shackles, debt };
        var test = Deck(TestDeckPath);
        test.entries.Clear();
        foreach (var c in all) test.entries.Add(new DeckPreset.Entry { card = c, count = 1 });
        EditorUtility.SetDirty(test);

        var starter = Deck(StarterDeckPath);
        starter.entries.Clear();
        void Add(CardDefinition c, int n) => starter.entries.Add(new DeckPreset.Entry { card = c, count = n });
        Add(slash, 2); Add(smolder, 1); Add(lunge, 1); Add(faith, 2); Add(parry, 1);
        Add(repel, 1); Add(absorb, 2); Add(prayer, 1); Add(tremor, 1);
        EditorUtility.SetDirty(starter);

        AssetDatabase.SaveAssets();
        Debug.Log($"[Cards] Done: {all.Length} cards in {DefDir}, decks StarterDeck and TestDeck_AllCards.");
        return test;
    }

    static CardDefinition Card(string file, string name, CardType type, int cost, int upCost, CardKeywords kw,
        string desc, string upDesc, CardValue[] values, params CardEffect[] effects)
    {
        string path = $"{DefDir}/{file}.asset";
        var c = AssetDatabase.LoadAssetAtPath<CardDefinition>(path);
        bool isNew = c == null;
        if (isNew) c = ScriptableObject.CreateInstance<CardDefinition>();
        c.id = file.Substring(3);
        c.displayName = name;
        c.type = type;
        c.keywords = kw;
        c.art = art;
        c.cost = cost;
        c.upgradedCost = upCost;
        c.description = desc;
        c.upgradedDescription = upDesc ?? "";
        c.values = new List<CardValue>(values);
        c.effects = new List<CardEffect>(effects);
        c.canUpgrade = true;
        c.castStyle = CardCastStyle.LeftHandPush;
        c.releaseDelay = 0.28f;
        if (isNew) AssetDatabase.CreateAsset(c, path);
        else EditorUtility.SetDirty(c);
        return c;
    }

    static DeckPreset Deck(string path)
    {
        var d = AssetDatabase.LoadAssetAtPath<DeckPreset>(path);
        if (d != null) return d;
        d = ScriptableObject.CreateInstance<DeckPreset>();
        AssetDatabase.CreateAsset(d, path);
        return d;
    }

    static void EnsureFolder(string parent, string name)
    {
        if (!AssetDatabase.IsValidFolder(parent + "/" + name)) AssetDatabase.CreateFolder(parent, name);
    }
}
