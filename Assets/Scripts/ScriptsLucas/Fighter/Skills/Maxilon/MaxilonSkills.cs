using System;
using System.Collections.Generic;
using UnityEngine;

public class MaxilonSkills : SkillController
{
    #region Variables
    [Header("Invocar bichos (0 cargas)")]
    [Tooltip("Vacio = lo busca en la escena")]
    [SerializeField] BugSpawner spawner;
    [SerializeField, Min(0)] int ownBugs = 5;
    [SerializeField, Min(0)] int rivalBugs = 2;
    [Tooltip("Segundos entre un bicho y el siguiente")]
    [SerializeField, Min(0.1f)] float summonInterval = 1f;
    [Tooltip("Tiempo del eructo en el que no puede hacer otra cosa")]
    [SerializeField] float burpLockTime = 0.8f;

    [Header("Modo caza")]
    [SerializeField] Transform cloudLeft;
    [SerializeField] Transform cloudRight;
    [SerializeField] Transform cloudTop;
    [Tooltip("Radio de cada nube: los bichos dentro de este radio se pueden comer")]
    [SerializeField, Min(0.1f)] float cloudRadius = 1.2f;
    [Tooltip("Objetos de las nubes de olor: se activan en modo caza")]
    [SerializeField] GameObject[] cloudVisuals;
    [Tooltip("Segundos manteniendo la habilidad para salir del modo caza")]
    [SerializeField, Min(0.1f)] float exitHuntHold = 0.5f;
    [Tooltip("Cargas que da cada bicho comido")]
    [SerializeField, Min(0f)] float barPerBug = 1f;

    [Header("Modo caza: pasadas de los bichos")]
    [Tooltip("Velocidad a la que atraviesan la nube (mas lento = mas facil comerselos)")]
    [SerializeField, Min(0.1f)] float crossSpeed = 4f;
    [Tooltip("Segundos entre pasadas de cada bicho (minimo y maximo)")]
    [SerializeField, Min(0.1f)] float crossIntervalMin = 1f;
    [SerializeField, Min(0.1f)] float crossIntervalMax = 3f;
    [Tooltip("Distancia fuera de la nube donde empieza y acaba la pasada")]
    [SerializeField, Min(0f)] float crossMargin = 0.8f;
    [Tooltip("Inclinacion maxima de la pasada respecto a la horizontal (grados)")]
    [SerializeField, Range(0f, 80f)] float crossMaxAngle = 30f;

    [Header("Escupitajo (1-4 cargas)")]
    [Tooltip("Prefab del escupitajo (con el componente Projectile). Vacio = efecto instantaneo")]
    [SerializeField] Projectile spitPrefab;
    [Tooltip("Boca de Maxilon. Vacio = el Projectile Origin del Fighter. Tambien es donde vuelan los bichos que se come")]
    [SerializeField] Transform mouthPoint;
    [SerializeField] float spitSpeed = 25f;
    [SerializeField, Min(1)] int maxLevels = 4;
    [SerializeField, Min(0.1f)] float holdPerLevel = 0.5f;
    [Tooltip("Segundos de stun al rival. Indice = nivel (el 0 no se usa)")]
    [SerializeField] float[] stunByLevel = { 0f, 1f, 2f, 3f, 4f };
    [Tooltip("Dano del escupitajo (0 = solo el stun)")]
    [SerializeField] float spitDamage = 0f;
    [SerializeField] float spitLockTime = 0.4f;

    [Header("Ultimate (5 cargas): bola de bichos")]
    [Tooltip("Prefab de la bola gigante (con el componente Projectile). Vacio = impacto instantaneo")]
    [SerializeField] Projectile giantBallPrefab;
    [SerializeField] float ballSpeed = 15f;
    [Tooltip("Segundos de preparacion antes de lanzarla")]
    [SerializeField] float ultimateWindup = 0.8f;
    [SerializeField, Min(1)] int swarmBugs = 10;
    [SerializeField] float swarmDpsPerBug = 20f;
    [SerializeField] float swarmDuration = 10f;
    [Tooltip("Boton con el que el rival se quita los bichos de encima")]
    [SerializeField] AttackKind swarmShakeButton = AttackKind.Melee;
    [Tooltip("Bichos que se quita el rival por pulsacion")]
    [SerializeField, Min(1)] int bugsRemovedPerPress = 1;
    [Tooltip("Se ocultan durante la ultimate (p. ej. las babas)")]
    [SerializeField] Renderer[] hideDuringUltimate;
    [Tooltip("Segundos que siguen ocultos desde que empieza la ultimate")]
    [SerializeField, Min(0f)] float hiddenDuringUltimateTime = 1.2f;

