using System;
using System.Collections;
using System.Collections.Generic;
using Unity.VisualScripting;
using UnityEngine;

public class Fighter : MonoBehaviour, IFighter
{
    #region Variables
    public enum FighterState { Idle, Acting, Blocking, Channeling, Stunned }

    public enum StatusEffect { Stun, AttackUp, DefenseUp, Slow, Swarm, Bleed }
    
    [Header("Identidad y Combate")]
    [SerializeField] Fighter rival;
    public bool isLeftPlayer = true;

    [Header("Referencias por defecto")]
    [SerializeField] Transform defaultAimPoint;
    [SerializeField] Transform defaultProjectileOrigin;

    [Header("Barra de energía")]
    [SerializeField, Min(1)] int maxSkillUses = 5;
    [SerializeField, Range(0f, 5f)] float skillBar = 0f;
    [Header("Buffer de entrada")]
    [Tooltip("Cuantas pulsaciones se guardan mientras la planta esta ocupada. 0 = sin buffer")]
    [SerializeField, Range(0, 5)] int inputBufferSize = 3;
    [Tooltip("Melee y rango no terminan hasta que acaba su clip")]
    [SerializeField] bool waitForAttackClip = true;
    [Header("Animacion de golpe")]
    [Tooltip("Tiempo minimo entre dos animaciones de golpe (evita que los ticks de una ulti la reinicien cada 0,1 s)")]
    [SerializeField, Min(0f)] float hitAnimCooldown = 0.3f;
    [Tooltip("Tiempo de delay en segundos entre que inicia la animacion de disparar hasta que sale el proyectil.")]
    [SerializeField] float rangedDelayAnim = 0.3f;

    // Acciones Base (Inyectadas por PlantCharacterModule desde el prefab hijo)
    private PlayerAction meleeAction;
    private PlayerAction rangedAction;
    private BlockAction blockAction;
    private SkillController skillController;

    // Referencias Visuales (Inyectadas por PlantCharacterModule)
    public Animator CharacterAnimator { get; private set; }
    public Transform AimPoint { get; private set; }
    public Transform ProjectileOrigin { get; private set; }
    public Transform StemTransform { get; private set; }

    // Estado interno
    private FighterState state = FighterState.Idle;
    private bool inputEnabled = true;

    // Buffer de entrada: solo se guarda la ultima pulsacion
    private enum BufferedInput { Melee, Ranged, Skill }
    private struct BufferedPress { public BufferedInput input; public bool released; }
    private readonly List<BufferedPress> inputBuffer = new List<BufferedPress>();

    // Bloqueo y Parry
    private bool blockHeld = false;
    private double blockPressTime = -10.0;

    // Acción en curso
    private PlayerAction currentAction;
    private ActionContext currentActionCtx;
    private Coroutine actionCoroutine;

    // Estados alterados
    private float stunTimer = 0f;
    private float slowTimer = 0f;
    private float actionSpeed = 1f;

    private float nextHitAnimTime;

    private float stunDuration;
    private float slowDuration;
    private float swarmDuration;
    private float bleedUntil;
    private float bleedDuration;
    private float attackUpUntil;
    private float attackUpDuration;
    private float defenseUpUntil;
    private float defenseUpDuration;

    // Enjambre (Ultimate de Maxilón)
    private bool hasSwarm = false;
    private int swarmBugsRemaining = 0;
    private float swarmDpsPerBug = 0f;
    private float swarmTimer = 0f;
    private float swarmTickAccum = 0f;
    private AttackKind swarmShakeKind = AttackKind.Melee;
    private int swarmRemovePerPress = 1;
    private IDamageable swarmSource;

    // Sangrados activos (Aros de Rosaros)
    private readonly List<Coroutine> activeBleeds = new List<Coroutine>();

    // Bichos asignados a este lado
    private readonly List<IDamageable> registeredBugs = new List<IDamageable>();

    // Eventos para ScoreSystem, UI y Habilidades
    public event Action<HitReport> HitReceived;
    public event Action<float> OnSkillBarChanged;
    #endregion

    #region Public Properties & IFighter
    // =========================================================================
    // PROPIEDADES PÚBLICAS E INTERFAZ IFighter
    // =========================================================================
    public Fighter Rival => rival;
    public AttackSide RivalSide => isLeftPlayer ? AttackSide.Right : AttackSide.Left;
    public FighterState State => state;
    public bool InputEnabled { get => inputEnabled; set => inputEnabled = value; }

