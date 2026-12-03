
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

    private TriggerSlotManager slotManager;

    private GrasshopperPanelBounceReceiver panelBounceReceiver;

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
            ReleaseMainPrimaryInput();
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
        if (side != TriggerSide.Main ||
            control != TriggerControl.Primary ||
            !pressed)
        {
            return;
        }

        if (!IsGrasshopperActive)
            return;

        if (jumpProvider == null ||
            !jumpProvider.isActiveAndEnabled)
        {
            return;
        }

        // JumpProvider側でジャンプできない場合は
        // 加速とエフェクトを発生させない。
        if (!jumpProvider.CanJump())
            return;

        // スティック方向があれば水平加速を発生させる。
        // 方向入力がなければ前回の加速を解除し、垂直ジャンプにする。
        if (directionalMovement != null)
        {
            directionalMovement.LaunchFromCurrentInput();
        }

        SpawnJumpEffectAtFeet();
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
        if (!IsGrasshopperActive)
        {
            return false;
        }

        if (surfaceNormal.sqrMagnitude < 0.0001f)
        {
            return false;
        }

        Vector3 up = characterController != null
            ? characterController.transform.up
            : Vector3.up;

        Vector3 normal = surfaceNormal.normalized;

        float verticalDot = Vector3.Dot(normal, up);

        // 下向きの面、つまり天井側からの接触では反発しない。
        if (verticalDot < -0.25f)
        {
            return false;
        }

        bool bounced = false;

        // 上向きの面なら通常ジャンプを発生させる。
        if (verticalDot >= 0.35f)
        {
            if (jumpProvider != null &&
                jumpProvider.isActiveAndEnabled &&
                jumpProvider.CanJump())
            {
                jumpProvider.Jump();
                bounced = true;
            }
        }

        // 水平成分がある場合は、その方向へ反発する。
        Vector3 horizontalDirection =
            Vector3.ProjectOnPlane(normal, up);

        if (horizontalDirection.sqrMagnitude > 0.01f &&
            directionalMovement != null)
        {
            bool horizontalBounced =
                directionalMovement.LaunchFromWorldDirection(
                    horizontalDirection
                );

            bounced |= horizontalBounced;
        }

        return bounced;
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

    // ==================================================
    // Lifecycle
    // ==================================================

    private void OnDisable()
    {
        if (inputRouter != null)
        {
            inputRouter.DigitalInputForwarded -=
                HandleDigitalInput;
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
}
