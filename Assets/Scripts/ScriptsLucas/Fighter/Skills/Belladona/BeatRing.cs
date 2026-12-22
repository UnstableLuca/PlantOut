using UnityEngine;

/// <summary>
/// Aro que se cierra sobre otro fijo: cuando se tocan es el pulso. Verde = a ritmo, rojo = fallo.
/// Se coloca en un hijo del prefab de Belladona.
/// </summary>
public class BeatRing : MonoBehaviour
{
    [Tooltip("Vacio = lo busca en los padres")]
    [SerializeField] BelladonaSkills belladona;
    [SerializeField] Material lineMaterial;
    [SerializeField, Min(0.01f)] float radius = 0.4f;
    [Tooltip("Tamano del aro movil al empezar cada pulso (veces el radio)")]
    [SerializeField, Min(1.1f)] float startScale = 2.5f;
    [SerializeField, Min(0.001f)] float width = 0.04f;
    [SerializeField] Color idleColor = new Color(1f, 1f, 1f, 0.6f);
    [SerializeField] Color ultimateColor = new Color(1f, 0.85f, 0.2f, 1f);
    [SerializeField] Color hitColor = new Color(0.3f, 1f, 0.4f, 1f);
    [SerializeField] Color missColor = new Color(1f, 0.25f, 0.25f, 1f);
    [SerializeField, Min(0f)] float flashTime = 0.2f;

    const int Points = 40;

    LineRenderer fixedRing;
    LineRenderer movingRing;
    Color flashColor;
    float flashUntil;

    void Awake()
    {
        if (belladona == null) belladona = GetComponentInParent<BelladonaSkills>();
        fixedRing = CreateRing("Fijo");
        movingRing = CreateRing("Movil");
        fixedRing.transform.localScale = Vector3.one * radius;
    }

    void OnEnable()
    {
        if (belladona != null) belladona.RhythmJudged += OnJudged;
    }

    void OnDisable()
    {
        if (belladona != null) belladona.RhythmJudged -= OnJudged;
    }

    void OnJudged(bool onBeat)
    {
        flashColor = onBeat ? hitColor : missColor;
        flashUntil = Time.time + flashTime;
    }

    void LateUpdate()
    {
        RhythmSystem rhythm = belladona != null ? belladona.Rhythm : null;
        fixedRing.enabled = movingRing.enabled = rhythm != null;
        if (rhythm == null) return;

        Camera cam = Camera.main;
        if (cam != null) transform.rotation = cam.transform.rotation;

        float progress = Mathf.Repeat(rhythm.Position, 1f);
        movingRing.transform.localScale = Vector3.one * (radius * Mathf.Lerp(startScale, 1f, progress));

        Color color = belladona.IsUltimate ? ultimateColor : idleColor;
        SetColor(fixedRing, Time.time < flashUntil ? flashColor : color);

        color.a *= progress;
        SetColor(movingRing, color);
    }

    LineRenderer CreateRing(string ringName)
    {
        var go = new GameObject(ringName);
        go.layer = gameObject.layer;
        go.transform.SetParent(transform, false);

        var line = go.AddComponent<LineRenderer>();
        line.useWorldSpace = false;
        line.loop = true;
        line.sharedMaterial = lineMaterial;
        line.widthMultiplier = width;
        line.shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.Off;
        line.receiveShadows = false;
        line.positionCount = Points;
        for (int i = 0; i < Points; i++)
        {
            float a = i * Mathf.PI * 2f / Points;
            line.SetPosition(i, new Vector3(Mathf.Cos(a), Mathf.Sin(a), 0f));
        }
        return line;
    }

    static void SetColor(LineRenderer line, Color color)
    {
        line.startColor = color;
        line.endColor = color;
    }
}
