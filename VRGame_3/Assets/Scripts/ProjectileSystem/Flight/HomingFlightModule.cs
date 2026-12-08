using UnityEngine;

/// <summary>
/// ProjectileHomingTargetを探索し、予測迎撃と終端捕捉でRigidbodyを誘導する飛翔Module。
/// ScriptableObjectは静的設定のみを持ち、追尾状態は発射ごとのRuntimeに保持する。
/// </summary>
[CreateAssetMenu(
    fileName = "HomingFlight",
    menuName = "Game/Projectiles/Flight/Homing"
)]
public sealed class HomingFlightModule : ProjectileFlightModule
{
    [Header("Target Search")]
    [SerializeField, Min(0.1f)]
    private float searchRadius = 30f;

    [SerializeField, Range(0f, 180f)]
    [Tooltip("弾の現在進行方向を中心とした探索半角。180なら全周を探索する。")]
    private float searchHalfAngle = 105f;

    [SerializeField, Min(0.01f)]
    private float searchInterval = 0.12f;

    [SerializeField, Min(1f)]
    [Tooltip("ロック中の対象が探索半径×倍率より遠くなった場合、ロックを解除する。")]
    private float targetLossDistanceMultiplier = 1.5f;

    [SerializeField]
    [Tooltip("ONの場合、探索時に遮蔽物で隠れた対象を取得しない。遮蔽物Layerを設定する。")]
    private bool requireLineOfSightForAcquisition;

    [SerializeField]
    private LayerMask obstructionLayers = ~0;

    [SerializeField]
    [Tooltip("横軸=探索距離/探索半径。値が高い対象を優先する。")]
    private AnimationCurve searchPriorityByDistance = new AnimationCurve(
        new Keyframe(0f, 1f),
        new Keyframe(0.5f, 0.65f),
        new Keyframe(1f, 0.05f));

    [Header("Guidance")]
    [SerializeField, Min(0f)]
    private float maximumTurnRateDegreesPerSecond = 360f;

    [SerializeField]
    [Tooltip("横軸=目標との角度/180度。値が通常旋回速度倍率になる。")]
    private AnimationCurve steeringRateByAngle = new AnimationCurve(
        new Keyframe(0f, 0.9f),
        new Keyframe(0.25f, 1f),
        new Keyframe(0.6f, 1.1f),
        new Keyframe(1f, 1.2f));

    [SerializeField, Min(0.1f)]
    [Tooltip("この距離以内では終端用の高い旋回速度を使用する。")]
    private float terminalCaptureDistance = 7f;

    [SerializeField, Min(0f)]
    [Tooltip("終端捕捉中の最低旋回速度。度/秒。")]
    private float terminalTurnRateDegreesPerSecond = 1440f;

    [SerializeField, Min(0.05f)]
    [Tooltip("この距離以内では目標方向へ直接向け、近距離での周回を防ぐ。")]
    private float terminalSnapDistance = 1.25f;

    [Header("Moving Target Prediction")]
    [SerializeField, Min(0f)]
    [Tooltip("目標速度推定の追従率。0なら推定を更新しない。")]
    private float targetVelocitySmoothing = 10f;

    [SerializeField, Min(0f)]
    [Tooltip("目標速度推定の最大値。VRの追跡ジャンプを速度として扱わないための上限。")]
    private float maximumTargetSpeed = 12f;

    [SerializeField, Min(0.05f)]
    [Tooltip("予測位置を先読みする最大時間。")]
    private float maximumPredictionTime = 1.25f;

    internal float EvaluateSearchPriority(float distanceRatio)
    {
        return searchPriorityByDistance != null && searchPriorityByDistance.length > 0
            ? searchPriorityByDistance.Evaluate(Mathf.Clamp01(distanceRatio))
            : 1f - Mathf.Clamp01(distanceRatio);
    }

    internal float EvaluateSteeringRate(float angleRatio)
    {
        return steeringRateByAngle != null && steeringRateByAngle.length > 0
            ? steeringRateByAngle.Evaluate(Mathf.Clamp01(angleRatio))
            : 1f;
    }

