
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

    [Tooltip("加速して最高速度を維持する時間")]
    [SerializeField, Min(0f)]
    private float accelerationDuration = 0.15f;

    [Tooltip("加速終了後の減速度 (m/s^2)")]
    [SerializeField, Min(0f)]
    private float deceleration = 16f;

    private readonly XROriginMovement transformation =
        new XROriginMovement();

    private Vector3 currentVelocity;
    private Vector3 targetVelocity;

    private float accelerationTimer;
    private bool boostActive;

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
            gravityProvider.onGroundedChanged.AddListener(
                HandleGroundedChanged
            );
        }
    }

    protected override void OnDisable()
    {
        if (gravityProvider != null)
        {
            gravityProvider.onGroundedChanged.RemoveListener(
                HandleGroundedChanged
            );
        }

        ClearMomentum();

        base.OnDisable();
    }


    // ==================================================
    // Launch
    // ==================================================

    /// <summary>
    /// 現在のスティック入力方向に高速で飛び出す。
    /// </summary>
    public bool LaunchFromCurrentInput()
    {
        if (moveProvider == null || launchSpeed <= 0f)
        {
            ClearMomentum();
            return false;
        }

        if (!TryGetInputDirection(out Vector3 direction))
        {
            ClearMomentum();
            return false;
        }

        BeginBoost(direction);
        return true;
    }

    /// <summary>
    /// 指定されたワールド方向へ水平加速する。
    /// パネルとの接触反発など、スティック入力以外から使用する。
    /// </summary>
    public bool LaunchFromWorldDirection(Vector3 worldDirection)
    {
        if (moveProvider == null || launchSpeed <= 0f)
        {
            return false;
        }

        Vector3 up = GetOriginUp();

        Vector3 direction = Vector3.ProjectOnPlane(
            worldDirection,
            up
        );

        if (direction.sqrMagnitude < 0.0001f)
        {
            return false;
        }

        BeginBoost(direction.normalized);
        return true;
    }


    /// <summary>
    /// ワールドの上方向を基準に、真下へ高速移動する。
    /// 指定時間は速度を維持し、その後は既存のDecelerationで減速する。
    /// </summary>
    public bool LaunchDive(float downwardSpeed, float holdDuration)
    {
        if (!isActiveAndEnabled ||
            moveProvider == null ||
            downwardSpeed <= 0f)
        {
            return false;
        }

        Vector3 up = GetOriginUp();

        if (up.sqrMagnitude < 0.0001f)
        {
            return false;
        }

        Vector3 diveVelocity =
            -up.normalized * downwardSpeed;

        // 既存の水平ブーストを解除して急降下速度に置き換える。
        currentVelocity = diveVelocity;
        targetVelocity = diveVelocity;

        accelerationTimer = Mathf.Max(0f, holdDuration);
        boostActive = true;

        return true;
    }


    private void BeginBoost(Vector3 direction)
    {
        // 前回の水平速度を引き継がず、新しい方向に置き換える。
        currentVelocity = Vector3.zero;
        targetVelocity = direction * launchSpeed;

        accelerationTimer = accelerationDuration;
        boostActive = true;

        if (accelerationTimer <= 0f)
        {
            currentVelocity = targetVelocity;
        }
    }

    private Vector3 GetOriginUp()
    {
        if (mediator != null &&
            mediator.xrOrigin != null &&
            mediator.xrOrigin.Origin != null)
        {
            return mediator.xrOrigin.Origin.transform.up;
        }

        return transform.up;
    }

    // ==================================================
    // Movement
    // ==================================================

    private void Update()
    {
        if (!boostActive)
            return;

        float deltaTime = Time.deltaTime;

        if (deltaTime <= 0f)
            return;

        if (accelerationTimer > 0f)
        {
            // 指定時間で最高速度まで加速する。
            currentVelocity = Vector3.MoveTowards(
                currentVelocity,
                targetVelocity,
                acceleration * deltaTime
            );

            accelerationTimer -= deltaTime;
        }
        else
        {
            // 最高速度到達後は徐々に停止する。
            currentVelocity = Vector3.MoveTowards(
                currentVelocity,
                Vector3.zero,
                deceleration * deltaTime
            );
        }

        if (currentVelocity.sqrMagnitude >
            StopVelocitySqrMagnitude)
        {
            if (locomotionState != LocomotionState.Moving)
            {
                TryStartLocomotionImmediately();
            }

            if (locomotionState == LocomotionState.Moving)
            {
                // 上下移動はJumpProviderとGravityProviderに任せる。
                transformation.motion =
                    currentVelocity * deltaTime;

                TryQueueTransformation(transformation);
            }
        }

        if (accelerationTimer <= 0f &&
            currentVelocity.sqrMagnitude <=
            StopVelocitySqrMagnitude)
        {
            ClearMomentum();
        }
    }

    // ==================================================
    // Input Direction
    // ==================================================

    private bool TryGetInputDirection(out Vector3 direction)
    {
        direction = Vector3.zero;

        if (moveProvider == null || mediator == null)
            return false;

        Vector2 input =
            moveProvider.leftHandMoveInput.ReadValue() +
            moveProvider.rightHandMoveInput.ReadValue();

        Vector3 inputMove = Vector3.ClampMagnitude(
            new Vector3(
                moveProvider.enableStrafe ? input.x : 0f,
                0f,
                input.y
            ),
            1f
        );

        if (inputMove.sqrMagnitude <
            inputDeadZone * inputDeadZone)
        {
            return false;
        }

        Transform originTransform =
            mediator.xrOrigin != null &&
            mediator.xrOrigin.Origin != null
                ? mediator.xrOrigin.Origin.transform
                : null;

        if (originTransform == null)
            return false;

        Transform forwardSource = moveProvider.forwardSource;

        if (forwardSource == null &&
            mediator.xrOrigin.Camera != null)
        {
            forwardSource =
                mediator.xrOrigin.Camera.transform;
        }

        if (forwardSource == null)
            return false;

        Vector3 originUp = originTransform.up;

        Vector3 inputForward = forwardSource.forward;

        if (Mathf.Approximately(
            Mathf.Abs(Vector3.Dot(inputForward, originUp)),
            1f))
        {
            inputForward = -forwardSource.up;
        }

        Vector3 projectedForward =
            Vector3.ProjectOnPlane(inputForward, originUp);

        if (projectedForward.sqrMagnitude < 0.0001f)
        {
            projectedForward =
                Vector3.ProjectOnPlane(
                    originTransform.forward,
                    originUp
                );
        }

        if (projectedForward.sqrMagnitude < 0.0001f)
            return false;

        Quaternion forwardRotation =
            Quaternion.FromToRotation(
                originTransform.forward,
                projectedForward.normalized
            );

        Vector3 directionInRigSpace =
            forwardRotation * inputMove;

        direction =
            originTransform.TransformDirection(
                directionInRigSpace
            );

        direction =
            Vector3.ProjectOnPlane(direction, originUp);

        if (direction.sqrMagnitude < 0.0001f)
            return false;

        // 入力の強さではなく、方向だけを使う。
        direction.Normalize();

        return true;
    }

    // ==================================================
    // Reset
    // ==================================================

    public void ClearMomentum()
    {
        currentVelocity = Vector3.zero;
        targetVelocity = Vector3.zero;

        accelerationTimer = 0f;
        boostActive = false;

        if (locomotionState == LocomotionState.Moving ||
            locomotionState == LocomotionState.Preparing)
        {
            TryEndLocomotion();
        }
    }

    private void HandleGroundedChanged(bool grounded)
    {
        if (grounded)
        {
            ClearMomentum();
        }
    }

    private void OnValidate()
    {
        inputDeadZone = Mathf.Max(0f, inputDeadZone);
        launchSpeed = Mathf.Max(0f, launchSpeed);
        acceleration = Mathf.Max(0f, acceleration);
        accelerationDuration = Mathf.Max(0f, accelerationDuration);
        deceleration = Mathf.Max(0f, deceleration);
    }
}
