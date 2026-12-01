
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

    private class ActionBinding
    {
        public InputAction Action;
        public Action<InputAction.CallbackContext> Performed;
        public Action<InputAction.CallbackContext> Canceled;
        public bool EnabledByRouter;
    }

    private void OnEnable()
    {
        BindHand(mainActions, TriggerSide.Main);
        BindHand(subActions, TriggerSide.Sub);
    }

    private void OnDisable()
    {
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

        if (action == null)
            return;

        float value = action.enabled
            ? action.ReadValue<float>()
            : 0f;

        slotManager.SendValueInput(
            side,
            control,
            value
        );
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
