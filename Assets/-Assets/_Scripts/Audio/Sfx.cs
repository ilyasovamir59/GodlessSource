using System.Collections;
using System.Collections.Generic;
using UnityEngine;

public enum Surface { Grass, Dirt, Wood, Stone, Water }

/// <summary>
/// Проигрывание звуков из <see cref="SoundLibrary"/> через пул AudioSource.
///   Sfx.Play(key, position)   — 3D-звук в точке;
///   Sfx.Play2D(key)           — без позиции (интерфейс, сердцебиение, гром вдали);
///   Sfx.PlayDelayed(...)      — с задержкой.
/// Один и тот же клип группы не звучит два раза подряд.
/// </summary>
public static class Sfx
{
    const int PoolSize = 32;
    static readonly List<AudioSource> pool = new List<AudioSource>();
    static readonly Dictionary<string, int> lastIndex = new Dictionary<string, int>();
    static Transform root;
    static SfxRunner runner;
    static int next;

    public static SoundLibrary Library => SoundLibrary.Instance;

    public static AudioSource Play(string key, Vector3 position, float volume = 1f, float pitchMul = 1f,
        float minDistance = 2f, float maxDistance = 40f)
        => PlayInternal(key, position, true, volume, pitchMul, minDistance, maxDistance);

    public static AudioSource Play2D(string key, float volume = 1f, float pitchMul = 1f)
        => PlayInternal(key, Vector3.zero, false, volume, pitchMul, 1f, 1f);

    public static void PlayDelayed(string key, Vector3 position, float delay, float volume = 1f, float pitchMul = 1f)
    {
        EnsurePool();
        runner.StartCoroutine(Delayed(key, position, delay, volume, pitchMul));
    }

    static IEnumerator Delayed(string key, Vector3 position, float delay, float volume, float pitchMul)
    {
        yield return new WaitForSeconds(delay);
        Play(key, position, volume, pitchMul);
    }

    public static bool Has(string key) => Library != null && Library.Get(key) != null;

    static AudioListener listener;
    /// <summary>Слушатель (камера игрока) — чтобы не считать звуки, которых не слышно.</summary>
    public static Transform Listener
    {
        get
        {
            if (listener == null || !listener.isActiveAndEnabled) listener = Object.FindFirstObjectByType<AudioListener>();
            return listener != null ? listener.transform : null;
        }
    }

    static AudioSource PlayInternal(string key, Vector3 position, bool spatial, float volume, float pitchMul,
        float minDistance, float maxDistance)
    {
        var lib = Library;
        if (lib == null) return null;
        var g = lib.Get(key);
        if (g == null) return null;
        EnsurePool();

        // Случайный клип, но не тот же, что в прошлый раз
        int count = g.clips.Length, idx = Random.Range(0, count);
        if (count > 1 && lastIndex.TryGetValue(key, out int last) && idx == last) idx = (idx + 1 + Random.Range(0, count - 1)) % count;
        lastIndex[key] = idx;
        var clip = g.clips[idx];
        if (clip == null) return null;

        var src = NextSource();
        src.transform.position = position;
        src.spatialBlend = spatial ? 1f : 0f;
        src.minDistance = minDistance;
        src.maxDistance = maxDistance;
        src.pitch = Random.Range(g.pitch.x, g.pitch.y) * pitchMul;
        src.volume = Mathf.Clamp01(g.volume * volume * lib.sfxVolume);
        src.clip = clip;
        src.Play();
        return src;
    }

    static AudioSource NextSource()
    {
        // Сначала свободный источник, иначе — самый старый
        for (int i = 0; i < pool.Count; i++)
        {
            var s = pool[(next + i) % pool.Count];
            if (!s.isPlaying) { next = (next + i + 1) % pool.Count; return s; }
        }
        var r = pool[next];
        next = (next + 1) % pool.Count;
        return r;
    }

    static void EnsurePool()
    {
        if (root != null) return;
        pool.Clear();
        var go = new GameObject("[Sfx]");
        Object.DontDestroyOnLoad(go);
        root = go.transform;
        runner = go.AddComponent<SfxRunner>();
        for (int i = 0; i < PoolSize; i++)
        {
            var s = new GameObject("Src" + i).AddComponent<AudioSource>();
            s.transform.SetParent(root, false);
            s.playOnAwake = false;
            s.rolloffMode = AudioRolloffMode.Logarithmic;
            s.dopplerLevel = 0f;
            s.spread = 30f;
            pool.Add(s);
        }
    }

    // ---------- Поверхность под ногами ----------
    static readonly RaycastHit[] surfHits = new RaycastHit[6];

    /// <summary>Из чего земля под точкой: Terrain — трава, доски/полы — дерево, камень/кирпич — камень, вода.</summary>
    public static Surface DetectSurface(Vector3 feet, Transform ignore = null)
    {
        int n = Physics.RaycastNonAlloc(feet + Vector3.up * 0.5f, Vector3.down, surfHits, 1.6f, ~0, QueryTriggerInteraction.Collide);
        float best = float.MaxValue; Collider col = null;
        for (int i = 0; i < n; i++)
        {
            var h = surfHits[i];
            if (ignore != null && h.collider.transform.IsChildOf(ignore)) continue;
            if (h.collider.isTrigger && !IsWaterName(h.collider.name)) continue;
            if (h.distance < best) { best = h.distance; col = h.collider; }
        }
        if (col == null) return Surface.Grass;
        if (IsWaterName(col.name)) return Surface.Water;
        if (col is TerrainCollider) return Surface.Grass;

        string n2 = col.name.ToLowerInvariant();
        var r = col.GetComponent<Renderer>();
        string mat = r != null && r.sharedMaterial != null ? r.sharedMaterial.name.ToLowerInvariant() : "";
        string s = n2 + " " + mat;
        if (ContainsAny(s, "wood", "plank", "floor", "board", "bed", "barrel", "crate", "table", "door", "bridge", "hay")) return Surface.Wood;
        if (ContainsAny(s, "stone", "rock", "brick", "cobble", "tower", "wall", "concrete", "cliff", "mow")) return Surface.Stone;
        if (ContainsAny(s, "sand", "dirt", "mud", "path", "road", "soil")) return Surface.Dirt;
        return Surface.Dirt;
    }

    static bool IsWaterName(string n) => n.ToLowerInvariant().Contains("water");

    static bool ContainsAny(string s, params string[] parts)
    {
        foreach (var p in parts) if (s.Contains(p)) return true;
        return false;
    }

    class SfxRunner : MonoBehaviour { }
}
