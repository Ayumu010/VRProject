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
    [Tooltip("急降下時に追加する下方向速度 (m/s)")]
    [SerializeField, Min(0f)]
    private float diveDownwardSpeed = 14f;

    [Tooltip("急降下の追加速度を維持する時間")]
    [SerializeField, Min(0f)]
    private float diveHoldDuration = 0.15f;

    [Tooltip("地上入力から離陸を待つ最大時間")]
    [SerializeField, Min(0.1f)]
    private float diveTakeoffWaitTimeout = 0.8f;

    private TriggerSlotManager slotManager;
    private GrasshopperPanelBounceReceiver panelBounceReceiver;

    private bool mainPrimaryHeld;
    private bool subThumbstickPressHeld;

    // 1回のA + L3入力を、入力順に関係なく1回だけ処理する。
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
            inputRouter.DigitalInputForwarded += HandleDigitalInput;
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
                "GrasshopperJumpController: CharacterController is missing. " +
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
                characterController.gameObject.AddComponent<GrasshopperPanelBounceReceiver>();
        }

        panelBounceReceiver.Initialize(this);
    }

    private void CaptureOriginalSettings()
    {
        if (jumpProvider != null && !hasCapturedJumpSettings)
        {
            originalJumpHeight = jumpProvider.jumpHeight;
            originalUnlimitedInAirJumps = jumpProvider.unlimitedInAirJumps;
            hasCapturedJumpSettings = true;
        }

        if (gravityProvider != null && !hasCapturedGravitySettings)
        {
            originalGravityModifier = gravityProvider.gravityAccelerationModifier;
            hasCapturedGravitySettings = true;
        }

        if (moveProvider != null && !hasCapturedMoveSettings)
        {
            originalInAirControlModifier = moveProvider.inAirControlModifier;
            hasCapturedMoveSettings = true;
        }
    }

    // ==================================================
    // Grasshopper Selection
    // ==================================================

    public void SetGrasshopperSelected(TriggerSide side, bool selected)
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

        if (jumpProvider != null && hasCapturedJumpSettings)
        {
            jumpProvider.unlimitedInAirJumps =
                originalUnlimitedInAirJumps || active;

            jumpProvider.jumpHeight =
                active ? grasshopperJumpHeight : originalJumpHeight;
        }

        if (gravityProvider != null && hasCapturedGravitySettings)
        {
            gravityProvider.gravityAccelerationModifier =
                active ? grasshopperGravityModifier : originalGravityModifier;
        }

        if (moveProvider != null && hasCapturedMoveSettings)
        {
            moveProvider.inAirControlModifier =
                active ? grasshopperInAirControl : originalInAirControlModifier;
        }
    }

    private void RestoreOriginalSettings()
    {
        if (jumpProvider != null && hasCapturedJumpSettings)
        {
            jumpProvider.jumpHeight = originalJumpHeight;
            jumpProvider.unlimitedInAirJumps = originalUnlimitedInAirJumps;
        }

        if (gravityProvider != null && hasCapturedGravitySettings)
        {
            gravityProvider.gravityAccelerationModifier = originalGravityModifier;
        }

        if (moveProvider != null && hasCapturedMoveSettings)
        {
            moveProvider.inAirControlModifier = originalInAirControlModifier;
        }
    }

    // ==================================================
    // Jump / Dive Input
    // ==================================================

    private void HandleDigitalInput(
        TriggerSide side,
        TriggerControl control,
        bool pressed)
    {
        if (side == TriggerSide.Main && control == TriggerControl.Primary)
        {
            mainPrimaryHeld = pressed;

            if (!pressed)
            {
                if (!divePendingUntilAirborne)
                    diveInputConsumed = false;

                return;
            }

            if (!IsGrasshopperActive)
                return;

            // L3が先に押されて予約済みの場合も、ここで通常方向ブーストへ
            // 落ちずに急降下コンボとして処理する。
            if (subThumbstickPressHeld && TryBeginDiveOrQueue())
            {
                // エフェクトはA入力時に1回だけ再生する。
                SpawnJumpEffectAtFeet();
                return;
            }

            HandleNormalJumpFeedback();
            return;
        }

        if (side == TriggerSide.Sub && control == TriggerControl.ThumbstickPress)
        {
            subThumbstickPressHeld = pressed;

            if (!pressed)
            {
                if (!divePendingUntilAirborne)
                    diveInputConsumed = false;

                return;
            }

            // Aが先に押されていた場合も、L3入力時点でコンボを検出する。
            if (mainPrimaryHeld && IsGrasshopperActive)
            {
                TryBeginDiveOrQueue();
            }
        }
    }

    private void HandleNormalJumpFeedback()
    {
        if (!IsGrasshopperActive ||
            jumpProvider == null ||
            !jumpProvider.isActiveAndEnabled ||
            !jumpProvider.CanJump())
        {
            return;
        }

        if (directionalMovement != null)
        {
            // 通常ジャンプは急降下を解除して上方向のJumpProviderを優先する。
            directionalMovement.CancelDive();

            // スティック入力がない場合は新しいブーストを開始しない。
            // 既存の水平慣性はDirectionalMovement側で自然に減衰させる。
            directionalMovement.LaunchFromCurrentInput();
        }

        SpawnJumpEffectAtFeet();
    }

    private bool TryBeginDiveOrQueue()
    {
        if (!IsGrasshopperActive ||
            !mainPrimaryHeld ||
            !subThumbstickPressHeld)
        {
            return false;
        }

        // 先に押された側で既に予約・開始済みなら、コンボは成立済み。
        // A側で通常ジャンプの方向ブーストを重ねないようtrueを返す。
        if (diveInputConsumed)
            return true;

        if (jumpProvider == null ||
            !jumpProvider.isActiveAndEnabled ||
            !jumpProvider.CanJump())
        {
            return false;
        }

        if (gravityProvider == null || directionalMovement == null)
            return false;

        diveInputConsumed = true;

        // 地上ではAによるJumpProviderの離陸を待ってから急降下する。
        if (gravityProvider.isGrounded)
        {
            // Aが先に押されて方向ブーストが始まっていた場合も、
            // 予約時点で一度クリアし、離陸後の急降下と競合させない。
            directionalMovement.ClearMomentum();
            divePendingUntilAirborne = true;
            divePendingStartTime = Time.time;
            return true;
        }

        return StartDiveNow();
    }

    private bool StartDiveNow()
    {
        divePendingUntilAirborne = false;
        divePendingStartTime = 0f;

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
            $"Grasshopper Dive started. Speed={diveDownwardSpeed:F1}m/s",
            this
        );

        // ボタンを離していても成立済みの急降下は継続する。
        // consumedだけ解除し、次の入力を受け付けられるようにする。
        if (!mainPrimaryHeld || !subThumbstickPressHeld)
            diveInputConsumed = false;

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
    /// 上向き面はJumpProvider、側面はDirectionalMovement、斜面は両方を使用する。
    /// </summary>
    public bool TryBounceFromPanel(Vector3 surfaceNormal)
    {
        if (!IsGrasshopperActive || surfaceNormal.sqrMagnitude < 0.0001f)
            return false;

        Vector3 up = characterController != null
            ? characterController.transform.up
            : Vector3.up;

        Vector3 normal = surfaceNormal.normalized;
        float verticalDot = Vector3.Dot(normal, up);

        // 天井側からの接触は反発対象外。
        if (verticalDot < -0.25f)
            return false;

        bool canJump =
            verticalDot >= 0.35f &&
            jumpProvider != null &&
            jumpProvider.isActiveAndEnabled &&
            jumpProvider.CanJump();

        Vector3 horizontalDirection = Vector3.ProjectOnPlane(normal, up);
        bool canPushHorizontally =
            horizontalDirection.sqrMagnitude > 0.01f &&
            directionalMovement != null &&
            directionalMovement.isActiveAndEnabled;

        if (!canJump && !canPushHorizontally)
            return false;

        // パネル反発を優先し、離陸待ちの急降下予約・実行中の追加速度を解除する。
        CancelPendingDiveForPanelBounce();
        directionalMovement?.ClearMomentum();

        bool bounced = false;

        if (canJump)
        {
            jumpProvider.Jump();
            SpawnJumpEffectAtFeet();
            bounced = true;
        }

        if (canPushHorizontally)
        {
            bounced |= directionalMovement.LaunchFromWorldDirection(
                horizontalDirection
            );
        }

        return bounced;
    }

    private void CancelPendingDiveForPanelBounce()
    {
        divePendingUntilAirborne = false;
        divePendingStartTime = 0f;

        // コンボボタンを保持したままパネルに反発した場合、同じ入力を
        // 次フレームに急降下として再解釈しない。
        diveInputConsumed = mainPrimaryHeld && subThumbstickPressHeld;
    }

    // ==================================================
    // Jump Effect
    // ==================================================

    private void SpawnJumpEffectAtFeet()
    {
        if (jumpEffectPrefab == null ||
            characterController == null ||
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

        Vector3 up = characterController.transform.up;
        Vector3 forward = Vector3.ProjectOnPlane(
            characterController.transform.forward,
            up
        );

        if (forward.sqrMagnitude < 0.0001f)
            forward = Vector3.ProjectOnPlane(Vector3.forward, up);

        if (forward.sqrMagnitude < 0.0001f)
            forward = Vector3.forward;

        Quaternion effectRotation =
            Quaternion.LookRotation(up, forward.normalized) *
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
    // Input Release / Pending Dive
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
            divePendingStartTime = 0f;
            return;
        }

        if (!gravityProvider.isGrounded)
        {
            StartDiveNow();
            return;
        }

        if (Time.time - divePendingStartTime > diveTakeoffWaitTimeout)
        {
            divePendingUntilAirborne = false;
            diveInputConsumed = false;
            divePendingStartTime = 0f;
        }
    }

    // ==================================================
    // Lifecycle
    // ==================================================

    private void OnDisable()
    {
        if (inputRouter != null)
            inputRouter.DigitalInputForwarded -= HandleDigitalInput;

        // Router参照の有無に関係なく、入力状態を必ずリセットする。
        ResetDiveInputState();
        directionalMovement?.ClearMomentum();
        RestoreOriginalSettings();
    }

    private void OnDestroy()
    {
        if (inputRouter != null)
            inputRouter.DigitalInputForwarded -= HandleDigitalInput;

        if (panelBounceReceiver != null)
            panelBounceReceiver.Initialize(null);

        RestoreOriginalSettings();
    }

    private void OnValidate()
    {
        diveDownwardSpeed = Mathf.Max(0f, diveDownwardSpeed);
        diveHoldDuration = Mathf.Max(0f, diveHoldDuration);
        diveTakeoffWaitTimeout = Mathf.Max(0.1f, diveTakeoffWaitTimeout);
    }
}
