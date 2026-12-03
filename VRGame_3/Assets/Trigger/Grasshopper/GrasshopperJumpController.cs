
using UnityEngine;
using UnityEngine.XR.Interaction.Toolkit.Locomotion.Jump;
using UnityEngine.XR.Interaction.Toolkit.Locomotion.Gravity;
using UnityEngine.XR.Interaction.Toolkit.Samples.StarterAssets;

[DisallowMultipleComponent]
[RequireComponent(typeof(TriggerSlotManager))]
public sealed class GrasshopperJumpController : MonoBehaviour
{
    [Header("Jump Provider")]
    [SerializeField]
    private JumpProvider jumpProvider;

    [Header("Movement Provider")]
    [SerializeField]
    private DynamicMoveProvider moveProvider;

    [SerializeField]
    private GrasshopperDirectionalJumpMovement directionalMovement;

    [Header("Gravity Provider")]
    [SerializeField]
    private GravityProvider gravityProvider;

    [Header("Player")]
    [SerializeField]
    private CharacterController characterController;

    [Header("Jump Effect")]
    [SerializeField]
    private GameObject jumpEffectPrefab;

    [SerializeField]
    private float footEffectHeightOffset = 0.02f;

    [Tooltip("エフェクトの描画面を足裏と平行にした後の追加回転")]
    [SerializeField]
    private Vector3 footEffectRotationOffset = Vector3.zero;

    [Header("Input Router")]
    [SerializeField]
    private TriggerInputRouter inputRouter;

    [Header("Grasshopper Tuning")]
    [SerializeField, Min(0f)]
    private float grasshopperJumpHeight = 1.8f;

    [SerializeField, Min(0f)]
    private float grasshopperGravityModifier = 0.7f;

    [SerializeField, Range(0f, 1f)]
    private float grasshopperInAirControl = 1f;

    [Header("Dive")]
    [Tooltip("急降下時の下方向速度 (m/s)")]
    [SerializeField, Min(0f)]
    private float diveDownwardSpeed = 14f;

    [Tooltip("急降下速度を維持する時間")]
    [SerializeField, Min(0f)]
    private float diveHoldDuration = 0.15f;

    [Tooltip("地上入力から離陸を待つ最大時間")]
    [SerializeField, Min(0.1f)]
    private float diveTakeoffWaitTimeout = 0.8f;


    private TriggerSlotManager slotManager;

    private GrasshopperPanelBounceReceiver panelBounceReceiver;


    private bool mainPrimaryHeld;
    private bool subThumbstickPressHeld;

    private bool diveInputConsumed;
    private bool divePendingUntilAirborne;

    private float divePendingStartTime;

    private bool mainGrasshopperSelected;
    private bool subGrasshopperSelected;

    private float originalJumpHeight;
    private float originalGravityModifier;
    private float originalInAirControlModifier;

    private bool originalUnlimitedInAirJumps;

    private bool hasCapturedJumpSettings;
    private bool hasCapturedGravitySettings;
    private bool hasCapturedMoveSettings;

    private bool IsGrasshopperActive =>
        isActiveAndEnabled &&
        (mainGrasshopperSelected || subGrasshopperSelected);

    // ==================================================
    // Initialization
    // ==================================================

    private void Awake()
    {
        ResolveReferences();
        CaptureOriginalSettings();
        ResolvePanelBounceReceiver();
    }

    private void OnEnable()
    {
        ResolveReferences();
        CaptureOriginalSettings();
        ResolvePanelBounceReceiver();

        if (inputRouter != null)
        {
            inputRouter.DigitalInputForwarded +=
                HandleDigitalInput;
        }

        ApplyProviderSettings();
    }

    private void ResolveReferences()
    {
        if (slotManager == null)
            slotManager = GetComponent<TriggerSlotManager>();

        if (inputRouter == null)
            inputRouter = GetComponent<TriggerInputRouter>();
    }

    private void ResolvePanelBounceReceiver()
    {
        if (characterController == null)
        {
            Debug.LogError(
                "GrasshopperJumpController: " +
                "CharacterController is missing. " +
                "Panel bounce cannot be initialized.",
                this
            );

            return;
        }

        panelBounceReceiver =
            characterController.GetComponent<GrasshopperPanelBounceReceiver>();

        if (panelBounceReceiver == null)
        {
            panelBounceReceiver =
                characterController.gameObject
                    .AddComponent<GrasshopperPanelBounceReceiver>();
        }

        panelBounceReceiver.Initialize(this);
    }

