using System;
using UnityEngine;

public class PeasumSkills : SkillController
{
    public enum PeaType { Ice, Fire, Special }

    #region Variables
    [Header("Guisante (0 cargas / toque rapido)")]
    [SerializeField] float peaDamage = 20f;
    [SerializeField, Min(0f)] float peaCooldown = 2f;
    [Tooltip("Tiempo sin poder actuar tras lanzarlo")]
    [SerializeField, Min(0f)] float peaLockTime = 0.3f;

    [Header("Combinaciones")]
    [Tooltip("Fuego despues de hielo")]
    [SerializeField, Min(0f)] float fireAfterIceMultiplier = 2f;
    [Tooltip("Hielo despues de fuego (ademas ralentiza)")]
    [SerializeField, Min(0f)] float iceAfterFireMultiplier = 0.5f;
    [SerializeField, Min(0f)] float specialMultiplier = 3f;
    [SerializeField, Min(0f)] float slowDuration = 3f;
    [Tooltip("Velocidad de las acciones del rival mientras dura: 0.5 = la mitad")]
    [SerializeField, Range(0.1f, 1f)] float slowFactor = 0.5f;

    [Header("Cambio de modo (mantener con 1-4 cargas)")]
    [SerializeField] PeaType startMode = PeaType.Ice;
    [SerializeField, Min(1)] int maxLevels = 4;
    [SerializeField, Min(0.1f)] float holdPerLevel = 0.5f;
    [Tooltip("Duracion del bufo. Indice = cargas gastadas (el 0 no se usa)")]
    [SerializeField] float[] buffDurationByLevel = { 0f, 4f, 6f, 8f, 12f };
    [Tooltip("Calor: multiplicador del dano que hace. Indice = cargas gastadas")]
    [SerializeField] float[] heatAttackByLevel = { 1f, 1.25f, 1.5f, 1.75f, 2f };
    [Tooltip("Frio: multiplicador del dano que recibe. Indice = cargas gastadas")]
    [SerializeField] float[] coldDefenseByLevel = { 1f, 0.8f, 0.7f, 0.6f, 0.5f };
    [Tooltip("Tiempo sin poder actuar tras cambiar de modo")]
    [SerializeField, Min(0f)] float switchLockTime = 0.3f;

    [Header("Ultimate (5 cargas)")]
    [Tooltip("Caladas: cada una mete un guisante en la recamara")]
    [SerializeField, Min(1)] int puffs = 10;
    [SerializeField, Min(0.05f)] float puffInterval = 0.25f;
    [Tooltip("Segundos entre disparos al vaciar la recamara")]
    [SerializeField, Min(0.02f)] float shotInterval = 0.15f;
    [Tooltip("Dano base de cada guisante, antes de combinaciones")]
    [SerializeField] float ultimatePeaDamage = 55f;
    [SerializeField, Range(0f, 1f)] float fireChance = 0.4f;
    [Tooltip("Lo que falta hasta 1 es la probabilidad del especial")]
    [SerializeField, Range(0f, 1f)] float iceChance = 0.4f;
    [Tooltip("Si esta activo, un golpe limpio cancela la ultimate (y pierdes las 5 cargas)")]
    [SerializeField] bool ultimateInterruptible = false;

    [Header("Proyectiles (vacio = golpe instantaneo)")]
    [SerializeField] Projectile icePrefab;
    [SerializeField] Projectile firePrefab;
    [SerializeField] Projectile specialPrefab;
    [Tooltip("Vacio = el Projectile Origin del Fighter")]
    [SerializeField] Transform peaOrigin;
    [SerializeField] float peaSpeed = 25f;

    [Header("Visuales opcionales")]
    [Tooltip("Activos mientras el modo es frio")]
    [SerializeField] GameObject[] coldVisuals;
    [Tooltip("Activos mientras el modo es calor")]
    [SerializeField] GameObject[] heatVisuals;
    [Tooltip("Humo del cigarro: activo mientras carga la recamara")]
    [SerializeField] GameObject[] smokeVisuals;

    [Header("Animator (vacio = no se usa)")]
    [Tooltip("Si se deja vacio busca el Animator en los hijos")]
    [SerializeField] Animator animator;
    [Tooltip("Bool: true mientras mantienes la habilidad")]
    [SerializeField] string chargingParameter = "Charging";
    [Tooltip("Bool: true en modo calor, false en modo frio")]
    [SerializeField] string heatParameter = "Heat";
    [Tooltip("Bool: true mientras da caladas")]
    [SerializeField] string smokingParameter = "Smoking";
    [SerializeField] string peaTrigger = "Pea";
    [SerializeField] string switchTrigger = "ModeSwitch";