    private void OnValidate()
    {
        searchRadius = Mathf.Max(0.1f, searchRadius);
        searchHalfAngle = Mathf.Clamp(searchHalfAngle, 0f, 180f);
        searchInterval = Mathf.Max(0.01f, searchInterval);
        targetLossDistanceMultiplier = Mathf.Max(1f, targetLossDistanceMultiplier);
        maximumTurnRateDegreesPerSecond = Mathf.Max(0f, maximumTurnRateDegreesPerSecond);
        terminalCaptureDistance = Mathf.Max(0.1f, terminalCaptureDistance);
        terminalTurnRateDegreesPerSecond = Mathf.Max(0f, terminalTurnRateDegreesPerSecond);
        terminalSnapDistance = Mathf.Clamp(terminalSnapDistance, 0.05f, terminalCaptureDistance);
        targetVelocitySmoothing = Mathf.Max(0f, targetVelocitySmoothing);
        maximumTargetSpeed = Mathf.Max(0f, maximumTargetSpeed);
        maximumPredictionTime = Mathf.Max(0.05f, maximumPredictionTime);

        if (searchPriorityByDistance == null || searchPriorityByDistance.length == 0)
        {
            searchPriorityByDistance = new AnimationCurve(
                new Keyframe(0f, 1f),
                new Keyframe(0.5f, 0.65f),
                new Keyframe(1f, 0.05f));
        }

        if (steeringRateByAngle == null || steeringRateByAngle.length == 0)
        {
            steeringRateByAngle = new AnimationCurve(
                new Keyframe(0f, 0.9f),
                new Keyframe(0.25f, 1f),
                new Keyframe(0.6f, 1.1f),
                new Keyframe(1f, 1.2f));
        }
    }

    public override IProjectileFlightRuntime CreateRuntime()
    {
        return new Runtime(this);
    }

    private sealed class Runtime : IProjectileFlightRuntime
    {
        private const int RaycastBufferSize = 32;
        private const float MinimumSqrMagnitude = 0.000001f;

        private readonly HomingFlightModule settings;
        private readonly RaycastHit[] raycastBuffer = new RaycastHit[RaycastBufferSize];

        private ProjectileHomingTarget currentTarget;
        private Vector3 currentDirection;
        private Vector3 previousTargetPosition;
        private Vector3 estimatedTargetVelocity;
        private bool hasTargetPositionSample;
        private float searchTimer;

        public Runtime(HomingFlightModule settings)
        {
            this.settings = settings;
        }

        public void Initialize(
            ProjectileRuntimeContext context,
            Vector3 initialDirection)
        {
            if (context.Rigidbody == null || context.Profile == null || context.Transform == null)
                return;

            currentDirection = initialDirection.sqrMagnitude > MinimumSqrMagnitude
                ? initialDirection.normalized
                : context.Transform.forward;

            searchTimer = 0f;
            SetCurrentTarget(null);

            // 共通Projectile Prefabは直進用に回転をFreezeしているため、Houndでは解除する。
            context.Rigidbody.constraints &= ~(
                RigidbodyConstraints.FreezeRotationX |
                RigidbodyConstraints.FreezeRotationY |
                RigidbodyConstraints.FreezeRotationZ);
            context.Rigidbody.angularVelocity = Vector3.zero;

            SearchForTarget(context);
            searchTimer = settings.searchInterval;
            ApplyVelocityAndRotation(context, currentDirection);
        }

        public void FixedTick(
            ProjectileRuntimeContext context,
            float deltaTime)
        {
            if (context.Rigidbody == null ||
                context.Transform == null ||
                context.Profile == null ||
                deltaTime <= 0f)
            {
                return;
            }

            Vector3 velocity = context.Rigidbody.linearVelocity;
            if (velocity.sqrMagnitude > MinimumSqrMagnitude)
                currentDirection = velocity.normalized;

            if (!IsCurrentTargetValid(context))
            {
                SetCurrentTarget(null);
                searchTimer = 0f;
            }

            if (currentTarget == null)
            {
                searchTimer -= deltaTime;
                if (searchTimer <= 0f)
                {
                    SearchForTarget(context);
                    searchTimer = settings.searchInterval;
                }
            }

            if (currentTarget != null)
            {
                Vector3 targetPosition = currentTarget.AimPosition;
                UpdateTargetVelocity(targetPosition, deltaTime);

                Vector3 interceptPosition = CalculateInterceptPosition(
                    context.Transform.position,
                    targetPosition,
                    estimatedTargetVelocity,
                    context.Profile.Speed);

                Vector3 toIntercept = interceptPosition - context.Transform.position;
                float distance = toIntercept.magnitude;

                if (distance > 0.0001f)
                {
                    Vector3 desiredDirection = toIntercept / distance;
                    float angle = Vector3.Angle(currentDirection, desiredDirection);
                    float normalizedAngle = Mathf.Clamp01(angle / 180f);

                    float turnRate = settings.maximumTurnRateDegreesPerSecond *
                                     Mathf.Max(0f, settings.EvaluateSteeringRate(normalizedAngle));

                    // 一定速度の純粋追尾は接近時に旋回半径が大きくなり、目標を周回することがある。
                    // 終端距離では十分な旋回力を確保し、捕捉距離内では照準点へ直接向ける。
                    if (distance <= settings.terminalCaptureDistance)
                    {
                        turnRate = Mathf.Max(
                            turnRate,
                            settings.terminalTurnRateDegreesPerSecond);
                    }

                    if (distance <= settings.terminalSnapDistance)
                    {
                        currentDirection = desiredDirection;
                    }
                    else
                    {
                        float turnRadians = turnRate * Mathf.Deg2Rad * deltaTime;
                        currentDirection = Vector3.RotateTowards(
                            currentDirection,
                            desiredDirection,
                            turnRadians,
                            0f).normalized;
                    }
                }
            }

            ApplyVelocityAndRotation(context, currentDirection);
        }

