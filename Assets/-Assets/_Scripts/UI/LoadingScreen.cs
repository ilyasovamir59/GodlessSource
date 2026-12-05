using System.Collections;
using UnityEngine;
using UnityEngine.SceneManagement;
using UnityEngine.UI;

/// <summary>
/// Экран загрузки: чёрный фон, покачивающийся череп, «Loading» и полоска, внизу — случайная строка.
/// LoadingScreen.Load("StoryScene_Act1") — асинхронно грузит сцену, потом плавно гаснет.
/// </summary>
public class LoadingScreen : MonoBehaviour
{
    static readonly string[] Lines =
    {
        "The dead do not rest here. Neither will you.",
        "Food heals. Ember burns. Cards remember.",
        "Doors close when you pass. Do not take it personally.",
        "At night the monsters leave their lairs.",
        "The Church sees everything. Almost.",
        "Merchants hold auctions for rare things. Look for a crowd around a trader.",
        "Win the auction and the Ashen Oath is yours: a blade that cuts deep and makes your steps quick.",
        "The old church breeds monsters. At night green growths swell on its floor.",
    };

    public static bool Busy { get; private set; }

    public static void Load(string scene)
    {
        if (Busy) return;
        Busy = true;
        Time.timeScale = 1f;
        AudioListener.pause = false;
        var canvas = MenuKit.MakeCanvas("LoadingScreen", 1000, true);
        canvas.gameObject.AddComponent<LoadingScreen>().StartCoroutine(canvas.GetComponent<LoadingScreen>().Run(scene));
    }

    RectTransform skull;
    Image fill;
    CanvasGroup group;
    Text label;

    IEnumerator Run(string scene)
    {
        group = gameObject.AddComponent<CanvasGroup>();
        group.blocksRaycasts = true;
        var bg = MenuKit.Img("Black", transform, Color.black);
        bg.raycastTarget = true;
        MenuKit.Stretch(bg.rectTransform);
        var sk = MenuKit.Raw("Skull", transform, Resources.Load<Texture2D>("Menu/Skull"));
        skull = sk.rectTransform;
        MenuKit.Place(skull, new Vector2(0.5f, 0.5f), new Vector2(0f, 80f), new Vector2(360f, 360f));
        sk.color = new Color(1f, 1f, 1f, 0.85f);
        label = MenuKit.Txt("Label", transform, 40, TextAnchor.MiddleCenter, MenuKit.Ink);
        MenuKit.Place(label.rectTransform, new Vector2(0.5f, 0.5f), new Vector2(0f, -170f), new Vector2(600f, 60f));
        var barBg = MenuKit.Img("BarBg", transform, new Color(1f, 1f, 1f, 0.12f));
        MenuKit.Place(barBg.rectTransform, new Vector2(0.5f, 0.5f), new Vector2(0f, -225f), new Vector2(520f, 8f));
        fill = MenuKit.Img("Fill", barBg.rectTransform, MenuKit.Accent);
        fill.rectTransform.anchorMin = Vector2.zero; fill.rectTransform.anchorMax = new Vector2(0f, 1f);
        fill.rectTransform.pivot = new Vector2(0f, 0.5f);
        fill.rectTransform.offsetMin = fill.rectTransform.offsetMax = Vector2.zero;
        var tip = MenuKit.Txt("Tip", transform, 24, TextAnchor.MiddleCenter, new Color(0.8f, 0.75f, 0.68f, 0.8f));
        MenuKit.Place(tip.rectTransform, new Vector2(0.5f, 0f), new Vector2(0f, 70f), new Vector2(1400f, 40f));
        tip.text = Lines[Random.Range(0, Lines.Length)];

        // Появление
        for (float t = 0f; t < 1f; t += Time.unscaledDeltaTime / 0.35f) { group.alpha = t; yield return null; }
        group.alpha = 1f;
        MusicDirector.FadeAll(1.2f);

        var op = SceneManager.LoadSceneAsync(scene);
        if (op == null) { Busy = false; Destroy(gameObject); yield break; }
        op.allowSceneActivation = false;
        float shown = 0f, minTime = Time.unscaledTime + 1.5f;
        while (op.progress < 0.9f || Time.unscaledTime < minTime || shown < 0.99f)
        {
            float target = Mathf.Clamp01(op.progress / 0.9f) * (Time.unscaledTime < minTime ? 0.9f : 1f);
            shown = Mathf.MoveTowards(shown, target, Time.unscaledDeltaTime * 0.9f);
            Tick(shown);
            yield return null;
        }
        Tick(1f);
        op.allowSceneActivation = true;
        while (!op.isDone) { Tick(1f); yield return null; }
        yield return null;
        yield return null;
        for (float t = 1f; t > 0f; t -= Time.unscaledDeltaTime / 0.8f) { group.alpha = t; Tick(1f); yield return null; }
        Busy = false;
        Destroy(gameObject);
    }

    void Tick(float k)
    {
        float t = Time.unscaledTime;
        skull.localRotation = Quaternion.Euler(0f, 0f, Mathf.Sin(t * 1.3f) * 4f);
        skull.anchoredPosition = new Vector2(Mathf.Sin(t * 0.8f) * 10f, 80f + Mathf.Sin(t * 1.6f) * 6f);
        fill.rectTransform.anchorMax = new Vector2(k, 1f);
        int dots = (int)(t * 2f) % 4;
        label.text = "Loading" + new string('.', dots);
    }
}
