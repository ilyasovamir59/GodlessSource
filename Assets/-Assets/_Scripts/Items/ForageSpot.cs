using System.Collections.Generic;
using UnityEngine;

/// <summary>
/// Место сбора на дереве или кусте: плоды не показаны моделью — при взгляде на растение
/// просто появляется подсказка «(E) Pick Wild Apples». После сбора отрастает через regrowTime.
/// Коллайдер не нужен: PlayerCombat ищет точку по направлению взгляда (FindFocused).
/// Расставляются редко — Tools ▸ World ▸ Setup Foraging.
/// </summary>
public class ForageSpot : Interactable
{
    public ItemDefinition item;
    public Vector2Int amount = new Vector2Int(1, 3);
    [Tooltip("Seconds until it grows back")]
    public float regrowTime = 420f;
    [Tooltip("Height of the part you look at (fruit in the crown, herb at the roots), m above the pivot")]
    public float lookHeight = 1.4f;
    [Tooltip("How far from the axis the plant counts as looked at, m")]
    public float radius = 0.9f;

    public static readonly List<ForageSpot> All = new List<ForageSpot>();

    float readyAt;
    public bool Ready => Time.time >= readyAt;

    public override string Prompt => item != null && Ready ? $"(E) Pick {item.displayName}" : "";

    void Reset() => maxDistance = 3f;
    void OnEnable() => All.Add(this);
    void OnDisable() => All.Remove(this);

    Vector3 LookPoint => transform.position + Vector3.up * lookHeight;

    public override void Interact(PlayerCombat player)
    {
        if (!Ready || item == null || player == null || player.Inventory == null) return;
        int n = Random.Range(amount.x, amount.y + 1);
        int added = player.Inventory.Add(item, n);
        if (added <= 0) { TownLaw.Notice("The bag is full"); return; }
        readyAt = Time.time + regrowTime * Random.Range(0.85f, 1.2f);
        if (Sfx.Has(SoundKeys.BranchSnap)) Sfx.Play(SoundKeys.BranchSnap, LookPoint, 0.35f, 1.3f, 1f, 12f);
        OnPicked?.Invoke(player);
    }

    /// <summary>Сорвали плоды (кто сорвал).</summary>
    public event System.Action<PlayerCombat> OnPicked;

    static readonly RaycastHit[] occluders = new RaycastHit[8];

    /// <summary>Растение под взглядом: ближайшая точка к лучу в пределах radius и maxDistance, не за стеной.</summary>
    public static ForageSpot FindFocused(Transform view, float blockedAt = float.MaxValue)
    {
        ForageSpot best = null; float bestScore = float.MaxValue;
        Vector3 o = view.position, f = view.forward;
        for (int i = 0; i < All.Count; i++)
        {
            var s = All[i];
            if (s == null || !s.CanInteract) continue;
            // Вертикальный отрезок: от земли до уровня плодов — смотреть можно и на ствол, и на крону
            Vector3 a = s.transform.position + Vector3.up * 0.2f, b = s.LookPoint + Vector3.up * 0.6f;
            Vector3 p = ClosestOnSegmentToRay(a, b, o, f);
            Vector3 to = p - o;
            float along = Vector3.Dot(to, f);
            if (along <= 0.2f || along > s.maxDistance + s.radius) continue;
            float off = (to - f * along).magnitude;
            if (off > s.radius) continue;
            if (along - s.radius > blockedAt) continue; // перед растением стена или дом
            float score = off + along * 0.1f;
            if (score < bestScore) { bestScore = score; best = s; }
        }
        return best;
    }

    static Vector3 ClosestOnSegmentToRay(Vector3 a, Vector3 b, Vector3 o, Vector3 f)
    {
        Vector3 u = b - a;
        Vector3 w = a - o;
        float uu = Vector3.Dot(u, u), uf = Vector3.Dot(u, f), wu = Vector3.Dot(w, u), wf = Vector3.Dot(w, f);
        float denom = uu - uf * uf;
        float t = denom > 1e-5f ? (uf * wf - wu) / denom : 0f;
        return a + u * Mathf.Clamp01(t);
    }

    void OnDrawGizmosSelected()
    {
        Gizmos.color = new Color(0.6f, 1f, 0.4f, 0.8f);
        Gizmos.DrawLine(transform.position, LookPoint + Vector3.up * 0.6f);
        Gizmos.DrawWireSphere(LookPoint, radius);
    }
}
