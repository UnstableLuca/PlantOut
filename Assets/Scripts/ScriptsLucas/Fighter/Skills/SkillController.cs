using UnityEngine;

public class SkillController : MonoBehaviour
{
    protected Fighter fighter;

    protected virtual void Awake()
    {
        fighter = GetComponentInParent<Fighter>();
        if (fighter == null)
            fighter = GetComponent<Fighter>();
    }

    public virtual bool SuperArmor => false;

    /// <summary>true = los golpes no hacen nada: ni dano, ni puntos, ni cortes (ultimate de Belladona).</summary>
    public virtual bool Invulnerable => false;

    public virtual bool AllowsBarGain => true;
    public virtual Transform BugCatchPoint => null;

    /// <summary>false = pulsar la habilidad sin poder actuar no se guarda en el buffer (p. ej. lo que va a ritmo).</summary>
    public virtual bool BuffersSkillPress => true;

    public virtual void OnSkillPressed() { }
    public virtual void OnSkillReleased() { }

    public virtual bool InterceptAttack(AttackKind kind) => false;
    public virtual bool InterceptBlockPress() => false;

    public virtual void OnChannelInterrupted() { }

    public virtual float ModifyAttackDamage(AttackKind kind, float baseDamage) => baseDamage;

    /// <summary>Dano que recibe esta planta, despues de bloqueo o parry (proteccion de Peasum).</summary>
    public virtual float ModifyIncomingDamage(in HitData hit, float damage) => damage;

    public virtual void ResetState() { }
}