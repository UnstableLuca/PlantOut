using System;
using UnityEngine;

public class BelladonaSkills : SkillController
{
    #region Variables
    [Header("Ritmo")]
    [Tooltip("BPM si no hay un RhythmSystem en la escena")]
    [SerializeField, Min(20f)] float fallbackBpm = 100f;
    [Tooltip("Margen en segundos antes y despues del pulso que cuenta como acierto")]
    [SerializeField, Range(0.03f, 0.3f)] float hitWindow = 0.12f;

    [Header("Rango: la bola de la campana")]
    [Tooltip("true: un toque suelta la bola y hay que volver a pulsar cuando cae en la hoja. false: un solo toque, que tiene que ir a ritmo")]
    [SerializeField] bool rangedNeedsSecondPress = true;
    [Tooltip("Tiempo minimo de caida: la bola llega a la hoja en el primer pulso despues de este tiempo")]
    [SerializeField, Min(0f)] float minBallFall = 0.45f;
    [Tooltip("Tiempo sin poder actuar despues del disparo (acierto o fallo)")]
    [SerializeField, Min(0f)] float rangedLockTime = 0.25f;
    [Tooltip("Bola que se infla en la campana y cae a la hoja (opcional)")]
    [SerializeField] Transform ballVisual;
    [SerializeField] Transform bellPoint;
    [SerializeField] Transform leafPoint;

    [Header("Campanas (0-4 cargas)")]
    [Tooltip("Carga que gana cada vez que pulsa a ritmo (0.25 = un cuarto de barra)")]
    [SerializeField, Min(0f)] float barPerBeat = 0.25f;
    [Tooltip("Tiempo sin poder actuar tras un acierto")]
    [SerializeField, Min(0f)] float beatLockTime = 0.15f;

    [Header("Fallo: cabeza en catapulta")]
    [Tooltip("Dano al rival. Indice = cargas que tenia al fallar (0-4)")]
    [SerializeField] float[] catapultDamageByCharges = { 5f, 10f, 20f, 40f, 80f };
    [Tooltip("Si esta activo, la catapulta gasta las cargas completas que hubiera")]
    [SerializeField] bool missSpendsCharges = true;
    [Tooltip("Tiempo sin poder actuar tras un fallo")]
    [SerializeField, Min(0f)] float missLockTime = 0.5f;
    [Tooltip("Prefab de la cabeza (con el componente Projectile). Vacio = golpe instantaneo")]
    [SerializeField] Projectile headPrefab;
    [Tooltip("Vacio = el Projectile Origin del Fighter")]
    [SerializeField] Transform headOrigin;
    [SerializeField] float headSpeed = 18f;

    [Header("Ultimate (5 cargas)")]
    [Tooltip("Dano segun notas acertadas: el primero es con 1 nota. El tamano es el numero de notas. Con 0 no hay dano")]
    [SerializeField] float[] ultimateDamageByNotes = { 200f, 300f, 450f, 650f, 900f, 1200f, 1400f, 1600f };
    [Tooltip("Pulsos de preparacion antes de la primera nota")]
    [SerializeField, Min(1)] int ultimateLeadBeats = 2;
    [Tooltip("Segundos desde la ultima nota hasta que las campanas disparan")]
    [SerializeField, Min(0f)] float ultimateReleaseTime = 0.5f;
    [SerializeField, Min(0f)] float ultimateHitstun = 0.5f;
    [Tooltip("Prefab del disparo (con el componente Projectile). Vacio = golpe instantaneo")]
    [SerializeField] Projectile ultimatePrefab;
    [Tooltip("Punto entre las dos campanas de arriba. Vacio = el Projectile Origin del Fighter")]
    [SerializeField] Transform ultimateOrigin;
    [SerializeField] float ultimateSpeed = 22f;

    [Header("Animator (vacio = no se usa)")]
    [Tooltip("Si se deja vacio busca el Animator en los hijos")]
    [SerializeField] Animator animator;
    [SerializeField] string ballTrigger = "BellBall";
    [Tooltip("Disparo de la bola a ritmo")]
    [SerializeField] string shootTrigger = "Ranged";
    [Tooltip("La bola se escapa por fallar el ritmo")]
    [SerializeField] string ballMissTrigger = "BallMiss";
    [SerializeField] string bellTrigger = "BellCharge";
    [SerializeField] string catapultTrigger = "Catapult";
    [Tooltip("Bool: true mientras las campanas reunen energia")]
    [SerializeField] string ultimateParameter = "Ultimate";
    [SerializeField] string noteTrigger = "UltimateNote";
    [SerializeField] string releaseTrigger = "UltimateRelease";

    enum Phase { Idle, Locked, BallFalling, UltimateNotes, UltimateRelease }

