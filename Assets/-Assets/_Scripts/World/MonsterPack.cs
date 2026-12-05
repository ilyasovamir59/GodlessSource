using System.Collections.Generic;
using UnityEngine;

/// <summary>
/// Стая монстров (2–6). Бродит по логову, держится вместе; если один дерётся — остальные
/// бегут на помощь. Иногда выходит в набег — к дороге между поселениями.
/// Создаётся WorldPopulation.
/// </summary>
public class MonsterPack : MonoBehaviour
{
    public Settlement lair;
    public List<SimpleMeleeEnemy> members = new List<SimpleMeleeEnemy>();
    public Vector2 moveInterval = new Vector2(25f, 55f);
    public float spread = 3.5f;
    [Tooltip("Packs do not settle this close to where the player wakes up")]
    public float safeRadius = 35f;

    public bool IsRaiding { get; private set; }
    public int Alive { get { int n = 0; foreach (var m in members) if (m != null && !m.IsDead) n++; return n; } }
    public Vector3 Center { get; private set; }

    float nextMove, raidUntil, nextAssist;

    void Start()
    {
        Center = transform.position;
        nextMove = Time.time + Random.Range(moveInterval.x, moveInterval.y) * 0.5f;
        ApplyHome();
    }

    void Update()
    {
        members.RemoveAll(m => m == null);
        if (members.Count == 0) { Destroy(gameObject); return; }

        // Помощь своим: кто-то в бою — свободные подтягиваются
        if (Time.time >= nextAssist)
        {
            nextAssist = Time.time + 0.5f;
            foreach (var m in members)
            {
                if (m.IsDead || !m.InCombat || m.Target == null) continue;
                foreach (var o in members)
                    if (o != m && !o.IsDead && !o.InCombat && (o.transform.position - m.transform.position).sqrMagnitude < 30f * 30f)
                        o.Assist(m.Target);
            }
        }

        if (IsRaiding && Time.time >= raidUntil) { IsRaiding = false; nextMove = 0f; }
        if (Time.time < nextMove) return;
        nextMove = Time.time + Random.Range(moveInterval.x, moveInterval.y);
        if (IsRaiding) return;
        // Точка в логове, но не у места пробуждения игрока
        for (int i = 0; lair != null && i < 8; i++)
        {
            if (!lair.RandomPoint(out Vector3 p, 0.85f)) continue;
            if (WorldPopulation.HasSafePoint && (p - WorldPopulation.SafePoint).sqrMagnitude < safeRadius * safeRadius) continue;
            Center = p; ApplyHome();
            break;
        }
    }

    /// <summary>Набег: стая идёт к точке и бродит там duration секунд, потом возвращается в логово.</summary>
    public void Raid(Vector3 point, float duration)
    {
        IsRaiding = true;
        raidUntil = Time.time + duration;
        Center = point;
        ApplyHome();
    }

    void ApplyHome()
    {
        transform.position = Center;
        for (int i = 0; i < members.Count; i++)
        {
            var m = members[i];
            if (m == null) continue;
            float a = i * Mathf.PI * 2f / Mathf.Max(1, members.Count);
            Vector3 off = new Vector3(Mathf.Cos(a), 0f, Mathf.Sin(a)) * spread * Random.Range(0.4f, 1f);
            m.SetHome(Center + off, spread);
        }
    }
}