    public int MaxSkillUses => maxSkillUses;
    public float SkillBar => skillBar;
    public float ActionSpeed => actionSpeed;

    public Transform BugCatchPoint => skillController != null ? skillController.BugCatchPoint : null;

    public bool CanAct =>
        inputEnabled &&
        state == FighterState.Idle;
    #endregion

    #region Awake, Start & Update
    void Awake()
    {
        AimPoint = defaultAimPoint != null ? defaultAimPoint : transform;
        ProjectileOrigin = defaultProjectileOrigin != null ? defaultProjectileOrigin : transform;
    }

    void Start()
    {
        OnSkillBarChanged?.Invoke(skillBar);
    }

    void Update()
    {
        float dt = Time.deltaTime;

        if (state == FighterState.Stunned)
        {
            stunTimer -= dt;
            if (stunTimer <= 0f)
            {
                state = FighterState.Idle;
                if (CharacterAnimator != null) CharacterAnimator.SetBool("Stunned", false);
                if (blockHeld) TryStartBlock();
            }
        }

        if (slowTimer > 0f)
        {
            slowTimer -= dt;
            if (slowTimer <= 0f)
            {
                actionSpeed = 1f;
            }
        }

        if (hasSwarm)
        {
            UpdateSwarm(dt);
        }

        UpdateInputBuffer();
    }
#endregion

    #region Child Link
    public void SetRival(Fighter newRival)
    {
        rival = newRival;
    }

    public void RegisterCharacter(
        PlayerAction melee,
        PlayerAction ranged,
        PlayerAction block,
        Animator animator,
        Transform aimPoint,
        Transform projectileOrigin,
        Transform stemTransform,
        SkillController childSkillController = null)
    {
        meleeAction = melee;
        rangedAction = ranged;
        blockAction = block as BlockAction;
        CharacterAnimator = animator;

        if (aimPoint != null) AimPoint = aimPoint;
        if (projectileOrigin != null) ProjectileOrigin = projectileOrigin;
        StemTransform = stemTransform;

        skillController = childSkillController != null
            ? childSkillController
            : GetComponentInChildren<SkillController>();

        PlantHeight heightSystem = GetComponent<PlantHeight>();
        if (heightSystem != null && stemTransform != null)
        {
            heightSystem.SendMessage("SetStemTransform", stemTransform, SendMessageOptions.DontRequireReceiver);
        }
    }
    #endregion

    #region Inputs
    public void RequestAttack(AttackKind kind)
    {
        if (!inputEnabled) return;

        // Si tiene encima el enjambre de Maxilón, pulsar el botón indicado quita bichos
        if (hasSwarm && kind == swarmShakeKind)
        {
            swarmBugsRemaining -= swarmRemovePerPress;
            if (swarmBugsRemaining <= 0)
            {
                ClearSwarm();
            }
            return;
        }

        // Dar prioridad a interceptaciones (ej: Maxilón comiendo nubes en modo caza)
        if (skillController != null && skillController.InterceptAttack(kind))
            return;

        PlayerAction chosen = kind == AttackKind.Melee ? meleeAction : rangedAction;
        if (chosen == null) return;

        ActionContext ctx = new ActionContext(this, Time.timeAsDouble);
        if (!chosen.CanExecute(ctx))
        {
            BufferInput(kind == AttackKind.Melee ? BufferedInput.Melee : BufferedInput.Ranged);
            return;
        }

        StartAction(chosen, ctx);
    }

    public void RequestBlockPress()
    {
        if (!inputEnabled) return;

        blockHeld = true;

        if (skillController != null && skillController.InterceptBlockPress())
            return;

        inputBuffer.Clear();

        TryStartBlock();
    }

    public void RequestBlockRelease()
    {
        blockHeld = false;

        if (state == FighterState.Blocking)
        {
            EndBlock();
            state = FighterState.Idle;
        }
    }

    public void RequestSkillPress()
    {
        if (!inputEnabled) return;
        if (skillController == null) return;

        bool couldAct = CanAct;
        bool bufferable = skillController.BuffersSkillPress;
        skillController.OnSkillPressed();
        if (!couldAct && bufferable) BufferInput(BufferedInput.Skill);
    }

