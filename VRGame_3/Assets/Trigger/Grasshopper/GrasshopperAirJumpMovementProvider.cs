
using UnityEngine;
using UnityEngine.XR.Interaction.Toolkit.Locomotion;

[DisallowMultipleComponent]
[AddComponentMenu("Game/Locomotion/Grasshopper Air Jump Movement Provider")]
public sealed class GrasshopperAirJumpMovementProvider : LocomotionProvider
{
    private const float MinimumVectorSqrMagnitude = 0.0001f;

    [Header("Horizontal Jump Settings")]
    [Tooltip("空中ジャンプ1回ごとに追加する水平方向の速度 (m/s)")]
    [SerializeField, Min(0f)]
    private float horizontalImpulseSpeed = 2.5f;

    [Tooltip("水平方向の最大速度。0の場合は制限なし")]
    [SerializeField, Min(0f)]
    private float maximumHorizontalSpeed = 0f;

    [Tooltip("水平方向の速度が減少する割合 (m/s^2)。0の場合は減速しない")]
    [SerializeField, Min(0f)]
    private float horizontalDeceleration = 3.5f;

    private readonly XROriginMovement movement =
        new XROriginMovement();

    private Vector3 horizontalVelocity;

    private Vector3 upDirection = Vector3.up;

    /// <summary>
    /// 現在の水平方向の速度。
    /// </summary>
    public float HorizontalSpeed => horizontalVelocity.magnitude;

    /// <summary>
    /// 空中ジャンプ時に水平方向の速度を更新する。
    /// 
    /// 既存速度の大きさに今回の追加速度を加え、
    /// 向きは最新のスティック入力方向に切り替える。
    /// </summary>
    public bool ApplyDirectionalJump(
        Vector3 inputDirectionWorld,
        float inputMagnitude,
        Vector3 currentUp)
    {
        if (!isActiveAndEnabled)
            return false;

        if (horizontalImpulseSpeed <= 0f)
            return false;

        if (currentUp.sqrMagnitude > MinimumVectorSqrMagnitude)
        {
            upDirection = currentUp.normalized;
        }

        // 入力方向から上下成分を除去する。
        Vector3 horizontalDirection =
            Vector3.ProjectOnPlane(
                inputDirectionWorld,
                upDirection
            );

        if (horizontalDirection.sqrMagnitude <= MinimumVectorSqrMagnitude)
            return false;

        float magnitude = Mathf.Clamp01(inputMagnitude);

        if (magnitude <= 0.01f)
            return false;

        // 既存速度も現在の水平面に合わせる。
        horizontalVelocity =
            Vector3.ProjectOnPlane(
                horizontalVelocity,
                upDirection
            );

        // 既存速度の大きさに今回の速度を加算する。
        float nextSpeed =
            horizontalVelocity.magnitude +
            horizontalImpulseSpeed * magnitude;

        // 最大速度制限。0の場合は無制限。
        if (maximumHorizontalSpeed > 0f)
        {
            nextSpeed = Mathf.Min(
                nextSpeed,
                maximumHorizontalSpeed
            );
        }

        // 速度の向きは今回の入力方向に切り替える。
        horizontalVelocity =
            horizontalDirection.normalized * nextSpeed;

        return true;
    }

    private void Update()
    {
        horizontalVelocity =
            Vector3.ProjectOnPlane(
                horizontalVelocity,
                upDirection
            );

        // 水平方向の速度がなくなったらLocomotionを終了する。
        if (horizontalVelocity.sqrMagnitude <= MinimumVectorSqrMagnitude)
        {
            horizontalVelocity = Vector3.zero;
            EndLocomotionIfNeeded();
            return;
        }

        float deltaTime = Time.deltaTime;

        if (deltaTime <= 0f)
            return;

        // Locomotionを開始する。
        if (locomotionState != LocomotionState.Moving)
        {
            TryStartLocomotionImmediately();
        }

        if (locomotionState != LocomotionState.Moving)
            return;

        // 現在の速度から今回のフレームの移動量を計算する。
        movement.motion = horizontalVelocity * deltaTime;

        // XRIのBody Transformerへ移動を登録する。
        if (!TryQueueTransformation(movement))
            return;

        // 移動量を登録した後に速度を減衰させる。
        if (horizontalDeceleration > 0f)
        {
            horizontalVelocity = Vector3.MoveTowards(
                horizontalVelocity,
                Vector3.zero,
                horizontalDeceleration * deltaTime
            );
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

    protected override void OnDisable()
    {
        horizontalVelocity = Vector3.zero;

        EndLocomotionIfNeeded();

        base.OnDisable();
    }

    private void OnValidate()
    {
        horizontalImpulseSpeed =
            Mathf.Max(0f, horizontalImpulseSpeed);

        maximumHorizontalSpeed =
            Mathf.Max(0f, maximumHorizontalSpeed);

        horizontalDeceleration =
            Mathf.Max(0f, horizontalDeceleration);
    }
}
