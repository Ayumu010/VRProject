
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

    [SerializeField, Min(0f)]
    private float launchSpeed = 6f;

    [SerializeField, Min(0f)]
    private float acceleration = 30f;

    [SerializeField, Min(0f)]
    private float accelerationDuration = 0.18f;

    [SerializeField, Min(0f)]
    private float deceleration = 10f;

    private readonly XROriginMovement transformation =
        new XROriginMovement();

    private Vector3 currentVelocity;
    private Vector3 targetVelocity;

    private float accelerationTimer;
    private bool boostActive;

    private const float StopVelocitySqrMagnitude = 0.0004f;

    private void Awake()
    {
        // 移動入力・ジャンプ処理より後、
        // GravityProviderより前に変換を適用する。
        transformationPriority = 1;
    }

    private void OnEnable()
    {
        if (gravityProvider != null)
        {
            gravityProvider.onGroundedChanged.AddListener(
                HandleGroundedChanged
            );
        }
    }

    /// <summary>
    /// 現在の移動スティック方向へ加速を開始する。
    /// 新しいジャンプでは前の速度を加算せず上書きする。
    /// </summary>
    public bool LaunchFromCurrentInput()
    {
        if (moveProvider == null)
        {
            ClearMomentum();
            return false;
        }

        if (!TryGetInputDirection(out Vector3 direction))
        {
            ClearMomentum();
            return false;
        }

        currentVelocity = Vector3.zero;
        targetVelocity = direction * launchSpeed;

        accelerationTimer = accelerationDuration;
        boostActive = true;

        return true;
    }

    /// <summary>
    /// 水平方向の加速を解除する。
    /// </summary>
    public void ClearMomentum()
    {
        currentVelocity = Vector3.zero;
        targetVelocity = Vector3.zero;

        accelerationTimer = 0f;
        boostActive = false;

        TryEndLocomotion();
    }

    private void Update()
    {
        if (!boostActive)
            return;

        float deltaTime = Time.deltaTime;

        if (deltaTime <= 0f)
            return;

        if (accelerationTimer > 0f)
        {
            currentVelocity = Vector3.MoveTowards(
                currentVelocity,
                targetVelocity,
                acceleration * deltaTime
            );

            accelerationTimer -= deltaTime;
        }
        else
        {
            currentVelocity = Vector3.MoveTowards(
                currentVelocity,
                Vector3.zero,
                deceleration * deltaTime
            );
        }

        // 水平方向の移動のみを適用する。
        if (currentVelocity.sqrMagnitude >
            StopVelocitySqrMagnitude)
        {
            if (locomotionState != LocomotionState.Moving)
            {
                TryStartLocomotionImmediately();
            }

            if (locomotionState == LocomotionState.Moving)
            {
                transformation.motion =
                    currentVelocity * deltaTime;

                TryQueueTransformation(transformation);
            }
        }

        if (accelerationTimer <= 0f &&
            currentVelocity.sqrMagnitude <=
            StopVelocitySqrMagnitude)
        {
            currentVelocity = Vector3.zero;
            targetVelocity = Vector3.zero;
            boostActive = false;

            TryEndLocomotion();
        }
    }

    /// <summary>
    /// 移動スティックからワールド座標の水平方向を取得する。
    /// DynamicMoveProviderと同じ前方基準を使用する。
    /// </summary>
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

        // Fly設定時は前方・右方向をそのまま使用する。
        if (moveProvider.enableFly)
        {
            direction =
                forwardSource.right * inputMove.x +
                forwardSource.forward * inputMove.z;

            direction.Normalize();

            return direction.sqrMagnitude > 0f;
        }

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

        direction.Normalize();

        return true;
    }

    private void HandleGroundedChanged(bool grounded)
    {
        // 着地したら空中加速を必ず解除する。
        if (grounded)
        {
            ClearMomentum();
        }
    }

    private void OnDisable()
    {
        if (gravityProvider != null)
        {
            gravityProvider.onGroundedChanged.RemoveListener(
                HandleGroundedChanged
            );
        }

        ClearMomentum();
    }
}
