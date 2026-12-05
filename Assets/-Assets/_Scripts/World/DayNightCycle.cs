using System;
using UnityEngine;
using UnityEngine.Rendering;

/// <summary>
/// Смена дня и ночи. Полные сутки — dayLengthMinutes (по умолчанию 15 минут).
///   • солнце восходит/заходит (направленный свет), ночью тот же свет становится холодной луной;
///   • небо плавно перетекает между дневной и ночной панорамой (шейдер Skybox/Day Night Blend),
///     на рассвете и закате — тёплый оттенок;
///   • окружающий свет и отражения темнеют к ночи (от исходного освещения сцены).
/// Время: TimeOfDay 0..1 (0 — полночь, 0.5 — полдень), Hour 0..24, IsNight, NightAmount, событие OnNightChanged.
/// Ставится Tools/World/Setup Day-Night. Пост-процессинг не трогает.
/// </summary>
public class DayNightCycle : MonoBehaviour
{
    public static DayNightCycle Instance { get; private set; }

    [Header("Time")]
    [Tooltip("Real minutes per full day")]
    public float dayLengthMinutes = 15f;
    [Range(0f, 24f)] public float startHour = 8f;
    public bool paused;

    [Header("Scene")]
    public Light sun;
    [Tooltip("Skybox material using Skybox/Day Night Blend")]
    public Material skybox;

    [Header("Sun & Moon")]
    [Tooltip("Sun colour near the horizon")]
    public Color sunsetColor = new Color(1f, 0.52f, 0.28f);
    public Color moonColor = new Color(0.55f, 0.66f, 1f);
    public float moonIntensity = 0.8f;

    [Header("Ambient")]
    [Tooltip("Ambient tint over the day (0 = midnight, 0.5 = noon)")]
    public Gradient ambientTint;
    [Range(0f, 1f)] public float nightReflection = 0.2f;

    [Header("Sky")]
    public float dayExposure = 1f;
    public float nightExposure = 0.55f;
    public Color twilightTint = new Color(1f, 0.62f, 0.45f);
    [Tooltip("Degrees per day the panoramas drift (clouds, stars)")]
    public float skyDrift = 40f;

    /// <summary>0..1, 0 — полночь, 0.25 — рассвет, 0.5 — полдень, 0.75 — закат.</summary>
    public float TimeOfDay { get; private set; }
    public float Hour => TimeOfDay * 24f;
    /// <summary>0 днём, 1 глубокой ночью, плавно в сумерках.</summary>
    public float NightAmount { get; private set; }
    public bool IsNight => NightAmount > 0.5f;
    /// <summary>true — наступила ночь, false — наступил день.</summary>
    public event Action<bool> OnNightChanged;

    Material skyInstance;
    float sunIntensity = 1f, sunYaw;
    Color sunDayColor = Color.white;
    SphericalHarmonicsL2 dayProbe;
    AmbientMode originalAmbient;
    float originalReflection = 1f;
    bool wasNight;

    static readonly int BlendId = Shader.PropertyToID("_Blend");
    static readonly int TintId = Shader.PropertyToID("_Tint");
    static readonly int DayExpId = Shader.PropertyToID("_DayExposure");
    static readonly int NightExpId = Shader.PropertyToID("_NightExposure");
    static readonly int DayRotId = Shader.PropertyToID("_DayRotation");
    static readonly int NightRotId = Shader.PropertyToID("_NightRotation");

    void Reset() { ambientTint = DefaultAmbient(); }

    void Awake()
    {
        Instance = this;
        if (ambientTint == null || ambientTint.colorKeys.Length < 2) ambientTint = DefaultAmbient();
        TimeOfDay = Mathf.Repeat(startHour / 24f, 1f);
    }

    void OnDestroy()
    {
        if (Instance == this) Instance = null;
        if (skyInstance != null) Destroy(skyInstance);
        // Вернуть освещение сцены как было (важно для редактора после выхода из Play)
        RenderSettings.ambientMode = originalAmbient;
        RenderSettings.reflectionIntensity = originalReflection;
    }

    void Start()
    {
        if (sun == null) sun = RenderSettings.sun;
        if (sun == null)
            foreach (var l in FindObjectsByType<Light>(FindObjectsSortMode.None))
                if (l.type == LightType.Directional) { sun = l; break; }
        if (sun != null)
        {
            sunIntensity = sun.intensity;
            sunDayColor = sun.color;
            sunYaw = sun.transform.eulerAngles.y;
        }

        originalAmbient = RenderSettings.ambientMode;
        originalReflection = RenderSettings.reflectionIntensity;
        dayProbe = RenderSettings.ambientProbe;   // дневной окружающий свет — исходный свет сцены
        RenderSettings.ambientMode = AmbientMode.Custom;

        if (skybox != null)
        {
            skyInstance = new Material(skybox);
            RenderSettings.skybox = skyInstance;
        }
        Apply();
        wasNight = IsNight;
    }

