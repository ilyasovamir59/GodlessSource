using UnityEngine;

/// <summary>
/// Вещь в руке жителя (корзинка, хлеб, мешок): висит под кистью и остаётся вертикальной,
/// поворачиваясь вместе с хозяином. При смерти падает на землю.
/// </summary>
public class CarryProp : MonoBehaviour
{
    public Transform hand;
    public Transform owner;
    [Tooltip("Distance from the pivot to the top of the item (the handle)")]
    public float topOffset;
    public float yawOffset;

    bool dropped;

    /// <summary>Создаёт вещь из префаба/модели: без коллайдеров, размер — по наибольшей стороне.</summary>
    public static CarryProp Attach(GameObject prefab, Transform hand, Transform owner, float maxSize)
    {
        if (prefab == null || hand == null) return null;
        var go = Instantiate(prefab);
        go.name = prefab.name + " (carried)";
        foreach (var c in go.GetComponentsInChildren<Collider>()) Destroy(c);
        go.transform.rotation = Quaternion.identity;
        go.transform.position = Vector3.zero;
        var rends = go.GetComponentsInChildren<Renderer>();
        if (rends.Length == 0) { Destroy(go); return null; }
        Bounds b = rends[0].bounds;
        foreach (var r in rends) b.Encapsulate(r.bounds);
        float big = Mathf.Max(b.size.x, b.size.y, b.size.z);
        if (big > 0.0001f) go.transform.localScale *= maxSize / big;
        b = rends[0].bounds;
        foreach (var r in rends) b.Encapsulate(r.bounds);
        foreach (var r in rends) r.shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.On;

        var p = go.AddComponent<CarryProp>();
        p.hand = hand;
        p.owner = owner;
        p.topOffset = b.max.y - go.transform.position.y;
        p.yawOffset = Random.Range(-25f, 25f);
        go.transform.SetParent(owner, true);
        p.LateUpdate();
        return p;
    }

    void LateUpdate()
    {
        if (dropped || hand == null || owner == null) return;
        // Ручка — в кисти, сама вещь висит отвесно
        transform.rotation = Quaternion.Euler(0f, owner.eulerAngles.y + yawOffset, 0f);
        transform.position = hand.position - Vector3.up * (topOffset - 0.04f) + owner.forward * 0.04f;
    }

    public void Drop()
    {
        if (dropped) return;
        dropped = true;
        transform.SetParent(null, true);
        // Падает на землю под собой
        if (Physics.Raycast(transform.position + Vector3.up * 0.5f, Vector3.down, out RaycastHit hit, 4f, ~0, QueryTriggerInteraction.Ignore)
            && hit.collider.GetComponentInParent<Actor>() == null)
            transform.position = hit.point + Vector3.up * (topOffset * 0.1f);
        transform.rotation = Quaternion.Euler(Random.Range(-15f, 15f), Random.Range(0f, 360f), Random.Range(70f, 95f));
        Destroy(gameObject, 30f);
    }
}
