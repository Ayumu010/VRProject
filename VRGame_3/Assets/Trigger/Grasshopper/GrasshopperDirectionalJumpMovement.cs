using UnityEngine;
using UnityEngine.XR.Interaction.Toolkit.Locomotion;
using UnityEngine.XR.Interaction.Toolkit.Locomotion.Gravity;
using UnityEngine.XR.Interaction.Toolkit.Samples.StarterAssets;

[DisallowMultipleComponent]
public sealed class GrasshopperDirectionalJumpMovement : LocomotionProvider
{
    [Header("References")]
    [SerializeField]
    private DynamicMoveProvider moveProvider;

    [SerializeField]
    private GravityProvider gravityProvider;

    [Header("Directional Boost")]
    [SerializeField, Min(0f)]
    private float inputDeadZone = 0.2f;

    [Tooltip("方向ジャンプ時の最高速度 (m/s)")]
    [SerializeField, Min(0f)]
    private float launchSpeed = 12f;

    [Tooltip("最高速度に到達するための加速度 (m/s^2)")]
    [SerializeField, Min(0f)]
    private float acceleration = 80f;

    [Tooltip("最高速度まで加速を続ける時間")]
    [SerializeField, Min(0f)]
    private float accelerationDuration = 0.15f;

    [Tooltip("方向ブースト終了後の減速度 (m/s^2)")]
    [SerializeField, Min(0f)]
    private float deceleration = 16f;

    [Header("Dive")]
    [Tooltip("急降下の維持時間経過後、下方向速度を減衰させる減速度 (m/s^2)")]
    [SerializeField, Min(0f)]
    private float diveDeceleration = 60f;

    private readonly XROriginMovement transformation = new XROriginMovement();

    // 水平方向ブーストと急降下速度は独立して保持する。
    // 急降下を開始しても、既に得ている水平方向の慣性は失わない。
    private Vector3 horizontalVelocity;
    private Vector3 targetHorizontalVelocity;
    private float horizontalAccelerationTimer;
    private bool horizontalBoostActive;

    private Vector3 diveVelocity;
    private float diveHoldTimer;
    private bool diveBoostActive;

    private const float StopVelocitySqrMagnitude = 0.0004f;

    // ==================================================
    // Lifecycle
    // ==================================================

    protected override void Awake()
    {
        base.Awake();

        // Move / Jumpより後、Gravityより前に適用する。
        transformationPriority = 1;
    }

    protected override void OnEnable()
    {
        base.OnEnable();

        if (gravityProvider != null)
        {
            gravityProvider.onGroundedChanged.AddListener(HandleGroundedChanged);
        }
    }

    protected override void OnDisable()
    {
        if (gravityProvider != null)
        {
            gravityProvider.onGroundedChanged.RemoveListener(HandleGroundedChanged);
        }

        ClearMomentum();
        base.OnDisable();
    }

    // ==================================================
    // Launch
    // ==================================================

    /// <summary>
    /// 現在のスティック入力が示す方向へ水平ブーストする。
    /// 入力がデッドゾーン内なら、既存の慣性には触れず新規ブーストだけを行わない。
    /// </summary>
    public bool LaunchFromCurrentInput()
    {
        if (!isActiveAndEnabled || launchSpeed <= 0f)
            return false;

        if (!TryGetInputDirection(out Vector3 direction))
            return false;

        BeginHorizontalBoost(direction);
        return true;
    }

    /// <summary>
    /// 指定ワールド方向の水平成分へブーストする。
    /// パネル反発など、スティック入力以外から使用する。
    /// </summary>
    public bool LaunchFromWorldDirection(Vector3 worldDirection)
    {
        if (!isActiveAndEnabled || launchSpeed <= 0f)
            return false;

        Vector3 up = GetOriginUp();
        Vector3 direction = Vector3.ProjectOnPlane(worldDirection, up);

        if (direction.sqrMagnitude < 0.0001f)
            return false;

        BeginHorizontalBoost(direction.normalized);
        return true;
    }

