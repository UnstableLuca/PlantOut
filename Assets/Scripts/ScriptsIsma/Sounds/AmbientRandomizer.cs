using System.Collections;
using UnityEngine;

public class AmbientRandomizer : MonoBehaviour
{
    public AudioSource source;
    public AudioClip[] ambientClips;
    public float minDelay = 6f;
    public float maxDelay = 18f;
    public Vector3 areaSize = new Vector3(10f, 3f, 10f);

    private Vector3 startPos;

    void Start()
    {
        startPos = transform.position;
        StartCoroutine(PlayLoop());
    }

    IEnumerator PlayLoop()
    {
        while (true)
        {
            yield return new WaitForSeconds(Random.Range(minDelay, maxDelay));

            if (ambientClips.Length > 0 && source != null)
            {
                // Mueve el emisor a un punto aleatorio del invernadero
                transform.position = startPos + new Vector3(
                    Random.Range(-areaSize.x / 2, areaSize.x / 2),
                    Random.Range(0, areaSize.y),
                    Random.Range(-areaSize.z / 2, areaSize.z / 2)
                );

                source.pitch = Random.Range(0.9f, 1.1f);
                source.PlayOneShot(ambientClips[Random.Range(0, ambientClips.Length)]);
            }
        }
    }
}