    [Header("Animator (vacio = no se usa)")]
    [Tooltip("Si se deja vacio busca el Animator en los hijos")]
    [SerializeField] Animator animator;
    [Tooltip("Bool: true mientras esta en modo caza")]
    [SerializeField] string huntingParameter = "Hunting";
    [Tooltip("Bool: true mientras mantienes la habilidad cargando el escupitajo")]
    [SerializeField] string chargingParameter = "Charging";
    [SerializeField] string burpTrigger = "Burp";
    [SerializeField] string eatLeftTrigger = "EatLeft";
    [SerializeField] string eatRightTrigger = "EatRight";
    [SerializeField] string eatUpTrigger = "EatUp";
    [SerializeField] string spitTrigger = "Spit";
    [SerializeField] string ultimateTrigger = "UltimateThrow";

    enum Phase { Idle, Holding, Casting, UltimateWindup }

    Phase phase;
    int level;
    float holdTimer;
    float timer;
    float showHiddenAt = -1f;

    bool hunting;
    bool exitHolding;
    float exitTimer;
    float summonBlockedUntil;   // Time.time

    readonly List<IDamageable> bugBuffer = new List<IDamageable>();
    readonly Dictionary<Bug, float> nextCross = new Dictionary<Bug, float>();   // bicho -> cuando hace su proxima pasada
    readonly List<Bug> deadBuffer = new List<Bug>();

    // Estado publico (UI)

    public bool Hunting => hunting;
    public int Level => level;

    public event Action<bool> HuntingChanged;
    public event Action<int> BugsEaten;

    public override Transform BugCatchPoint =>
        mouthPoint != null ? mouthPoint : (fighter != null ? fighter.ProjectileOrigin : null);
    
    public override bool SuperArmor => phase == Phase.UltimateWindup;
    #endregion

    #region Awake
    protected override void Awake()
    {
        base.Awake();
        if (animator == null) animator = GetComponentInChildren<Animator>();
        if (animator == null && fighter != null) animator = fighter.CharacterAnimator;
        SetCloudVisuals(false);
    }
    #endregion

    #region Input
    // En modo caza la pulsacion ya cuenta para salir del modo
    public override bool BuffersSkillPress => !hunting;

    public override void OnSkillPressed()
    {
        if (fighter == null) return;

        // En modo caza, mantener la habilidad sirve para salir
        if (hunting)
        {
            // Con la barra llena la ultimate sale al momento (antes solo empezaba a salir del modo caza)
            if (fighter.CanAct && fighter.SkillBar + 0.0001f >= fighter.MaxSkillUses)
            {
                ExitHunt();
                StartUltimate();
                return;
            }

            exitHolding = true;
            exitTimer = 0f;
            return;
        }

        if (phase != Phase.Idle || !fighter.CanAct) return;

        int charges = Mathf.FloorToInt(fighter.SkillBar + 0.0001f);

        if (charges >= fighter.MaxSkillUses)
        {
            StartUltimate();
            return;
        }

        if (charges == 0)
        {
            TrySummon();
            return;
        }

        // 1-4 cargas: empieza a mantener para cargar el escupitajo.
        if (!fighter.BeginChannel()) return;

        phase = Phase.Holding;
        holdTimer = 0f;
        level = 0;
        SetCharging(true);
    }

    public override void OnSkillReleased()
    {
        if (hunting)
        {
            exitHolding = false;
            return;
        }

        if (phase != Phase.Holding) return;

        SetCharging(false);

        if (level > 0)
        {
            Spit(level);
            level = 0;
        }
        else
        {
            EndPhase();      
        }
    }

    public override bool InterceptAttack(AttackKind kind)
    {
        if (!hunting) return false;
        EatCloud(SideCloudIndex(towardRival: kind == AttackKind.Melee));
        return true;
    }

    public override bool InterceptBlockPress()
    {
        if (!hunting) return false;
        EatCloud(2);
        return true;
    }

    public override void OnChannelInterrupted()
    {
        // Te golpean: lo que estuvieras preparando se pierde (las cargas gastadas no se devuelven)
        if (phase == Phase.Holding)
        {
            SetCharging(false);
            level = 0;
        }

        phase = Phase.Idle;
    }
    #endregion