    Phase phase;
    float timer;
    int lastBeatUsed = int.MinValue;

    int ballBeat;
    float ballStart;
    Vector3 ballScale = Vector3.one;

    int firstNoteBeat;
    int noteIndex;
    int notesHit;

    RhythmSystem rhythm;
    PlantCharacterModule module;

    // Estado publico (UI, animacion)

    public RhythmSystem Rhythm => rhythm;
    public bool IsUltimate => phase == Phase.UltimateNotes || phase == Phase.UltimateRelease;
    public int NoteCount => ultimateDamageByNotes != null ? ultimateDamageByNotes.Length : 0;
    public int NotesPlayed => noteIndex;
    public int NotesHit => notesHit;

    /// <summary>true = a ritmo, false = fallo. Sale en la bola, en las campanas y en cada nota.</summary>
    public event Action<bool> RhythmJudged;

    public override bool SuperArmor => IsUltimate;
    public override bool Invulnerable => IsUltimate;

    // Todo lo que hace con la habilidad va a ritmo: una pulsacion retrasada contaria como fallo
    public override bool BuffersSkillPress => false;
    #endregion

    #region Awake
    protected override void Awake()
    {
        base.Awake();
        if (animator == null) animator = GetComponentInChildren<Animator>();
        module = GetComponentInParent<PlantCharacterModule>();
        if (ballVisual != null) ballScale = ballVisual.localScale;
        ShowBall(false);
    }

    void Start()
    {
        rhythm = RhythmSystem.GetOrCreate(fallbackBpm);
    }
    #endregion

    #region Input
    public override void OnSkillPressed()
    {
        if (fighter == null || rhythm == null) return;

        if (phase == Phase.UltimateNotes)
        {
            PlayNote();
            return;
        }

        if (phase != Phase.Idle || !fighter.CanAct) return;

        if (Charges() >= fighter.MaxSkillUses) StartUltimate();
        else RingBells();
    }

    public override bool InterceptAttack(AttackKind kind)
    {
        if (kind != AttackKind.Ranged || fighter == null || rhythm == null) return false;

        if (phase == Phase.BallFalling)
        {
            ShootBall(Mathf.Abs(rhythm.Now - rhythm.TimeOfBeat(ballBeat)) <= hitWindow);
            return true;
        }

        // Soltar la bola no va a ritmo: si aun no puede actuar, que lo guarde el buffer del Fighter
        if (rangedNeedsSecondPress && phase == Phase.Idle && !fighter.CanAct) return false;

        if (phase != Phase.Idle || !fighter.BeginChannel()) return true;

        if (rangedNeedsSecondPress) DropBall();
        else ShootBall(rhythm.Judge(hitWindow, out _));
        return true;
    }

    public override void OnChannelInterrupted()
    {
        // Te golpean: se pierde la bola que estuviera cayendo
        ShowBall(false);
        phase = Phase.Idle;
    }
    #endregion

    #region Update
    void Update()
    {
        if (fighter == null || rhythm == null) return;

        switch (phase)
        {
            case Phase.Locked:
                timer -= Time.deltaTime * fighter.ActionSpeed;
                if (timer <= 0f) EndPhase();
                break;

            case Phase.BallFalling:
                UpdateBall();
                if (rhythm.Now > rhythm.TimeOfBeat(ballBeat) + hitWindow) ShootBall(false);
                break;

            case Phase.UltimateNotes:
                while (noteIndex < NoteCount && rhythm.Now > NoteTime(noteIndex) + hitWindow)
                    ResolveNote(false);
                if (noteIndex >= NoteCount) StartRelease();
                break;

            case Phase.UltimateRelease:
                timer -= Time.deltaTime;
                if (timer <= 0f) ReleaseUltimate();
                break;
        }
    }

    int Charges() => Mathf.FloorToInt(fighter.SkillBar + 0.0001f);

    void Lock(float seconds)
    {
        phase = Phase.Locked;
        timer = seconds;
    }

    void EndPhase()
    {
        phase = Phase.Idle;
        fighter.EndChannel();
    }
    #endregion

    #region Ranged
    void DropBall()
    {
        phase = Phase.BallFalling;
        ballStart = rhythm.Now;
        ballBeat = rhythm.NextBeatAfter(Mathf.Max(minBallFall, hitWindow));
        Trigger(ballTrigger);
        ShowBall(true);
        UpdateBall();
    }

    void ShootBall(bool onBeat)
    {
        ShowBall(false);
        Trigger(onBeat ? shootTrigger : ballMissTrigger);
        Lock(rangedLockTime);

        // Dano, proyectil y barra salen del asset de rango, como en las demas plantas
        if (onBeat && module != null && module.rangedAsset != null)
            module.rangedAsset.OnPhaseEnter(new ActionContext(fighter, Time.timeAsDouble), ActionPhase.Active);

        RhythmJudged?.Invoke(onBeat);
    }

