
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
    /// �f�W�^�����͂��]�����ꂽ�Ƃ��ɒʒm����B
    /// �����F��A���͎�ށA�������
    /// </summary>
    public event System.Action<TriggerSide, TriggerControl, bool>
        DigitalInputForwarded;


    private readonly List<ActionBinding> bindings =
        new List<ActionBinding>();

    // �v���C���[�̑����V�X�e��
    private Transform cachedPlayerRoot;
    private IPlayerDamageSystem playerDamageSystem;
    private bool hasResolvedDamageSystem;

    // QuestTouchPlusController�����݂��Ȃ�XR Device Simulator���ł́A
    // �ėpXRController�̃A�i���O�l����Trigger/Grip���͂�⊮����B
    private bool mainTriggerFallbackPressed;
    private bool mainGripFallbackPressed;
    private bool subTriggerFallbackPressed;
    private bool subGripFallbackPressed;

    // InputActionイベントと毎フレームの状態確認を同じ状態に統合する。
    private bool mainTriggerRoutedPressed;
    private bool mainGripRoutedPressed;
    private bool subTriggerRoutedPressed;
    private bool subGripRoutedPressed;


    // Quest�ŗL��TriggerTouch����������Ȃ��������̋ߎ���ԁB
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

        float mainTriggerValue = ForwardValue(
            mainActions.triggerValue,
            TriggerSide.Main,
            TriggerValueControl.Trigger);

        float mainGripValue = ForwardValue(
            mainActions.gripValue,
            TriggerSide.Main,
            TriggerValueControl.Grip);

        float subTriggerValue = ForwardValue(
            subActions.triggerValue,
            TriggerSide.Sub,
            TriggerValueControl.Trigger);

        float subGripValue = ForwardValue(
            subActions.gripValue,
            TriggerSide.Sub,
            TriggerValueControl.Grip);

        ForwardDigitalFallback(
            mainActions.trigger, TriggerSide.Main,
            TriggerControl.Trigger, mainTriggerValue,
            ref mainTriggerFallbackPressed);

        ForwardDigitalFallback(
            mainActions.grip, TriggerSide.Main,
            TriggerControl.Grip, mainGripValue,
            ref mainGripFallbackPressed);

        ForwardDigitalFallback(
            subActions.trigger, TriggerSide.Sub,
            TriggerControl.Trigger, subTriggerValue,
            ref subTriggerFallbackPressed);

        ForwardDigitalFallback(
            subActions.grip, TriggerSide.Sub,
            TriggerControl.Grip, subGripValue,
            ref subGripFallbackPressed);

        ForwardTriggerTouchFallback(
            mainActions.triggerTouch, TriggerSide.Main,
            mainTriggerValue, ref mainTriggerTouchFallbackTouched);

        ForwardTriggerTouchFallback(
            subActions.triggerTouch, TriggerSide.Sub,
            subTriggerValue, ref subTriggerTouchFallbackTouched);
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
            ForwardDigitalInput(side, control, true);
        };

        Action<InputAction.CallbackContext> canceled = context =>
        {
            ForwardDigitalInput(side, control, false);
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

    private float ForwardValue(
        InputActionProperty property,
        TriggerSide side,
        TriggerValueControl control)
    {
        InputAction action = property.action;

        if (action == null || slotManager == null)
            return 0f;

        float value = action.enabled
            ? action.ReadValue<float>()
            : 0f;

        value *= GetHandControlMultiplier(side);

        slotManager.SendValueInput(side, control, value);
        return value;
    }

    /// <summary>
    /// �v���C���[�̑����Ǘ��V�X�e�����擾����B
    /// TriggerSlotManager���ێ�����PlayerRoot���猟������B
    /// </summary>
    private void ResolvePlayerDamageSystem()
    {
        if (slotManager == null)
            return;

        Transform currentRoot = slotManager.PlayerRoot;

        // �v���C���[���ύX���ꂽ�ꍇ�͌����������B
        if (currentRoot != cachedPlayerRoot)
        {
            cachedPlayerRoot = currentRoot;
            playerDamageSystem = null;
            hasResolvedDamageSystem = false;
        }

        if (hasResolvedDamageSystem || currentRoot == null)
            return;

        hasResolvedDamageSystem = true;

        // PlayerRoot���g�Ɛe�K�w�������B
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

        // ������Ȃ��ꍇ�͎q�K�w�������B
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
    /// �w�肵����̑�����Ԃ�����͔{�����擾����B
    /// �����V�X�e�����Ȃ����ł͏]���ǂ���1�{�B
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

    private static bool HasResolvedControls(InputActionProperty property)
    {
        InputAction action = property.action;
        return action != null && action.enabled && action.controls.Count > 0;
    }

    private void ForwardDigitalFallback(
        InputActionProperty digitalProperty,
        TriggerSide side,
        TriggerControl control,
        float analogValue,
        ref bool fallbackPressed)
    {
        bool pressed;

        // デジタルActionが実デバイスに接続されていれば、
        // performed/canceledイベントだけでなく現在の押下状態も毎フレーム確認する。
        if (HasResolvedControls(digitalProperty))
        {
            pressed = digitalProperty.action.IsPressed();
        }
        else
        {
            // XR Device Simulatorなど、Quest固有デジタルActionが解決されない環境では
            // 汎用XRControllerのアナログ値から押下状態を補う。
            pressed = analogValue >= DigitalFallbackThreshold;
        }

        fallbackPressed = pressed;
        ForwardDigitalInput(side, control, pressed);
    }

    private void ForwardDigitalInput(
    TriggerSide side,
    TriggerControl control,
    bool pressed)
    {
        // TriggerとGripはイベントとポーリングの両方から届くため、
        // ここで同じ押下状態の二重転送を防ぐ。
        if (control == TriggerControl.Trigger ||
            control == TriggerControl.Grip)
        {
            bool previous = GetRoutedDigitalState(side, control);
            if (previous == pressed)
                return;

            SetRoutedDigitalState(side, control, pressed);
        }

        if (slotManager != null)
            slotManager.SendInput(side, control, pressed);

        DigitalInputForwarded?.Invoke(side, control, pressed);
    }

    private bool GetRoutedDigitalState(
        TriggerSide side,
        TriggerControl control)
    {
        if (side == TriggerSide.Main)
        {
            if (control == TriggerControl.Trigger)
                return mainTriggerRoutedPressed;

            if (control == TriggerControl.Grip)
                return mainGripRoutedPressed;
        }
        else
        {
            if (control == TriggerControl.Trigger)
                return subTriggerRoutedPressed;

            if (control == TriggerControl.Grip)
                return subGripRoutedPressed;
        }

        return false;
    }

    private void SetRoutedDigitalState(
        TriggerSide side,
        TriggerControl control,
        bool pressed)
    {
        if (side == TriggerSide.Main)
        {
            if (control == TriggerControl.Trigger)
                mainTriggerRoutedPressed = pressed;
            else if (control == TriggerControl.Grip)
                mainGripRoutedPressed = pressed;
        }
        else
        {
            if (control == TriggerControl.Trigger)
                subTriggerRoutedPressed = pressed;
            else if (control == TriggerControl.Grip)
                subGripRoutedPressed = pressed;
        }
    }


    private void ForwardTriggerTouchFallback(
        InputActionProperty touchProperty,
        TriggerSide side,
        float analogValue,
        ref bool fallbackTouched)
    {
        bool touched =
            !HasResolvedControls(touchProperty) &&
            analogValue >= TriggerTouchFallbackThreshold;

        if (touched == fallbackTouched)
            return;

        fallbackTouched = touched;

        if (slotManager != null)
        {
            slotManager.SendTouchInput(
                side,
                TriggerTouchControl.Trigger,
                touched);
        }
    }

    private void ResetFallbackInputState()
    {
        mainTriggerFallbackPressed = false;
        mainGripFallbackPressed = false;
        subTriggerFallbackPressed = false;
        subGripFallbackPressed = false;
        mainTriggerTouchFallbackTouched = false;
        subTriggerTouchFallbackTouched = false;

        mainTriggerRoutedPressed = false;
        mainGripRoutedPressed = false;
        subTriggerRoutedPressed = false;
        subGripRoutedPressed = false;
    }

    private void ReleaseFallbackInputs()
    {
        ReleaseDigitalFallback(
            TriggerSide.Main, TriggerControl.Trigger,
            ref mainTriggerFallbackPressed);

        ReleaseDigitalFallback(
            TriggerSide.Main, TriggerControl.Grip,
            ref mainGripFallbackPressed);

        ReleaseDigitalFallback(
            TriggerSide.Sub, TriggerControl.Trigger,
            ref subTriggerFallbackPressed);

        ReleaseDigitalFallback(
            TriggerSide.Sub, TriggerControl.Grip,
            ref subGripFallbackPressed);

        ReleaseTouchFallback(
            TriggerSide.Main, ref mainTriggerTouchFallbackTouched);

        ReleaseTouchFallback(
            TriggerSide.Sub, ref subTriggerTouchFallbackTouched);
    }

    private void ReleaseDigitalFallback(
        TriggerSide side,
        TriggerControl control,
        ref bool fallbackPressed)
    {
        fallbackPressed = false;
        ForwardDigitalInput(side, control, false);
    }

    private void ReleaseTouchFallback(
        TriggerSide side,
        ref bool fallbackTouched)
    {
        if (!fallbackTouched)
            return;

        fallbackTouched = false;

        if (slotManager != null)
        {
            slotManager.SendTouchInput(
                side,
                TriggerTouchControl.Trigger,
                false);
        }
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
