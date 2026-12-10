
using System;
using System.Collections.Generic;
using UnityEngine;
using UnityEngine.InputSystem;

public class TriggerInputRouter : MonoBehaviour
{
    [Serializable]
    private class HandInputActions
    {
        [Header("Existing digital actions")]
        public InputActionProperty trigger;
        public InputActionProperty grip;
        public InputActionProperty primary;
        public InputActionProperty secondary;

        [Header("Continuous float actions")]
        public InputActionProperty triggerValue;
        public InputActionProperty gripValue;

        [Header("Capacitive touch actions")]
        public InputActionProperty triggerTouch;
        public InputActionProperty primaryTouch;
        public InputActionProperty secondaryTouch;

        [Header("Independent digital actions")]
        public InputActionProperty thumbstickPress;
    }

    [Header("Trigger Manager")]
    [SerializeField]
    private TriggerSlotManager slotManager;

    [Header("MAIN - Right Controller")]
    [SerializeField]
    private HandInputActions mainActions = new HandInputActions();

    [Header("SUB - Left Controller")]
    [SerializeField]
    private HandInputActions subActions = new HandInputActions();

    [Header("Input Settings")]
    [SerializeField]
    private bool enableActionsIfNeeded = true;

    /// <summary>
    /// デジタル入力が転送されたときに通知する。
    /// 引数：手、入力種類、押下状態
    /// </summary>
    public event System.Action<TriggerSide, TriggerControl, bool>
        DigitalInputForwarded;


    private readonly List<ActionBinding> bindings =
        new List<ActionBinding>();

    // プレイヤーの損傷システム
    private Transform cachedPlayerRoot;
    private IPlayerDamageSystem playerDamageSystem;
    private bool hasResolvedDamageSystem;

     // QuestTouchPlusControllerが存在しないXR Device Simulator等では、
     // 汎用XRControllerのアナログ値からTrigger/Grip入力を補完する。
     private bool mainTriggerFallbackPressed;
     private bool mainGripFallbackPressed;
     private bool subTriggerFallbackPressed;
     private bool subGripFallbackPressed;
 
     // Quest固有のTriggerTouchが解決されない環境向けの近似状態。
     private bool mainTriggerTouchFallbackTouched;
     private bool subTriggerTouchFallbackTouched;
 
     private const float DigitalFallbackThreshold = 0.5f;
     private const float TriggerTouchFallbackThreshold = 0.05f;


    private class ActionBinding
    {
        public InputAction Action;
        public Action<InputAction.CallbackContext> Performed;
        public Action<InputAction.CallbackContext> Canceled;
        public bool EnabledByRouter;
    }

    private void OnEnable()
    {
        ResetFallbackInputState();
        BindHand(mainActions, TriggerSide.Main);
        BindHand(subActions, TriggerSide.Sub);
    }

    private void OnDisable()
    {
        ReleaseFallbackInputs();

        if (slotManager != null)
        {
            slotManager.ReleaseInputs(TriggerSide.Main);
            slotManager.ReleaseInputs(TriggerSide.Sub);
        }

        UnbindAll();
    }

    private void Update()
    {
        if (slotManager == null)
            return;

        ForwardValue(
            mainActions.triggerValue,
            TriggerSide.Main,
            TriggerValueControl.Trigger
        );

        ForwardValue(
            mainActions.gripValue,
            TriggerSide.Main,
            TriggerValueControl.Grip
        );

        ForwardValue(
            subActions.triggerValue,
            TriggerSide.Sub,
            TriggerValueControl.Trigger
        );

        ForwardValue(
            subActions.gripValue,
            TriggerSide.Sub,
            TriggerValueControl.Grip
        );
    }

    // ==================================================
    // Binding
    // ==================================================

    private void BindHand(
        HandInputActions actions,
        TriggerSide side)
    {
        BindDigitalAction(
            actions.trigger,
            side,
            TriggerControl.Trigger
        );

        BindDigitalAction(
            actions.grip,
            side,
            TriggerControl.Grip
        );

        BindDigitalAction(
            actions.primary,
            side,
            TriggerControl.Primary
        );

        BindDigitalAction(
            actions.secondary,
            side,
            TriggerControl.Secondary
        );

        BindDigitalAction(
            actions.thumbstickPress,
            side,
            TriggerControl.ThumbstickPress
        );

        BindValueAction(actions.triggerValue);
        BindValueAction(actions.gripValue);

        BindTouchAction(
            actions.triggerTouch,
            side,
            TriggerTouchControl.Trigger
        );

        BindTouchAction(
            actions.primaryTouch,
            side,
            TriggerTouchControl.Primary
        );

        BindTouchAction(
            actions.secondaryTouch,
            side,
            TriggerTouchControl.Secondary
        );
    }


    private void BindDigitalAction(
        InputActionProperty property,
        TriggerSide side,
        TriggerControl control)
    {
        InputAction action = property.action;

        if (action == null)
            return;

        Action<InputAction.CallbackContext> performed = context =>
        {
            if (slotManager != null)
            {
                slotManager.SendInput(
                    side,
                    control,
                    true
                );
            }

            DigitalInputForwarded?.Invoke(
                side,
                control,
                true
            );
        };

        Action<InputAction.CallbackContext> canceled = context =>
        {
            if (slotManager != null)
            {
                slotManager.SendInput(
                    side,
                    control,
                    false
                );
            }

            DigitalInputForwarded?.Invoke(
                side,
                control,
                false
            );
        };

        RegisterAction(
            action,
            performed,
            canceled
        );
    }

