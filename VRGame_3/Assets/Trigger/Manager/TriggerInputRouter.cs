
using UnityEngine;
using UnityEngine.InputSystem;
using UnityEngine.InputSystem.Controls;

[DisallowMultipleComponent]
public sealed class TriggerInputRouter : MonoBehaviour
{
    [Header("Trigger Manager")]
    [SerializeField]
    private TriggerSlotManager slotManager;

    [Header("Input Actions")]
    [SerializeField]
    private InputActionAsset inputActions;

    [SerializeField]
    private string actionMapName = "AdaptiveHands";

    [Header("Input Thresholds")]
    [SerializeField, Range(0.01f, 0.99f)]
    private float digitalPressThreshold = 0.5f;

    [SerializeField, Range(0.001f, 0.5f)]
    private float touchFallbackThreshold = 0.05f;

    private sealed class HandActions
    {
        public InputAction TriggerPress;
        public InputAction GripPress;
        public InputAction Primary;
        public InputAction Secondary;
        public InputAction ThumbstickPress;

        public InputAction TriggerValue;
        public InputAction GripValue;

        public InputAction TriggerTouch;
        public InputAction PrimaryTouch;
        public InputAction SecondaryTouch;

        // Generic XRController fallbacks for XR Device Simulator.
        public InputAction ThumbstickPressFallback;
        public InputAction PrimaryTouchFallback;
        public InputAction SecondaryTouchFallback;
    }

    // MAIN = Right Hand
    private readonly HandActions mainActions = new HandActions();

    // SUB = Left Hand
    private readonly HandActions subActions = new HandActions();

    private InputActionMap actionMap;

    private bool warnedMissingAsset;
    private bool warnedMissingMap;
    private bool warnedMapDisabled;
    private bool warnedMissingSlotManager;

    // =========================================================
    // Lifecycle
    // =========================================================

    private void OnEnable()
    {
        ResolveActions();
        CreateFallbackActions();
        EnableFallbackActions();
    }

    private void OnDisable()
    {
        ReleaseAllInputs();
        DisableFallbackActions();
    }

    private void OnDestroy()
    {
        DisposeFallbackActions();
    }

    private void Update()
    {
        if (slotManager == null)
        {
            if (!warnedMissingSlotManager)
            {
                Debug.LogError(
                    "TriggerInputRouter: TriggerSlotManager is not assigned.",
                    this);

                warnedMissingSlotManager = true;
            }

            return;
        }

        if (actionMap == null)
        {
            ReleaseAllInputs();
            return;
        }

        // AdaptiveHandsInputActions is enabled by InputActionManager.
        // This component must not enable or disable the shared Action Map.
        if (!actionMap.enabled)
        {
            if (!warnedMapDisabled)
            {
                ReleaseAllInputs();

                Debug.LogError(
                    "TriggerInputRouter: Action Map '" +
                    actionMapName +
                    "' is disabled. Check InputActionManager and its Action Assets.",
                    this);

                warnedMapDisabled = true;
            }

            return;
        }

        warnedMapDisabled = false;

        ForwardHand(mainActions, TriggerSide.Main);
        ForwardHand(subActions, TriggerSide.Sub);
    }

    // =========================================================
    // Action Resolution
    // =========================================================

    private void ResolveActions()
    {
        actionMap = null;

        if (inputActions == null)
        {
            if (!warnedMissingAsset)
            {
                Debug.LogError(
                    "TriggerInputRouter: AdaptiveHandsInputActions is not assigned.",
                    this);

                warnedMissingAsset = true;
            }

            return;
        }

        warnedMissingAsset = false;

        actionMap = inputActions.FindActionMap(actionMapName, false);

        if (actionMap == null)
        {
            if (!warnedMissingMap)
            {
                Debug.LogError(
                    "TriggerInputRouter: Action Map '" +
                    actionMapName +
                    "' was not found in '" +
                    inputActions.name +
                    "'.",
                    this);

                warnedMissingMap = true;
            }

            return;
        }

        warnedMissingMap = false;

        // Main = Right Controller
        ResolveHandActions(mainActions, "R_");

        // Sub = Left Controller
        ResolveHandActions(subActions, "L_");
    }