        private bool IsCurrentTargetValid(ProjectileRuntimeContext context)
        {
            if (currentTarget == null || !currentTarget.IsTargetable)
                return false;

            Transform targetRoot = currentTarget.TargetRoot;
            if (targetRoot == null || IsSameHierarchy(targetRoot, context.OwnerRoot))
                return false;

            float maximumDistance =
                settings.searchRadius * settings.targetLossDistanceMultiplier;

            Vector3 toTarget = currentTarget.AimPosition - context.Transform.position;
            return toTarget.sqrMagnitude <= maximumDistance * maximumDistance;
        }

        private void SearchForTarget(ProjectileRuntimeContext context)
        {
            float searchRadius = settings.searchRadius;
            float searchRadiusSqr = searchRadius * searchRadius;
            float halfAngle = settings.searchHalfAngle;
            float bestScore = float.NegativeInfinity;
            float bestDistanceSqr = float.PositiveInfinity;
            ProjectileHomingTarget bestTarget = null;

            foreach (ProjectileHomingTarget candidate in ProjectileHomingTarget.ActiveTargets)
            {
                if (candidate == null || !candidate.IsTargetable)
                    continue;

                Transform targetRoot = candidate.TargetRoot;
                if (targetRoot == null ||
                    IsSameHierarchy(targetRoot, context.OwnerRoot) ||
                    IsSameHierarchy(targetRoot, context.Transform))
                {
                    continue;
                }

                Vector3 toTarget = candidate.AimPosition - context.Transform.position;
                float distanceSqr = toTarget.sqrMagnitude;
                if (distanceSqr <= 0.0001f || distanceSqr > searchRadiusSqr)
                    continue;

                float distance = Mathf.Sqrt(distanceSqr);
                Vector3 direction = toTarget / distance;
                float angle = Vector3.Angle(currentDirection, direction);
                if (angle > halfAngle)
                    continue;

                if (settings.requireLineOfSightForAcquisition &&
                    !HasLineOfSight(context, targetRoot, direction, distance))
                {
                    continue;
                }

                float distanceRatio = Mathf.Clamp01(distance / searchRadius);
                float distancePriority = settings.EvaluateSearchPriority(distanceRatio);
                float anglePriority = halfAngle > 0.001f
                    ? Mathf.Lerp(1f, 0.75f, Mathf.Clamp01(angle / halfAngle))
                    : 1f;

                float score = distancePriority * anglePriority;
                if (score <= 0f)
                    continue;

                if (score > bestScore ||
                    (Mathf.Approximately(score, bestScore) && distanceSqr < bestDistanceSqr))
                {
                    bestScore = score;
                    bestDistanceSqr = distanceSqr;
                    bestTarget = candidate;
                }
            }

            SetCurrentTarget(bestTarget);
        }

        private void SetCurrentTarget(ProjectileHomingTarget target)
        {
            currentTarget = target;
            estimatedTargetVelocity = Vector3.zero;
            hasTargetPositionSample = target != null;
            previousTargetPosition = target != null
                ? target.AimPosition
                : Vector3.zero;
        }

        private void UpdateTargetVelocity(Vector3 targetPosition, float deltaTime)
        {
            if (!hasTargetPositionSample)
            {
                previousTargetPosition = targetPosition;
                estimatedTargetVelocity = Vector3.zero;
                hasTargetPositionSample = true;
                return;
            }

            Vector3 measuredVelocity = (targetPosition - previousTargetPosition) / deltaTime;
            previousTargetPosition = targetPosition;

            if (settings.maximumTargetSpeed > 0f)
            {
                measuredVelocity = Vector3.ClampMagnitude(
                    measuredVelocity,
                    settings.maximumTargetSpeed);
            }
            else
            {
                measuredVelocity = Vector3.zero;
            }

            if (settings.targetVelocitySmoothing <= 0f)
            {
                estimatedTargetVelocity = measuredVelocity;
                return;
            }

            float blend = 1f - Mathf.Exp(-settings.targetVelocitySmoothing * deltaTime);
            estimatedTargetVelocity = Vector3.Lerp(
                estimatedTargetVelocity,
                measuredVelocity,
                blend);
        }

