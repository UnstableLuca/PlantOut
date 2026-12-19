using UnityEngine;

public class SoundVariation : MonoBehaviour
{
    public AudioSource source;
    public AudioClip[] clips; // Mete aquí 2 o 3 variaciones (ej. pasar página)

    [Range(0.8f, 1.2f)] public float minPitch = 0.92f;
    [Range(0.8f, 1.2f)] public float maxPitch = 1.08f;
    [Range(0.05f, 1f)] public float volume = 1f;

    public void PlayRandom()
    {
        if (clips == null || clips.Length == 0 || source == null) return;

        source.clip = clips[Random.Range(0, clips.Length)];
        source.pitch = Random.Range(minPitch, maxPitch);
        source.volume = volume;
        source.PlayOneShot(source.clip);
    }
}