    private void CaptureOriginalSettings()
    {
        if (jumpProvider != null &&
            !hasCapturedJumpSettings)
        {
            originalJumpHeight =
                jumpProvider.jumpHeight;

            originalUnlimitedInAirJumps =
                jumpProvider.unlimitedInAirJumps;

            hasCapturedJumpSettings = true;
        }

        if (gravityProvider != null &&
            !hasCapturedGravitySettings)
        {
            originalGravityModifier =
                gravityProvider.gravityAccelerationModifier;

            hasCapturedGravitySettings = true;
        }

        if (moveProvider != null &&
            !hasCapturedMoveSettings)
        {
            originalInAirControlModifier =
                moveProvider.inAirControlModifier;

            hasCapturedMoveSettings = true;
        }
    }

    // ==================================================
    // Grasshopper Selection
    // ==================================================

    public void SetGrasshopperSelected(
        TriggerSide side,
        bool selected)
    {
        bool wasActive = IsGrasshopperActive;

        switch (side)
        {
            case TriggerSide.Main:
                mainGrasshopperSelected = selected;
                break;

            case TriggerSide.Sub:
                subGrasshopperSelected = selected;
                break;

            default:
                Debug.LogError(
                    $"GrasshopperJumpController: Unknown side [{side}]",
                    this
                );
                return;
        }

        bool isActive = IsGrasshopperActive;


        if (!wasActive && isActive)
        {
            ResetDiveInputState();
            ReleaseMainPrimaryInput();
        }
        else if (wasActive && !isActive)
        {
            ResetDiveInputState();
        }

        ApplyProviderSettings();

        if (!isActive && directionalMovement != null)
        {
            directionalMovement.ClearMomentum();
        }
    }

    // ==================================================
    // Provider Settings
    // ==================================================

    private void ApplyProviderSettings()
    {
        CaptureOriginalSettings();

        bool active = IsGrasshopperActive;

        if (jumpProvider != null &&
            hasCapturedJumpSettings)
        {
            jumpProvider.unlimitedInAirJumps =
                originalUnlimitedInAirJumps || active;

            jumpProvider.jumpHeight =
                active
                    ? grasshopperJumpHeight
                    : originalJumpHeight;
        }

        if (gravityProvider != null &&
            hasCapturedGravitySettings)
        {
            gravityProvider.gravityAccelerationModifier =
                active
                    ? grasshopperGravityModifier
                    : originalGravityModifier;
        }

        if (moveProvider != null &&
            hasCapturedMoveSettings)
        {
            moveProvider.inAirControlModifier =
                active
                    ? grasshopperInAirControl
                    : originalInAirControlModifier;
        }
    }

    private void RestoreOriginalSettings()
    {
        if (jumpProvider != null &&
            hasCapturedJumpSettings)
        {
            jumpProvider.jumpHeight = originalJumpHeight;

            jumpProvider.unlimitedInAirJumps =
                originalUnlimitedInAirJumps;
        }

        if (gravityProvider != null &&
            hasCapturedGravitySettings)
        {
            gravityProvider.gravityAccelerationModifier =
                originalGravityModifier;
        }

        if (moveProvider != null &&
            hasCapturedMoveSettings)
        {
            moveProvider.inAirControlModifier =
                originalInAirControlModifier;
        }
    }

    // ==================================================
    // Jump Input
    // ==================================================


