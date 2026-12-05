using UnityEngine;

/// <summary>
/// Рост Огонька (Акт I): в начале у героя всего 3 огонька. Предел растёт на 1 за убитых чудовищ,
/// но медленно — каждый следующий огонёк требует больше убийств. До 10.
/// </summary>
public class EmberGrowth : MonoBehaviour
{
    public int startMax = 3;
    [Tooltip("Total kills needed for each next Ember (4th, 5th, ...)")]
    public int[] killsForNext = { 12, 26, 44, 66, 92, 122, 156 };

    public int Kills { get; private set; }

    PlayerCombat player;
    EmberResource ember;

    void Awake()
    {
        player = GetComponent<PlayerCombat>();
        ember = GetComponent<EmberResource>();
        if (player == null || ember == null) { enabled = false; return; }
        ember.maxEmber = startMax;
        ember.startEmber = Mathf.Min(ember.startEmber, startMax);
    }

    void OnEnable() { if (player != null) player.OnKill += OnKill; }
    void OnDisable() { if (player != null) player.OnKill -= OnKill; }

    void OnKill(Health target)
    {
        Kills++;
        int index = ember.maxEmber - startMax;
        if (index < 0 || index >= killsForNext.Length || ember.maxEmber >= 10) return;
        if (Kills < killsForNext[index]) return;
        ember.SetMax(ember.maxEmber + 1);
        ember.Gain(1);
        TownLaw.Notice($"Your Ember grows stronger: {ember.maxEmber} flames");
    }
}