        /// <summary>
        /// 弾速を一定とした直線迎撃位置を求める。
        /// 解が存在しない場合は先読みせず、現在の照準点を使用する。
        /// </summary>
        private Vector3 CalculateInterceptPosition(
            Vector3 projectilePosition,
            Vector3 targetPosition,
            Vector3 targetVelocity,
            float projectileSpeed)
        {
            Vector3 relativePosition = targetPosition - projectilePosition;
            float speed = Mathf.Max(0.01f, projectileSpeed);
            float a = Vector3.Dot(targetVelocity, targetVelocity) - speed * speed;
            float b = 2f * Vector3.Dot(relativePosition, targetVelocity);
            float c = relativePosition.sqrMagnitude;
            float interceptTime = 0f;

            if (Mathf.Abs(a) < 0.0001f)
            {
                if (b < -0.0001f)
                    interceptTime = -c / b;
            }
            else
            {
                float discriminant = b * b - 4f * a * c;
                if (discriminant >= 0f)
                {
                    float root = Mathf.Sqrt(discriminant);
                    float denominator = 2f * a;
                    float first = (-b - root) / denominator;
                    float second = (-b + root) / denominator;

                    if (first > 0f && second > 0f)
                        interceptTime = Mathf.Min(first, second);
                    else if (first > 0f)
                        interceptTime = first;
                    else if (second > 0f)
                        interceptTime = second;
                }
            }

            if (interceptTime <= 0f)
                return targetPosition;

            interceptTime = Mathf.Min(interceptTime, settings.maximumPredictionTime);
            return targetPosition + targetVelocity * interceptTime;
        }

        private bool HasLineOfSight(
            ProjectileRuntimeContext context,
            Transform targetRoot,
            Vector3 direction,
            float distance)
        {
            int hitCount = Physics.RaycastNonAlloc(
                context.Transform.position,
                direction,
                raycastBuffer,
                distance,
                settings.obstructionLayers,
                QueryTriggerInteraction.Ignore);

            RaycastHit[] hits = raycastBuffer;
            if (hitCount == raycastBuffer.Length)
            {
                hits = Physics.RaycastAll(
                    context.Transform.position,
                    direction,
                    distance,
                    settings.obstructionLayers,
                    QueryTriggerInteraction.Ignore);
                hitCount = hits.Length;
            }

            float closestBlockerDistance = float.PositiveInfinity;
            float closestTargetDistance = float.PositiveInfinity;

            for (int i = 0; i < hitCount; i++)
            {
                Collider hitCollider = hits[i].collider;
                if (hitCollider == null)
                    continue;

                Transform hitTransform = hitCollider.transform;
                if (IsSameHierarchy(hitTransform, context.OwnerRoot) ||
                    IsSameHierarchy(hitTransform, context.Transform))
                {
                    continue;
                }

                if (IsSameHierarchy(hitTransform, targetRoot))
                {
                    closestTargetDistance = Mathf.Min(
                        closestTargetDistance,
                        hits[i].distance);
                }
                else
                {
                    closestBlockerDistance = Mathf.Min(
                        closestBlockerDistance,
                        hits[i].distance);
                }
            }

            // 対象にColliderがない場合は遮蔽物がない限り取得可能とする。
            return closestBlockerDistance >= closestTargetDistance;
        }

        private static bool IsSameHierarchy(Transform first, Transform second)
        {
            if (first == null || second == null)
                return false;

            return first == second ||
                   first.IsChildOf(second) ||
                   second.IsChildOf(first);
        }

        private static void ApplyVelocityAndRotation(
            ProjectileRuntimeContext context,
            Vector3 direction)
        {
            if (context.Rigidbody == null || context.Profile == null ||
                direction.sqrMagnitude < MinimumSqrMagnitude)
            {
                return;
            }

            direction.Normalize();
            Vector3 up = Mathf.Abs(Vector3.Dot(direction, Vector3.up)) > 0.99f
                ? Vector3.forward
                : Vector3.up;

            Quaternion rotation = Quaternion.LookRotation(direction, up);
            context.Rigidbody.MoveRotation(rotation);
            context.Rigidbody.linearVelocity = direction * context.Profile.Speed;
        }
    }
}
