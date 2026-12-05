using UnityEngine;

/// <summary>
/// Карта, выпавшая из мертвеца: небольшая, парит над землёй, вращается и тускло светится.
/// Подбирается сама: через миг после падения летит к герою, если он рядом (E — тоже можно). Если sealed — карта запечатана (видна в колоде, но в бой пока не идёт).
/// </summary>
public class CardPickup : Interactable
{
    public CardDefinition card;
    public bool sealedCard = true;
    public System.Action<CardPickup> onTaken;

    [Tooltip("The card flies to the player within this distance")]
    public float magnetRadius = 9f;
    public float magnetDelay = 0.8f;

    Transform visual;
    float baseY, seed, born;
    bool flying, taken;
    PlayerCombat target;

    public override string Prompt => card != null ? "(E) Take the card" : "";

    public static CardPickup Spawn(CardDefinition card, Vector3 ground, bool sealedCard)
    {
        var go = new GameObject("Card drop " + (card != null ? card.displayName : ""));
        go.transform.position = ground + Vector3.up * 0.8f;
        var p = go.AddComponent<CardPickup>();
        p.card = card;
        p.sealedCard = sealedCard;
        p.maxDistance = 3.2f;
        p.BuildVisual();
        return p;
    }

    void BuildVisual()
    {
        visual = GameObject.CreatePrimitive(PrimitiveType.Cube).transform;
        visual.name = "Card";
        visual.SetParent(transform, false);
        visual.localScale = new Vector3(0.17f, 0.27f, 0.006f);
        Object.Destroy(visual.GetComponent<Collider>());
        var shader = Shader.Find("Universal Render Pipeline/Unlit");
        if (shader == null) shader = Shader.Find("Unlit/Texture");
        var mat = new Material(shader);
        var tex = card != null ? card.art : null;
        if (mat.HasProperty("_BaseMap")) mat.SetTexture("_BaseMap", tex);
        if (mat.HasProperty("_MainTex")) mat.SetTexture("_MainTex", tex);
        Color tint = card == null ? Color.white
                   : card.type == CardType.Curse ? new Color(0.85f, 0.7f, 0.95f)
                   : card.type == CardType.Junk ? new Color(0.8f, 0.8f, 0.78f) : new Color(1f, 0.95f, 0.85f);
        if (mat.HasProperty("_BaseColor")) mat.SetColor("_BaseColor", tint);
        if (mat.HasProperty("_Color")) mat.SetColor("_Color", tint);
        visual.GetComponent<Renderer>().sharedMaterial = mat;
        visual.GetComponent<Renderer>().shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.Off;

        var lightGo = new GameObject("Glow");
        lightGo.transform.SetParent(transform, false);
        var l = lightGo.AddComponent<Light>();
        l.type = LightType.Point;
        l.range = 2.2f;
        l.intensity = 1.4f;
        l.color = card != null && card.type == CardType.Curse ? new Color(0.7f, 0.4f, 1f) : new Color(1f, 0.72f, 0.4f);
        l.shadows = LightShadows.None;

        var box = gameObject.AddComponent<BoxCollider>();
        box.size = new Vector3(0.5f, 0.6f, 0.5f);
        box.isTrigger = true;
        gameObject.layer = 0;
        baseY = transform.position.y;
        seed = Random.value * 10f;
        born = Time.time;
    }

    void Update()
    {
        if (visual == null || taken) return;
        float t = Time.time + seed;
        if (target == null) target = FindFirstObjectByType<PlayerCombat>();
        if (target != null && !target.Health.IsDead && Time.time - born > magnetDelay)
        {
            Vector3 aim = target.transform.position + Vector3.up * 1.1f;
            if (!flying && (aim - transform.position).sqrMagnitude < magnetRadius * magnetRadius) flying = true;
            if (flying)
            {
                // Летит к герою, ускоряясь, и сама уходит в колоду
                float speed = 4f + 10f * Mathf.Clamp01((Time.time - born - magnetDelay) * 0.8f);
                transform.position = Vector3.MoveTowards(transform.position, aim, speed * Time.deltaTime);
                visual.localRotation = Quaternion.Euler(0f, t * 400f, 0f);
                if ((aim - transform.position).sqrMagnitude < 0.25f) Interact(target);
                return;
            }
        }
        visual.localRotation = Quaternion.Euler(8f * Mathf.Sin(t * 1.3f), t * 70f, 0f);
        var p = transform.position;
        p.y = baseY + Mathf.Sin(t * 2f) * 0.06f;
        transform.position = p;
    }

    public override void Interact(PlayerCombat player)
    {
        if (taken || card == null || player == null) return;
        var cards = player.GetComponent<CardCombatController>();
        if (cards == null) return;
        if (sealedCard) cards.AddSealed(card);
        else cards.AddCard(card);
        if (Sfx.Has(SoundKeys.ChestOpen)) Sfx.Play(SoundKeys.ChestOpen, transform.position, 0.45f, 1.5f, 1f, 10f);
        TownLaw.Notice("+ " + card.displayName);
        taken = true;
        onTaken?.Invoke(this);
        Destroy(gameObject);
    }
}
