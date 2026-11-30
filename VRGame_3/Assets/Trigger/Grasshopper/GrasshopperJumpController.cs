
using UnityEngine;
using UnityEngine.XR.Interaction.Toolkit.Locomotion.Jump;

[DisallowMultipleComponent]
[RequireComponent(typeof(TriggerSlotManager))]
public sealed class GrasshopperJumpController : MonoBehaviour
{
    [Header("Jump Provider")]
    [SerializeField]
    private JumpProvider jumpProvider;

    private bool mainGrasshopperSelected;
    private bool subGrasshopperSelected;

    private bool originalUnlimitedInAirJumps;
    private bool hasCapturedOriginalSetting;

    private bool hasLoggedMissingProvider;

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

    private void OnDisable()
    {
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
}
