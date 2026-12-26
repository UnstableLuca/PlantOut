using UnityEngine;
using UnityEngine.InputSystem;
using UnityEngine.InputSystem.Utilities;

public enum KeyboardLayout { Player1_WASD, Player2_IJKL, Custom }

[RequireComponent(typeof(Fighter))]
public class FighterInput : MonoBehaviour
{
    [Header("Teclado")]
    [SerializeField] KeyboardLayout keyboardLayout = KeyboardLayout.Player1_WASD;

    [Tooltip("Solo con Layout = Custom. Formato del Input System, p.ej. <Keyboard>/j")]
    [SerializeField] string customMelee = "<Keyboard>/j";
    [SerializeField] string customRanged = "<Keyboard>/l";
    [SerializeField] string customBlock = "<Keyboard>/k";
    [SerializeField] string customSkill = "<Keyboard>/i";

    [Header("Mando")]
    [SerializeField] bool useGamepad = true;
    [Tooltip("-1 = cualquier mando. 0 = primer mando conectado, 1 = el segundo... Con dos jugadores usa 0 y 1.")]
    [SerializeField] int gamepadIndex = -1;
    [Tooltip("A la derecha, cambia los botones de melee y rango para que el melee mire al rival")]
    [SerializeField] bool mirrorGamepadOnRight = true;

    private Fighter fighter;
    private InputActions inputActions;
    private InputAction melee, ranged, block, skill;

    void Awake()
    {
        fighter = GetComponent<Fighter>();
        inputActions = new InputActions();

        // Obtiene el Action Map "Combat" del asset InputActions
        InputActionMap combatMap = inputActions.asset.FindActionMap("Combat", throwIfNotFound: true);

        melee = combatMap.FindAction("Melee", throwIfNotFound: true);
        ranged = combatMap.FindAction("Ranged", throwIfNotFound: true);
        block = combatMap.FindAction("Block", throwIfNotFound: true);
        skill = combatMap.FindAction("Skill", throwIfNotFound: true);

        // Si se usa Layout Custom, añadimos sus bindings personalizados al asset en tiempo de ejecución
        if (keyboardLayout == KeyboardLayout.Custom)
        {
            if (!string.IsNullOrEmpty(customMelee)) melee.AddBinding(customMelee);
            if (!string.IsNullOrEmpty(customRanged)) ranged.AddBinding(customRanged);
            if (!string.IsNullOrEmpty(customBlock)) block.AddBinding(customBlock);
            if (!string.IsNullOrEmpty(customSkill)) skill.AddBinding(customSkill);
        }

        DisableOtherPlayersKeys();
        ConfigureDevices();
    }

    // Cada FighterInput tiene su propia copia del asset, pero dentro de ella Melee/Ranged/Block/Skill
    // tienen las teclas de los dos jugadores. Una accion de tipo Button solo sigue al control mas pulsado:
    // si el otro jugador mantiene su tecla, la tuya no dispara 'performed'. Por eso se anulan aqui
    // las teclas que no son de este jugador.
    private void DisableOtherPlayersKeys()
    {
        foreach (InputAction action in new[] { melee, ranged, block, skill })
        {
            for (int i = 0; i < action.bindings.Count; i++)
            {
                InputBinding binding = action.bindings[i];
                if (binding.isComposite || binding.isPartOfComposite) continue;

                string path = binding.path;
                if (string.IsNullOrEmpty(path) || !path.StartsWith("<Keyboard>/", System.StringComparison.OrdinalIgnoreCase)) continue;

                if (!IsOwnKey(path.ToLower()))
                    action.ApplyBindingOverride(i, string.Empty);
            }
        }
    }

    private bool IsOwnKey(string path)
    {
        switch (keyboardLayout)
        {
            case KeyboardLayout.Player1_WASD:
                return path == "<keyboard>/d" || path == "<keyboard>/a" ||
                       path == "<keyboard>/s" || path == "<keyboard>/w";

            case KeyboardLayout.Player2_IJKL:
                return path == "<keyboard>/j" || path == "<keyboard>/l" ||
                       path == "<keyboard>/k" || path == "<keyboard>/i";

            case KeyboardLayout.Custom:
                return path == customMelee.ToLower() || path == customRanged.ToLower() ||
                       path == customBlock.ToLower() || path == customSkill.ToLower();
        }
        return false;
    }

    private void ConfigureDevices()
    {
        var devicesList = new System.Collections.Generic.List<InputDevice>();

        if (Keyboard.current != null)
            devicesList.Add(Keyboard.current);

        if (useGamepad)
        {
            var gamepads = Gamepad.all;
            if (gamepadIndex >= 0 && gamepadIndex < gamepads.Count)
            {
                devicesList.Add(gamepads[gamepadIndex]);
            }
            else if (gamepadIndex < 0)
            {
                for (int i = 0; i < gamepads.Count; i++)
                    devicesList.Add(gamepads[i]);
            }
        }

        if (devicesList.Count > 0)
        {
            inputActions.devices = new ReadOnlyArray<InputDevice>(devicesList.ToArray());
        }
    }

    void OnEnable()
    {
        melee.performed += OnMelee;
        ranged.performed += OnRanged;
        block.performed += OnBlockPressed;
        block.canceled += OnBlockReleased;
        skill.performed += OnSkillPressed;
        skill.canceled += OnSkillReleased;

        inputActions.asset.FindActionMap("Combat").Enable();
    }

    void OnDisable()
    {
        inputActions.asset.FindActionMap("Combat").Disable();

        melee.performed -= OnMelee;
        ranged.performed -= OnRanged;
        block.performed -= OnBlockPressed;
        block.canceled -= OnBlockReleased;
        skill.performed -= OnSkillPressed;
        skill.canceled -= OnSkillReleased;
    }

    void OnDestroy()
    {
        inputActions?.Dispose();
    }

    private bool Accept(InputAction.CallbackContext ctx)
    {
        if (ctx.control.device is Gamepad pad)
        {
            if (!useGamepad) return false;
            if (gamepadIndex < 0) return true;
            return gamepadIndex < Gamepad.all.Count && Gamepad.all[gamepadIndex] == pad;
        }

        if (ctx.control.device is Keyboard)
            return IsOwnKey("<keyboard>/" + ctx.control.name.ToLower());

        return false;
    }

    // En mando, el jugador de la derecha tiene melee y rango cambiados: el melee es siempre el boton
    // que mira al rival, como en teclado (D y J)
    private AttackKind KindFor(InputAction.CallbackContext ctx, AttackKind kind)
    {
        if (!mirrorGamepadOnRight || fighter.isLeftPlayer || !(ctx.control.device is Gamepad)) return kind;
        return kind == AttackKind.Melee ? AttackKind.Ranged : AttackKind.Melee;
    }

    void OnMelee(InputAction.CallbackContext ctx) { if (Accept(ctx)) fighter.RequestAttack(KindFor(ctx, AttackKind.Melee)); }
    void OnRanged(InputAction.CallbackContext ctx) { if (Accept(ctx)) fighter.RequestAttack(KindFor(ctx, AttackKind.Ranged)); }
    void OnBlockPressed(InputAction.CallbackContext ctx) { if (Accept(ctx)) fighter.RequestBlockPress(); }
    void OnBlockReleased(InputAction.CallbackContext ctx) { if (Accept(ctx)) fighter.RequestBlockRelease(); }
    void OnSkillPressed(InputAction.CallbackContext ctx) { if (Accept(ctx)) fighter.RequestSkillPress(); }
    void OnSkillReleased(InputAction.CallbackContext ctx) { if (Accept(ctx)) fighter.RequestSkillRelease(); }
}