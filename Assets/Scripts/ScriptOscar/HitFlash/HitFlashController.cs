using System.Collections;
using System.Collections.Generic;
using UnityEngine;

public class HitFlashController : MonoBehaviour
{
    [Header("Jugadores")]
    [SerializeField] Fighter playerLeft;
    [SerializeField] Fighter playerRight;

    [Header("Propiedades")]
    [SerializeField] string flashColorProperty = "_FlashColor";
    [SerializeField] string flashAmountProperty = "_FlashAmount";
    [SerializeField] string fallbackColorProperty = "_BaseColor";

    [Header("Colores y tiempos")]
    [SerializeField] Color hitFlashColor = new Color(1f, 0.92f, 0.85f, 1f);
    [SerializeField] Color parryFlashColor = new Color(0.55f, 0.95f, 1f, 1f);
    [SerializeField, Min(0.01f)] float flashDuration = 0.08f;
    [SerializeField, Range(0f, 1f)] float blendStrength = 0.85f;
    [SerializeField, Min(0f)] float minCooldownPerFighter = 0.06f;

    [Header("DEMAS")]
    [SerializeField] bool ignoreDamageOverTime = true;
    [SerializeField] bool flashOnBlocked = false;
    [SerializeField] bool includeStem = false;

   

    private readonly Dictionary<Fighter, Coroutine> activeRoutines = new Dictionary<Fighter, Coroutine>();
    private readonly Dictionary<Fighter, double> lastFlashTime = new Dictionary<Fighter, double>();

    private int flashColorId;
    private int flashAmountId;
    private int fallbackColorId;

    private struct RendererFlashState
    {
        public Renderer renderer;
        public bool usesFlashShader;
        public bool usesFallbackColor;
        public Color originalColor;
    }

    void Awake()
    {
        flashColorId = Shader.PropertyToID(flashColorProperty);
        flashAmountId = Shader.PropertyToID(flashAmountProperty);
        fallbackColorId = Shader.PropertyToID(fallbackColorProperty);
    }

    void OnEnable()
    {
   
        Subscribe(true);
    }

    void OnDisable()
    {
        Subscribe(false);
        StopAllFlashes();
    }

    public void BindFighters(Fighter left, Fighter right)
    {
        Subscribe(false);
        playerLeft = left;
        playerRight = right;
        if (isActiveAndEnabled) Subscribe(true);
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
        if (report.Result == BlockResult.Blocked && !flashOnBlocked) return;

        double now = Time.unscaledTimeAsDouble;
        if (lastFlashTime.TryGetValue(victim, out double prev) && now - prev < minCooldownPerFighter)
            return;

        lastFlashTime[victim] = now;

        Color flashCol = report.Result == BlockResult.Parried ? parryFlashColor : hitFlashColor;

        if (activeRoutines.TryGetValue(victim, out Coroutine running) && running != null)
            StopCoroutine(running);

        activeRoutines[victim] = StartCoroutine(FlashRoutine(victim, flashCol));
    }

    IEnumerator FlashRoutine(Fighter victim, Color flashColor)
    {
        Renderer[] renderers = CollectRenderers(victim);
        if (renderers.Length == 0)
        {
            activeRoutines.Remove(victim);
            yield break;
        }

        var states = new List<RendererFlashState>(renderers.Length);
        var block = new MaterialPropertyBlock();

        for (int i = 0; i < renderers.Length; i++)
        {
            Renderer r = renderers[i];
            if (r == null || r.sharedMaterial == null) continue;

            Material mat = r.sharedMaterial;
            bool hasFlash = mat.HasProperty(flashColorId) && mat.HasProperty(flashAmountId);
            bool hasFallback = !hasFlash && mat.HasProperty(fallbackColorId);

            if (!hasFlash && !hasFallback) continue;

            r.GetPropertyBlock(block);

            if (hasFlash)
            {
                block.SetColor(flashColorId, flashColor);
                block.SetFloat(flashAmountId, blendStrength);
                r.SetPropertyBlock(block);

                states.Add(new RendererFlashState
                {
                    renderer = r,
                    usesFlashShader = true
                });
            }
            else
            {
                Color baseCol = block.GetColor(fallbackColorId);
                if (baseCol == default) baseCol = mat.GetColor(fallbackColorId);

                Color target = Color.Lerp(baseCol, flashColor, blendStrength);
                block.SetColor(fallbackColorId, target);
                r.SetPropertyBlock(block);

                states.Add(new RendererFlashState
                {
                    renderer = r,
                    usesFallbackColor = true,
                    originalColor = baseCol
                });
            }

           
                //Debug.Log($"[Flash] {victim.name} -> {r.name} | flashShader={hasFlash} | fallback={hasFallback}");
        }

        yield return new WaitForSecondsRealtime(flashDuration);

        RestoreStates(states);
        activeRoutines.Remove(victim);
    }

    Renderer[] CollectRenderers(Fighter victim)
    {
        Transform root = victim.CharacterAnimator != null
            ? victim.CharacterAnimator.transform
            : victim.transform;

        Renderer[] all = root.GetComponentsInChildren<Renderer>(true);
        if (includeStem || victim.StemTransform == null) return all;

        var filtered = new List<Renderer>(all.Length);
        foreach (Renderer r in all)
        {
            if (r == null) continue;
            if (r.transform == victim.StemTransform || r.transform.IsChildOf(victim.StemTransform))
                continue;
            filtered.Add(r);
        }
        return filtered.ToArray();
    }

    void RestoreStates(List<RendererFlashState> states)
    {
        var block = new MaterialPropertyBlock();
        for (int i = 0; i < states.Count; i++)
        {
            RendererFlashState s = states[i];
            if (s.renderer == null) continue;

            s.renderer.GetPropertyBlock(block);
            if (s.usesFlashShader)
            {
                block.SetFloat(flashAmountId, 0f);
            }
            else if (s.usesFallbackColor)
            {
                block.SetColor(fallbackColorId, s.originalColor);
            }
            s.renderer.SetPropertyBlock(block);
        }
    }

    void StopAllFlashes()
    {
        foreach (var kv in activeRoutines)
            if (kv.Value != null) StopCoroutine(kv.Value);
        activeRoutines.Clear();
    }
}