    enum Phase { Idle, Holding, Casting, Smoking, Firing }

    Phase phase;
    PeaType mode;
    PeaType? lastPea;
    PeaType[] chamber;
    int loaded;
    int fired;

    int level;
    float holdTimer;
    float timer;
    double peaReadyAt;

    float buffTimer;
    float attackScale = 1f;
    float defenseScale = 1f;

    // Estado publico (UI, animacion)

    public PeaType Mode => mode;
    public int LoadedPeas => loaded - fired;
    public float PeaCooldownLeft => Mathf.Max(0f, (float)(peaReadyAt - Time.timeAsDouble));

    public event Action<PeaType> ModeChanged;
    public event Action<PeaType> PeaLoaded;

    public override bool SuperArmor =>
        !ultimateInterruptible && (phase == Phase.Smoking || phase == Phase.Firing);
    #endregion

    #region Awake
    protected override void Awake()
    {
        base.Awake();
        if (animator == null) animator = GetComponentInChildren<Animator>();
        SetSmoking(false);
    }

    void Start()
    {
        SetMode(startMode);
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

        if (charges == 0)
        {
            TryPea();
            return;
        }

        // 1-4 cargas: mantener cambia de modo. Si sueltas antes de la primera carga, es el guisante
        if (!fighter.BeginChannel()) return;

        phase = Phase.Holding;
        holdTimer = 0f;
        level = 0;
        SetBool(chargingParameter, true);
    }

    public override void OnSkillReleased()
    {
        if (phase != Phase.Holding) return;

        SetBool(chargingParameter, false);

        if (level > 0)
        {
            SwitchMode(level);
        }
        else
        {
            EndPhase();
            TryPea();
        }
    }

    public override void OnChannelInterrupted()
    {
        // Te golpean: se pierde lo que estuvieras preparando (las cargas gastadas no se devuelven)
        SetBool(chargingParameter, false);
        SetSmoking(false);
        phase = Phase.Idle;
    }
    #endregion

    #region Update
    void Update()
    {
        if (fighter == null) return;

        if (buffTimer > 0f)
        {
            buffTimer -= Time.deltaTime;
            if (buffTimer <= 0f) ClearBuffs();
        }

        float dt = Time.deltaTime * fighter.ActionSpeed;

        switch (phase)
        {
            case Phase.Holding:
                holdTimer += dt;
                while (holdTimer >= holdPerLevel)
                {
                    holdTimer -= holdPerLevel;

                    if (level >= maxLevels || !fighter.TrySpendUses(1))
                    {
                        holdTimer = 0f;   // tope o sin barra: espera a que sueltes
                        break;
                    }
                    level++;
                }
                break;

            case Phase.Casting:
                timer -= dt;
                if (timer <= 0f) EndPhase();
                break;

            case Phase.Smoking:
                timer -= dt;
                while (timer <= 0f && phase == Phase.Smoking) LoadPea();
                break;

            case Phase.Firing:
                timer -= dt;
                while (timer <= 0f && phase == Phase.Firing) FireFromChamber();
                break;
        }
    }

    void EndPhase()
    {
        phase = Phase.Idle;
        fighter.EndChannel();
    }
    #endregion

    #region Peas
    bool TryPea()
    {
        if (Time.timeAsDouble < peaReadyAt) return false;
        if (!fighter.BeginChannel()) return false;

        phase = Phase.Casting;
        timer = peaLockTime;
        peaReadyAt = Time.timeAsDouble + peaCooldown;

        LaunchPea(mode, peaDamage * attackScale);
        return true;
    }

    void LaunchPea(PeaType type, float baseDamage)
    {
        float damage = baseDamage;
        bool slows = false;

        if (type == PeaType.Special)
        {
            damage *= specialMultiplier;
        }
        else if (type == PeaType.Fire && lastPea == PeaType.Ice)
        {
            damage *= fireAfterIceMultiplier;
        }
        else if (type == PeaType.Ice && lastPea == PeaType.Fire)
        {
            damage *= iceAfterFireMultiplier;
            slows = true;
        }

        lastPea = type;
        Trigger(peaTrigger);

        Fighter rival = fighter.Rival;
        if (rival == null) return;

        Projectile prefab = type == PeaType.Fire ? firePrefab : type == PeaType.Ice ? icePrefab : specialPrefab;
        Transform aim = rival.AimPoint;
        if (prefab == null || aim == null)
        {
            HitWithPea(rival, damage, slows);
            return;
        }

        Transform origin = peaOrigin != null ? peaOrigin : fighter.ProjectileOrigin;
        Projectile pea = Instantiate(prefab, origin.position, origin.rotation);
        pea.Launch(aim, peaSpeed, () => HitWithPea(rival, damage, slows));
    }

