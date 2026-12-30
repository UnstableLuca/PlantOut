using UnityEngine;

[RequireComponent(typeof(AudioSource))]
public class AnimationSounds : MonoBehaviour
{
    [SerializeField, Range(0f, 0.3f)] float pitchVariation = 0.05f;

    AudioSource source;
    AudioClip lastClip;

    int lastFrame = -1;


    void Awake() => source = GetComponent<AudioSource>();

    public void PlaySound(AudioClip clip)
    {
        if (clip == null) return;

        if (clip == lastClip && Time.frameCount == lastFrame) return;
        lastClip = clip;
        lastFrame = Time.frameCount;

        source.pitch = 1f + Random.Range(-pitchVariation, pitchVariation);
        source.PlayOneShot(clip);
    }
}
