using System.Collections;
using UnityEngine;

/// <summary>
/// Акт I, малое поселение: из дома выглядывает мальчик и зовёт мать, та выходит в проём двери, забирает его и закрывает дверь.
/// Мальчик и мать — модели жителей (мальчик — уменьшенный житель), без моделей — капсулы. Запускает StoryTrigger у дома.
/// Позже этот мальчик станет последней жертвой уничтоженного поселения (Акт II).
/// Оба идут с анимацией шага, темп которой подогнан под скорость и рост (мальчик меньше — шаг чаще), и не проходят друг сквозь друга:
/// мальчик стоит на крыльце чуть сбоку, мать — в проёме, уводит его, пропустив вперёд.
/// </summary>
public class VillageBoyScene : MonoBehaviour
{
    public Door door;
    public GameObject boy, mother;
    [Tooltip("Inside the house, behind the door")]
    public Transform insidePoint;
    [Tooltip("On the porch, where the boy steps out")]
    public Transform porchPoint;
    [Tooltip("In the door opening, where the mother stops (optional)")]
    public Transform doorwayPoint;
    public string quest = "those_who_hide", objective = "hear_boy";
    [Tooltip("Who the boy stares at (the hero model in the cutscene). Empty = the player")]
    public Transform watchTarget;
    [Tooltip("Cutscene that ends when the door closes")]
    public StoryCutscene releaseOnDoorClosed;

    [TextArea] public string boyLine1 = "Mama! Mama, look! There is a man out there!";
    [TextArea] public string boyLine2 = "Why does he walk like that?";
    [TextArea] public string motherLine = "Hush! Get inside, now! Do not look at him!";
    [Header("Voice (optional)")]
    public AudioClip boyVoice;
    public AudioClip motherVoice;
    [Range(0f, 1f)] public float voiceVolume = 1f;

    [Header("Walk")]
    public float boySpeed = 1.5f, motherSpeed = 1.7f;
    [Tooltip("Walk animation speed of a full-size villager (m/s) at Speed = 1")]
    public float animWalkSpeed = 1.3f, animRunSpeed = 3.4f;

    public bool Played { get; private set; }
    Transform player;

    void Awake()
    {
        if (boy != null) boy.SetActive(false);
        if (mother != null) mother.SetActive(false);
    }

    public void Play()
    {
        if (Played || insidePoint == null || porchPoint == null || boy == null) return;
        Played = true;
        var pc = FindFirstObjectByType<PlayerCombat>();
        player = pc != null ? pc.transform : null;
        StartCoroutine(Run());
    }

    IEnumerator Run()
    {
        var ui = StoryUI.Instance;
        Vector3 inside = insidePoint.position, porch = porchPoint.position;
        Vector3 doorway = doorwayPoint != null ? doorwayPoint.position : Vector3.Lerp(inside, porch, 0.45f);
        Vector3 inward = inside - porch; inward.y = 0f; inward = inward.sqrMagnitude > 1e-4f ? inward.normalized : Vector3.forward;
        Vector3 side = Vector3.Cross(Vector3.up, inward);

        if (door != null) door.SetOpen(true, porch);
        yield return new WaitForSeconds(0.6f);

        // Мальчик выбегает на крыльцо
        boy.SetActive(true);
        boy.transform.position = inside;
        yield return Walk(boy.transform, porch, boySpeed);
        Say(boy.transform, boyVoice);
        ui?.ShowSubtitle("Boy", boyLine1, 3f);
        yield return Look(boy.transform, 3f);
        ui?.ShowSubtitle("Boy", boyLine2, 2.4f);

        // Мать выходит в проём двери, чуть сбоку от мальчика
        Vector3 motherStop = doorway - side * 0.25f;
        if (mother != null)
        {
            mother.SetActive(true);
            mother.transform.position = inside - side * 0.2f;
            StartCoroutine(Walk(mother.transform, motherStop, motherSpeed, boy.transform));
        }
        yield return Look(boy.transform, 1.4f);
        Say(mother != null ? mother.transform : boy.transform, motherVoice);
        ui?.ShowSubtitle("Mother", motherLine, 2.6f);
        yield return new WaitForSeconds(0.6f);

        // Мальчик идёт мимо матери в дом, мать — следом, спиной к двери она не поворачивается до проёма
        Vector3 boyIn = inside + side * 0.25f;
        var boyGo = StartCoroutine(Walk(boy.transform, doorway + side * 0.2f, boySpeed * 1.15f));
        yield return new WaitForSeconds(0.35f);
        if (mother != null) StartCoroutine(Walk(mother.transform, inside - side * 0.2f, motherSpeed * 0.9f));
        yield return boyGo;
        yield return Walk(boy.transform, boyIn, boySpeed * 1.15f);
        boy.SetActive(false);
        yield return new WaitForSeconds(0.3f);
        if (mother != null) mother.SetActive(false);
        if (door != null) { yield return new WaitForSeconds(0.15f); door.SetOpen(false, porch); }
        yield return new WaitForSeconds(0.5f);
        if (releaseOnDoorClosed != null) releaseOnDoorClosed.Release();
        yield return new WaitForSeconds(1.2f);
        if (QuestManager.Instance != null) QuestManager.Instance.CompleteObjective(quest, objective);
    }