    private void HandleDigitalInput(
        TriggerSide side,
        TriggerControl control,
        bool pressed)
    {
        // ==================================================
        // Main / Right Primary (A)
        // ==================================================

        if (side == TriggerSide.Main &&
            control == TriggerControl.Primary)
        {
            mainPrimaryHeld = pressed;

            if (!pressed)
            {
                // 離陸待ちの急降下は、既に成立した入力なので維持する。
                if (!divePendingUntilAirborne)
                {
                    diveInputConsumed = false;
                }

                return;
            }

            if (!IsGrasshopperActive)
                return;

            // L3が押されている場合は急降下コンボとして扱う。
            if (subThumbstickPressHeld &&
                TryBeginDiveOrQueue())
            {
                // AボタンのJumpProvider入力自体は既存設定に任せる。
                // ここでは足元エフェクトのみ再生する。
                SpawnJumpEffectAtFeet();
                return;
            }

            HandleNormalJumpFeedback();
            return;
        }



        // ==================================================
        // Sub / Left Thumbstick Press (L3)
        // ==================================================

        if (side == TriggerSide.Sub &&
            control == TriggerControl.ThumbstickPress)
        {
            subThumbstickPressHeld = pressed;

            if (!pressed)
            {
                if (!divePendingUntilAirborne)
                {
                    diveInputConsumed = false;
                }

                return;
            }

            // Aボタンを押している状態でL3が押された場合も検出する。
            if (mainPrimaryHeld && IsGrasshopperActive)
            {
                TryBeginDiveOrQueue();
            }
        }
    }


    private void HandleNormalJumpFeedback()
    {
        if (!IsGrasshopperActive)
            return;

        if (jumpProvider == null ||
            !jumpProvider.isActiveAndEnabled)
        {
            return;
        }

        if (!jumpProvider.CanJump())
            return;

        // 通常ジャンプ時の方向ブースト。
        if (directionalMovement != null)
        {
            directionalMovement.LaunchFromCurrentInput();
        }

        SpawnJumpEffectAtFeet();
    }


    private bool TryBeginDiveOrQueue()
    {
        if (diveInputConsumed ||
            !IsGrasshopperActive ||
            !mainPrimaryHeld ||
            !subThumbstickPressHeld)
        {
            return false;
        }

        if (jumpProvider == null ||
            !jumpProvider.isActiveAndEnabled ||
            !jumpProvider.CanJump())
        {
            return false;
        }

        if (gravityProvider == null ||
            directionalMovement == null)
        {
            return false;
        }

        diveInputConsumed = true;

        // 地上の場合、Aボタンによるジャンプ後に急降下する。
        if (gravityProvider.isGrounded)
        {
            divePendingUntilAirborne = true;
            divePendingStartTime = Time.time;
            return true;
        }

        return StartDiveNow();
    }

    private bool StartDiveNow()
    {
        divePendingUntilAirborne = false;

        if (directionalMovement == null)
        {
            diveInputConsumed = false;
            return false;
        }

        bool started = directionalMovement.LaunchDive(
            diveDownwardSpeed,
            diveHoldDuration
        );

        if (!started)
        {
            diveInputConsumed = false;
            return false;
        }

        Debug.Log(
            $"Grasshopper Dive started. " +
            $"Speed={diveDownwardSpeed:F1}m/s"
        );

        // 入力を既に離していた場合は次のコンボを受け付けられるようにする。
        if (!mainPrimaryHeld || !subThumbstickPressHeld)
        {
            diveInputConsumed = false;
        }

        return true;
    }

    private void ResetDiveInputState()
    {
        mainPrimaryHeld = false;
        subThumbstickPressHeld = false;

        diveInputConsumed = false;
        divePendingUntilAirborne = false;

        divePendingStartTime = 0f;
    }


    // ==================================================
    // Panel Bounce
    // ==================================================

    /// <summary>
    /// パネルとの接触時に、接触面の法線方向へ反発する。
    /// 上向きの面はJumpProvider、横方向はDirectionalMovementを使用する。
    /// </summary>

    public bool TryBounceFromPanel(Vector3 surfaceNormal)
    {
        if (!IsGrasshopperActive ||
            surfaceNormal.sqrMagnitude < 0.0001f)
        {
            return false;
        }

        Vector3 up = characterController != null
            ? characterController.transform.up
            : Vector3.up;

        Vector3 normal = surfaceNormal.normalized;
        float verticalDot = Vector3.Dot(normal, up);

        // 天井側からの接触では反発させない。
        if (verticalDot < -0.25f)
        {
            return false;
        }

        bool canJump =
            verticalDot >= 0.35f &&
            jumpProvider != null &&
            jumpProvider.isActiveAndEnabled &&
            jumpProvider.CanJump();

        Vector3 horizontalDirection =
            Vector3.ProjectOnPlane(normal, up);

        bool canPushHorizontally =
            horizontalDirection.sqrMagnitude > 0.01f &&
            directionalMovement != null;

        if (!canJump && !canPushHorizontally)
        {
            return false;
        }

        // 急降下中の下向き速度が反発を打ち消さないようにリセットする。
        if (directionalMovement != null)
        {
            directionalMovement.ClearMomentum();
        }

        if (canJump)
        {
            jumpProvider.Jump();
            SpawnJumpEffectAtFeet();
        }

        if (canPushHorizontally)
        {
            directionalMovement.LaunchFromWorldDirection(
                horizontalDirection
            );
        }

        return true;
    }