    public void RequestSkillRelease()
    {
        if (!inputEnabled) return;

        // Si la habilidad sigue en cola, se apunta que ya se solto
        for (int i = inputBuffer.Count - 1; i >= 0; i--)
        {
            if (inputBuffer[i].input != BufferedInput.Skill || inputBuffer[i].released) continue;
            inputBuffer[i] = new BufferedPress { input = BufferedInput.Skill, released = true };
            break;
        }

        skillController?.OnSkillReleased();
    }

    private void BufferInput(BufferedInput input)
    {
        if (Time.timeScale <= 0f || state == FighterState.Stunned) return;
        if (inputBuffer.Count >= inputBufferSize) return;   // cola llena: se ignora

        inputBuffer.Add(new BufferedPress { input = input });
    }

    private void UpdateInputBuffer()
    {
        if (inputBuffer.Count == 0) return;

        if (!inputEnabled || Time.timeScale <= 0f)
        {
            inputBuffer.Clear();
            return;
        }

        if (!CanAct) return;

        BufferedPress press = inputBuffer[0];
        inputBuffer.RemoveAt(0);

        if (press.input != BufferedInput.Skill)
        {
            RequestAttack(press.input == BufferedInput.Melee ? AttackKind.Melee : AttackKind.Ranged);
            return;
        }

        // Si ya se solto cuenta como toque; si sigue pulsada, empieza a mantener
        RequestSkillPress();
        if (press.released) skillController?.OnSkillReleased();
    }
    #endregion

    #region Actions Phases
    // EJECUCIÓN DE ACCIONES POR FASES (Startup -> Active -> Recovery)
    private void TryStartBlock()
    {
        if (!CanAct) return;

        if (blockAction != null)
        {
            ActionContext ctx = new ActionContext(this, Time.timeAsDouble);
            if (!blockAction.CanExecute(ctx)) return;
            blockAction.Execute(ctx);
        }
        else
        {
            BeginBlock(Time.timeAsDouble);
        }
    }

    private void StartAction(PlayerAction action, ActionContext ctx)
    {
        InterruptCurrentAction();

        currentAction = action;
        currentActionCtx = ctx;
        state = FighterState.Acting;

        action.Execute(ctx);
        actionCoroutine = StartCoroutine(ActionRoutine(action, ctx));
    }

    private IEnumerator ActionRoutine(PlayerAction action, ActionContext ctx)
    {
        if (action is AttackAction attack)
        {
            if (AttackKind.Ranged == attack.kind)
            {
                yield return WaitActionTime(rangedDelayAnim);
            }
        }
        
        float spd = Mathf.Max(0.1f, actionSpeed);

        // Fase 1: Startup
        action.OnPhaseEnter(ctx, ActionPhase.Startup);
        if (action.startup > 0f)
            yield return new WaitForSeconds(action.startup / spd);

        // Fase 2: Active (aquí AttackAction lanza el proyectil o resuelve el impacto)
        action.OnPhaseEnter(ctx, ActionPhase.Active);
        if (action.active > 0f)
            yield return new WaitForSeconds(action.active / spd);

        // Fase 3: Recovery
        int attackClip = GetAttackClip();

        // Fase 3: Recovery
        action.OnPhaseEnter(ctx, ActionPhase.Recovery);
        if (action.recovery > 0f)
            yield return new WaitForSeconds(action.recovery / spd);

        // Sigue ocupada hasta que el Animator sale del clip (tope de 2 s)
        float limit = Time.time + 2f;
        while (attackClip != 0 && Time.time < limit && GetAttackClip() == attackClip)
            yield return null;

        currentAction = null;
        actionCoroutine = null;
        if (state == FighterState.Acting)
        {
            state = FighterState.Idle;
            if (blockHeld) TryStartBlock();
            UpdateInputBuffer();
        }
    }

    // Clip que suena en la capa base (0 = ninguno, ya termino o es un bucle como idle)
    private int GetAttackClip()
    {
        if (!waitForAttackClip || CharacterAnimator == null) return 0;

        bool changing = CharacterAnimator.IsInTransition(0);
        AnimatorStateInfo info = changing
            ? CharacterAnimator.GetNextAnimatorStateInfo(0)
            : CharacterAnimator.GetCurrentAnimatorStateInfo(0);
        int clips = changing
            ? CharacterAnimator.GetNextAnimatorClipInfoCount(0)
            : CharacterAnimator.GetCurrentAnimatorClipInfoCount(0);

        if (clips == 0 || info.loop || info.normalizedTime >= 1f) return 0;
        return info.fullPathHash;
    }

