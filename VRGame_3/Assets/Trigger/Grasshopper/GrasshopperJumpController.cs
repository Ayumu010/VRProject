
using UnityEngine;
using UnityEngine.XR.Interaction.Toolkit.Locomotion.Jump;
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

    [Header("Player")]
    [SerializeField]
    private CharacterController characterController;

    [Header("Jump Effect")]
    [SerializeField]
    private GameObject jumpEffectPrefab;

    [SerializeField]
    private float footEffectHeightOffset = 0.02f;

    [Header("Input Router")]
    [SerializeField]
    private TriggerInputRouter inputRouter;

    private TriggerSlotManager slotManager;

    private bool mainGrasshopperSelected;
    private bool subGrasshopperSelected;

    private bool originalUnlimitedInAirJumps;
    private bool hasCapturedOriginalJumpSetting;

    private float originalInAirControlModifier;
    private bool hasCapturedOriginalMoveSetting;

    private bool hasLoggedMissingJumpProvider;
    private bool hasLoggedMissingMoveProvider;
    private bool hasLoggedMissingEffectPrefab;
    private bool hasLoggedMissingCharacterController;

    private const float GrasshopperInAirControlModifier = 1f;

    /// <summary>
    /// いずれかの手でGrasshopperが選択されているか。
    /// </summary>
    public bool IsGrasshopperActive =>
        isActiveAndEnabled &&
        (mainGrasshopperSelected || subGrasshopperSelected);

    // ==================================================
    // Initialization
    // ==================================================

    private void Awake()
    {
        ResolveReferences();
    }

    private void OnEnable()
    {
        ResolveReferences();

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
        {
            slotManager =
                GetComponent<TriggerSlotManager>();
        }

        if (inputRouter == null)
        {
            inputRouter =
                GetComponent<TriggerInputRouter>();
        }

        CaptureOriginalSettings();
    }

    private void CaptureOriginalSettings()
    {
        if (jumpProvider != null &&
            !hasCapturedOriginalJumpSetting)
        {
            originalUnlimitedInAirJumps =
                jumpProvider.unlimitedInAirJumps;

            hasCapturedOriginalJumpSetting = true;
        }

        if (moveProvider != null &&
            !hasCapturedOriginalMoveSetting)
        {
            originalInAirControlModifier =
                moveProvider.inAirControlModifier;

            hasCapturedOriginalMoveSetting = true;
        }
    }

    // ==================================================
    // Grasshopper Selection
    // ==================================================

    public void SetGrasshopperSelected(
        TriggerSide side,
        bool selected)
    {
        ResolveReferences();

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
    }

    // ==================================================
    // Provider Settings
    // ==================================================

    private void ApplyProviderSettings()
    {
        CaptureOriginalSettings();

        if (jumpProvider != null &&
            hasCapturedOriginalJumpSetting)
        {
            jumpProvider.unlimitedInAirJumps =
                originalUnlimitedInAirJumps ||
                IsGrasshopperActive;
        }
        else if (!hasLoggedMissingJumpProvider)
        {
            Debug.LogError(
                "GrasshopperJumpController: " +
                "Jump Provider is not assigned.",
                this
            );

            hasLoggedMissingJumpProvider = true;
        }

        if (moveProvider != null &&
            hasCapturedOriginalMoveSetting)
        {
            moveProvider.inAirControlModifier =
                IsGrasshopperActive
                    ? GrasshopperInAirControlModifier
                    : originalInAirControlModifier;
        }
        else if (!hasLoggedMissingMoveProvider)
        {
            Debug.LogError(
                "GrasshopperJumpController: " +
                "Dynamic Move Provider is not assigned.",
                this
            );

            hasLoggedMissingMoveProvider = true;
        }
    }

    private void RestoreOriginalSettings()
    {
        if (jumpProvider != null &&
            hasCapturedOriginalJumpSetting)
        {
            jumpProvider.unlimitedInAirJumps =
                originalUnlimitedInAirJumps;
        }

        if (moveProvider != null &&
            hasCapturedOriginalMoveSetting)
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
        // ジャンプ入力は右手Primary（Aボタン）のみを対象にする。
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

        // JumpProvider側でジャンプできない入力では
        // エフェクトも生成しない。
        if (!jumpProvider.CanJump())
            return;

        SpawnJumpEffectAtFeet();
    }

    // ==================================================
    // Jump Effect
    // ==================================================

    private void SpawnJumpEffectAtFeet()
    {
        if (jumpEffectPrefab == null)
        {
            if (!hasLoggedMissingEffectPrefab)
            {
                Debug.LogError(
                    "GrasshopperJumpController: " +
                    "Jump Effect Prefab is not assigned.",
                    this
                );

                hasLoggedMissingEffectPrefab = true;
            }

            return;
        }

        if (characterController == null ||
            !characterController.enabled)
        {
            if (!hasLoggedMissingCharacterController)
            {
                Debug.LogError(
                    "GrasshopperJumpController: " +
                    "Character Controller is missing or disabled.",
                    this
                );

                hasLoggedMissingCharacterController = true;
            }

            return;
        }

        Bounds bounds = characterController.bounds;

        Vector3 effectPosition = new Vector3(
            bounds.center.x,
            bounds.min.y + footEffectHeightOffset,
            bounds.center.z
        );

        GameObject effectInstance = Instantiate(
            jumpEffectPrefab,
            effectPosition,
            characterController.transform.rotation
        );

        GrasshopperEffectPlayback playback =
            effectInstance.GetComponent<GrasshopperEffectPlayback>();

        if (playback == null)
        {
            Debug.LogError(
                "GrasshopperJumpController: " +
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
        {
            slotManager =
                GetComponent<TriggerSlotManager>();
        }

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

        RestoreOriginalSettings();
    }

    private void OnDestroy()
    {
        if (inputRouter != null)
        {
            inputRouter.DigitalInputForwarded -=
                HandleDigitalInput;
        }

        RestoreOriginalSettings();
    }
}
