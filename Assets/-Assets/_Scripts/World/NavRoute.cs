using UnityEngine;
using UnityEngine.AI;

/// <summary>
/// Маршрут по NavMesh для NPC, которые двигаются CharacterController'ом (жители, рыцари, монстры).
/// Отдаёт направление к следующему повороту пути: так NPC обходят дома и стены и проходят в города через ворота.
/// Если NavMesh нет (не запечён) или путь не найден — направление прямо на цель, как раньше.
/// NavMesh запекается в Tools ▸ World ▸ Setup Living World.
/// </summary>
public class NavRoute
{
    const float RepathInterval = 2.5f;   // c — путь пересчитывается, даже если цель стоит
    const float MinRepath = 0.35f;       // c — не чаще, даже если цель бегает
    const float GoalMoved = 1.5f;        // м — цель сместилась, пора пересчитать
    const float CornerReached = 0.7f;    // м — поворот пройден
    const float Direct = 2.2f;           // м — у самой цели идём напрямую (двери, прилавки, вход в дом)

    NavMeshPath path;   // создаётся при первом расчёте: в конструкторе MonoBehaviour Unity его создавать не даёт
    readonly Vector3[] corners = new Vector3[48];
    int count, index;
    Vector3 goal;
    float nextRepath, lastRepath = -10f;
    bool hasPath;

    static float nextAvailabilityCheck = -1f;
    static bool navAvailable;

    /// <summary>Есть ли в сцене NavMesh. Проверка тяжёлая, поэтому кэшируется на 5 секунд.</summary>
    public static bool Available
    {
        get
        {
            if (Time.unscaledTime >= nextAvailabilityCheck)
            {
                nextAvailabilityCheck = Time.unscaledTime + 5f;
                var t = NavMesh.CalculateTriangulation();
                navAvailable = t.vertices != null && t.vertices.Length > 0;
            }
            return navAvailable;
        }
    }

    /// <summary>Сбросить путь (новая цель, телепорт, смена состояния).</summary>
    public void Clear() { hasPath = false; count = 0; index = 0; nextRepath = 0f; }

    /// <summary>Горизонтальное направление движения от from к to (нормализованное) с учётом пути.</summary>
    public Vector3 Direction(Vector3 from, Vector3 to)
    {
        Vector3 straight = Flat(to - from);
        if (straight.magnitude <= Direct || !Available) return Norm(straight);

        bool goalMoved = Flat(to - goal).magnitude > GoalMoved;
        if (Time.time >= nextRepath || goalMoved && Time.time - lastRepath >= MinRepath)
            Repath(from, to);
        if (!hasPath) return Norm(straight);

        // Пропускаем пройденные повороты
        while (index < count - 1 && Flat(corners[index] - from).magnitude < CornerReached) index++;
        Vector3 d = Flat(corners[index] - from);
        if (index == count - 1 && d.magnitude < CornerReached) return Norm(straight); // путь кончился (частичный) — дальше напрямую
        return Norm(d);
    }

    /// <summary>Сколько осталось идти по пути (для таймаутов); без пути — по прямой.</summary>
    public float RemainingDistance(Vector3 from, Vector3 to)
    {
        if (!hasPath) return Flat(to - from).magnitude;
        float sum = Flat(corners[index] - from).magnitude;
        for (int i = index; i < count - 1; i++) sum += Flat(corners[i + 1] - corners[i]).magnitude;
        return sum;
    }

    void Repath(Vector3 from, Vector3 to)
    {
        goal = to;
        lastRepath = Time.time;
        nextRepath = Time.time + RepathInterval * Random.Range(0.85f, 1.15f);
        hasPath = false;
        if (!NavMesh.SamplePosition(from, out NavMeshHit a, 3f, NavMesh.AllAreas)) return;
        if (!NavMesh.SamplePosition(to, out NavMeshHit b, 5f, NavMesh.AllAreas)) return;
        if (path == null) path = new NavMeshPath();
        if (!NavMesh.CalculatePath(a.position, b.position, NavMesh.AllAreas, path) || path.status == NavMeshPathStatus.PathInvalid) return;
        count = path.GetCornersNonAlloc(corners);
        if (count < 2) return;
        index = 1;
        hasPath = true;
    }

    static Vector3 Flat(Vector3 v) { v.y = 0f; return v; }
    static Vector3 Norm(Vector3 v) => v.sqrMagnitude > 0.0001f ? v.normalized : Vector3.zero;
}