    #region Update
    void Update()
    {
        if (fighter == null) return;

        if (showHiddenAt > 0f && Time.time >= showHiddenAt)
        {
            showHiddenAt = -1f;
            SetUltimateHidden(false);
        }

        float dt = Time.deltaTime * fighter.ActionSpeed;

        switch (phase)
        {
            case Phase.Holding:
                holdTimer += dt;
                while (phase == Phase.Holding && holdTimer >= holdPerLevel)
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

            case Phase.UltimateWindup:
                timer -= dt;
                if (timer <= 0f)
                {
                    LaunchBall();
                    EndPhase();
                }
                break;
        }

        if (hunting)
        {
            ScheduleCrossings();

            // Sale solo cuando ya han salido todos los bichos invocados y no queda ninguno vivo
            if (Time.time >= summonBlockedUntil && spawner != null && spawner.AliveFor(fighter) == 0)
                ExitHunt();
            else if (exitHolding)
            {
                exitTimer += Time.deltaTime;
                if (exitTimer >= exitHuntHold) ExitHunt();
            }
        }
    }

    void EndPhase()
    {
        phase = Phase.Idle;
        fighter.EndChannel();
    }
    #endregion

    #region Summon & Hunt
    bool TrySummon()
    {
        if (hunting || Time.time < summonBlockedUntil) return false;

        if (spawner == null) spawner = FindAnyObjectByType<BugSpawner>();
        if (spawner == null) return false;

        // Hasta que no haya bichos en pantalla no se puede volver a invocar
        if (spawner.AliveTotal > 0) return false;

        if (!fighter.BeginChannel()) return false;

        phase = Phase.Casting;
        timer = burpLockTime;
        Trigger(burpTrigger);

        spawner.SummonBugs(fighter, ownBugs, summonInterval);
        if (fighter.Rival != null) spawner.SummonBugs(fighter.Rival, rivalBugs, summonInterval);

        // Hasta que hayan salido todos (el ultimo sale a los N-1 intervalos)
        summonBlockedUntil = Time.time + Mathf.Max(ownBugs, rivalBugs) * summonInterval + 0.1f;

        EnterHunt();
        return true;
    }

    void EnterHunt()
    {
        hunting = true;
        exitHolding = false;
        nextCross.Clear();
        SetCloudVisuals(true);
        SetBool(huntingParameter, true);
        HuntingChanged?.Invoke(true);
    }

    void ExitHunt()
    {
        hunting = false;
        exitHolding = false;
        nextCross.Clear();   // los que esten a mitad de pasada la terminan y vuelven a su sitio

        SetCloudVisuals(false);
        SetBool(huntingParameter, false);
        HuntingChanged?.Invoke(false);
    }

    Transform CloudAt(int index) => index == 0 ? cloudLeft : index == 1 ? cloudRight : cloudTop;
    int SideCloudIndex(bool towardRival)
    {
        if (cloudLeft == null) return 1;
        if (cloudRight == null) return 0;

        float me = fighter.transform.position.x;
        float rivalDir = fighter.Rival != null
            ? Mathf.Sign(fighter.Rival.transform.position.x - me)
            : (fighter.isLeftPlayer ? 1f : -1f);

        bool leftCloudTowardRival = Mathf.Sign(cloudLeft.position.x - me) == rivalDir;
        return leftCloudTowardRival == towardRival ? 0 : 1;
    }

    Transform RandomCloud()
    {
        int start = UnityEngine.Random.Range(0, 3);
        for (int i = 0; i < 3; i++)
        {
            Transform cloud = CloudAt((start + i) % 3);
            if (cloud != null) return cloud;
        }
        return null;
    }

    void ScheduleCrossings()
    {
        // Olvida los bichos que ya no existen
        deadBuffer.Clear();
        foreach (var kv in nextCross) if (kv.Key == null) deadBuffer.Add(kv.Key);
        foreach (var dead in deadBuffer) nextCross.Remove(dead);

        fighter.CollectBugs(bugBuffer);
        foreach (var d in bugBuffer)
        {
            if (!(d is Bug bug) || bug == null || !bug.CanCross) continue;

            if (!nextCross.TryGetValue(bug, out float at))
            {
                // Bicho nuevo: su primera pasada llega pronto
                nextCross[bug] = Time.time + UnityEngine.Random.Range(0f, crossIntervalMin);
                continue;
            }
            if (Time.time < at) continue;

            Transform cloud = RandomCloud();
            if (cloud == null) return;

            // Linea casi horizontal que atraviesa la nube por el centro
            Vector3 dir = UnityEngine.Random.value < 0.5f ? Vector3.right : Vector3.left;
            dir = Quaternion.Euler(0f, 0f, UnityEngine.Random.Range(-crossMaxAngle, crossMaxAngle)) * dir;
            float reach = cloudRadius + crossMargin;

            if (bug.CrossThrough(cloud.position - dir * reach, cloud.position + dir * reach, crossSpeed))
                nextCross[bug] = Time.time + UnityEngine.Random.Range(crossIntervalMin, Mathf.Max(crossIntervalMin, crossIntervalMax));
        }
    }

