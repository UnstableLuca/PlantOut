using System;
using System.Collections;
using UnityEngine;

public class ArandinoSkills : SkillController
{
    #region Variables
    [Header("Palillo (0 cargas / toque rapido)")]
    [Tooltip("Prefab del palillo (con el componente Projectile). Vacio = el efecto es instantaneo")]
    [SerializeField] Projectile toothpickPrefab;
    [Tooltip("Boca de Arandino. Vacio = el Projectile Origin del Fighter")]
    [SerializeField] Transform mouthPoint;
    [SerializeField] float toothpickSpeed = 25f;
    [SerializeField] float slowDuration = 2f;
    [Tooltip("Velocidad de las acciones del rival mientras dura: 0.5 = la mitad")]
    [SerializeField, Range(0.1f, 1f)] float slowFactor = 0.5f;
    [SerializeField] float toothpickCooldown = 4f;
    [Tooltip("Tiempo que Arandino no puede hacer otra cosa tras lanzarlo")]
    [SerializeField] float toothpickLockTime = 0.5f;

    [Header("Arandanos (mantener con 1-4 cargas)")]
    [SerializeField, Min(1)] int maxBerries = 4;
    [SerializeField, Min(0.1f)] float holdPerBerry = 0.5f;
    [Tooltip("Dano segun arandanos lanzados. Indice = numero de arandanos (el 0 no se usa)")]
    [SerializeField] float[] damageByBerries = { 0f, 20f, 40f, 80f, 120f };
    [Tooltip("Stun del rival en segundos. Indice = numero de arandanos (el 0 no se usa)")]
    [SerializeField] float[] stunByBerries = { 0f, 0f, 0f, 0.5f, 1f };
    [Tooltip("Segundos de comba hasta que los arandanos salen disparados")]
    [SerializeField] float swingLaunchDelay = 0.35f;
    [Tooltip("Duracion total del movimiento (Arandino no puede actuar)")]
    [SerializeField] float swingDuration = 0.8f;
    [Tooltip("Prefab del arandano volador (con el componente Projectile). Vacio = golpe instantaneo")]
    [SerializeField] Projectile berryPrefab;
    [Tooltip("Cabeza de Arandino. Vacio = el Projectile Origin del Fighter")]
    [SerializeField] Transform berryOrigin;
    [SerializeField] float berrySpeed = 20f;
    [Tooltip("Segundos entre un arandano y el siguiente al lanzarlos")]
    [SerializeField, Min(0f)] float berryStagger = 0.06f;

    [Header("Ultimate (5 cargas)")]
    [SerializeField] float ultimateDamage = 800f;
    [Tooltip("Segundos que tardan los arandanos en hacerse gigantes antes de explotar")]
    [SerializeField] float ultimateGrowTime = 2f;
    [SerializeField] float ultimateHitstun = 0.5f;
    [Tooltip("Stun propio al explotar, mientras vuelven a crecer")]
    [SerializeField] float selfStunDuration = 4f;
    [Tooltip("Si esta activo, un golpe limpio mientras crecen cancela la ultimate (y pierdes las 5 cargas)")]
    [SerializeField] bool ultimateInterruptible = true;

    [Header("Animator (vacio = no se usa)")]
    [Tooltip("Si se deja vacio busca el Animator en los hijos")]
    [SerializeField] Animator animator;
    [Tooltip("Int: arandanos crecidos (0-4)")]
    [SerializeField] string berriesParameter = "Berries";
    [Tooltip("Bool: true mientras mantienes la habilidad cargando arandanos")]
    [SerializeField] string toothpickTrigger = "Toothpick";
    [SerializeField] string ultimateTrigger = "Ultimate";
    [SerializeField] string launchTrigger = "BerryLaunch";
    [Tooltip("Delay entre que se lanza la animación hasta que se lanza el proyectil")]
    [SerializeField] private float toothpickDelay = 0.5f;
    [Tooltip("Delay entre que se lanza la animación hasta que se lanza el proyectil")]
    [SerializeField] private float berryDelay = 0.8f;