    void HitWithPea(Fighter rival, float damage, bool slows)
    {
        if (rival == null) return;

        var hit = new HitData(fighter, damage, 0f, isSkill: true, parryable: true, kind: AttackKind.Ranged);

        // La ralentizacion solo entra si el golpe es limpio
        if (rival.ReceiveHit(hit) == BlockResult.None && slows)
            rival.ApplySlow(slowFactor, slowDuration);
    }
    #endregion

    #region Modes
    void SwitchMode(int spent)
    {
        phase = Phase.Casting;
        timer = switchLockTime;

        SetMode(mode == PeaType.Fire ? PeaType.Ice : PeaType.Fire);
        Trigger(switchTrigger);

        ClearBuffs();
        buffTimer = At(buffDurationByLevel, spent);

        if (mode == PeaType.Fire)
        {
            attackScale = At(heatAttackByLevel, spent, 1f);
            fighter.ApplyBuff(Fighter.StatusEffect.AttackUp, buffTimer);
        }
        else
        {
            defenseScale = At(coldDefenseByLevel, spent, 1f);
            fighter.ApplyBuff(Fighter.StatusEffect.DefenseUp, buffTimer);
        }
    }

    void SetMode(PeaType value)
    {
        mode = value;
        SetActive(coldVisuals, mode == PeaType.Ice);
        SetActive(heatVisuals, mode == PeaType.Fire);
        SetBool(heatParameter, mode == PeaType.Fire);
        ModeChanged?.Invoke(mode);
    }

    void ClearBuffs()
    {
        buffTimer = 0f;
        attackScale = 1f;
        defenseScale = 1f;
        fighter.ClearBuff(Fighter.StatusEffect.AttackUp);
        fighter.ClearBuff(Fighter.StatusEffect.DefenseUp);
    }

    public override float ModifyAttackDamage(AttackKind kind, float baseDamage) => baseDamage * attackScale;

    public override float ModifyIncomingDamage(in HitData hit, float damage) => damage * defenseScale;
    #endregion

    #region Ultimate
    void StartUltimate()
    {
        if (!fighter.BeginChannel()) return;
        fighter.TrySpendUses(fighter.MaxSkillUses);

        chamber = new PeaType[puffs];
        loaded = 0;
        fired = 0;

        phase = Phase.Smoking;
        timer = puffInterval;
        fighter.ResetCombatTriggers();
        SetSmoking(true);
    }

    void LoadPea()
    {
        float roll = UnityEngine.Random.value;
        PeaType type = roll < fireChance ? PeaType.Fire
                     : roll < fireChance + iceChance ? PeaType.Ice
                     : PeaType.Special;

        chamber[loaded++] = type;
        PeaLoaded?.Invoke(type);

        if (loaded < chamber.Length)
        {
            timer += puffInterval;
            return;
        }

        SetSmoking(false);
        phase = Phase.Firing;
        timer = shotInterval;
    }

    void FireFromChamber()
    {
        LaunchPea(chamber[fired++], ultimatePeaDamage);

        if (fired < chamber.Length) timer += shotInterval;
        else EndPhase();
    }
    #endregion

    #region Modifiers/Utilities
    public override void ResetState()
    {
        phase = Phase.Idle;
        fighter.EndChannel();
        peaReadyAt = 0;
        lastPea = null;
        loaded = fired = 0;
        ClearBuffs();
        SetBool(chargingParameter, false);
        SetSmoking(false);
        SetMode(startMode);
    }

    void SetSmoking(bool value)
    {
        SetActive(smokeVisuals, value);
        SetBool(smokingParameter, value);
    }

    static void SetActive(GameObject[] objects, bool value)
    {
        if (objects == null) return;
        foreach (GameObject go in objects)
            if (go != null) go.SetActive(value);
    }

    void SetBool(string parameter, bool value)
    {
        if (animator != null && !string.IsNullOrEmpty(parameter)) animator.SetBool(parameter, value);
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
    #endregion
}
