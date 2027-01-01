using System.Collections.Generic;
using UnityEngine;

public class HitParticlesController : MonoBehaviour
{
    [Header("Jugadores")]
    [SerializeField] Fighter playerLeft;
    [SerializeField] Fighter playerRight;
    [SerializeField] bool autoFindFighters = true;

    [Header("Prefabs")]
    [SerializeField] ParticleSystem plantHitParticlesPrefab;
    [SerializeField] ParticleSystem parryParticlesPrefab;

    [Header("Spawn y Dirección")]
    [SerializeField] Vector3 fallbackOffset = new Vector3(0f, 1.1f, 0f);
    [SerializeField] float spreadAngle = 35f;
    [SerializeField] float minDamageForParticles = 0f;
    [SerializeField, Min(0f)] float minCooldownPerFighter = 0.05f;
    [SerializeField] bool scaleCountByDamage = false;
    [SerializeField, Min(1)] int baseBurstCount = 10;
    [SerializeField, Min(1)] int maxBurstCount = 24;

    [Header("DEMAS")]
    [SerializeField] bool ignoreDamageOverTime = true;
    [SerializeField] bool spawnOnBlocked = false;

    

    private readonly Dictionary<Fighter, double> lastSpawnTime = new Dictionary<Fighter, double>();

    void OnEnable()
    {
        if (autoFindFighters && (playerLeft == null || playerRight == null))
            TryAutoFindFighters();

        Subscribe(true);
    }

    void OnDisable()
    {
        Subscribe(false);
    }

    public void BindFighters(Fighter left, Fighter right)
    {
        Subscribe(false);
        playerLeft = left;
        playerRight = right;
        if (isActiveAndEnabled) Subscribe(true);
    }

    void TryAutoFindFighters()
    {
        Fighter[] fighters = FindObjectsByType<Fighter>();
        foreach (Fighter f in fighters)
        {
            if (f == null) continue;
            if (f.isLeftPlayer && playerLeft == null) playerLeft = f;
            else if (!f.isLeftPlayer && playerRight == null) playerRight = f;
        }
    }

    void Subscribe(bool attach)
    {
        AttachFighter(playerLeft, attach);
        AttachFighter(playerRight, attach);
    }

    void AttachFighter(Fighter fighter, bool attach)
    {
        if (fighter == null) return;
        fighter.HitReceived -= OnHitReceived;
        if (attach) fighter.HitReceived += OnHitReceived;
    }

    void OnHitReceived(HitReport report)
    {
        Fighter victim = report.Victim;
        if (victim == null) return;
        if (ignoreDamageOverTime && report.IsDamageOverTime) return;
        if (report.Result == BlockResult.Ignored) return;
        if (report.Result == BlockResult.Blocked && !spawnOnBlocked) return;

        bool isParry = report.Result == BlockResult.Parried;
        if (!isParry && report.FinalDamage < minDamageForParticles) return;

        double now = Time.unscaledTimeAsDouble;
        if (!isParry && lastSpawnTime.TryGetValue(victim, out double prev) && now - prev < minCooldownPerFighter)
            return;

        lastSpawnTime[victim] = now;

        ParticleSystem prefab = isParry && parryParticlesPrefab != null
            ? parryParticlesPrefab
            : plantHitParticlesPrefab;

        if (prefab == null) return;

        Vector3 spawnPos = victim.AimPoint != null
            ? victim.AimPoint.position
            : victim.transform.position + fallbackOffset;

        Vector3 dir = Vector3.up;
        if (report.Source is Component sourceComp)
        {
            Vector3 delta = spawnPos - sourceComp.transform.position;
            delta.y = Mathf.Max(delta.y, 0.15f);
            if (delta.sqrMagnitude > 0.0001f)
                dir = delta.normalized;
        }

        Quaternion rot = Quaternion.LookRotation(dir);
        if (spreadAngle > 0f)
            rot *= Quaternion.Euler(
                Random.Range(-spreadAngle * 0.4f, spreadAngle * 0.4f),
                Random.Range(-spreadAngle, spreadAngle),
                0f
            );

        ParticleSystem instance = Instantiate(prefab, spawnPos, rot);

        if (scaleCountByDamage && !isParry)
        {
            int count = Mathf.Clamp(
                Mathf.RoundToInt(baseBurstCount + report.FinalDamage * 0.35f),
                baseBurstCount,
                maxBurstCount
            );
            var emission = instance.emission;
            if (emission.burstCount > 0)
            {
                var burst = emission.GetBurst(0);
                burst.count = count;
                emission.SetBurst(0, burst);
            }
        }

        var main = instance.main;
        main.useUnscaledTime = true;
        instance.Play();

        float life = main.duration + main.startLifetime.constantMax + 0.5f;
        Destroy(instance.gameObject, life);


        // Debug.Log($"[HitParticles] vic={victim.name} parry={isParry} dmg={report.FinalDamage} pos={spawnPos}");
    }
    
}