using UnityEngine;

/// <summary>Клипы музыки (Resources/MusicLibrary). Заполняет Tools ▸ Menu ▸ Setup Main Menu из папки с музыкой.</summary>
[CreateAssetMenu(menuName = "Fantasy/Music Library")]
public class MusicLibrary : ScriptableObject
{
    [Range(0f, 1f)] public float volume = 0.55f;
    public AudioClip menu;
    public AudioClip[] day = new AudioClip[0];
    public AudioClip[] night = new AudioClip[0];
    public AudioClip tension;
    public AudioClip battle;
    [Header("Night ambience")]
    public AudioClip crickets;
    [Range(0f, 1f)] public float cricketsVolume = 0.35f;
}
