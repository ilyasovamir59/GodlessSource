using UnityEngine;

/// <summary>
/// Акт II, город: человек в толпе, который следит за героем (соглядатай Церкви).
/// Появляется, когда герой побродил по городу. Держится на расстоянии и смотрит; подойдёшь — уходит
/// к следующей точке маршрута. В конце маршрута тупик: догнал — он выдаёт пару фраз, роняет письмо и убегает.
/// Убьёшь — письмо при нём. Письмо (StoryTalk) засчитывает следующую цель.
/// </summary>
[RequireComponent(typeof(CharacterController))]
public class WatcherNPC : MonoBehaviour
{
    public string quest = "the_watchers";
    [Tooltip("He appears once this objective is done")]
    public string waitObjective = "look_around";
    [Tooltip("Completed when he is caught or killed")]
    public string objective = "spot_watcher";

    [Tooltip("He only shows up while the hero is in this town")]
    public Settlement town;
    [Tooltip("Spare points in the town (he also picks his own spots around the hero)")]
    public Transform[] route = new Transform[0];
    public GameObject body;
    public Animator animator;
    [Tooltip("The letter he drops (inactive)")]
    public GameObject letter;

    public float walkSpeed = 1.55f, runSpeed = 3.8f;
    public float animWalkSpeed = 1.3f;
    public float spookDistance = 8f, catchDistance = 2.8f;
    [Tooltip("How many times he walks away before he is cornered")]
    public int hopsToCorner = 3;
    public float gravity = -20f, turnSpeed = 300f;

    [TextArea] public string caughtLine1 = "Stay back! Stay back, dead man!";
    [TextArea] public string caughtLine2 = "The Abbot knows your face. He knows where you have been. We all know.";

    enum Mode { Hidden, Watch, Walk, Cornered, Talk, Flee, Gone, Dead }
    Mode mode = Mode.Hidden;
    CharacterController cc;
    Health health;
    Transform player;
    int hops;
    Vector3 walkTarget;
    float vy, animSpeed, modeTime, next;
    Vector3 fleeDir;
    static readonly int SpeedHash = Animator.StringToHash("Speed");

    void Awake()
    {
        cc = GetComponent<CharacterController>();
        health = GetComponent<Health>();
        if (health != null) health.OnDeath += OnDeath;
        Show(false);
    }

    void OnDestroy() { if (health != null) health.OnDeath -= OnDeath; }

    void Start()
    {
        var pc = FindFirstObjectByType<PlayerCombat>();
        player = pc != null ? pc.transform : null;
    }

    void Show(bool on)
    {
        if (body != null) body.SetActive(on);
        cc.enabled = on;
        foreach (var a in GetComponents<Actor>()) a.enabled = on;
    }

    void SetMode(Mode m) { mode = m; modeTime = 0f; }

