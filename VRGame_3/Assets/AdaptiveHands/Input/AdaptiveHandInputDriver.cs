
using UnityEngine;
using UnityEngine.InputSystem;
using UnityEngine.InputSystem.Controls;
using Debug = UnityEngine.Debug;

namespace AdaptiveHands
{
    /// <summary>
    /// Reads Quest Touch Plus controller inputs
    /// and sends them to the hand pose controller.
    /// Attach one instance to each RiggedHand object.
    /// </summary>
    public class AdaptiveHandInputDriver : MonoBehaviour
    {
        public enum HandSide
        {
            Left,
            Right
        }

        [Header("References")]
        [SerializeField] private RiggedHand riggedHand;
        [SerializeField] private HandPoseController poseController;
        [SerializeField] private InputActionAsset inputActions;

        [Header("Damage Integration")]
        [SerializeField]
        [Tooltip("未設定の場合は親階層からIPlayerDamageSystemを自動取得する。")]
        private MonoBehaviour damageSystemComponent;

        [Header("Controller")]
        [SerializeField] private HandSide handSide;

#if UNITY_EDITOR
        [Header("Editor Debug Input")]
        [SerializeField] private bool useDebugInput;

        [Header("Analog Inputs")]
        [SerializeField, Range(0f, 1f)]
        private float debugTrigger;

        [SerializeField, Range(0f, 1f)]
        private float debugGrip;

        [Header("Index Inputs")]
        [SerializeField] private bool debugTriggerTouch;

        [SerializeField, Range(0f, 1f)]
        private float debugTriggerProximity;

        [SerializeField, Range(0f, 1f)]
        private float debugTriggerCurl;

        [SerializeField, Range(0f, 1f)]
        private float debugTriggerSlide;

        [SerializeField, Range(0f, 1f)]
        private float debugTriggerForce;

        [Header("Thumb Inputs")]
        [SerializeField, Range(0f, 1f)]
        private float debugThumbProximity;

        [SerializeField] private bool debugThumbrestTouched;
        [SerializeField] private bool debugThumbstickTouched;
        [SerializeField] private bool debugPrimaryTouched;
        [SerializeField] private bool debugSecondaryTouched;
#endif

        private InputAction trigger;
        private InputAction grip;

        private IPlayerDamageSystem damageSystem;
        private bool damageSystemResolved;

        private InputAction triggerTouch;
        private InputAction triggerProximity;
        private InputAction triggerCurl;
        private InputAction triggerSlide;
        private InputAction triggerForce;

        private InputAction thumbProximity;
        private InputAction thumbrestTouched;
        private InputAction thumbstickTouched;
        private InputAction primaryTouched;
        private InputAction secondaryTouched;

        // Generic XRController fallbacks for XR Device Simulator.
        private InputAction fallbackThumbstickTouched;
        private InputAction fallbackPrimaryTouched;
        private InputAction fallbackSecondaryTouched;

        private bool initialized;

        private const float TriggerTouchFallbackThreshold = 0.05f;

        // =====================================================
        // Initialization
        // =====================================================

        private void Awake()
        {
            if (riggedHand == null)
                riggedHand = GetComponent<RiggedHand>();

            if (poseController == null)
                poseController = GetComponent<HandPoseController>();

            if (riggedHand == null)
            {
                Debug.LogError(
                    "RiggedHand reference is missing.",
                    this);

                return;
            }

            if (poseController == null)
            {
                Debug.LogError(
                    "HandPoseController reference is missing.",
                    this);

                return;
            }

            ResolveDamageSystem();
            InputActionMap map = null;

            if (inputActions != null)
            {
                map = inputActions.FindActionMap(
                    "AdaptiveHands",
                    false);
            }

            if (map != null)
            {
                string prefix =
                    handSide == HandSide.Left ? "L_" : "R_";

                trigger = FindAction(map, prefix + "Trigger");
                grip = FindAction(map, prefix + "Grip");

                triggerTouch = FindAction(map, prefix + "TriggerTouch");
                triggerProximity = FindAction(map, prefix + "TriggerProximity");
                triggerCurl = FindAction(map, prefix + "TriggerCurl");
                triggerSlide = FindAction(map, prefix + "TriggerSlide");
                triggerForce = FindAction(map, prefix + "TriggerForce");

                thumbProximity = FindAction(map, prefix + "ThumbProximity");
                thumbrestTouched = FindAction(map, prefix + "ThumbrestTouched");
                thumbstickTouched = FindAction(map, prefix + "ThumbstickTouched");
                primaryTouched = FindAction(map, prefix + "PrimaryTouched");
                secondaryTouched = FindAction(map, prefix + "SecondaryTouched");
            }

            CreateFallbackActions();

#if UNITY_EDITOR
            if (useDebugInput)
            {
                initialized = true;
                return;
            }
#endif

            if (inputActions == null)
            {
                Debug.LogError(
                    "AdaptiveHandsInputActions is not assigned.",
                    this);

                return;
            }

            if (map == null)
            {
                Debug.LogError(
                    "Action Map 'AdaptiveHands' was not found.",
                    this);

                return;
            }

            initialized = true;
        }