    private void ResolveHandActions(
        HandActions target,
        string prefix)
    {
        target.TriggerPress = FindAction(prefix + "TriggerPress");
        target.GripPress = FindAction(prefix + "GripPress");
        target.Primary = FindAction(prefix + "Primary");
        target.Secondary = FindAction(prefix + "Secondary");
        target.ThumbstickPress = FindAction(prefix + "ThumbstickPress");

        target.TriggerValue = FindAction(prefix + "Trigger");
        target.GripValue = FindAction(prefix + "Grip");

        target.TriggerTouch = FindAction(prefix + "TriggerTouch");
        target.PrimaryTouch = FindAction(prefix + "PrimaryTouched");
        target.SecondaryTouch = FindAction(prefix + "SecondaryTouched");
    }

    private InputAction FindAction(string actionName)
    {
        if (actionMap == null)
            return null;

        InputAction action = actionMap.FindAction(actionName, false);

        if (action == null)
        {
            Debug.LogError(
                "TriggerInputRouter: Required Action '" +
                actionMapName +
                "/" +
                actionName +
                "' was not found.",
                this);
        }

        return action;
    }

    // =========================================================
    // Simulator Fallback Actions
    // =========================================================

    private void CreateFallbackActions()
    {
        if (mainActions.ThumbstickPressFallback == null)
        {
            mainActions.ThumbstickPressFallback = CreateButtonAction(
                "Main_ThumbstickPress_Fallback",
                "<XRController>{RightHand}/primary2DAxisClick");
        }

        if (subActions.ThumbstickPressFallback == null)
        {
            subActions.ThumbstickPressFallback = CreateButtonAction(
                "Sub_ThumbstickPress_Fallback",
                "<XRController>{LeftHand}/primary2DAxisClick");
        }

        if (mainActions.PrimaryTouchFallback == null)
        {
            mainActions.PrimaryTouchFallback = CreateButtonAction(
                "Main_PrimaryTouch_Fallback",
                "<XRController>{RightHand}/primaryTouch");
        }

        if (subActions.PrimaryTouchFallback == null)
        {
            subActions.PrimaryTouchFallback = CreateButtonAction(
                "Sub_PrimaryTouch_Fallback",
                "<XRController>{LeftHand}/primaryTouch");
        }

        if (mainActions.SecondaryTouchFallback == null)
        {
            mainActions.SecondaryTouchFallback = CreateButtonAction(
                "Main_SecondaryTouch_Fallback",
                "<XRController>{RightHand}/secondaryTouch");
        }

        if (subActions.SecondaryTouchFallback == null)
        {
            subActions.SecondaryTouchFallback = CreateButtonAction(
                "Sub_SecondaryTouch_Fallback",
                "<XRController>{LeftHand}/secondaryTouch");
        }
    }

    private static InputAction CreateButtonAction(
        string actionName,
        string bindingPath)
    {
        return new InputAction(
            name: actionName,
            type: InputActionType.Button,
            binding: bindingPath,
            expectedControlType: "Button");
    }

    private void EnableFallbackActions()
    {
        EnableFallbackActionsForHand(mainActions);
        EnableFallbackActionsForHand(subActions);
    }

    private void EnableFallbackActionsForHand(HandActions actions)
    {
        actions.ThumbstickPressFallback?.Enable();
        actions.PrimaryTouchFallback?.Enable();
        actions.SecondaryTouchFallback?.Enable();
    }

    private void DisableFallbackActions()
    {
        DisableFallbackActionsForHand(mainActions);
        DisableFallbackActionsForHand(subActions);
    }