    private void BindTouchAction(
        InputActionProperty property,
        TriggerSide side,
        TriggerTouchControl control)
    {
        InputAction action = property.action;

        if (action == null)
            return;

        Action<InputAction.CallbackContext> performed = context =>
        {
            if (slotManager != null)
            {
                slotManager.SendTouchInput(
                    side,
                    control,
                    true
                );
            }
        };

        Action<InputAction.CallbackContext> canceled = context =>
        {
            if (slotManager != null)
            {
                slotManager.SendTouchInput(
                    side,
                    control,
                    false
                );
            }
        };

        RegisterAction(
            action,
            performed,
            canceled
        );

        if (action.enabled &&
            action.IsPressed() &&
            slotManager != null)
        {
            slotManager.SendTouchInput(
                side,
                control,
                true
            );
        }
    }

    private void BindValueAction(InputActionProperty property)
    {
        InputAction action = property.action;

        if (action == null)
            return;

        RegisterAction(
            action,
            null,
            null
        );
    }

    private void RegisterAction(
        InputAction action,
        Action<InputAction.CallbackContext> performed,
        Action<InputAction.CallbackContext> canceled)
    {
        if (action == null)
            return;

        if (performed != null)
            action.performed += performed;

        if (canceled != null)
            action.canceled += canceled;

        bool enabledByRouter = false;

        if (enableActionsIfNeeded && !action.enabled)
        {
            action.Enable();
            enabledByRouter = true;
        }

        bindings.Add(new ActionBinding
        {
            Action = action,
            Performed = performed,
            Canceled = canceled,
            EnabledByRouter = enabledByRouter
        });
    }

    // ==================================================
    // Value forwarding
    // ==================================================

    private void ForwardValue(
        InputActionProperty property,
        TriggerSide side,
        TriggerValueControl control)
    {
        InputAction action = property.action;

        if (action == null || slotManager == null)
            return;

        float value = action.enabled
            ? action.ReadValue<float>()
            : 0f;

        // 手の損傷率に応じてアナログ入力を弱める。
        value *= GetHandControlMultiplier(side);

        slotManager.SendValueInput(
            side,
            control,
            value
        );
    }

    /// <summary>
    /// プレイヤーの損傷管理システムを取得する。
    /// TriggerSlotManagerが保持するPlayerRootから検索する。
    /// </summary>
    private void ResolvePlayerDamageSystem()
    {
        if (slotManager == null)
            return;

        Transform currentRoot = slotManager.PlayerRoot;

        // プレイヤーが変更された場合は検索し直す。
        if (currentRoot != cachedPlayerRoot)
        {
            cachedPlayerRoot = currentRoot;
            playerDamageSystem = null;
            hasResolvedDamageSystem = false;
        }

        if (hasResolvedDamageSystem || currentRoot == null)
            return;

        hasResolvedDamageSystem = true;

        // PlayerRoot自身と親階層を検索。
        MonoBehaviour[] components =
            currentRoot.GetComponentsInParent<MonoBehaviour>(true);

        for (int i = 0; i < components.Length; i++)
        {
            MonoBehaviour component = components[i];

            if (component == null ||
                !component.isActiveAndEnabled)
            {
                continue;
            }

            if (component is IPlayerDamageSystem damageSystem)
            {
                playerDamageSystem = damageSystem;
                return;
            }
        }

        // 見つからない場合は子階層も検索。
        components =
            currentRoot.GetComponentsInChildren<MonoBehaviour>(true);

        for (int i = 0; i < components.Length; i++)
        {
            MonoBehaviour component = components[i];

            if (component == null ||
                !component.isActiveAndEnabled)
            {
                continue;
            }

            if (component is IPlayerDamageSystem damageSystem)
            {
                playerDamageSystem = damageSystem;
                return;
            }
        }
    }

    /// <summary>
    /// 指定した手の損傷状態から入力倍率を取得する。
    /// 損傷システムがない環境では従来どおり1倍。
    /// </summary>
    private float GetHandControlMultiplier(TriggerSide side)
    {
        ResolvePlayerDamageSystem();

        if (playerDamageSystem == null)
            return 1f;

        float multiplier =
            playerDamageSystem.GetHandControlMultiplier(side);

        if (float.IsNaN(multiplier) ||
            float.IsInfinity(multiplier))
        {
            return 1f;
        }

        return Mathf.Clamp01(multiplier);
    }

    // ==================================================
    // Unbinding
    // ==================================================

    private void UnbindAll()
    {
        foreach (ActionBinding binding in bindings)
        {
            if (binding.Action == null)
                continue;

            if (binding.Performed != null)
            {
                binding.Action.performed -=
                    binding.Performed;
            }

            if (binding.Canceled != null)
            {
                binding.Action.canceled -=
                    binding.Canceled;
            }

            if (binding.EnabledByRouter &&
                binding.Action.enabled)
            {
                binding.Action.Disable();
            }
        }

        bindings.Clear();
    }
}
