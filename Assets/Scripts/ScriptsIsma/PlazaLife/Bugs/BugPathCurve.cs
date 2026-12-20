using UnityEngine;

public class BugPathCurve : MonoBehaviour
{
    [Header("4 puntos del recorrido cerrado")]
    public Transform[] points = new Transform[4];

    [Header("Visualización en Editor")]
    public Color curveColor = Color.green;
    [Range(8, 40)] public int segmentsPerTramo = 16;

    // t va de 0 a 1 representando el 100% del bucle completo
    public Vector3 GetPoint(float t)
    {
        if (points == null || points.Length < 4) return transform.position;

        t = Mathf.Repeat(t, 1f);
        int count = points.Length;

        float scaledT = t * count;
        int i1 = Mathf.FloorToInt(scaledT) % count;
        float u = scaledT - Mathf.Floor(scaledT);

        // Índices cíclicos para cerrar el bucle automáticamente
        int i0 = (i1 - 1 + count) % count;
        int i2 = (i1 + 1) % count;
        int i3 = (i1 + 2) % count;

        return CatmullRom(
            points[i0].position,
            points[i1].position,
            points[i2].position,
            points[i3].position,
            u
        );
    }

    private Vector3 CatmullRom(Vector3 p0, Vector3 p1, Vector3 p2, Vector3 p3, float u)
    {
        float u2 = u * u;
        float u3 = u2 * u;

        return 0.5f * (
            (2f * p1) +
            (-p0 + p2) * u +
            (2f * p0 - 5f * p1 + 4f * p2 - p3) * u2 +
            (-p0 + 3f * p1 - 3f * p2 + p3) * u3
        );
    }

    private void OnDrawGizmos()
    {
        if (points == null || points.Length < 4) return;
        for (int i = 0; i < points.Length; i++)
            if (points[i] == null) return;

        Gizmos.color = curveColor;
        int totalSegments = segmentsPerTramo * points.Length;
        Vector3 prevPoint = GetPoint(0f);

        for (int i = 1; i <= totalSegments; i++)
        {
            float t = i / (float)totalSegments;
            Vector3 nextPoint = GetPoint(t);
            Gizmos.DrawLine(prevPoint, nextPoint);
            prevPoint = nextPoint;
        }

        // Dibuja los 4 nodos por donde pasará el bicho
        for (int i = 0; i < points.Length; i++)
            Gizmos.DrawSphere(points[i].position, 0.08f);
    }
}
