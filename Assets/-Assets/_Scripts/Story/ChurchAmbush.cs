using System.Collections.Generic;
using UnityEngine;

/// <summary>
/// Акт II, финал: герой пришёл к церкви на холме за уведёнными из деревни — паства Аббата выходит ему навстречу.
/// Fire() (из StoryTrigger): ворота открываются, из глубины церкви по одному выходят культисты — первым главный в чёрном
/// (выше и крепче остальных), за ним двое; бродившие поблизости тоже ополчаются. Каждая смерть засчитывает цель.
/// Бой облегчён: остальные бьют слабее и реже, магия меньше оглушает (Cultist.Soften).
/// </summary>
public class ChurchAmbush : MonoBehaviour
{
    public WorldPopulation population;
    public string quest = "the_abbots_flock";
    public string objective = "faithful";
    public int required = 3;
    [Tooltip("Who comes out of the church: the leader and the rest")]
    public int fromChurch = 3;
    [Tooltip("Wanderers this close to the church join the fight")]
    public float radius = 25f;
    [Header("Easier fight")]
    [Range(0.3f, 1f)] public float damageMul = 0.65f;
    [Range(0.2f, 1f)] public float stunMul = 0.55f;
    public float cooldownAdd = 0.8f;
    [TextArea] public string line = "There he is! The walker from the ford! For the Abbot!";

    readonly List<Cultist> tracked = new List<Cultist>();
    bool active, finished;
    int counted;
    float next;

    public void Fire()
    {
        if (active) return;
        active = true;
        Vector3 c = population != null && population.church != null ? population.church.position : transform.position;
        foreach (var cu in Cultist.All)
            if (cu != null && !cu.IsDead && (cu.transform.position - c).sqrMagnitude < radius * radius) Track(cu);
        if (population != null) population.SummonFromChurch(fromChurch, true, Track);
        StoryUI.Instance?.ShowSubtitle("Cultist", line, 3.5f);
        Debug.Log($"[Story] Church ambush: {tracked.Count} faithful nearby, {fromChurch} come out of the church.");
    }

    void Track(Cultist cu)
    {
        if (cu == null || tracked.Contains(cu)) return;
        tracked.Add(cu);
        if (!cu.IsHostile) cu.BecomeHostile(Cultist.Response.Random);
        if (!cu.IsLeader) cu.Soften(damageMul, stunMul, cooldownAdd);
    }

    void Update()
    {
        if (!active || finished || Time.time < next) return;
        next = Time.time + 0.3f;
        int dead = 0;
        foreach (var cu in tracked) if (cu == null || cu.IsDead || !cu.gameObject.activeInHierarchy) dead++;
        var qm = QuestManager.Instance;
        if (qm == null) return;
        while (counted < dead && counted < required)
        {
            counted++;
            qm.Progress(quest, objective);
            Debug.Log($"[Story] Church ambush: {counted} of {required} faithful fallen ({tracked.Count - dead} still standing).");
        }
        // Все вышедшие мертвы, а нужно больше — всё равно засчитать (когда все уже вышли из церкви)
        if (tracked.Count >= fromChurch && dead >= tracked.Count && counted < required)
        {
            qm.CompleteObjective(quest, objective);
            counted = required;
        }
        if (counted >= required) finished = true;
    }
}
