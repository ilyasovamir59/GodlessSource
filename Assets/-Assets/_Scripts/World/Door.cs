using System.Collections.Generic;
using UnityEngine;

/// <summary>
/// Дверь на петлях: E — открыть/закрыть. Поворачивается вокруг вертикали через пивот объекта
/// (у моделей домов пивот двери стоит на петле). Открывается всегда от того, кто открывает.
/// Жители и рыцари открывают двери сами, подойдя вплотную, и закрывают за собой; монстры — не умеют.
/// </summary>
public class Door : Interactable
{
    public float openAngle = 100f;
    public float openTime = 0.7f;
    public AudioClip openSound, closeSound;
    [Range(0f, 1f)] public float volume = 0.8f;

    [Header("NPC")]
    public bool npcsCanOpen = true;
    [Tooltip("An NPC this close to the doorway opens the door")]
    public float npcOpenDistance = 1.7f;
    [Tooltip("Closes this many seconds after the NPC has gone")]
    public float npcCloseDelay = 2.5f;

    public static readonly List<Door> All = new List<Door>();

    public bool IsOpen { get; private set; }
    /// <summary>Середина проёма (по закрытой створке).</summary>
    public Vector3 Center { get; private set; }
    /// <summary>Горизонтальное направление внутрь дома.</summary>
    public Vector3 InsideDir { get; private set; }
    /// <summary>Занята жителем, который идёт в дом.</summary>
    [System.NonSerialized] public Villager reservedBy;

    Quaternion closedRot;
    Vector3 hingeToCenter;   // горизонтальный вектор от петли к середине створки (в закрытом положении)
    float angle, fromAngle, toAngle, t = 1f;
    AudioSource audioSrc;
    bool openedByNpc;
    float nextNpcCheck, npcGoneSince = -1f;

    public override string Prompt => t < 1f ? "" : IsOpen ? "(E) Close the door" : "(E) Open the door";

    void Awake()
    {
        closedRot = transform.rotation;
        var r = GetComponent<Renderer>();
        Vector3 center = r != null ? r.bounds.center : transform.position + transform.forward * 0.5f;
        Center = center;
        hingeToCenter = Vector3.ProjectOnPlane(center - transform.position, Vector3.up);
        audioSrc = CreateAudio(center);

        // Внутрь — по нормали створки, в сторону центра дома
        Vector3 normal = Vector3.Cross(Vector3.up, hingeToCenter).normalized;
        if (normal.sqrMagnitude < 0.01f) normal = transform.forward;
        Vector3 house = HouseCenter(center);
        Vector3 toHouse = house - center; toHouse.y = 0f;
        InsideDir = Vector3.Dot(normal, toHouse) >= 0f ? normal : -normal;
    }

    void OnEnable() => All.Add(this);
    void OnDisable() => All.Remove(this);

    Vector3 HouseCenter(Vector3 fallback)
    {
        for (var p = transform.parent; p != null; p = p.parent)
        {
            var rends = p.GetComponentsInChildren<Renderer>();
            if (rends.Length == 0) continue;
            Bounds b = rends[0].bounds;
            foreach (var rr in rends) b.Encapsulate(rr.bounds);
            if (b.size.x > 3f && b.size.z > 3f) return b.center;
        }
        return fallback - transform.forward;
    }

    /// <summary>Открыть или закрыть сценарием (сюжетные сцены). Открывается от точки from.</summary>
    public void SetOpen(bool open, Vector3 from)
    {
        if (IsOpen == open || t < 1f) return;
        openedByNpc = false;
        Toggle(from);
    }

    public override void Interact(PlayerCombat player)
    {
        if (t < 1f) return;
        openedByNpc = false;
        Toggle(player.transform.position);
    }

    void Toggle(Vector3 from)
    {
        fromAngle = angle;
        if (IsOpen) toAngle = 0f;
        else
        {
            // Поворот на +угол уводит створку в сторону cross(up, hingeToCenter) — открываем от того, кто открывает
            Vector3 swing = Vector3.Cross(Vector3.up, hingeToCenter);
            Vector3 toOpener = from - transform.position;
            toAngle = Vector3.Dot(swing, toOpener) > 0f ? -openAngle : openAngle;
        }
        IsOpen = !IsOpen;
        t = 0f;
        // Звуки из библиотеки (фэнтези-пак), иначе — свои клипы
        if (Sfx.Play(IsOpen ? SoundKeys.DoorOpen : SoundKeys.DoorClose, audioSrc.transform.position, volume, 1f, 1.5f, 20f) != null) return;
        var clip = IsOpen ? openSound : (closeSound != null ? closeSound : openSound);
        if (clip != null) { audioSrc.pitch = Random.Range(0.93f, 1.07f); audioSrc.PlayOneShot(clip, volume); }
    }

    void Update()
    {
        if (npcsCanOpen && Time.time >= nextNpcCheck) { nextNpcCheck = Time.time + 0.2f; SenseNpcs(); }
        if (t >= 1f) return;
        t = Mathf.Min(1f, t + Time.deltaTime / Mathf.Max(0.05f, openTime));
        angle = Mathf.Lerp(fromAngle, toAngle, Ease(t));
        transform.rotation = Quaternion.AngleAxis(angle, Vector3.up) * closedRot;
    }

    void SenseNpcs()
    {
        Actor near = null; float best = float.MaxValue; bool anyoneInDoorway = false;
        var all = Actor.All;
        for (int i = 0; i < all.Count; i++)
        {
            var a = all[i];
            if (!a.IsAlive) continue;
            Vector3 d = a.transform.position - Center; d.y = 0f;
            float m = d.magnitude;
            if (m < npcOpenDistance + 1f) anyoneInDoorway = true;
            if (a.faction != Faction.Villager && a.faction != Faction.Guard && a.faction != Faction.Cultist) continue;
            if (m < npcOpenDistance && m < best) { best = m; near = a; }
        }
        if (t < 1f) return;
        if (near != null)
        {
            npcGoneSince = -1f;
            if (!IsOpen) { openedByNpc = true; Toggle(near.transform.position); }
            return;
        }
        // Закрываем за собой, когда в проёме никого (дверь, открытую игроком, не трогаем)
        if (IsOpen && openedByNpc)
        {
            if (anyoneInDoorway) { npcGoneSince = -1f; return; }
            if (npcGoneSince < 0f) npcGoneSince = Time.time;
            else if (Time.time - npcGoneSince > npcCloseDelay) { openedByNpc = false; npcGoneSince = -1f; Toggle(Center); }
        }
    }
}
