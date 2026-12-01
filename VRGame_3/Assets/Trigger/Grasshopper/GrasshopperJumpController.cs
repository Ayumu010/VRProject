
using UnityEngine;
using UnityEngine.InputSystem;
using UnityEngine.XR.Interaction.Toolkit.Locomotion.Jump;
using UnityEngine.XR.Interaction.Toolkit.Samples.StarterAssets;

[DefaultExecutionOrder(-1000)]
[DisallowMultipleComponent]
[RequireComponent(typeof(TriggerSlotManager))]
public sealed class GrasshopperJumpController : MonoBehaviour
{
    [Header("Jump Provider")]
    [SerializeField]
    private JumpProvider jumpProvider;

    [Header("Directional Air Jump")]
    [Tooltip("JumpProviderと同じJump Input Actionを指定する")]
    [SerializeField]
    private InputActionReference jumpInput;

    [Tooltip("既存のDynamicMoveProvider")]
    [SerializeField]
    private DynamicMoveProvider moveProvider;

    [Tooltip("新しく追加する水平方向移動Provider")]
    [SerializeField]
    private GrasshopperAirJumpMovementProvider airJumpMovementProvider;

    [Tooltip("方向入力として認識する最低スティック入力値")]
    [SerializeField, Range(0f, 1f)]
    private float minimumDirectionalInputMagnitude = 0.15f;

    private bool mainGrasshopperSelected;
    private bool subGrasshopperSelected;

    private bool originalUnlimitedInAirJumps;
    private bool hasCapturedOriginalSetting;

    private bool hasLoggedMissingProvider;
    private bool hasLoggedDirectionalSetupError;

    // Updateで判定し、LateUpdateで方向を取得するためのフラグ。
    private bool pendingDirectionalAirJump;

    /// <summary>
    /// いずれかの手でGrasshopperが選択されているか。
    /// </summary>
    public bool IsGrasshopperActive =>
        isActiveAndEnabled &&
        (mainGrasshopperSelected || subGrasshopperSelected);

    private void Awake()
    {
        TryInitialize();
    }

    private void OnEnable()
    {
        ApplyJumpAvailability();
    }

    /// <summary>
    /// 各手のGrasshopper選択状態を更新する。
    /// </summary>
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

        // Grasshopperが有効になった瞬間、
        // 押されっぱなしの右手Primary入力を解除する。
        if (!wasActive && isActive)
        {
            ReleaseMainPrimaryInput();
        }

        ApplyJumpAvailability();
    }

    /// <summary>
    /// JumpProviderの元の設定を保存する。
    /// </summary>
    private bool TryInitialize()
    {
        if (hasCapturedOriginalSetting)
            return jumpProvider != null;

        if (jumpProvider == null)
        {
            if (!hasLoggedMissingProvider)
            {
                Debug.LogError(
                    "GrasshopperJumpController: " +
                    "Jump Provider is not assigned.",
                    this
                );

                hasLoggedMissingProvider = true;
            }

            return false;
        }

        originalUnlimitedInAirJumps =
            jumpProvider.unlimitedInAirJumps;

        hasCapturedOriginalSetting = true;

        return true;
    }

    /// <summary>
    /// Grasshopperの選択状態に応じて空中ジャンプを切り替える。
    /// </summary>
    private void ApplyJumpAvailability()
    {
        if (!TryInitialize())
            return;

        jumpProvider.unlimitedInAirJumps =
            originalUnlimitedInAirJumps ||
            IsGrasshopperActive;
    }

    /// <summary>
    /// Aボタンを押したままGrasshopperを選択した場合に備え、
    /// Main側のPrimary入力を解除する。
    /// </summary>
    private void ReleaseMainPrimaryInput()
    {
        TriggerSlotManager manager =
            GetComponent<TriggerSlotManager>();

        if (manager == null)
            return;

        manager.SendInput(
            TriggerSide.Main,
            TriggerControl.Primary,
            false
        );
    }

    /// <summary>
    /// Jump入力と空中状態を確認する。
    ///
    /// このクラスはDefaultExecutionOrderでXRI Providerより先に実行する。
    /// そのため、ジャンプ処理や重力更新で状態が変わる前の
    /// grounded状態を確認できる。
    /// </summary>
    private void Update()
    {
        pendingDirectionalAirJump = false;

        if (!IsGrasshopperActive)
            return;

        if (!TryValidateDirectionalReferences())
            return;

        InputAction action = jumpInput.action;

        if (!action.enabled || !action.WasPressedThisFrame())
            return;

        if (jumpProvider.gravityProvider == null)
        {
            LogDirectionalSetupError(
                "JumpProvider has no GravityProvider."
            );

            return;
        }

        var gravity = jumpProvider.gravityProvider;

        // 地上ジャンプには水平方向の追加速度を付与しない。
        if (gravity.isGrounded)
            return;

        // JumpProvider側でもジャンプ可能な状態か確認する。
        if (!jumpProvider.CanJump())
            return;

        pendingDirectionalAirJump = true;
    }

    /// <summary>
    /// DynamicMoveProviderの更新後に方向入力を取得する。
    /// </summary>
    private void LateUpdate()
    {
        if (!pendingDirectionalAirJump)
            return;

        pendingDirectionalAirJump = false;

        if (!IsGrasshopperActive)
            return;

        if (!TryValidateDirectionalReferences())
            return;

        if (jumpProvider.gravityProvider == null)
            return;

        float inputMagnitude =
            Mathf.Clamp01(moveProvider.DesiredMoveInputMagnitude);

        // スティック入力が小さい場合は水平方向に加速しない。
        if (inputMagnitude < minimumDirectionalInputMagnitude)
            return;

        Vector3 inputDirection =
            moveProvider.DesiredMoveWorld;

        if (inputDirection.sqrMagnitude <= 0.0001f)
            return;

        airJumpMovementProvider.ApplyDirectionalJump(
            inputDirection,
            inputMagnitude,
            jumpProvider.gravityProvider.GetCurrentUp()
        );
    }

    private bool TryValidateDirectionalReferences()
    {
        if (jumpProvider != null &&
            jumpInput != null &&
            jumpInput.action != null &&
            moveProvider != null &&
            airJumpMovementProvider != null)
        {
            return true;
        }

        LogDirectionalSetupError(
            "Directional air jump references are missing. " +
            "Assign Jump Input, Move Provider, and " +
            "Air Jump Movement Provider."
        );

        return false;
    }

    private void LogDirectionalSetupError(string message)
    {
        if (hasLoggedDirectionalSetupError)
            return;

        Debug.LogError(
            $"GrasshopperJumpController: {message}",
            this
        );

        hasLoggedDirectionalSetupError = true;
    }

    private void OnDisable()
    {
        pendingDirectionalAirJump = false;
        RestoreOriginalJumpSetting();
    }

    private void OnDestroy()
    {
        RestoreOriginalJumpSetting();
    }

    private void RestoreOriginalJumpSetting()
    {
        if (!hasCapturedOriginalSetting ||
            jumpProvider == null)
        {
            return;
        }

        jumpProvider.unlimitedInAirJumps =
            originalUnlimitedInAirJumps;
    }

    private void OnValidate()
    {
        minimumDirectionalInputMagnitude =
            Mathf.Clamp01(minimumDirectionalInputMagnitude);
    }
}