        /// <summary>
        /// IPlayerDamageSystemを取得する。
        /// Inspector参照がなければ親階層から自動検索する。
        /// </summary>
        private void ResolveDamageSystem()
        {
            if (damageSystemResolved)
                return;

            damageSystemResolved = true;

            // Inspector参照を優先する。
            if (damageSystemComponent != null)
            {
                damageSystem =
                    damageSystemComponent as IPlayerDamageSystem;

                if (damageSystem != null &&
                    damageSystemComponent.isActiveAndEnabled)
                {
                    return;
                }

                Debug.LogWarning(
                    "AdaptiveHandInputDriver: Assigned Damage System " +
                    "does not implement IPlayerDamageSystem or is disabled. " +
                    "Searching parent hierarchy.",
                    this);

                damageSystem = null;
                damageSystemComponent = null;
            }

            // 手の親階層から検索する。
            MonoBehaviour[] components =
                GetComponentsInParent<MonoBehaviour>(true);

            for (int i = 0; i < components.Length; i++)
            {
                MonoBehaviour component = components[i];

                if (component == null ||
                    !component.isActiveAndEnabled)
                {
                    continue;
                }

                if (component is IPlayerDamageSystem found)
                {
                    damageSystemComponent = component;
                    damageSystem = found;
                    return;
                }
            }
        }

        /// <summary>
        /// 手の損傷率から指の操作倍率を取得する。
        /// </summary>
        private float GetHandControlMultiplier()
        {
            ResolveDamageSystem();

            if (damageSystem == null ||
                damageSystemComponent == null)
            {
                // 損傷管理がない既存環境では通常動作。
                return 1f;
            }

            TriggerSide side =
                handSide == HandSide.Right
                    ? TriggerSide.Main
                    : TriggerSide.Sub;

            float multiplier =
                damageSystem.GetHandControlMultiplier(side);

            if (float.IsNaN(multiplier) ||
                float.IsInfinity(multiplier))
            {
                return 1f;
            }

            return Mathf.Clamp01(multiplier);
        }

        /// <summary>
        /// 手の損傷倍率を各アナログ入力に適用する。
        /// </summary>
        private void ApplyHandDamageMultiplier(
            ref float triggerValue,
            ref float gripValue,
            ref float proximityValue,
            ref float curlValue,
            ref float slideValue,
            ref float forceValue,
            ref float thumbValue)
        {
            float multiplier = GetHandControlMultiplier();

            triggerValue *= multiplier;
            gripValue *= multiplier;
            proximityValue *= multiplier;
            curlValue *= multiplier;
            slideValue *= multiplier;
            forceValue *= multiplier;
            thumbValue *= multiplier;
        }

        private InputAction FindAction(
            InputActionMap map,
            string actionName)
        {
            InputAction action = map.FindAction(
                actionName,
                false);

            if (action == null)
            {
                Debug.LogError(
                    $"Input Action '{actionName}' was not found.",
                    this);
            }

            return action;
        }

        // =====================================================
        // Fallback Actions
        // =====================================================

        private void CreateFallbackActions()
        {
            string handUsage =
                handSide == HandSide.Left
                    ? "LeftHand"
                    : "RightHand";

            fallbackThumbstickTouched ??= new InputAction(
                name: "AdaptiveHands_ThumbstickTouch_Fallback",
                type: InputActionType.Button,
                binding: $"<XRController>{{{handUsage}}}/primary2DAxisTouch",
                expectedControlType: "Button");

            fallbackPrimaryTouched ??= new InputAction(
                name: "AdaptiveHands_PrimaryTouch_Fallback",
                type: InputActionType.Button,
                binding: $"<XRController>{{{handUsage}}}/primaryTouch",
                expectedControlType: "Button");

            fallbackSecondaryTouched ??= new InputAction(
                name: "AdaptiveHands_SecondaryTouch_Fallback",
                type: InputActionType.Button,
                binding: $"<XRController>{{{handUsage}}}/secondaryTouch",
                expectedControlType: "Button");
        }

        private void OnEnable()
        {
            fallbackThumbstickTouched?.Enable();
            fallbackPrimaryTouched?.Enable();
            fallbackSecondaryTouched?.Enable();
        }

