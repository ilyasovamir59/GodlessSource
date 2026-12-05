using UnityEngine;

/// <summary>
/// Начало обучения: герой обыскивает тела вокруг себя. Находки идут по порядку обыска —
/// неважно, какое тело он выберет первым: в одних еда и монеты, в других пусто,
/// а в последнем (bodies.Length-м) — кинжал (уходит в сумку, надеть его надо в инвентаре). До этого кинжала в мире нет (прячется на старте).
/// Каждый обыск засчитывает цель quest/objective.
/// </summary>
public class BattlefieldLoot : MonoBehaviour
{
    [System.Serializable]
    public class Find
    {
        public ItemDefinition item;
        public int count = 1;
        public int coins;
        [Tooltip("Short line shown when nothing useful is found")]
        public string line = "";
    }

    public LootBody[] bodies = new LootBody[0];
    [Tooltip("What the 1st, 2nd, 3rd... searched body holds. The last body always holds the dagger.")]
    public Find[] finds = new Find[0];
    [Tooltip("The dagger lying on the field: hidden until the last body is searched")]
    public WeaponPickup dagger;
    public string quest = "awakening", objective = "search";

    [Tooltip("Seconds without a search before a hint says where the next body lies")]
    public float hintDelay = 18f;

    public int SearchedCount { get; private set; }
    float lastSearch = -1f;
    Transform view;
    PlayerCombat pc;
    public bool DaggerFound { get; private set; }

    void Awake()
    {
        foreach (var b in bodies) if (b != null) b.group = this;
        if (dagger != null && bodies.Length > 0) dagger.gameObject.SetActive(false);
    }

    public void OnSearched(LootBody body, PlayerCombat player)
    {
        int index = SearchedCount++;
        lastSearch = Time.time;
        QuestManager.Instance?.Progress(quest, objective);

        if (SearchedCount >= bodies.Length && !DaggerFound)
        {
            GiveDagger(player);
            return;
        }
        var f = index < finds.Length ? finds[index] : null;
        bool any = false;
        if (f != null && f.item != null && player.Inventory != null && player.Inventory.Add(f.item, Mathf.Max(1, f.count)) > 0) any = true;
        if (f != null && f.coins > 0 && player.Inventory != null) { player.Inventory.AddCoins(f.coins); TownLaw.Notice($"+{f.coins} coins"); any = true; }
        if (!any) TownLaw.Notice(f != null && !string.IsNullOrEmpty(f.line) ? f.line : "Nothing of use.");
    }

    void Update()
    {
        if (DaggerFound || bodies.Length == 0) return;
        // Отсчёт идёт только в игре: пока открыто окно обучения или пробуждение — ждём
        if (pc == null) pc = FindFirstObjectByType<PlayerCombat>();
        if (lastSearch < 0f || TutorialUI.Showing || Time.timeScale <= 0f
            || (pc != null && pc.Controller != null && pc.Controller.InCutscene)) { lastSearch = Time.time; return; }
        if (Time.time - lastSearch < hintDelay) return;
        lastSearch = Time.time;
        if (view == null) { var cam = Camera.main; if (cam != null) view = cam.transform; }
        if (view == null) return;
        LootBody best = null; float bd = float.MaxValue;
        foreach (var b in bodies)
        {
            if (b == null || b.Searched) continue;
            float d = (b.Center - view.position).sqrMagnitude;
            if (d < bd) { bd = d; best = b; }
        }
        if (best == null) return;
        Vector3 to = best.Center - view.position; to.y = 0f;
        Vector3 f = view.forward; f.y = 0f;
        float ang = Vector3.SignedAngle(f, to, Vector3.up);
        string where = Mathf.Abs(ang) < 40f ? "ahead of you" : Mathf.Abs(ang) > 135f ? "behind you"
                     : ang > 0f ? "to your right" : "to your left";
        TownLaw.Notice($"A faint glow {where}: someone left unsearched.");
    }

    /// <summary>Кинжал уходит в сумку — надеть его герой должен сам, в инвентаре (I).</summary>
    void GiveDagger(PlayerCombat player)
    {
        DaggerFound = true;
        if (dagger == null) return;
        var weapon = dagger.GetComponent<MeleeWeapon>();
        var item = dagger.item;
        if (weapon == null || item == null || player.Inventory == null)
        {
            // Запасной путь: сразу в руку
            dagger.gameObject.SetActive(true);
            if (dagger.Weapon != null) player.Equip(dagger.Weapon);
            return;
        }
        PlayerCombat.ReadyWeapons[item] = weapon;
        player.Inventory.Add(item, 1, false);
        TownLaw.Notice("A dagger, still sharp under the rust.");
    }
}