    enum Phase { Idle, Launching, Casting, Ultimate } // Swinging - hab rango, Launching - , Ultimate

    Phase phase;
    int berries;
    int swingBerries;
    float holdTimer;
    float timer;
    bool launched;
    double toothpickReadyAt;

    // Estado publico (UI, animacion)

    public int Berries => berries;
    public bool IsGrowingUltimate => phase == Phase.Ultimate;
    public float ToothpickCooldownLeft => Mathf.Max(0f, (float)(toothpickReadyAt - Time.timeAsDouble));

    public event Action<int> BerriesChanged;
    public event Action UltimateExploded;

    public override bool SuperArmor => phase == Phase.Ultimate && !ultimateInterruptible;
    #endregion

    #region Awake
    protected override void Awake()
    {
        base.Awake();
        if (animator == null) animator = GetComponentInChildren<Animator>();
        if (animator == null && fighter != null) animator = fighter.CharacterAnimator;
    }
    #endregion

    #region Input
    public override void OnSkillPressed()
    {
        if (fighter == null || phase != Phase.Idle || !fighter.CanAct) return;

        int charges = Mathf.FloorToInt(fighter.SkillBar + 0.0001f);

        if (charges >= fighter.MaxSkillUses)
        {
            StartUltimate();
            return;
        }

        // Sin cargas: directo al palillo
        if (charges == 0)
        {
            TryToothpick();
            return;
        }

        TryLaunching(charges);
    }
    #endregion

    #region Update
    void Update()
    {
        if (fighter == null) return;

        float dt = Time.deltaTime * fighter.ActionSpeed;   // ralentizado = todo tarda mas

        switch (phase)
        {
            case Phase.Casting:
                timer -= dt;
                if (timer <= 0f) EndPhase();
                break;
        }
    }

    void EndPhase()
    {
        phase = Phase.Idle;
        fighter.EndChannel();
    }
    #endregion

    #region Toothpick
    bool TryToothpick()
    {
        if (Time.timeAsDouble < toothpickReadyAt) return false;
        if (!fighter.BeginChannel()) return false;

        phase = Phase.Casting;
        timer = toothpickLockTime;
        toothpickReadyAt = Time.timeAsDouble + toothpickCooldown;
        Trigger(toothpickTrigger);

        StartCoroutine(ToothpickRoutine());
        return true;
    }

    IEnumerator ToothpickRoutine()
    {
        yield return WaitActionTime(toothpickDelay);
        
        Fighter rival = fighter.Rival;
        if (rival == null) yield break;   // lo lanzas al aire

        Transform aim = rival.AimPoint;
        if (toothpickPrefab == null || aim == null)
        {
            HitWithToothpick(rival);
            yield break;
        }

        Transform origin = mouthPoint != null ? mouthPoint : fighter.ProjectileOrigin;
        Projectile pick = Instantiate(toothpickPrefab, origin.position, origin.rotation);
        pick.Launch(aim, toothpickSpeed, () => HitWithToothpick(rival));
    }

    void HitWithToothpick(Fighter rival)
    {
        if (rival == null) return;

        // Sin dano y sin cortar la accion del rival: solo aplica la ralentizacion si entra limpio
        var hit = new HitData(fighter, 0f, 0f, isSkill: true, parryable: true,
                              kind: AttackKind.Ranged, interrupts: false);

        if (rival.ReceiveHit(hit) == BlockResult.None)
            rival.ApplySlow(slowFactor, slowDuration);
    }
    #endregion

    #region Berries
    bool TryLaunching(int berries)
    {
        if (!fighter.BeginChannel()) return false;

        fighter.TrySpendUses(berries);

        phase = Phase.Casting;
        timer = swingDuration;
        SetBerries(berries);
        Trigger(launchTrigger);

        StartCoroutine(BerriesRoutine(berries));
        return true;
    }