    // ==================================================
    // Jump Effect
    // ==================================================

    private void SpawnJumpEffectAtFeet()
    {
        if (jumpEffectPrefab == null)
            return;

        if (characterController == null ||
            !characterController.enabled)
        {
            return;
        }

        Bounds bounds = characterController.bounds;

        Vector3 effectPosition = new Vector3(
            bounds.center.x,
            bounds.min.y + footEffectHeightOffset,
            bounds.center.z
        );

        // ローカル+Z方向を床面の法線に合わせる。
        // EffekseerのXY描画面を水平にする。
        Vector3 up = characterController.transform.up;

        Vector3 forward =
            Vector3.ProjectOnPlane(
                characterController.transform.forward,
                up
            );

        if (forward.sqrMagnitude < 0.0001f)
        {
            forward =
                Vector3.ProjectOnPlane(Vector3.forward, up);
        }

        if (forward.sqrMagnitude < 0.0001f)
            forward = Vector3.forward;

        Quaternion effectRotation =
            Quaternion.LookRotation(
                up,
                forward.normalized
            ) *
            Quaternion.Euler(footEffectRotationOffset);

        GameObject effectInstance = Instantiate(
            jumpEffectPrefab,
            effectPosition,
            effectRotation
        );

        GrasshopperEffectPlayback playback =
            effectInstance.GetComponent<GrasshopperEffectPlayback>();

        if (playback == null)
        {
            Debug.LogError(
                "GrasshopperEffectPlayback is missing from Jump Effect Prefab.",
                effectInstance
            );

            Destroy(effectInstance);
            return;
        }

        playback.PlayImmediateAndDestroy();
    }

    // ==================================================
    // Input Release
    // ==================================================

    private void ReleaseMainPrimaryInput()
    {
        if (slotManager == null)
            return;

        slotManager.SendInput(
            TriggerSide.Main,
            TriggerControl.Primary,
            false
        );
    }

    private void Update()
    {
        if (!divePendingUntilAirborne)
            return;

        if (!IsGrasshopperActive)
        {
            ResetDiveInputState();
            return;
        }

        if (gravityProvider == null)
        {
            divePendingUntilAirborne = false;
            diveInputConsumed = false;
            return;
        }

        // ジャンプして接地状態が解除された瞬間に急降下を開始する。
        if (!gravityProvider.isGrounded)
        {
            StartDiveNow();
            return;
        }

        // 離陸できなかった場合に入力状態が残り続けないようにする。
        if (Time.time - divePendingStartTime >
            diveTakeoffWaitTimeout)
        {
            divePendingUntilAirborne = false;
            diveInputConsumed = false;
        }
    }


    // ==================================================
    // Lifecycle
    // ==================================================

    private void OnDisable()
    {
        if (inputRouter != null)
        {
            inputRouter.DigitalInputForwarded -=
                HandleDigitalInput;
            ResetDiveInputState();
        }

        if (directionalMovement != null)
        {
            directionalMovement.ClearMomentum();
        }

        RestoreOriginalSettings();
    }

    private void OnDestroy()
    {
        if (inputRouter != null)
        {
            inputRouter.DigitalInputForwarded -=
                HandleDigitalInput;
        }

        if (panelBounceReceiver != null)
        {
            panelBounceReceiver.Initialize(null);
        }

        RestoreOriginalSettings();
    }

    private void OnValidate()
    {
        diveDownwardSpeed = Mathf.Max(0f, diveDownwardSpeed);
        diveHoldDuration = Mathf.Max(0f, diveHoldDuration);
        diveTakeoffWaitTimeout = Mathf.Max(0.1f, diveTakeoffWaitTimeout);
    }
}
