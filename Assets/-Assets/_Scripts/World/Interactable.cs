using UnityEngine;

/// <summary>
/// Объект мира, с которым можно взаимодействовать клавишей E (двери, сундуки…).
/// PlayerCombat ищет его лучом из камеры и показывает Prompt в HUD.
/// </summary>
public abstract class Interactable : MonoBehaviour
{
    [Tooltip("No interaction beyond this distance (camera to hit point)")]
    public float maxDistance = 2.6f;

    /// <summary>Подсказка в HUD. Пустая строка — сейчас взаимодействовать нельзя.</summary>
    public abstract string Prompt { get; }

    public virtual bool CanInteract => enabled && !string.IsNullOrEmpty(Prompt);

    public abstract void Interact(PlayerCombat player);

    protected AudioSource CreateAudio(Vector3 worldPos)
    {
        var go = new GameObject("Audio");
        go.transform.SetParent(transform, false);
        go.transform.position = worldPos;
        var src = go.AddComponent<AudioSource>();
        src.playOnAwake = false;
        src.spatialBlend = 1f;
        src.minDistance = 1.5f;
        src.maxDistance = 18f;
        src.rolloffMode = AudioRolloffMode.Linear;
        return src;
    }

    protected static float Ease(float t) => t * t * (3f - 2f * t);
}
