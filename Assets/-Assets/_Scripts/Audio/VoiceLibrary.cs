using UnityEngine;

/// <summary>
/// Реплики людей (озвучка из -Sounds/Реплики). Лежит в Resources/VoiceLibrary.asset, заполняется
/// Tools ▸ World ▸ Apply New Content по папкам: ОбычныеСелянины, ЖенщинаСелянин, Рыцари.
/// </summary>
public class VoiceLibrary : ScriptableObject
{
    [Header("Men")]
    public AudioClip[] manGreet = new AudioClip[0];
    public AudioClip[] manAnnoyed = new AudioClip[0];
    [Header("Women")]
    public AudioClip[] womanGreet = new AudioClip[0];
    public AudioClip[] womanAnnoyed = new AudioClip[0];
    [Header("Merchants")]
    public AudioClip[] merchantCall = new AudioClip[0];
    [Header("Knights")]
    public AudioClip[] knightCalm = new AudioClip[0];
    public AudioClip[] knightAnnoyed = new AudioClip[0];
    public AudioClip[] knightHostile = new AudioClip[0];
    [Range(0f, 1.5f)] public float volume = 1f;

    static VoiceLibrary instance;
    static bool loaded;
    public static VoiceLibrary Instance
    {
        get
        {
            if (!loaded) { loaded = true; instance = Resources.Load<VoiceLibrary>("VoiceLibrary"); }
            return instance;
        }
    }

    public static AudioClip Pick(AudioClip[] set, AudioClip avoid = null)
    {
        if (set == null || set.Length == 0) return null;
        for (int i = 0; i < 4; i++)
        {
            var c = set[Random.Range(0, set.Length)];
            if (c != null && (c != avoid || set.Length == 1)) return c;
        }
        return set[0];
    }
}