    /// <summary>
    /// 下方向の追加速度を開始する。
    /// 通常のGravityProviderによる落下は維持しつつ、急降下分だけを加算する。
    /// 既存の水平ブーストは維持し、同じ急降下入力による速度の積み重ねは行わない。
    /// </summary>
    public bool LaunchDive(float downwardSpeed, float holdDuration)
    {
        if (!isActiveAndEnabled || downwardSpeed <= 0f)
            return false;

        Vector3 up = GetOriginUp();
        if (up.sqrMagnitude < 0.0001f)
            return false;

        diveVelocity = -up.normalized * downwardSpeed;
        diveHoldTimer = Mathf.Max(0f, holdDuration);
        diveBoostActive = true;
        return true;
    }

    private void BeginHorizontalBoost(Vector3 direction)
    {
        // 新しい方向ブーストは前回の水平速度を置き換える。
        // これによりジャンプを連続で入力しても速度が無制限に加算されない。
        horizontalVelocity = Vector3.zero;
        targetHorizontalVelocity = direction * launchSpeed;
        horizontalAccelerationTimer = accelerationDuration;
        horizontalBoostActive = true;

        if (horizontalAccelerationTimer <= 0f)
            horizontalVelocity = targetHorizontalVelocity;
    }

    private Vector3 GetOriginUp()
    {
        if (mediator != null &&
            mediator.xrOrigin != null &&
            mediator.xrOrigin.Origin != null)
        {
            return mediator.xrOrigin.Origin.transform.up.normalized;
        }

        return transform.up.normalized;
    }

    // ==================================================
    // Movement
    // ==================================================

    private void Update()
    {
        if (!horizontalBoostActive && !diveBoostActive)
        {
            EndLocomotionIfNeeded();
            return;
        }

        float deltaTime = Time.deltaTime;
        if (deltaTime <= 0f)
            return;

        UpdateHorizontalVelocity(deltaTime);
        UpdateDiveVelocity(deltaTime);

        Vector3 totalVelocity = horizontalVelocity + diveVelocity;
        if (totalVelocity.sqrMagnitude <= StopVelocitySqrMagnitude)
        {
            EndLocomotionIfNeeded();
            return;
        }

        if (locomotionState != LocomotionState.Moving)
            TryStartLocomotionImmediately();

        if (locomotionState != LocomotionState.Moving)
            return;

        // 方向ブーストと急降下の合成速度を、1つのBody Transformationで適用する。
        transformation.motion = totalVelocity * deltaTime;
        TryQueueTransformation(transformation);
    }

    private void UpdateHorizontalVelocity(float deltaTime)
    {
        if (!horizontalBoostActive)
            return;

        if (horizontalAccelerationTimer > 0f)
        {
            horizontalVelocity = Vector3.MoveTowards(
                horizontalVelocity,
                targetHorizontalVelocity,
                acceleration * deltaTime
            );

            horizontalAccelerationTimer = Mathf.Max(
                0f,
                horizontalAccelerationTimer - deltaTime
            );
        }
        else
        {
            horizontalVelocity = Vector3.MoveTowards(
                horizontalVelocity,
                Vector3.zero,
                deceleration * deltaTime
            );
        }

        if (horizontalVelocity.sqrMagnitude <= StopVelocitySqrMagnitude)
        {
            horizontalVelocity = Vector3.zero;
            targetHorizontalVelocity = Vector3.zero;
            horizontalAccelerationTimer = 0f;
            horizontalBoostActive = false;
        }
    }

    private void UpdateDiveVelocity(float deltaTime)
    {
        if (!diveBoostActive)
            return;

        if (diveHoldTimer > 0f)
        {
            diveHoldTimer = Mathf.Max(0f, diveHoldTimer - deltaTime);
        }
        else
        {
            diveVelocity = Vector3.MoveTowards(
                diveVelocity,
                Vector3.zero,
                diveDeceleration * deltaTime
            );
        }

        if (diveVelocity.sqrMagnitude <= StopVelocitySqrMagnitude)
        {
            diveVelocity = Vector3.zero;
            diveHoldTimer = 0f;
            diveBoostActive = false;
        }
    }