    private void DisableFallbackActionsForHand(HandActions actions)
    {
        actions.ThumbstickPressFallback?.Disable();
        actions.PrimaryTouchFallback?.Disable();
        actions.SecondaryTouchFallback?.Disable();
    }

    private void DisposeFallbackActions()
    {
        DisposeFallbackActionsForHand(mainActions);
        DisposeFallbackActionsForHand(subActions);
    }

    private void DisposeFallbackActionsForHand(HandActions actions)
    {
        actions.ThumbstickPressFallback?.Dispose();
        actions.PrimaryTouchFallback?.Dispose();
        actions.SecondaryTouchFallback?.Dispose();

        actions.ThumbstickPressFallback = null;
        actions.PrimaryTouchFallback = null;
        actions.SecondaryTouchFallback = null;
    }

    // =========================================================
    // Input Forwarding
    // =========================================================

    private void ForwardHand(
        HandActions actions,
        TriggerSide side)
    {
        float triggerValue = ReadFloat(actions.TriggerValue);
        float gripValue = ReadFloat(actions.GripValue);

        // Digital inputs remain independent from analog values.
        bool triggerPressed = ReadDigitalOrAnalogFallback(
            actions.TriggerPress,
            actions.TriggerValue);

        bool gripPressed = ReadDigitalOrAnalogFallback(
            actions.GripPress,
            actions.GripValue);

        bool primaryPressed = ReadButton(actions.Primary);
        bool secondaryPressed = ReadButton(actions.Secondary);

        bool thumbstickPressed = ReadButtonWithFallback(
            actions.ThumbstickPress,
            actions.ThumbstickPressFallback);

        // Trigger touch:
        // Quest uses the actual capacitive control.
        // Simulator fallback uses a small trigger-value threshold.
        bool triggerTouched = ReadTouch(
            actions.TriggerTouch,
            null,
            actions.TriggerValue,
            null);

        // Face-button touch:
        // Quest uses QuestTouchPlus controls.
        // Simulator uses generic XRController touch controls.
        bool primaryTouched = ReadTouch(
            actions.PrimaryTouch,
            actions.PrimaryTouchFallback,
            null,
            actions.Primary);

        bool secondaryTouched = ReadTouch(
            actions.SecondaryTouch,
            actions.SecondaryTouchFallback,
            null,
            actions.Secondary);

        // Digital route.
        slotManager.SendInput(
            side,
            TriggerControl.Trigger,
            triggerPressed);

        slotManager.SendInput(
            side,
            TriggerControl.Grip,
            gripPressed);

        slotManager.SendInput(
            side,
            TriggerControl.Primary,
            primaryPressed);

        slotManager.SendInput(
            side,
            TriggerControl.Secondary,
            secondaryPressed);

        slotManager.SendInput(
            side,
            TriggerControl.ThumbstickPress,
            thumbstickPressed);

        // Continuous float route.
        // Do not convert these values to bool.
        slotManager.SendValueInput(
            side,
            TriggerValueControl.Trigger,
            triggerValue);

        slotManager.SendValueInput(
            side,
            TriggerValueControl.Grip,
            gripValue);

        // Capacitive touch route.
        slotManager.SendTouchInput(
            side,
            TriggerTouchControl.Trigger,
            triggerTouched);

        slotManager.SendTouchInput(
            side,
            TriggerTouchControl.Primary,
            primaryTouched);

        slotManager.SendTouchInput(
            side,
            TriggerTouchControl.Secondary,
            secondaryTouched);
    }

    // =========================================================
    // Input Reading
    // =========================================================

    private static bool HasResolvedControls(InputAction action)
    {
        return action != null &&
               action.enabled &&
               action.controls.Count > 0;
    }

    private static float ReadFloat(InputAction action)
    {
        if (action == null || !action.enabled)
            return 0f;

        return Mathf.Clamp01(action.ReadValue<float>());
    }

