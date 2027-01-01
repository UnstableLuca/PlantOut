using System.Collections;
using UnityEngine;

public class HitstopManager : MonoBehaviour
{
    public static HitstopManager Instance { get; private set; }

    [Header("Jugadores")]
    [SerializeField] Fighter playerLeft;
    [SerializeField] Fighter playerRight;

    [Header("Umbral de Hit")]
    [SerializeField] float minDamageForHitstop = 40f;
    [SerializeField] float parryDuration = 0.09f;
    [SerializeField] float strongHitDuration = 0.07f;
    [SerializeField] float skillHitDuration = 0.08f;
    [SerializeField, Range(0.01f, 0.5f)] float hitstopTimeScale = 0.05f;
    [SerializeField, Min(0f)] float cooldown = 0.12f;

    Coroutine routine;
    float savedTimeScale = 1f;
    bool active;
    double lastTriggerTime = -10.0;

    void Awake()
    {
        if (Instance != null && Instance != this) { Destroy(gameObject); return; }
        Instance = this;
    }

    void OnEnable()
    {
        if (playerLeft != null) playerLeft.HitReceived += OnHitReceived;
        if (playerRight != null) playerRight.HitReceived += OnHitReceived;
    }

    void OnDisable()
    {
        if (playerLeft != null) playerLeft.HitReceived -= OnHitReceived;
        if (playerRight != null) playerRight.HitReceived -= OnHitReceived;
    }

    void OnDestroy()
    {
        if (Instance == this) Instance = null;
        if (active) Time.timeScale = savedTimeScale;
    }

    public void BindFighters(Fighter left, Fighter right)
    {
        OnDisable();
        playerLeft = left;
        playerRight = right;
        if (isActiveAndEnabled) OnEnable();
    }

    private void OnHitReceived(HitReport report)
    {
        //Debug.Log($"[HS] Hit vic={report.Victim?.name} res={report.Result} dmg={report.FinalDamage} dot={report.IsDamageOverTime}");
        if (report.IsDamageOverTime) return;
        if (report.Result == BlockResult.Ignored) return;
        if (Time.unscaledTimeAsDouble - lastTriggerTime < cooldown) return;

        float duration = 0f;

        if (report.Result == BlockResult.Parried)
            duration = parryDuration;
        else if (report.Result == BlockResult.None && report.FinalDamage >= minDamageForHitstop)
            duration = report.IsSkill ? skillHitDuration : strongHitDuration;

        if (duration > 0f)
            Trigger(duration, hitstopTimeScale);
    }

    public void Trigger(float duration, float timeScale)
    {
        if (duration <= 0f) return;

        if (!active)
            savedTimeScale = Time.timeScale > 0f ? Time.timeScale : 1f;

        lastTriggerTime = Time.unscaledTimeAsDouble;

        if (routine != null) StopCoroutine(routine);
        routine = StartCoroutine(HitstopRoutine(duration, timeScale));
    }

    private IEnumerator HitstopRoutine(float duration, float timeScale)
    {
        active = true;
        Time.timeScale = timeScale;
        //Debug.Log($"[HS] START ts={Time.timeScale} dur={duration}");
        yield return new WaitForSecondsRealtime(duration);
        Time.timeScale = savedTimeScale;
        active = false;
        routine = null;
    }
}