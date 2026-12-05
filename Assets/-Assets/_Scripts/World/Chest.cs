using UnityEngine;
using UnityEngine.Events;

/// <summary>
/// Сундук: E — открыть (крышка поднимается на петлях, пивот крышки — у задней кромки).
/// Открывается один раз. onOpened — точка расширения (добыча, карты, события) на будущее.
/// </summary>
public class Chest : Interactable
{
    public Transform lid;
    public float openAngle = 105f;
    public float openTime = 0.9f;
    public AudioClip openSound;
    [Range(0f, 1f)] public float volume = 0.7f;
    public float soundPitch = 1.25f;
    [Tooltip("Called when the lid has opened")]
    public UnityEvent onOpened;

    public bool IsOpen { get; private set; }
    public event System.Action<Chest, PlayerCombat> OnOpened;

    Quaternion lidClosed;
    Vector3 axis;
    float t = 1f;
    AudioSource audioSrc;
    PlayerCombat opener;

    public override string Prompt => IsOpen ? "" : "(E) Open the chest";

    void Awake()
    {
        if (lid == null) { enabled = false; return; }
        lidClosed = lid.rotation;
        var r = lid.GetComponent<Renderer>();
        Vector3 center = r != null ? r.bounds.center : lid.position;
        Vector3 toCenter = Vector3.ProjectOnPlane(center - lid.position, Vector3.up);
        if (toCenter.sqrMagnitude < 1e-6f) toCenter = transform.forward;
        // Ось петли — горизонталь поперёк крышки; знак выбираем так, чтобы передний край шёл вверх
        axis = Vector3.Cross(Vector3.up, toCenter).normalized;
        Vector3 tip = Quaternion.AngleAxis(30f, axis) * (center - lid.position);
        if (tip.y < (center - lid.position).y) axis = -axis;
        audioSrc = CreateAudio(center);
    }

    public override void Interact(PlayerCombat player)
    {
        if (IsOpen) return;
        IsOpen = true;
        opener = player;
        t = 0f;
        // Щелчок замка, затем скрип крышки (библиотека); иначе — свой клип
        if (Sfx.Has(SoundKeys.ChestOpen))
        {
            Sfx.Play(SoundKeys.ChestUnlock, audioSrc.transform.position, volume, 1f, 1.5f, 15f);
            Sfx.PlayDelayed(SoundKeys.ChestOpen, audioSrc.transform.position, 0.3f, volume);
            t = -0.3f / Mathf.Max(0.05f, openTime); // крышка поднимается после щелчка
        }
        else if (openSound != null) { audioSrc.pitch = soundPitch; audioSrc.PlayOneShot(openSound, volume); }
    }

    void Update()
    {
        if (t >= 1f) return;
        t = Mathf.Min(1f, t + Time.deltaTime / Mathf.Max(0.05f, openTime));
        // Сначала рывок (защёлка), затем плавный подъём
        float e = Ease(Mathf.Clamp01(t));
        lid.rotation = Quaternion.AngleAxis(openAngle * e, axis) * lidClosed;
        if (t >= 1f)
        {
            onOpened?.Invoke();
            OnOpened?.Invoke(this, opener);
        }
    }
}