    private void InterruptCurrentAction()
    {
        if (actionCoroutine != null)
        {
            StopCoroutine(actionCoroutine);
            actionCoroutine = null;
        }

        if (currentAction != null)
        {
            currentAction.OnInterrupted(currentActionCtx);
            currentAction = null;
        }
    }

    public void BeginBlock(double pressTime)
    {
        state = FighterState.Blocking;
        blockPressTime = pressTime;
        if (CharacterAnimator != null) CharacterAnimator.SetBool("Blocking", true);
    }

    public void EndBlock()
    {
        if (CharacterAnimator != null) CharacterAnimator.SetBool("Blocking", false);
    }
    #endregion

    #region Skill Channeling
    public bool BeginChannel()
    {
        if (!CanAct) return false;
        state = FighterState.Channeling;
        return true;
    }

    public void EndChannel()
    {
        if (state == FighterState.Channeling)
        {
            state = FighterState.Idle;
            if (blockHeld) TryStartBlock();
        }
    }
#endregion

    #region Skill Bar
    public bool TrySpendUses(int uses)
    {
        if (uses <= 0) return true;
        if (skillBar + 0.0001f < uses) return false;

        skillBar = Mathf.Max(0f, skillBar - uses);
        OnSkillBarChanged?.Invoke(skillBar);
        return true;
    }

    public void AddBar(float amount)
    {
        if (amount <= 0f) return;
        if (skillController != null && !skillController.AllowsBarGain) return;

        AddBarPassive(amount);
    }

    public void AddBarPassive(float amount)
    {
        skillBar = Mathf.Clamp(skillBar + amount, 0f, maxSkillUses);
        OnSkillBarChanged?.Invoke(skillBar);
    }
    #endregion

    #region Combat
    public IDamageable GetAutoTarget(bool includeBugs)
    {
        if (includeBugs)
        {
            for (int i = registeredBugs.Count - 1; i >= 0; i--)
            {
                IDamageable b = registeredBugs[i];
                if (b is UnityEngine.Object obj && !obj)
                {
                    registeredBugs.RemoveAt(i);
                    continue;
                }
                if (b is IShootable shootable && shootable.CanBeTargeted)
                    return b;
            }
        }

        return rival;
    }

    public float ModifyAttackDamage(AttackKind kind, float baseDamage)
    {
        return skillController != null
            ? skillController.ModifyAttackDamage(kind, baseDamage)
            : baseDamage;
    }

    public void PlayAnimation(string trigger)
    {
        if (CharacterAnimator != null && !string.IsNullOrEmpty(trigger))
        {
            CharacterAnimator.SetTrigger(trigger);
        }
    }
    void PlayHitReaction(bool force)
    {
        if (CharacterAnimator == null) return;

        // Rafaga continua (p. ej. los ticks de 0,1 s de la ulti de Spyke): la animacion sale solo al
        // principio. Cada golpe dentro del cooldown lo alarga, asi no se reinicia cada hitAnimCooldown
        bool inBurst = Time.time < nextHitAnimTime;
        nextHitAnimTime = Time.time + hitAnimCooldown;
        if (!force && inBurst) return;

        CharacterAnimator.SetTrigger("Hit");
    }

    public void ResetCombatTriggers()
    {
        if (CharacterAnimator == null) return;
        CharacterAnimator.ResetTrigger("Hit");
        CharacterAnimator.ResetTrigger("Melee");
        CharacterAnimator.ResetTrigger("Ranged");
    }

