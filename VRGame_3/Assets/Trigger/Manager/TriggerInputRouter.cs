using System;
using System.Collections.Generic;
using UnityEngine;
using UnityEngine.InputSystem;

public class TriggerInputRouter : MonoBehaviour
{
    [Serializable]
    private class HandInputActions
    {
        [Header("Existing digital actions (preserved)")]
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
            // This clears digital, touch and float state in the active behaviours.
            slotManager.ReleaseInputs(TriggerSide.Main);
            slotManager.ReleaseInputs(TriggerSide.Sub);
        }

        UnbindAll();
    }

    private void Update()
    {
        if (slotManager == null)
            return;

        // Value actions are sampled continuously. This also sends the current value
        // to a newly selected slot if the user changes slots while holding a control.
        ForwardValue(mainActions.triggerValue, TriggerSide.Main, TriggerValueControl.Trigger);
        ForwardValue(mainActions.gripValue, TriggerSide.Main, TriggerValueControl.Grip);
        ForwardValue(subActions.triggerValue, TriggerSide.Sub, TriggerValueControl.Trigger);
        ForwardValue(subActions.gripValue, TriggerSide.Sub, TriggerValueControl.Grip);
    }

    // -----------------------------------------------------------------
    // Binding
    // -----------------------------------------------------------------

    private void BindHand(HandInputActions actions, TriggerSide side)
    {
        // Keep the existing bool input route unchanged for other triggers.
        BindDigitalAction(actions.trigger, side, TriggerControl.Trigger);
        BindDigitalAction(actions.grip, side, TriggerControl.Grip);
        BindDigitalAction(actions.primary, side, TriggerControl.Primary);
        BindDigitalAction(actions.secondary, side, TriggerControl.Secondary);
        BindDigitalAction(actions.thumbstickPress, side, TriggerControl.ThumbstickPress);

        // Float actions are enabled/tracked here and sampled in Update.
        BindValueAction(actions.triggerValue);
        BindValueAction(actions.gripValue);

        // Capacitive touches use a dedicated bool route, not TriggerControl.
        BindTouchAction(actions.triggerTouch, side, TriggerTouchControl.Trigger);
        BindTouchAction(actions.primaryTouch, side, TriggerTouchControl.Primary);
        BindTouchAction(actions.secondaryTouch, side, TriggerTouchControl.Secondary);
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
            if (slotManager == null)
                return;

            // Grasshopper選択中は右手Primaryの押下を
            // Trigger側へ送らない。
            //
            // 右手AボタンはJumpProviderのJump入力として使用する。
            if (side == TriggerSide.Main &&
                control == TriggerControl.Primary &&
                IsGrasshopperActive())
            {
                return;
            }

            slotManager.SendInput(
                side,
                control,
                true
            );
        };

        Action<InputAction.CallbackContext> canceled = context =>
        {
            if (slotManager == null)
                return;

            // 解除入力は常に送る。
            // すでに押下状態がなければTriggerBehaviour側で無視される。
            slotManager.SendInput(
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

    private bool IsGrasshopperActive()
    {
        if (slotManager == null)
            return false;

        GrasshopperJumpController controller =
            slotManager.GetComponent<GrasshopperJumpController>();

        return controller != null &&
               controller.IsGrasshopperActive;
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
                slotManager.SendTouchInput(side, control, true);
        };

        Action<InputAction.CallbackContext> canceled = context =>
        {
            if (slotManager != null)
                slotManager.SendTouchInput(side, control, false);
        };

        RegisterAction(action, performed, canceled);

        // Button actions with initialStateCheck disabled may not emit performed
        // when the router starts while the user's finger is already touching.
        if (action.enabled && action.IsPressed() && slotManager != null)
            slotManager.SendTouchInput(side, control, true);
    }

    private void BindValueAction(InputActionProperty property)
    {
        InputAction action = property.action;
        if (action == null)
            return;

        // Do not convert a float to bool or route it through TriggerControl.
        // RegisterAction only manages its enable/disable lifetime.
        RegisterAction(action, null, null);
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

    // -----------------------------------------------------------------
    // Value forwarding
    // -----------------------------------------------------------------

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

        slotManager.SendValueInput(side, control, value);
    }

    // -----------------------------------------------------------------
    // Unbinding
    // -----------------------------------------------------------------

    private void UnbindAll()
    {
        foreach (ActionBinding binding in bindings)
        {
            if (binding.Action == null)
                continue;

            if (binding.Performed != null)
                binding.Action.performed -= binding.Performed;

            if (binding.Canceled != null)
                binding.Action.canceled -= binding.Canceled;

            if (binding.EnabledByRouter && binding.Action.enabled)
                binding.Action.Disable();
        }

        bindings.Clear();
    }
}