        private void OnDisable()
        {
            fallbackThumbstickTouched?.Disable();
            fallbackPrimaryTouched?.Disable();
            fallbackSecondaryTouched?.Disable();
        }

        private void OnDestroy()
        {
            fallbackThumbstickTouched?.Dispose();
            fallbackPrimaryTouched?.Dispose();
            fallbackSecondaryTouched?.Dispose();

            fallbackThumbstickTouched = null;
            fallbackPrimaryTouched = null;
            fallbackSecondaryTouched = null;
        }

        // =====================================================
        // Input Reading
        // =====================================================

        private float ReadAxis(InputAction action)
        {
            if (action == null || !action.enabled)
                return 0f;

            return Mathf.Clamp01(action.ReadValue<float>());
        }

        private static bool HasResolvedControls(InputAction action)
        {
            return action != null &&
                   action.enabled &&
                   action.controls.Count > 0;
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

        private static bool ReadButtonWithFallback(
            InputAction preferredAction,
            InputAction fallbackAction)
        {
            if (HasResolvedControls(preferredAction))
                return ReadButton(preferredAction);

            return ReadButton(fallbackAction);
        }

        private bool ReadTriggerTouch()
        {
            // Actual capacitive touch is preferred on Quest.
            if (HasResolvedControls(triggerTouch))
                return ReadButton(triggerTouch);

            // The simulator does not provide Quest-specific triggerTouched.
            // Use a small analog threshold as an approximation.
            return ReadAxis(trigger) >= TriggerTouchFallbackThreshold;
        }

        // =====================================================
        // Update
        // =====================================================

        private void Update()
        {
            if (!initialized)
                return;

            HandInputState inputState;

#if UNITY_EDITOR
            // Use manually configured inputs in Unity Editor.
            if (useDebugInput)
            {
                float debugTriggerValue = debugTrigger;
                float debugGripValue = debugGrip;
                float debugProximityValue = debugTriggerProximity;
                float debugCurlValue = debugTriggerCurl;
                float debugSlideValue = debugTriggerSlide;
                float debugForceValue = debugTriggerForce;
                float debugThumbValue = debugThumbProximity;

                ApplyHandDamageMultiplier(
                    ref debugTriggerValue,
                    ref debugGripValue,
                    ref debugProximityValue,
                    ref debugCurlValue,
                    ref debugSlideValue,
                    ref debugForceValue,
                    ref debugThumbValue);

                inputState = new HandInputState(
                    debugTriggerValue,
                    debugGripValue,
                    debugTriggerTouch,
                    debugProximityValue,
                    debugCurlValue,
                    debugSlideValue,
                    debugForceValue,
                    debugThumbValue,
                    debugThumbrestTouched,
                    debugThumbstickTouched,
                    debugPrimaryTouched,
                    debugSecondaryTouched
                );

                poseController.ProcessInput(inputState);
                return;
            }
#endif

            // Actual controller analog inputs.
            float triggerValue = ReadAxis(trigger);
            float gripValue = ReadAxis(grip);

            // Quest capacitive trigger touch, with simulator fallback.
            bool isTriggerTouched = ReadTriggerTouch();

            float proximityValue = ReadAxis(triggerProximity);
            float curlValue = ReadAxis(triggerCurl);
            float slideValue = ReadAxis(triggerSlide);
            float forceValue = ReadAxis(triggerForce);

            float thumbValue = ReadAxis(thumbProximity);

            // Hand injury multiplier.
            ApplyHandDamageMultiplier(
                ref triggerValue,
                ref gripValue,
                ref proximityValue,
                ref curlValue,
                ref slideValue,
                ref forceValue,
                ref thumbValue);

            bool thumbrest = ReadButton(thumbrestTouched);

            bool thumbstick = ReadButtonWithFallback(
                thumbstickTouched,
                fallbackThumbstickTouched);

            bool primary = ReadButtonWithFallback(
                primaryTouched,
                fallbackPrimaryTouched);

            bool secondary = ReadButtonWithFallback(
                secondaryTouched,
                fallbackSecondaryTouched);

            inputState = new HandInputState(
                triggerValue,
                gripValue,
                isTriggerTouched,
                proximityValue,
                curlValue,
                slideValue,
                forceValue,
                thumbValue,
                thumbrest,
                thumbstick,
                primary,
                secondary
            );

            // Process input and apply the resulting hand pose.
            poseController.ProcessInput(inputState);

            // Keep PoseHandDynamic out of the normal trigger path.
            // Calling it here previously caused the arm to snap.
        }

    }
}
