using UnityEngine;

/// <summary>
/// Оружие, лежащее в мире (просто лежит на земле, без свечения). Подбирается клавишей E,
/// если игрок рядом и смотрит на него. Подсказку показывает CombatHUD (через PlayerCombat.CurrentPrompt).
/// </summary>
[RequireComponent(typeof(MeleeWeapon))]
public class WeaponPickup : MonoBehaviour
{
    // Не сериализуется: старые сцены хранили русскую подсказку
    [System.NonSerialized] public string prompt = "(E) Take the dagger";
    public float pickupDistance = 2.8f;
    [Tooltip("Max angle between the view and the item")]
    public float maxLookAngle = 30f;

    [Tooltip("Inventory item for this weapon (weapon slot)")]
    public ItemDefinition item;

    public MeleeWeapon Weapon { get; private set; }

    void Awake()
    {
        Weapon = GetComponent<MeleeWeapon>();
        // Старые версии вешали на кинжал свечение — убираем, если осталось в сцене
        var oldGlow = transform.Find("PickupGlow");
        if (oldGlow != null) Destroy(oldGlow.gameObject);
    }

    public bool CanBePickedBy(Transform view)
    {
        if (!enabled || view == null) return false;
        Vector3 center = GetCenter();
        Vector3 to = center - view.position;
        if (to.magnitude > pickupDistance) return false;
        return Vector3.Angle(view.forward, to) <= maxLookAngle;
    }

    public Vector3 GetCenter()
    {
        var r = GetComponentInChildren<Renderer>();
        return r != null ? r.bounds.center : transform.position;
    }
}