    public BlockResult ReceiveHit(in HitData hit)
    {
        if (skillController != null && skillController.Invulnerable) return BlockResult.Ignored;

        BlockResult result = BlockResult.None;
        float finalDamage = hit.Damage;

        // Evaluar Bloqueo / Parry
        if (state == FighterState.Blocking)
        {
            double now = Time.timeAsDouble;
            float window = blockAction != null ? blockAction.parryWindow : 0.14f;
            bool isParry = hit.Parryable && (now - blockPressTime <= window);

            if (isParry)
            {
                result = BlockResult.Parried;
                float scale = hit.ParryScale >= 0f ? hit.ParryScale : 0f;
                finalDamage = hit.Damage * scale;

                float reward = blockAction != null ? blockAction.parryBarReward : 1f;
                AddBar(reward);
            }
            else
            {
                result = BlockResult.Blocked;
                float defaultScale = blockAction != null ? blockAction.blockDamageMultiplier : 0.2f;
                float scale = hit.BlockScale >= 0f ? hit.BlockScale : defaultScale;
                finalDamage = hit.Damage * scale;

                float reward = blockAction != null ? blockAction.blockBarReward : 0.1f;
                AddBar(reward);
            }
        }

        if (skillController != null) finalDamage = skillController.ModifyIncomingDamage(hit, finalDamage);

        // Notificar a ScoreSystem
        HitReceived?.Invoke(new HitReport(
            hit.Source, this, finalDamage, result,
            isDamageOverTime: false, kind: hit.Kind, isSkill: hit.IsSkill, allowHitstop: hit.AllowHitstop
        ));
        // Si entró limpio, evaluar interrupciones y stun
        if (result == BlockResult.None)
        {
            bool hasSuperArmor = skillController != null && skillController.SuperArmor;
            bool interrupted = false;

            if (hit.Interrupts && !hasSuperArmor)
            {
                if (state == FighterState.Acting)
                {
                    InterruptCurrentAction();
                    state = FighterState.Idle;
                    interrupted = true;
                }
                else if (state == FighterState.Channeling)
                {
                    skillController?.OnChannelInterrupted();
                    state = FighterState.Idle;
                    interrupted = true;
                }
            }

            if (hit.Hitstun > 0f && !hasSuperArmor)
            {
                Stun(hit.Hitstun);
            }
            else if (!hasSuperArmor && finalDamage > 0f)
            {
                // Si se ha cortado un ataque, la animacion de golpe sale siempre para cancelarlo
                PlayHitReaction(interrupted);
            }
        }

        return result;
    }
#endregion

    #region Altered States
    public void Stun(float duration)
    {
        if (duration <= 0f)
        {
            if (CharacterAnimator != null) CharacterAnimator.SetBool("Stunned", false);
            return;
        }

        if (state == FighterState.Acting) InterruptCurrentAction();
        else if (state == FighterState.Blocking) EndBlock();
        else if (state == FighterState.Channeling) skillController?.OnChannelInterrupted();

        state = FighterState.Stunned;
        inputBuffer.Clear();
        float newStun = Mathf.Max(stunTimer, duration);
        if (newStun > stunTimer) stunDuration = newStun;
        stunTimer = newStun;
        if (CharacterAnimator != null) CharacterAnimator.SetBool("Stunned", true);
    }

    public void ApplySlow(float factor, float duration)
    {
        if (duration <= 0f) return;

        // Si ya habia un slow activo se queda el mas fuerte
        float clamped = Mathf.Clamp(factor, 0.1f, 1f);
        actionSpeed = slowTimer > 0f ? Mathf.Min(actionSpeed, clamped) : clamped;

        float newSlow = Mathf.Max(slowTimer, duration);
        if (newSlow > slowTimer) slowDuration = newSlow;
        slowTimer = newSlow;
    }

    public void ApplyBleed(IDamageable source, float dps, float duration, float endBurstDamage)
    {
        if (duration <= 0f && endBurstDamage <= 0f) return;
        Coroutine c = StartCoroutine(BleedRoutine(source, dps, duration, endBurstDamage));
        activeBleeds.Add(c);
        float until = Time.time + Mathf.Max(0f, duration);
        if (until > bleedUntil)
        {
            bleedUntil = until;
            bleedDuration = Mathf.Max(0.01f, duration);
        }
    }

    private IEnumerator BleedRoutine(IDamageable source, float dps, float duration, float endBurst)
    {
        float elapsed = 0f;
        while (elapsed < duration)
        {
            yield return new WaitForSeconds(1f);
            elapsed += 1f;
            if (dps > 0f)
                ApplyDirectDotDamage(source, dps);
        }

        if (endBurst > 0f)
            ApplyDirectDotDamage(source, endBurst);
    }

    public void ApplySwarm(IDamageable source, int bugCount, float dpsPerBug, float duration,
                           AttackKind shakeButton, int removePerPress)
    {
        hasSwarm = true;
        swarmSource = source;
        swarmBugsRemaining = Mathf.Max(1, bugCount);
        swarmDpsPerBug = dpsPerBug;
        swarmTimer = duration;
        swarmDuration = duration;
        swarmTickAccum = 0f;
        swarmShakeKind = shakeButton;
        swarmRemovePerPress = Mathf.Max(1, removePerPress);
    }

