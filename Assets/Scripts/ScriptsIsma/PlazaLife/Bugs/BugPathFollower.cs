using UnityEngine;

public class BugPathFollower : MonoBehaviour
{
    public BugPathCurve path;

    [Header("Movimiento")]
    public float speed = 0.08f;
    [Range(0f, 1f)] public float startOffset = 0f;

    [Header("Zigzagueo de bicho")]
    public float swayAmplitude = 0.15f;
    public float swayFrequency = 6f;

    private float t;

    void Start() => t = startOffset;

    void Update()
    {
        if (path == null) return;

        t = Mathf.Repeat(t + speed * Time.deltaTime, 1f);

        Vector3 pos = path.GetPoint(t);
        Vector3 nextPos = path.GetPoint(t + 0.01f);

        Vector3 forward = (nextPos - pos).normalized;
        Vector3 right = Vector3.Cross(Vector3.up, forward).normalized;

        float sway = Mathf.Sin(Time.time * swayFrequency + startOffset * 10f) * swayAmplitude;
        transform.position = pos + right * sway;

        if (forward.sqrMagnitude > 0.0001f)
            transform.rotation = Quaternion.LookRotation(forward, Vector3.up);
    }
}
