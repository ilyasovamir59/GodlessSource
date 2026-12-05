using System.Collections;
using System.Collections.Generic;
using UnityEngine;

/// <summary>
/// Что лежит в сундуке. Когда крышка открылась (Chest.OnOpened) — из сундука вылетают монеты и предметы
/// (короткая дуга вверх и к герою, блеск), затем всё уходит в сумку, внизу — уведомление «+N coins», «+ Tomahawk».
/// Оружие (weaponPrefab) кладётся в сумку — надеть его можно в инвентаре (I).
/// Ставится Tools ▸ World ▸ Apply New Content на каждый сундук; случайная часть — по seed, одинаковая от запуска к запуску.
/// </summary>
[RequireComponent(typeof(Chest))]
public class ChestLoot : MonoBehaviour
{
    [System.Serializable]
    public class Entry
    {
        public ItemDefinition item;
        public int count = 1;
        [Range(0f, 1f)] public float chance = 1f;
    }

    public Vector2Int coins = new Vector2Int(3, 12);
    public Entry[] items = new Entry[0];
    [Tooltip("Pick one random entry among those with chance < 1 (the rest are always given)")]
    public bool onlyOneRandom = true;
    public int seed;

    Chest chest;
    bool given;

    void Awake()
    {
        chest = GetComponent<Chest>();
        chest.OnOpened += OnOpened;
    }

    void OnDestroy() { if (chest != null) chest.OnOpened -= OnOpened; }

    void OnOpened(Chest c, PlayerCombat player)
    {
        if (given) return;
        given = true;
        if (player == null) player = FindFirstObjectByType<PlayerCombat>();
        if (player == null || player.Inventory == null) return;

        var rng = new System.Random(seed != 0 ? seed : Mathf.RoundToInt(transform.position.x * 31f + transform.position.z * 17f));
        int n = coins.y > 0 ? rng.Next(coins.x, coins.y + 1) : 0;
        var picks = new List<Entry>();
        var random = new List<Entry>();
        foreach (var e in items)
        {
            if (e == null || e.item == null) continue;
            if (e.chance >= 1f) picks.Add(e);
            else if (onlyOneRandom) random.Add(e);
            else if (rng.NextDouble() < e.chance) picks.Add(e);
        }
        if (random.Count > 0)
        {
            var e = random[rng.Next(random.Count)];
            if (rng.NextDouble() < Mathf.Max(e.chance, 0.5f)) picks.Add(e);
        }
        StartCoroutine(Give(player, n, picks));
    }

    IEnumerator Give(PlayerCombat player, int n, List<Entry> picks)
    {
        Vector3 from = chest.lid != null ? chest.lid.position : transform.position + Vector3.up * 0.5f;
        // Видимые монетки: вылетают дугой к герою
        int shown = Mathf.Min(n, 10);
        for (int i = 0; i < shown; i++) { StartCoroutine(Fly(from, player, new Color(1f, 0.78f, 0.25f), 0.06f, i * 0.05f)); }
        foreach (var e in picks) StartCoroutine(Fly(from, player, e.item.color, 0.14f, 0.1f));
        yield return new WaitForSeconds(0.75f);
        var inv = player.Inventory;
        if (n > 0) { inv.AddCoins(n); TownLaw.Notice($"+{n} coins"); }
        foreach (var e in picks)
        {
            int got = inv.Add(e.item, Mathf.Max(1, e.count), false);
            if (got > 0) TownLaw.Notice(e.item.IsWeapon ? $"+ {e.item.displayName} - equip it in the bag (I)" : $"+ {e.item.displayName}" + (got > 1 ? $" x{got}" : ""));
            else TownLaw.Notice("The bag is full");
        }
        if (n == 0 && picks.Count == 0) TownLaw.Notice("The chest is empty.");
    }

    /// <summary>Блестящий кусочек: подлетает из сундука и летит к груди героя.</summary>
    IEnumerator Fly(Vector3 from, PlayerCombat player, Color color, float size, float delay)
    {
        if (delay > 0f) yield return new WaitForSeconds(delay);
        var go = GameObject.CreatePrimitive(PrimitiveType.Cylinder);
        go.name = "Loot";
        Destroy(go.GetComponent<Collider>());
        go.transform.localScale = new Vector3(size, size * 0.15f, size);
        var r = go.GetComponent<Renderer>();
        var shader = Shader.Find("Universal Render Pipeline/Unlit");
        if (shader != null) { r.material = new Material(shader); r.material.SetColor("_BaseColor", color * 1.4f); }
        r.shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.Off;
        Vector3 side = Random.insideUnitSphere * 0.5f; side.y = 0f;
        Vector3 peak = from + Vector3.up * Random.Range(0.6f, 1f) + side;
        Quaternion spin = Random.rotation;
        for (float t = 0f; t < 1f && player != null; t += Time.deltaTime / 0.6f)
        {
            Vector3 to = player.transform.position + Vector3.up * 1.2f;
            Vector3 a = Vector3.Lerp(from, peak, t), b = Vector3.Lerp(peak, to, t);
            go.transform.position = Vector3.Lerp(a, b, t);
            go.transform.rotation = spin * Quaternion.Euler(t * 720f, t * 360f, 0f);
            go.transform.localScale = new Vector3(size, size * 0.15f, size) * (1f - t * 0.6f);
            yield return null;
        }
        Destroy(go);
    }
}