    void EatCloud(int index)
    {
        Transform cloud = CloudAt(index);
        if (cloud == null || !fighter.InputEnabled) return;

        Trigger(index == 0 ? eatLeftTrigger : index == 1 ? eatRightTrigger : eatUpTrigger);

        fighter.CollectBugs(bugBuffer);
        float sqrRadius = cloudRadius * cloudRadius;
        int eaten = 0;

        foreach (var d in bugBuffer)
        {
            if (!(d is Bug bug) || bug == null) continue;
            if ((bug.transform.position - cloud.position).sqrMagnitude > sqrRadius) continue;

            nextCross.Remove(bug);
            bug.Eat(fighter);   // vuela a la boca
            eaten++;
        }

        if (eaten == 0) return;

        fighter.AddBar(eaten * barPerBug);
        BugsEaten?.Invoke(eaten);
    }
    #endregion

    #region Spit
    void Spit(int spitLevel)
    {
        // Mantiene el bloqueo un momento tras escupir
        phase = Phase.Casting;
        timer = spitLockTime;
        Trigger(spitTrigger);

        Fighter rival = fighter.Rival;
        if (rival == null) return;

        float stun = At(stunByLevel, spitLevel);
        Transform aim = rival.AimPoint;

        if (spitPrefab == null || aim == null)
        {
            HitWithSpit(rival, stun);
            return;
        }

        Transform origin = mouthPoint != null ? mouthPoint : fighter.ProjectileOrigin;
        Projectile spit = Instantiate(spitPrefab, origin.position, origin.rotation);
        spit.Launch(aim, spitSpeed, () => HitWithSpit(rival, stun));
    }

    void HitWithSpit(Fighter rival, float stun)
    {
        if (rival == null) return;
        rival.ReceiveHit(new HitData(fighter, spitDamage, stun, isSkill: true, parryable: true, kind: AttackKind.Ranged));
    }
    #endregion

    #region Ultimate
    void StartUltimate()
    {
        if (!fighter.BeginChannel()) return;
        fighter.TrySpendUses(fighter.MaxSkillUses);

        phase = Phase.UltimateWindup;
        timer = ultimateWindup;
        fighter.ResetCombatTriggers();
        Trigger(ultimateTrigger);
        SetUltimateHidden(true);
        showHiddenAt = Time.time + hiddenDuringUltimateTime;
    }

    void LaunchBall()
    {
        Fighter rival = fighter.Rival;
        if (rival == null) return;

        Transform aim = rival.AimPoint;
        if (giantBallPrefab == null || aim == null)
        {
            BallImpact(rival);
            return;
        }

        Transform origin = mouthPoint != null ? mouthPoint : fighter.ProjectileOrigin;
        Projectile ball = Instantiate(giantBallPrefab, origin.position, origin.rotation);
        ball.Launch(aim, ballSpeed, () => BallImpact(rival));
    }

    void BallImpact(Fighter rival)
    {
        if (rival == null) return;

        // Si lo bloquean o parrean no hay enjambre
        var hit = new HitData(fighter, 0f, 0f, isSkill: true, parryable: true,
                              kind: AttackKind.Ranged, interrupts: false);

        if (rival.ReceiveHit(hit) == BlockResult.None)
            rival.ApplySwarm(fighter, swarmBugs, swarmDpsPerBug, swarmDuration,
                             swarmShakeButton, bugsRemovedPerPress);
    }
    #endregion

    #region Modifiers/Utilities
    public override void ResetState()
    {
        if (hunting) ExitHunt();

        phase = Phase.Idle;
        fighter.EndChannel();
        level = 0;
        summonBlockedUntil = 0f;
        SetCharging(false);
        showHiddenAt = -1f;
        SetUltimateHidden(false);
    }
    void SetUltimateHidden(bool hidden)
    {
        if (hideDuringUltimate == null) return;
        foreach (Renderer r in hideDuringUltimate)
            if (r != null) r.enabled = !hidden;
    }

    void SetCloudVisuals(bool on)
    {
        if (cloudVisuals == null) return;
        foreach (var go in cloudVisuals)
            if (go != null) go.SetActive(on);
    }

    void SetCharging(bool value) => SetBool(chargingParameter, value);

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