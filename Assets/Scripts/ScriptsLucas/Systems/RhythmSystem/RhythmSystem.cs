using System;
using UnityEngine;

/// <summary>
/// Reloj musical del combate. Con musica sigue el AudioSource; sin musica lleva el compas solo.
/// No hace falta ponerlo en la escena: si no existe, Belladona crea uno con su BPM de reserva.
/// </summary>
[DefaultExecutionOrder(-50)]
public class RhythmSystem : MonoBehaviour
{
    [Tooltip("Musica del combate. Vacio = el compas se cuenta sin musica")]
    [SerializeField] AudioSource music;
    [Tooltip("Pulsos por minuto. Tiene que ser el BPM real de la cancion")]
    [SerializeField, Min(20f)] float bpm = 100f;
    [Tooltip("Segundo de la cancion en el que cae el primer pulso")]
    [SerializeField] float firstBeatOffset = 0f;

    public static RhythmSystem Instance { get; private set; }

    /// <summary>Se lanza en cada pulso, con su numero.</summary>
    public event Action<int> Beat;

    float songTime;
    float lastMusicTime;
    bool followingMusic;
    int lastBeat;

    public float BeatDuration => 60f / Mathf.Max(20f, bpm);

    /// <summary>Segundos desde el primer pulso.</summary>
    public float Now => songTime - firstBeatOffset;

    /// <summary>Posicion en pulsos: 3.5 = a medio camino entre el pulso 3 y el 4.</summary>
    public float Position => Now / BeatDuration;

    public float TimeOfBeat(int beat) => beat * BeatDuration;

    /// <summary>Devuelve el pulso mas cercano y si ahora mismo se esta dentro de su ventana.</summary>
    public bool Judge(float window, out int beat)
    {
        beat = Mathf.RoundToInt(Position);
        return Mathf.Abs(Now - TimeOfBeat(beat)) <= window;
    }

    /// <summary>El primer pulso que cae al menos 'minDelay' segundos despues de ahora.</summary>
    public int NextBeatAfter(float minDelay) => Mathf.CeilToInt((Now + minDelay) / BeatDuration);

    public static RhythmSystem GetOrCreate(float fallbackBpm)
    {
        if (Instance == null) Instance = FindAnyObjectByType<RhythmSystem>();
        if (Instance == null)
        {
            Instance = new GameObject("RhythmSystem (auto)").AddComponent<RhythmSystem>();
            Instance.bpm = fallbackBpm;
        }
        return Instance;
    }

    void Awake()
    {
        if (Instance == null) Instance = this;
        lastBeat = Mathf.FloorToInt(Position);
    }

    void OnDestroy()
    {
        if (Instance == this) Instance = null;
    }

    void Update()
    {
        if (Time.timeScale <= 0f)
        {
            followingMusic = false;   // en pausa el compas no avanza; al volver se realinea
            return;
        }

        if (music != null && music.isPlaying && music.clip != null)
        {
            float t = (float)music.timeSamples / music.clip.frequency;
            float delta = t - lastMusicTime;
            lastMusicTime = t;

            // Arranque, bucle o salto: avanza lo justo para volver a caer en el compas (nunca hacia atras)
            if (!followingMusic || delta < 0f || delta > 0.5f)
                songTime += Mathf.Repeat(t - songTime, BeatDuration);
            else
                songTime += delta;

            followingMusic = true;
        }
        else
        {
            followingMusic = false;
            songTime += Time.deltaTime;
        }

        int beat = Mathf.FloorToInt(Position);
        if (beat > lastBeat)
        {
            lastBeat = beat;
            Beat?.Invoke(beat);
        }
    }
}