    void Say(Transform who, AudioClip clip)
    {
        if (clip == null || who == null) return;
        var go = new GameObject("Voice");
        go.transform.position = who.position + Vector3.up * 1.4f;
        var src = go.AddComponent<AudioSource>();
        src.clip = clip;
        src.volume = voiceVolume;
        src.spatialBlend = 0.6f;   // слышно и на общем плане катсцены
        src.minDistance = 6f; src.maxDistance = 40f;
        src.Play();
        Destroy(go, clip.length + 0.2f);
    }

    /// <summary>Шагом/бегом к точке; темп анимации — под скорость и рост модели.</summary>
    IEnumerator Walk(Transform t, Vector3 to, float speed, Transform faceAtEnd = null)
    {
        var anim = t.GetComponentInChildren<Animator>();
        float scale = Mathf.Max(0.3f, t.lossyScale.y);
        float walk = animWalkSpeed * scale, run = animRunSpeed * scale;
        float param = speed <= walk ? speed / walk : 1f + Mathf.Clamp01((speed - walk) / Mathf.Max(0.1f, run - walk));
        Vector3 from = t.position;
        float dist = Vector3.Distance(from, to);
        float time = Mathf.Max(0.2f, dist / Mathf.Max(0.1f, speed));
        Vector3 dir = to - from; dir.y = 0f;
        Quaternion startRot = t.rotation, goalRot = dir.sqrMagnitude > 1e-4f ? Quaternion.LookRotation(dir) : t.rotation;
        float k = 0f;
        while (k < 1f)
        {
            k = Mathf.Min(1f, k + Time.deltaTime / time);
            // Разгон и торможение в начале и конце, середина — ровный шаг
            const float f = 0.15f, D = 1f - f;
            float e = k < f ? k * k / (2f * f) / D : k > 1f - f ? 1f - (1f - k) * (1f - k) / (2f * f) / D : (k - f * 0.5f) / D;
            t.position = Vector3.Lerp(from, to, Mathf.Clamp01(e)) + (anim != null ? Vector3.zero : Vector3.up * Mathf.Abs(Mathf.Sin(k * Mathf.PI * 4f)) * 0.04f);
            t.rotation = Quaternion.Slerp(startRot, goalRot, Mathf.Clamp01(k * 4f));
            if (anim != null) anim.SetFloat("Speed", k > 0.9f ? Mathf.Lerp(param, 0f, (k - 0.9f) * 10f) : param);
            yield return null;
        }
        if (anim != null) anim.SetFloat("Speed", 0f);
        if (faceAtEnd != null)
        {
            Vector3 d = faceAtEnd.position - t.position; d.y = 0f;
            if (d.sqrMagnitude > 0.01f)
            {
                Quaternion a = t.rotation, b = Quaternion.LookRotation(d);
                for (float f = 0f; f < 1f; f += Time.deltaTime / 0.35f) { t.rotation = Quaternion.Slerp(a, b, f); yield return null; }
            }
        }
    }

    IEnumerator Look(Transform t, float time)
    {
        float k = 0f;
        while (k < time)
        {
            k += Time.deltaTime;
            var who = watchTarget != null && watchTarget.gameObject.activeInHierarchy ? watchTarget : player;
            if (who != null)
            {
                Vector3 d = who.position - t.position; d.y = 0f;
                if (d.sqrMagnitude > 0.01f) t.rotation = Quaternion.Slerp(t.rotation, Quaternion.LookRotation(d), Time.deltaTime * 5f);
            }
            yield return null;
        }
    }
}
