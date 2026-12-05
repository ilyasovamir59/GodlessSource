using System.Collections.Generic;
using UnityEngine;

/// <summary>Поиск целей в 3D: конус, сфера, капсула (путь рывка), ближайшая в поле зрения.</summary>
public static class TargetQuery
{
    static readonly Collider[] buffer = new Collider[64];
    static readonly HashSet<Health> unique = new HashSet<Health>();

    /// <summary>Все живые Health команды team в радиусе.</summary>
    public static List<Health> Sphere(Vector3 center, float radius, Team team, List<Health> into = null)
    {
        into ??= new List<Health>();
        unique.Clear();
        int n = Physics.OverlapSphereNonAlloc(center, radius, buffer, ~0, QueryTriggerInteraction.Collide);
        for (int i = 0; i < n; i++)
        {
            var h = buffer[i].GetComponentInParent<Health>();
            if (h != null && !h.IsDead && h.team == team && unique.Add(h)) into.Add(h);
        }
        return into;
    }

    /// <summary>Цели в конусе: угол — полный (например 110°), проверка по центру цели.</summary>
    public static List<Health> Cone(Vector3 origin, Vector3 forward, float range, float angle, Team team)
    {
        var list = Sphere(origin, range, team);
        forward.y = 0f;
        if (forward.sqrMagnitude < 0.001f) return list;
        forward.Normalize();
        float half = angle * 0.5f;
        list.RemoveAll(h =>
        {
            Vector3 to = Center(h) - origin;
            to.y = 0f;
            if (to.sqrMagnitude < 0.36f) return false; // вплотную — всегда попадаем
            return Vector3.Angle(forward, to) > half;
        });
        return list;
    }

    /// <summary>Цели вдоль отрезка (путь рывка/волны).</summary>
    public static List<Health> Capsule(Vector3 from, Vector3 to, float radius, Team team)
    {
        var into = new List<Health>();
        unique.Clear();
        int n = Physics.OverlapCapsuleNonAlloc(from, to, radius, buffer, ~0, QueryTriggerInteraction.Collide);
        for (int i = 0; i < n; i++)
        {
            var h = buffer[i].GetComponentInParent<Health>();
            if (h != null && !h.IsDead && h.team == team && unique.Add(h)) into.Add(h);
        }
        return into;
    }

    /// <summary>Ближайшая к прицелу цель в конусе обзора (для меток и наведения).</summary>
    public static Health BestInView(Transform view, float range, float maxAngle, Team team)
    {
        Health best = null;
        float bestScore = float.MaxValue;
        foreach (var h in Sphere(view.position, range, team))
        {
            Vector3 to = Center(h) - view.position;
            float ang = Vector3.Angle(view.forward, to);
            if (ang > maxAngle) continue;
            float score = ang * 2f + to.magnitude; // приоритет — ближе к прицелу
            if (score < bestScore) { bestScore = score; best = h; }
        }
        return best;
    }

    public static Vector3 Center(Health h)
    {
        var col = h.GetComponentInChildren<Collider>();
        return col != null ? col.bounds.center : h.transform.position + Vector3.up;
    }
}