    void UpdateBall()
    {
        if (ballVisual == null || bellPoint == null || leafPoint == null) return;

        float progress = Mathf.InverseLerp(ballStart, rhythm.TimeOfBeat(ballBeat), rhythm.Now);

        // Primera mitad: se infla en la campana. Segunda: cae a la hoja y llega justo en el pulso
        float fall = Mathf.Clamp01(progress * 2f - 1f);
        ballVisual.localScale = ballScale * Mathf.Clamp01(progress * 2f);
        ballVisual.position = Vector3.Lerp(bellPoint.position, leafPoint.position, fall * fall);
    }

    void ShowBall(bool visible)
    {
        if (ballVisual != null) ballVisual.gameObject.SetActive(visible);
    }
    #endregion

    #region Bells
    void RingBells()
    {
        if (!fighter.BeginChannel()) return;

        // Cada pulso solo vale una vez
        bool onBeat = rhythm.Judge(hitWindow, out int beat) && beat != lastBeatUsed;

        if (onBeat)
        {
            lastBeatUsed = beat;
            Trigger(bellTrigger);
            Lock(beatLockTime);
            fighter.AddBar(barPerBeat);
        }
        else
        {
            LaunchHead();
        }

        RhythmJudged?.Invoke(onBeat);
    }

    void LaunchHead()
    {
        int charges = Charges();
        float damage = At(catapultDamageByCharges, charges);
        if (missSpendsCharges) fighter.TrySpendUses(charges);

        Trigger(catapultTrigger);
        Lock(missLockTime);

        Shoot(headPrefab, headOrigin, headSpeed, damage, 0f);
    }
    #endregion

    #region Ultimate
    float NoteTime(int index) => rhythm.TimeOfBeat(firstNoteBeat + index);

    void StartUltimate()
    {
        if (!fighter.BeginChannel()) return;
        fighter.TrySpendUses(fighter.MaxSkillUses);

        phase = Phase.UltimateNotes;
        noteIndex = 0;
        notesHit = 0;
        firstNoteBeat = rhythm.NextBeatAfter(0f) + ultimateLeadBeats;

        fighter.ResetCombatTriggers();
        SetUltimate(true);
    }

    void PlayNote()
    {
        if (noteIndex >= NoteCount) return;

        float diff = rhythm.Now - NoteTime(noteIndex);
        if (Mathf.Abs(diff) <= hitWindow) ResolveNote(true);
        else if (diff > -rhythm.BeatDuration * 0.5f) ResolveNote(false);   // pulsada fuera de tiempo: nota perdida
    }

    void ResolveNote(bool onBeat)
    {
        noteIndex++;
        if (onBeat)
        {
            notesHit++;
            Trigger(noteTrigger);
        }
        RhythmJudged?.Invoke(onBeat);
    }

    void StartRelease()
    {
        phase = Phase.UltimateRelease;
        timer = ultimateReleaseTime;
        Trigger(releaseTrigger);
    }

    void ReleaseUltimate()
    {
        SetUltimate(false);
        EndPhase();

        if (notesHit > 0)
            Shoot(ultimatePrefab, ultimateOrigin, ultimateSpeed,
                  At(ultimateDamageByNotes, notesHit - 1), ultimateHitstun);
    }
    #endregion

    #region Modifiers/Utilities
    public override void ResetState()
    {
        phase = Phase.Idle;
        fighter.EndChannel();
        lastBeatUsed = int.MinValue;
        ShowBall(false);
        SetUltimate(false);
    }

    void Shoot(Projectile prefab, Transform from, float speed, float damage, float hitstun)
    {
        Fighter rival = fighter.Rival;
        if (rival == null) return;

        Transform aim = rival.AimPoint;
        if (prefab == null || aim == null)
        {
            Hit(rival, damage, hitstun);
            return;
        }

        Transform origin = from != null ? from : fighter.ProjectileOrigin;
        Projectile shot = Instantiate(prefab, origin.position, origin.rotation);
        shot.Launch(aim, speed, () => Hit(rival, damage, hitstun));
    }

    void Hit(Fighter rival, float damage, float hitstun)
    {
        if (rival == null) return;
        rival.ReceiveHit(new HitData(fighter, damage, hitstun, isSkill: true, parryable: true, kind: AttackKind.Ranged));
    }

    void SetUltimate(bool value)
    {
        if (animator != null && !string.IsNullOrEmpty(ultimateParameter))
            animator.SetBool(ultimateParameter, value);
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