    void Update()
    {
        if (player == null || mode == Mode.Gone || mode == Mode.Dead) return;
        float dt = Time.deltaTime;
        modeTime += dt;
        Vector3 toPlayer = player.position - transform.position; toPlayer.y = 0f;
        float dist = toPlayer.magnitude;
        Vector3 move = Vector3.zero;

        switch (mode)
        {
            case Mode.Hidden:
                if (Time.time < next) return;
                next = Time.time + 0.5f;
                var qm = QuestManager.Instance;
                if (qm == null || !qm.IsActive(quest) || !qm.IsObjectiveDone(quest, waitObjective) || qm.IsObjectiveDone(quest, objective)) return;
                if (town != null && !town.Contains(player.position, 10f)) return;
                // Встаёт там, где герой его видит: не под носом и не за домами
                if (!FindSpot(out Vector3 spot)) return;
                transform.position = spot;
                Show(true);
                SetMode(Mode.Watch);
                string msg = hops == 0 ? "Someone in the crowd is watching you. A man who does not look away." : "The watcher is back, at the edge of the crowd.";
                TownLaw.Notice(msg);
                StoryUI.Instance?.ShowSubtitle("", msg, 5f);   // заметнее уведомления, которое легко перекрыть
                return;

            case Mode.Watch:
                Face(toPlayer, dt);
                if (dist < spookDistance && modeTime > 0.6f)
                {
                    if (hops >= hopsToCorner || !NextSpot(out walkTarget)) SetMode(Mode.Cornered);
                    else { hops++; SetMode(Mode.Walk); }
                }
                // Герой ушёл далеко — исчезает и потом снова появляется у него на виду
                else if ((dist > 45f || (town != null && !town.Contains(player.position, 10f))) && modeTime > 20f)
                {
                    Show(false);
                    SetMode(Mode.Hidden);
                    next = Time.time + 8f;
                    return;
                }
                break;

            case Mode.Walk:
            {
                Vector3 to = walkTarget - transform.position; to.y = 0f;
                float speed = dist < spookDistance * 0.5f ? runSpeed : walkSpeed;
                if (to.magnitude < 0.6f) { SetMode(Mode.Watch); break; }
                Face(to, dt);
                move = to.normalized * speed;
                if (modeTime > 14f) { transform.position = walkTarget; }   // застрял — рывок к точке
                break;
            }

            case Mode.Cornered:
                Face(toPlayer, dt);
                if (dist < catchDistance) { SetMode(Mode.Talk); StoryUI.Instance?.ShowSubtitle("Watcher", caughtLine1, 2.4f); }
                break;

            case Mode.Talk:
                Face(toPlayer, dt);
                if (modeTime > 2.5f && modeTime - dt <= 2.5f) StoryUI.Instance?.ShowSubtitle("Watcher", caughtLine2, 4f);
                if (modeTime > 4.5f)
                {
                    DropLetter();
                    fleeDir = -toPlayer.normalized;
                    SetMode(Mode.Flee);
                }
                break;

            case Mode.Flee:
            {
                Vector3 away = player.position - transform.position; away.y = 0f;
                fleeDir = Vector3.Slerp(fleeDir, -away.normalized, dt * 0.5f).normalized;
                Face(fleeDir, dt);
                move = fleeDir * runSpeed;
                if (modeTime > 7f && (dist > 20f || !SeenBy(player))) { Show(false); SetMode(Mode.Gone); return; }
                break;
            }
        }

        vy = cc.isGrounded ? -2f : vy + gravity * dt;
        if (cc.enabled) cc.Move((move + Vector3.up * vy) * dt);
        float target = move.magnitude <= walkSpeed * 1.15f ? move.magnitude / Mathf.Max(0.1f, animWalkSpeed)
                     : 1f + Mathf.Clamp01((move.magnitude - walkSpeed) / Mathf.Max(0.1f, runSpeed - walkSpeed));
        animSpeed = Mathf.Lerp(animSpeed, target, 1f - Mathf.Exp(-8f * dt));
        if (animator != null && animator.enabled) animator.SetFloat(SpeedHash, animSpeed);
    }

    static bool Clear(Vector3 a, Vector3 b) =>
        !Physics.Linecast(a + Vector3.up * 1.1f, b + Vector3.up * 1.1f, ~0, QueryTriggerInteraction.Ignore) &&
        !Physics.Linecast(a + Vector3.up * 0.5f, b + Vector3.up * 0.5f, ~0, QueryTriggerInteraction.Ignore);

    bool Visible(Vector3 p) =>
        !Physics.Linecast(player.position + Vector3.up * 1.6f, p + Vector3.up * 1.5f, ~0, QueryTriggerInteraction.Ignore);