    IEnumerator BerriesRoutine(int amount)
    {
        yield return WaitActionTime(berryDelay);

        if (phase != Phase.Casting) yield break;

        LaunchBerries(amount);
    }

    void LaunchBerries(int amount)
    {
        float damage = At(damageByBerries, amount);
        float stun = At(stunByBerries, amount);

        SetBerries(0);   // los arandanos salen disparados

        Fighter rival = fighter.Rival;
        if (rival == null || amount <= 0) return;

        FlyBerries(amount, rival, damage, stun);
    }

    void HitWithBerries(Fighter rival, float damage, float stun)
    {
        if (rival == null) return;
        rival.ReceiveHit(new HitData(fighter, damage, stun, isSkill: true, parryable: true, kind: AttackKind.Ranged));
    }

    void FlyBerries(int amount, Fighter rival, float damage, float stun)
    {
        Transform aim = rival.AimPoint;
        if (berryPrefab == null || aim == null)
        {
            HitWithBerries(rival, damage, stun);
            return;
        }

        Transform origin = berryOrigin != null ? berryOrigin : fighter.ProjectileOrigin;

        for (int i = 0; i < amount; i++)
        {
            float offsetX = UnityEngine.Random.Range(-0.5f, 0.5f);
            float offsetY = UnityEngine.Random.Range(-0.0f, 0.5f);

            Projectile berry = Instantiate(berryPrefab, origin.position + new Vector3(offsetX, offsetY, 0f), origin.rotation);

            // El golpe (dano + stun) se aplica cuando llega el ultimo arandano
            berry.Launch(aim, berrySpeed, (i == amount - 1) ? (Action)(() => HitWithBerries(rival, damage, stun)) : null);
        }
    }
    #endregion

    #region Ultimate
    // ---- LA ULTI ES DARLE A UN BOTON Y SE ANIMA TODO DEL TIRON -----
    void StartUltimate()
    {
        if (!fighter.BeginChannel()) return;
        fighter.TrySpendUses(fighter.MaxSkillUses);

        phase = Phase.Ultimate;
        timer = ultimateGrowTime;
        Trigger(ultimateTrigger);

        StartCoroutine(ExplodeUltimate());
    }

    IEnumerator ExplodeUltimate()
    {
        yield return WaitActionTime(2.0f);
        
        phase = Phase.Idle;
        fighter.EndChannel();

        Fighter rival = fighter.Rival;
        if (rival != null)
            rival.ReceiveHit(new HitData(fighter, ultimateDamage, ultimateHitstun, isSkill: true, parryable: true));

        UltimateExploded?.Invoke();

        // El coste: Arandino queda aturdido mientras vuelven a crecer los arandanos
        fighter.Stun(selfStunDuration);

        yield return null;
    }
    #endregion

    #region Modifiers/Utilities
    public override void ResetState()
    {
        StopAllCoroutines();
        phase = Phase.Idle;
        fighter.EndChannel();
        toothpickReadyAt = 0;
        SetBerries(0);
    }

    void SetBerries(int value)
    {
        berries = Mathf.Clamp(value, 0, maxBerries);
        if (animator != null && !string.IsNullOrEmpty(berriesParameter))
            animator.SetInteger(berriesParameter, berries);
        BerriesChanged?.Invoke(berries);
    }

    void Trigger(string trigger)
    {
        if (animator != null && !string.IsNullOrEmpty(trigger)) animator.SetTrigger(trigger);
    }

    static float At(float[] values, int index, float fallback = 0f)
    {
        if (values == null || values.Length == 0) return fallback;
        return values[Mathf.Clamp(index, 0, values.Length - 1)];
    }

    IEnumerator WaitActionTime(float seconds)
    {
        float remaining = seconds;
        while (remaining > 0)
        {
            remaining -= Time.deltaTime * fighter.ActionSpeed;
            yield return null;
        }
    }
    #endregion
}