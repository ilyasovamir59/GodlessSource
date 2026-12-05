using UnityEngine;

/// <summary>
/// Рыцарь-патрульный: обходит своё поселение (переносит «дом» SimpleMeleeEnemy по точкам),
/// иногда уходит в дальний дозор — по дороге к другому поселению и обратно.
/// В бой вступает сам (SimpleMeleeEnemy, faction = Guard).
/// </summary>
[RequireComponent(typeof(SimpleMeleeEnemy))]
public class GuardPatrol : MonoBehaviour
{
    public Settlement home;
    public Vector2 pointInterval = new Vector2(15f, 35f);
    [Range(0f, 1f)] public float roadPatrolChance = 0.15f;

    SimpleMeleeEnemy knight;
    float nextPoint;
    bool onRoad;
    Vector3 roadPoint;

    void Awake() => knight = GetComponent<SimpleMeleeEnemy>();

    void Start()
    {
        if (home == null) home = Settlement.NearestHome(transform.position);
        nextPoint = Time.time + Random.Range(2f, pointInterval.y);
    }

    void Update()
    {
        if (knight.IsDead || knight.InCombat || Time.time < nextPoint) return;
        nextPoint = Time.time + Random.Range(pointInterval.x, pointInterval.y);
        if (home == null) return;

        // Дальний дозор: идёт до середины дороги к соседнему поселению, потом обратно
        if (!onRoad && Random.value < roadPatrolChance)
        {
            var other = RandomOtherHome();
            if (other != null)
            {
                Vector3 mid = Vector3.Lerp(home.Center, other.Center, Random.Range(0.3f, 0.6f));
                if (Settlement.GroundAt(mid, out roadPoint))
                {
                    onRoad = true;
                    knight.SetHome(roadPoint, 6f);
                    nextPoint = Time.time + Flat(roadPoint - transform.position).magnitude / Mathf.Max(0.5f, knight.walkSpeed) + 20f;
                    return;
                }
            }
        }
        onRoad = false;
        if (home.RandomPoint(out Vector3 p, 0.75f)) knight.SetHome(p, 4f);
    }

    Settlement RandomOtherHome()
    {
        Settlement pick = null; int n = 0;
        foreach (var s in Settlement.All)
            if (s.IsHome && s != home && Random.Range(0, ++n) == 0) pick = s;
        return pick;
    }

    static Vector3 Flat(Vector3 v) { v.y = 0f; return v; }
}