    /// <summary>Место, где герой его видит: 12-32 м, без стен между ними.</summary>
    bool FindSpot(out Vector3 spot)
    {
        foreach (var r in route)
        {
            if (r == null) continue;
            float d = Vector3.Distance(player.position, r.position);
            if (d >= 12f && d <= 32f && Visible(r.position)) { spot = r.position; return true; }
        }
        for (int i = 0; i < 25; i++)
        {
            Vector3 p;
            if (town != null) { if (!town.RandomPoint(out p, 0.9f, 4)) continue; }
            else
            {
                Vector2 c = Random.insideUnitCircle.normalized * Random.Range(12f, 30f);
                if (!Settlement.GroundAt(player.position + new Vector3(c.x, 0f, c.y), out p)) continue;
            }
            float d = Vector3.Distance(player.position, p);
            if (d < 12f || d > 32f || !Visible(p)) continue;
            spot = p;
            return true;
        }
        spot = default;
        return false;
    }

    /// <summary>Куда уйти: 9-20 м, дальше от героя, путь без стен. Нет такого — тупик.</summary>
    bool NextSpot(out Vector3 spot)
    {
        Vector3 here = transform.position;
        float myDist = Vector3.Distance(here, player.position);
        for (int i = 0; i < 40; i++)
        {
            Vector3 p;
            if (town != null) { if (!town.RandomPoint(out p, 0.95f, 4)) continue; }
            else
            {
                Vector2 c = Random.insideUnitCircle.normalized * Random.Range(9f, 20f);
                if (!Settlement.GroundAt(here + new Vector3(c.x, 0f, c.y), out p)) continue;
            }
            float d = Vector3.Distance(here, p);
            if (d < 9f || d > 20f) continue;
            if (Vector3.Distance(p, player.position) < myDist + 3f) continue;
            if (!Clear(here, p)) continue;
            spot = p;
            return true;
        }
        spot = default;
        return false;
    }

    bool SeenBy(Transform who)
    {
        var cam = Camera.main;
        if (cam == null) return false;
        Vector3 d = transform.position + Vector3.up - cam.transform.position;
        return Vector3.Dot(cam.transform.forward, d.normalized) > 0.5f;
    }

    void Face(Vector3 dir, float dt)
    {
        dir.y = 0f;
        if (dir.sqrMagnitude < 0.001f) return;
        transform.rotation = Quaternion.RotateTowards(transform.rotation, Quaternion.LookRotation(dir), turnSpeed * dt);
    }

    void DropLetter()
    {
        if (letter != null && !letter.activeSelf)
        {
            // У его ног; луч вниз пропускает героя и самого соглядатая (иначе письмо повиснет на голове)
            Vector3 p = transform.position + transform.forward * 0.35f;
            var hits = Physics.RaycastAll(p + Vector3.up * 1.5f, Vector3.down, 4f, ~0, QueryTriggerInteraction.Ignore);
            float best = float.MaxValue;
            foreach (var h in hits)
            {
                if (h.collider.transform.IsChildOf(transform) || h.collider.GetComponentInParent<PlayerCombat>() != null) continue;
                if (h.distance < best) { best = h.distance; p = h.point; }
            }
            if (best == float.MaxValue) p.y = transform.position.y;
            letter.transform.SetParent(null);
            letter.transform.SetPositionAndRotation(p + Vector3.up * 0.03f, Quaternion.Euler(0f, Random.Range(0f, 360f), 0f));
            letter.SetActive(true);
        }
        QuestManager.Instance?.CompleteObjective(quest, objective);
    }

    void OnDeath(DamageInfo info)
    {
        SetMode(Mode.Dead);
        cc.enabled = false;
        DropLetter();
        CombatVfx.Run(FallOver());
    }

    System.Collections.IEnumerator FallOver()
    {
        Quaternion from = transform.rotation, to = from * Quaternion.Euler(-85f, 0f, 0f);
        for (float t = 0f; t < 1f && this != null; t += Time.deltaTime / 0.6f)
        {
            transform.rotation = Quaternion.Slerp(from, to, t * t);
            yield return null;
        }
        if (this != null && animator != null) animator.enabled = false;
    }
}