    private static bool ReadButton(InputAction action)
    {
        if (!HasResolvedControls(action))
            return false;

        var controls = action.controls;

        for (int i = 0; i < controls.Count; i++)
        {
            ButtonControl button = controls[i] as ButtonControl;

            if (button != null && button.isPressed)
                return true;
        }

        return false;
    }

    private bool ReadDigitalOrAnalogFallback(
        InputAction buttonAction,
        InputAction analogAction)
    {
        // Prefer the dedicated digital action on Quest.
        if (HasResolvedControls(buttonAction))
            return ReadButton(buttonAction);

        // XR Device Simulator exposes generic trigger/grip axes.
        return ReadFloat(analogAction) >= digitalPressThreshold;
    }

    private bool ReadButtonWithFallback(
        InputAction preferredAction,
        InputAction fallbackAction)
    {
        if (HasResolvedControls(preferredAction))
            return ReadButton(preferredAction);

        return ReadButton(fallbackAction);
    }

    private bool ReadTouch(
        InputAction preferredAction,
        InputAction fallbackAction,
        InputAction analogFallback,
        InputAction digitalFallback)
    {
        if (HasResolvedControls(preferredAction))
            return ReadButton(preferredAction);

        if (HasResolvedControls(fallbackAction))
            return ReadButton(fallbackAction);

        if (analogFallback != null)
        {
            return ReadFloat(analogFallback) >=
                   touchFallbackThreshold;
        }

        // Last-resort approximation for controllers without capacitive touch.
        return ReadButton(digitalFallback);
    }

    // =========================================================
    // Forced Release
    // =========================================================

    private void ReleaseAllInputs()
    {
        if (slotManager == null)
            return;

        slotManager.ReleaseInputs(TriggerSide.Main);
        slotManager.ReleaseInputs(TriggerSide.Sub);
    }

    // =========================================================
    // Diagnostics
    // =========================================================

    [ContextMenu("Log Input Status")]
    private void LogInputStatus()
    {
        Debug.Log(
            "[TriggerInputRouter]\n" +
            "Asset: " +
            (inputActions != null ? inputActions.name : "MISSING") +
            "\nAction Map: " +
            (actionMap != null ? actionMap.name : "MISSING") +
            "\nMap Enabled: " +
            (actionMap != null && actionMap.enabled) +
            "\n\nMAIN - Right Hand\n" +
            Describe(mainActions.TriggerPress) + "\n" +
            Describe(mainActions.GripPress) + "\n" +
            Describe(mainActions.Primary) + "\n" +
            Describe(mainActions.Secondary) + "\n" +
            Describe(mainActions.ThumbstickPress) + "\n" +
            Describe(mainActions.TriggerValue) + "\n" +
            Describe(mainActions.GripValue) + "\n" +
            Describe(mainActions.TriggerTouch) + "\n" +
            Describe(mainActions.PrimaryTouch) + "\n" +
            Describe(mainActions.SecondaryTouch) +
            "\n\nSUB - Left Hand\n" +
            Describe(subActions.TriggerPress) + "\n" +
            Describe(subActions.GripPress) + "\n" +
            Describe(subActions.Primary) + "\n" +
            Describe(subActions.Secondary) + "\n" +
            Describe(subActions.ThumbstickPress) + "\n" +
            Describe(subActions.TriggerValue) + "\n" +
            Describe(subActions.GripValue) + "\n" +
            Describe(subActions.TriggerTouch) + "\n" +
            Describe(subActions.PrimaryTouch) + "\n" +
            Describe(subActions.SecondaryTouch),
            this);
    }

    private static string Describe(InputAction action)
    {
        if (action == null)
            return "MISSING";

        return action.name +
               ": enabled=" + action.enabled +
               ", controls=" + action.controls.Count;
    }

    private void OnValidate()
    {
        digitalPressThreshold =
            Mathf.Clamp(digitalPressThreshold, 0.01f, 0.99f);

        touchFallbackThreshold =
            Mathf.Clamp(touchFallbackThreshold, 0.001f, 0.5f);
    }
}