    void Update()
    {
        if (!paused && dayLengthMinutes > 0.01f)
            TimeOfDay = Mathf.Repeat(TimeOfDay + Time.deltaTime / (dayLengthMinutes * 60f), 1f);
        Apply();
        if (IsNight != wasNight)
        {
            wasNight = IsNight;
            OnNightChanged?.Invoke(wasNight);
        }
    }

    /// <summary>Поставить время (часы 0..24).</summary>
    public void SetHour(float hour)
    {
        TimeOfDay = Mathf.Repeat(hour / 24f, 1f);
        Apply();
    }

    void Apply()
    {
        float t = TimeOfDay;
        float sunAngle = (t - 0.25f) * 360f;               // 0 — восход, 90 — зенит, 180 — закат
        float sunHeight = Mathf.Sin(sunAngle * Mathf.Deg2Rad); // -1..1
        float day = Mathf.SmoothStep(0f, 1f, Mathf.InverseLerp(-0.12f, 0.18f, sunHeight));
        NightAmount = 1f - day;

        // Свет: днём солнце, ночью луна с противоположной стороны. В момент смены оба у горизонта и гаснут — скачка не видно.
        if (sun != null)
        {
            bool sunUp = sunHeight >= 0f;
            float angle = sunUp ? sunAngle : sunAngle - 180f;
            sun.transform.rotation = Quaternion.Euler(angle, sunYaw, 0f);
            float h = Mathf.Abs(sunHeight);
            float fade = Mathf.SmoothStep(0f, 1f, Mathf.InverseLerp(0f, 0.1f, h));
            if (sunUp)
            {
                sun.intensity = sunIntensity * fade;
                sun.color = Color.Lerp(sunsetColor, sunDayColor, Mathf.SmoothStep(0f, 1f, Mathf.InverseLerp(0.05f, 0.45f, h)));
            }
            else
            {
                sun.intensity = moonIntensity * fade;
                sun.color = moonColor;
            }
            sun.enabled = sun.intensity > 0.002f;
        }

        // Окружающий свет: исходный дневной, окрашенный по времени суток
        Color a = ambientTint.Evaluate(t);
        var probe = dayProbe;
        for (int c = 0; c < 9; c++)
        {
            probe[0, c] *= a.r;
            probe[1, c] *= a.g;
            probe[2, c] *= a.b;
        }
        RenderSettings.ambientProbe = probe;
        RenderSettings.reflectionIntensity = Mathf.Lerp(originalReflection, originalReflection * nightReflection, NightAmount);

        // Небо
        if (skyInstance != null)
        {
            float twilight = Mathf.Clamp01(1f - Mathf.Abs(sunHeight) / 0.3f);   // 1 у горизонта
            Color tint = Color.Lerp(Color.white, twilightTint, twilight * 0.6f) * 0.5f;
            tint.a = 0.5f;
            skyInstance.SetFloat(BlendId, NightAmount);
            skyInstance.SetColor(TintId, tint);
            skyInstance.SetFloat(DayExpId, dayExposure * Mathf.Lerp(0.55f, 1f, day));
            skyInstance.SetFloat(NightExpId, nightExposure);
            skyInstance.SetFloat(DayRotId, Mathf.Repeat(t * skyDrift, 360f));
            skyInstance.SetFloat(NightRotId, Mathf.Repeat(t * skyDrift * 0.5f, 360f));
        }
    }

    public static Gradient DefaultAmbient()
    {
        var g = new Gradient();
        g.SetKeys(new[]
        {
            new GradientColorKey(new Color(0.32f, 0.36f, 0.55f), 0f),     // полночь — холодная синева
            new GradientColorKey(new Color(0.34f, 0.38f, 0.56f), 0.2f),
            new GradientColorKey(new Color(0.85f, 0.65f, 0.55f), 0.27f),  // рассвет
            new GradientColorKey(new Color(1f, 1f, 1f), 0.36f),           // день — как было в сцене
            new GradientColorKey(new Color(1f, 1f, 1f), 0.66f),
            new GradientColorKey(new Color(0.9f, 0.62f, 0.5f), 0.74f),   // закат
            new GradientColorKey(new Color(0.34f, 0.38f, 0.56f), 0.81f),
        }, new[] { new GradientAlphaKey(1f, 0f), new GradientAlphaKey(1f, 1f) });
        return g;
    }
}
