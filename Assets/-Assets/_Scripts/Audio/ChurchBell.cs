using UnityEngine;

/// <summary>
/// Колокол церкви на холме: изредка бьёт, и звон слышен по всему королевству.
/// Звучит «издалека»: чем дальше игрок от церкви, тем тише и глуше (низкие частоты), с эхом;
/// стерео-панорама — со стороны церкви. Звук — 2D-источник рядом со слушателем, поэтому его слышно везде.
/// Ставится WorldPopulation (поле bellClip), клип — -Sounds/churchbell.
/// </summary>
public class ChurchBell : MonoBehaviour
{
    public AudioClip clip;
    public Transform church;
    [Tooltip("Seconds between tolls (random)")]
    public Vector2 interval = new Vector2(420f, 720f);
    [Tooltip("First toll not earlier than this after start")]
    public float firstDelay = 60f;
    [Range(0f, 1f)] public float nearVolume = 0.85f;
    [Range(0f, 1f)] public float farVolume = 0.22f;
    [Tooltip("Distance at which the bell sounds the most distant")]
    public float farDistance = 500f;

    /// <summary>Колокол ударил (на это собираются культисты — ChurchGathering).</summary>
    public static event System.Action OnToll;

    [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.SubsystemRegistration)]
    static void ResetStatics() => OnToll = null;

    AudioSource src;
    AudioLowPassFilter lowPass;
    AudioEchoFilter echo;
    float nextToll;

    void Start()
    {
        var go = new GameObject("ChurchBellVoice");
        go.transform.SetParent(transform, false);
        src = go.AddComponent<AudioSource>();
        src.playOnAwake = false;
        src.spatialBlend = 0f;   // слышно везде; «даль» делаем фильтрами
        src.loop = false;
        src.priority = 40;
        lowPass = go.AddComponent<AudioLowPassFilter>();
        echo = go.AddComponent<AudioEchoFilter>();
        echo.delay = 520f;
        echo.decayRatio = 0.42f;
        echo.dryMix = 1f;
        echo.wetMix = 0.55f;
        nextToll = Time.time + firstDelay + Random.Range(0f, interval.x * 0.5f);
    }

    void Update()
    {
        if (clip == null) return;
        if (Time.time >= nextToll)
        {
            nextToll = Time.time + Random.Range(interval.x, interval.y);
            Toll();
        }
        if (src.isPlaying) UpdateDistance();
    }

    /// <summary>Ударить в колокол сейчас.</summary>
    public void Toll()
    {
        if (clip == null || src == null) return;
        UpdateDistance();
        src.pitch = Random.Range(0.96f, 1.02f);
        src.clip = clip;
        src.Play();
        OnToll?.Invoke();
    }

    void UpdateDistance()
    {
        var listener = Sfx.Listener;
        if (listener == null || church == null) return;
        Vector3 to = church.position - listener.position;
        float k = Mathf.Clamp01(to.magnitude / Mathf.Max(1f, farDistance));
        float e = Mathf.Sqrt(k);
        src.volume = Mathf.Lerp(nearVolume, farVolume, e);
        lowPass.cutoffFrequency = Mathf.Lerp(12000f, 1400f, e);
        echo.wetMix = Mathf.Lerp(0.3f, 0.65f, e);
        Vector3 flat = new Vector3(to.x, 0f, to.z);
        src.panStereo = flat.sqrMagnitude > 1f ? Mathf.Clamp(Vector3.Dot(listener.right, flat.normalized), -1f, 1f) * Mathf.Lerp(0.6f, 0.35f, e) : 0f;
    }
}
