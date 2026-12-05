using UnityEngine;

/// <summary>
/// Предмет, лежащий в мире (фонарь в доме...). E — взять в инвентарь; предмет исчезает из мира.
/// Нужен коллайдер (луч из камеры) — без него добавляется BoxCollider по модели.
/// </summary>
public class ItemPickup : Interactable
{
    public ItemDefinition item;
    public int count = 1;

    public override string Prompt => item != null ? "(E) Take the " + item.displayName.ToLowerInvariant() : "";

    void Awake()
    {
        if (GetComponentInChildren<Collider>() == null)
        {
            var box = gameObject.AddComponent<BoxCollider>();
            var r = GetComponentInChildren<Renderer>();
            if (r != null)
            {
                box.center = transform.InverseTransformPoint(r.bounds.center);
                Vector3 s = transform.lossyScale;
                box.size = new Vector3(r.bounds.size.x / Mathf.Max(1e-4f, Mathf.Abs(s.x)), r.bounds.size.y / Mathf.Max(1e-4f, Mathf.Abs(s.y)), r.bounds.size.z / Mathf.Max(1e-4f, Mathf.Abs(s.z)));
            }
        }
    }

    public override void Interact(PlayerCombat player)
    {
        if (item == null || player == null || player.Inventory == null) return;
        int added = player.Inventory.Add(item, count);
        if (added <= 0) { TownLaw.Notice("The bag is full"); return; }
        if (Sfx.Has(SoundKeys.ChestOpen)) Sfx.Play(SoundKeys.ChestOpen, transform.position, 0.5f, 1.2f, 1f, 10f);
        count -= added;
        if (count <= 0) Destroy(gameObject);
    }
}