    private void UpdateSwarm(float dt)
    {
        swarmTimer -= dt;
        swarmTickAccum += dt;

        while (swarmTickAccum >= 1f && swarmBugsRemaining > 0)
        {
            swarmTickAccum -= 1f;
            float tickDmg = swarmBugsRemaining * swarmDpsPerBug;
            if (tickDmg > 0f)
                ApplyDirectDotDamage(swarmSource, tickDmg);
        }

        if (swarmTimer <= 0f || swarmBugsRemaining <= 0)
        {
            ClearSwarm();
        }
    }

    private void ClearSwarm()
    {
        hasSwarm = false;
        swarmBugsRemaining = 0;
    }

    public void ClearEffects(bool resetBar)
    {
        InterruptCurrentAction();

        foreach (Coroutine c in activeBleeds)
            if (c != null) StopCoroutine(c);
        activeBleeds.Clear();

        bleedUntil = 0f;
        attackUpUntil = 0f;
        defenseUpUntil = 0f;

        ClearSwarm();

        stunTimer = 0f;
        slowTimer = 0f;
        actionSpeed = 1f;

        blockHeld = false;
        inputBuffer.Clear();
        EndBlock();
        state = FighterState.Idle;
        if (CharacterAnimator != null) CharacterAnimator.SetBool("Stunned", false);

        skillController?.ResetState();

        if (resetBar)
        {
            skillBar = 0f;
            OnSkillBarChanged?.Invoke(skillBar);
        }
    }

    private void ApplyDirectDotDamage(IDamageable source, float amount)
    {
        if (amount <= 0f) return;
        HitReceived?.Invoke(new HitReport(source, this, amount, BlockResult.None, true, allowHitstop: false));
    }

    public void ApplyBuff(StatusEffect effect, float duration)
    {
        if (duration <= 0f) return;
        float until = Time.time + duration;

        if (effect == StatusEffect.AttackUp) { attackUpUntil = until; attackUpDuration = duration; }
        else if (effect == StatusEffect.DefenseUp) { defenseUpUntil = until; defenseUpDuration = duration; }
    }

    public void ClearBuff(StatusEffect effect)
    {
        if (effect == StatusEffect.AttackUp) attackUpUntil = 0f;
        else if (effect == StatusEffect.DefenseUp) defenseUpUntil = 0f;
    }

    public bool TryGetStatus(StatusEffect effect, out float remaining, out float duration)
    {
        switch (effect)
        {
            case StatusEffect.Stun:
                remaining = state == FighterState.Stunned ? stunTimer : 0f;
                duration = stunDuration;
                break;
            case StatusEffect.AttackUp:
                remaining = attackUpUntil - Time.time;
                duration = attackUpDuration;
                break;
            case StatusEffect.DefenseUp:
                remaining = defenseUpUntil - Time.time;
                duration = defenseUpDuration;
                break;
            case StatusEffect.Slow:
                remaining = slowTimer;
                duration = slowDuration;
                break;
            case StatusEffect.Swarm:
                remaining = hasSwarm ? swarmTimer : 0f;
                duration = swarmDuration;
                break;
            case StatusEffect.Bleed:
                remaining = bleedUntil - Time.time;
                duration = bleedDuration;
                break;
            default:
                remaining = 0f;
                duration = 0f;
                break;
        }
        return remaining > 0f && duration > 0f;
    }

    public int GetStatusLevel(StatusEffect effect)
    {
        return effect == StatusEffect.Swarm && hasSwarm ? swarmBugsRemaining : 0;
    }
    #endregion

    #region Utils
    IEnumerator WaitActionTime(float seconds)
    {
        float remaining = seconds;
        while (remaining > 0)
        {
            remaining -= Time.deltaTime * ActionSpeed;
            yield return null;
        }
    }
    #endregion

    #region Bugs
    public void RegisterBug(AttackSide side, IDamageable bug)
    {
        if (bug != null && !registeredBugs.Contains(bug))
            registeredBugs.Add(bug);
    }

    public void UnregisterBug(IDamageable bug)
    {
        if (bug != null)
            registeredBugs.Remove(bug);
    }

    public void CollectBugs(List<IDamageable> buffer)
    {
        buffer.Clear();
        for (int i = registeredBugs.Count - 1; i >= 0; i--)
        {
            IDamageable b = registeredBugs[i];
            if (b is UnityEngine.Object obj && !obj)
            {
                registeredBugs.RemoveAt(i);
                continue;
            }
            buffer.Add(b);
        }
    }
    #endregion
}