    private void EndLocomotionIfNeeded()
    {
        if (locomotionState == LocomotionState.Moving ||
            locomotionState == LocomotionState.Preparing)
        {
            TryEndLocomotion();
        }
    }

    // ==================================================
    // Input Direction
    // ==================================================

    private bool TryGetInputDirection(out Vector3 direction)
    {
        direction = Vector3.zero;

        if (moveProvider == null || mediator == null ||
            mediator.xrOrigin == null || mediator.xrOrigin.Origin == null)
        {
            return false;
        }

        Vector2 input =
            moveProvider.leftHandMoveInput.ReadValue() +
            moveProvider.rightHandMoveInput.ReadValue();

        // Xはストレーフ設定が有効な場合だけ使用する。
        input.x = moveProvider.enableStrafe ? input.x : 0f;
        input = Vector2.ClampMagnitude(input, 1f);

        if (input.sqrMagnitude < inputDeadZone * inputDeadZone)
            return false;

        Transform originTransform = mediator.xrOrigin.Origin.transform;
        Vector3 up = originTransform.up.normalized;

        Transform forwardSource = moveProvider.forwardSource;
        if (forwardSource == null && mediator.xrOrigin.Camera != null)
            forwardSource = mediator.xrOrigin.Camera.transform;

        if (forwardSource == null)
            return false;

        // HMDの前方向を水平面へ投影する。
        // XR Originの向きと頭の向きのヨー差を二重適用しないよう、
        // 「Origin空間の方向を回転させてから再度TransformDirectionする」方式は使わない。
        Vector3 forward = Vector3.ProjectOnPlane(forwardSource.forward, up);

        // 真上・真下を向いている場合は、HMDの右方向から水平前方向を復元する。
        if (forward.sqrMagnitude < 0.0001f)
        {
            Vector3 projectedRight = Vector3.ProjectOnPlane(
                forwardSource.right,
                up
            );

            if (projectedRight.sqrMagnitude >= 0.0001f)
                forward = Vector3.Cross(projectedRight.normalized, up);
        }

        if (forward.sqrMagnitude < 0.0001f)
            forward = Vector3.ProjectOnPlane(originTransform.forward, up);

        if (forward.sqrMagnitude < 0.0001f)
            return false;

        forward.Normalize();
        Vector3 right = Vector3.Cross(up, forward).normalized;

        direction = right * input.x + forward * input.y;
        direction = Vector3.ProjectOnPlane(direction, up);

        if (direction.sqrMagnitude < 0.0001f)
            return false;

        // 入力の強さではなく、方向だけをブースト方向として使う。
        direction.Normalize();
        return true;
    }

    // ==================================================
    // Reset
    // ==================================================

    /// <summary>
    /// 急降下の追加速度だけを解除し、水平方向の慣性は維持する。
    /// 通常のジャンプ入力で上昇へ切り替える場合に使用する。
    /// </summary>
    public void CancelDive()
    {
        diveVelocity = Vector3.zero;
        diveHoldTimer = 0f;
        diveBoostActive = false;

        if (!horizontalBoostActive)
            EndLocomotionIfNeeded();
    }

    public void ClearMomentum()
    {
        horizontalVelocity = Vector3.zero;
        targetHorizontalVelocity = Vector3.zero;
        horizontalAccelerationTimer = 0f;
        horizontalBoostActive = false;

        diveVelocity = Vector3.zero;
        diveHoldTimer = 0f;
        diveBoostActive = false;

        EndLocomotionIfNeeded();
    }

    private void HandleGroundedChanged(bool grounded)
    {
        if (grounded)
            ClearMomentum();
    }

    private void OnValidate()
    {
        inputDeadZone = Mathf.Max(0f, inputDeadZone);
        launchSpeed = Mathf.Max(0f, launchSpeed);
        acceleration = Mathf.Max(0f, acceleration);
        accelerationDuration = Mathf.Max(0f, accelerationDuration);
        deceleration = Mathf.Max(0f, deceleration);
        diveDeceleration = Mathf.Max(0f, diveDeceleration);
    }
}
