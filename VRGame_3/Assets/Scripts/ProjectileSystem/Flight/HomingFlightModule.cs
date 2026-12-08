using UnityEngine;

/// <summary>
/// PlayerDamageHitboxの実Colliderへ向けて誘導するHoming Flight Module。
/// 固定空間点ではなく被弾Colliderを目標にするため、空中のRootオフセットへ集まる問題を避ける。
/// 追尾状態はProjectileごとのRuntimeに保持する。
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
    private float targetLossDistanceMultiplier = 1.5f;

    [SerializeField]
    [Tooltip("ONの場合、遮蔽物で隠れた対象を取得しない。遮蔽物Layerを設定する。")]
    private bool requireLineOfSightForAcquisition = true;

    [SerializeField]
    private LayerMask obstructionLayers = ~0;

    [SerializeField]
    private AnimationCurve searchPriorityByDistance = new AnimationCurve(
        new Keyframe(0f, 1f),
        new Keyframe(0.5f, 0.65f),
        new Keyframe(1f, 0.05f));

    [Header("Guidance")]
    [SerializeField, Min(0f)]
    private float maximumTurnRateDegreesPerSecond = 480f;

    [SerializeField]
    private AnimationCurve steeringRateByAngle = new AnimationCurve(
        new Keyframe(0f, 0.9f),
        new Keyframe(0.25f, 1f),
        new Keyframe(0.6f, 1.1f),
        new Keyframe(1f, 1.2f));

    [SerializeField, Min(0.1f)]
    [Tooltip("この距離以内では終端用の高い旋回速度を使用する。")]
    private float terminalCaptureDistance = 4f;

    [SerializeField, Min(0f)]
    private float terminalTurnRateDegreesPerSecond = 1440f;

    [SerializeField, Min(0.02f)]
    [Tooltip("被弾Collider中心までこの距離に入った場合のみ、進行方向を直接合わせる。")]
    private float terminalSnapDistance = 0.2f;

    [Header("Moving Target Prediction")]
    [SerializeField, Min(0.02f)]
    [Tooltip("被弾Collider中心の移動速度を計測する間隔。FixedUpdateごとの細かい追跡揺れを速度と誤認しないため、少し長めに取る。")]
    private float targetVelocitySampleInterval = 0.12f;

    [SerializeField, Min(0f)]
    private float targetVelocitySmoothing = 8f;

    [SerializeField, Min(0f)]
    [Tooltip("VRの追跡ジャンプなどを速度として扱わないための上限。")]
    private float maximumTargetSpeed = 8f;

    [SerializeField, Min(0.05f)]
    [Tooltip("予測位置の先読み上限。大きすぎると実際の敵がいない場所へ誘導される。")]
    private float maximumPredictionTime = 0.35f;

    [Header("Diagnostics")]
    [SerializeField]
    [Tooltip("ロックした対象とColliderをConsoleに出力する。通常プレイではOFF推奨。")]
    private bool debugLogTargetAcquisition;

    private void OnValidate()
    {
        searchRadius = Mathf.Max(0.1f, searchRadius);
        searchHalfAngle = Mathf.Clamp(searchHalfAngle, 0f, 180f);
        searchInterval = Mathf.Max(0.01f, searchInterval);
        targetLossDistanceMultiplier = Mathf.Max(1f, targetLossDistanceMultiplier);
        maximumTurnRateDegreesPerSecond = Mathf.Max(0f, maximumTurnRateDegreesPerSecond);
        terminalCaptureDistance = Mathf.Max(0.1f, terminalCaptureDistance);
        terminalTurnRateDegreesPerSecond = Mathf.Max(0f, terminalTurnRateDegreesPerSecond);
        terminalSnapDistance = Mathf.Clamp(terminalSnapDistance, 0.02f, terminalCaptureDistance);
        targetVelocitySampleInterval = Mathf.Max(0.02f, targetVelocitySampleInterval);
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

    private float EvaluateSearchPriority(float distanceRatio)
    {
        return searchPriorityByDistance != null && searchPriorityByDistance.length > 0
            ? searchPriorityByDistance.Evaluate(Mathf.Clamp01(distanceRatio))
            : 1f - Mathf.Clamp01(distanceRatio);
    }

    private float EvaluateSteeringRate(float angleRatio)
    {
        return steeringRateByAngle != null && steeringRateByAngle.length > 0
            ? steeringRateByAngle.Evaluate(Mathf.Clamp01(angleRatio))
            : 1f;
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
        private Collider currentTargetCollider;
        private Vector3 currentDirection;
        private Vector3 previousTargetPosition;
        private Vector3 estimatedTargetVelocity;
        private float targetVelocitySampleTimer;
        private float searchTimer;

        public Runtime(HomingFlightModule settings)
        {
            this.settings = settings;
        }

        public void Initialize(
            ProjectileRuntimeContext context,
            Vector3 initialDirection)
        {
            if (context.Rigidbody == null ||
                context.Profile == null ||
                context.Transform == null)
            {
                return;
            }

            currentDirection = initialDirection.sqrMagnitude > MinimumSqrMagnitude
                ? initialDirection.normalized
                : context.Transform.forward;

            searchTimer = 0f;
            ClearCurrentTarget();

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
                ClearCurrentTarget();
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

            if (currentTarget != null && currentTargetCollider != null)
            {
                // Collider.bounds.centerは実際のPlayerDamageHitboxに追従する。
                // Rootの固定オフセットや、実際の被弾領域から離れた空間点を追尾しない。
                Vector3 targetPosition = currentTargetCollider.bounds.center;
                UpdateTargetVelocity(targetPosition, deltaTime);

                Vector3 interceptPosition = CalculateInterceptPosition(
                    context.Transform.position,
                    targetPosition,
                    estimatedTargetVelocity,
                    context.Profile.Speed);

                Vector3 toIntercept = interceptPosition - context.Transform.position;
                float distance = toIntercept.magnitude;

                if (distance > MinimumSqrMagnitude)
                {
                    Vector3 desiredDirection = toIntercept / distance;
                    float angle = Vector3.Angle(currentDirection, desiredDirection);
                    float normalizedAngle = Mathf.Clamp01(angle / 180f);

                    float turnRate = settings.maximumTurnRateDegreesPerSecond *
                                     Mathf.Max(0f, settings.EvaluateSteeringRate(normalizedAngle));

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
            if (currentTarget == null ||
                currentTargetCollider == null ||
                !currentTarget.IsTargetable ||
                !ProjectileHomingTarget.IsValidDamageCollider(currentTargetCollider))
            {
                return false;
            }

            Transform targetRoot = currentTarget.TargetRoot;
            if (targetRoot == null || IsSameHierarchy(targetRoot, context.OwnerRoot))
                return false;

            float maximumDistance =
                settings.searchRadius * settings.targetLossDistanceMultiplier;

            Vector3 targetPosition = currentTargetCollider.bounds.center;
            return (targetPosition - context.Transform.position).sqrMagnitude <=
                   maximumDistance * maximumDistance;
        }

        private void SearchForTarget(ProjectileRuntimeContext context)
        {
            currentTarget = null;
            currentTargetCollider = null;

            float searchRadiusSqr = settings.searchRadius * settings.searchRadius;
            float halfAngle = settings.searchHalfAngle;
            float bestScore = float.NegativeInfinity;
            float bestDistanceSqr = float.PositiveInfinity;
            ProjectileHomingTarget bestTarget = null;
            Collider bestCollider = null;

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

                if (!candidate.TryGetTargetCollider(
                        context.Transform.position,
                        out Collider candidateCollider))
                {
                    // ダメージを受けるColliderがないMarkerは、空間上の仮想点として追尾しない。
                    continue;
                }

                Vector3 targetPosition = candidateCollider.bounds.center;
                Vector3 toTarget = targetPosition - context.Transform.position;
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

                float distanceRatio = Mathf.Clamp01(distance / settings.searchRadius);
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
                    bestCollider = candidateCollider;
                }
            }

            SetCurrentTarget(bestTarget, bestCollider);
        }

        private void SetCurrentTarget(
            ProjectileHomingTarget target,
            Collider targetCollider)
        {
            currentTarget = target;
            currentTargetCollider = targetCollider;
            estimatedTargetVelocity = Vector3.zero;
            targetVelocitySampleTimer = 0f;
            previousTargetPosition = targetCollider != null
                ? targetCollider.bounds.center
                : Vector3.zero;

            if (settings.debugLogTargetAcquisition && target != null && targetCollider != null)
            {
                Debug.Log(
                    $"Hound homing target acquired: {target.TargetRoot.name} / {targetCollider.name}",
                    target);
            }
        }

        private void ClearCurrentTarget()
        {
            currentTarget = null;
            currentTargetCollider = null;
            estimatedTargetVelocity = Vector3.zero;
            targetVelocitySampleTimer = 0f;
            previousTargetPosition = Vector3.zero;
        }

        private void UpdateTargetVelocity(Vector3 targetPosition, float deltaTime)
        {
            targetVelocitySampleTimer += deltaTime;
            if (targetVelocitySampleTimer < settings.targetVelocitySampleInterval)
                return;

            float sampleDelta = targetVelocitySampleTimer;
            targetVelocitySampleTimer = 0f;

            Vector3 measuredVelocity =
                (targetPosition - previousTargetPosition) / sampleDelta;
            previousTargetPosition = targetPosition;

            measuredVelocity = settings.maximumTargetSpeed > 0f
                ? Vector3.ClampMagnitude(measuredVelocity, settings.maximumTargetSpeed)
                : Vector3.zero;

            if (settings.targetVelocitySmoothing <= 0f)
            {
                estimatedTargetVelocity = measuredVelocity;
                return;
            }

            float blend = 1f - Mathf.Exp(-settings.targetVelocitySmoothing * sampleDelta);
            estimatedTargetVelocity = Vector3.Lerp(
                estimatedTargetVelocity,
                measuredVelocity,
                blend);
        }

        /// <summary>
        /// 弾速を一定とした直線迎撃位置を求める。
        /// 解が存在しない場合は先読みせず、被弾Collider中心を使用する。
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

            for (int i = 0; i < hitCount; i++)
            {
                Collider hitCollider = hits[i].collider;
                if (hitCollider == null)
                    continue;

                Transform hitTransform = hitCollider.transform;
                if (IsSameHierarchy(hitTransform, context.OwnerRoot) ||
                    IsSameHierarchy(hitTransform, context.Transform) ||
                    IsSameHierarchy(hitTransform, targetRoot))
                {
                    continue;
                }

                closestBlockerDistance = Mathf.Min(
                    closestBlockerDistance,
                    hits[i].distance);
            }

            return float.IsPositiveInfinity(closestBlockerDistance);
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
            if (context.Rigidbody == null ||
                context.Profile == null ||
                direction.sqrMagnitude < MinimumSqrMagnitude)
            {
                return;
            }

            direction.Normalize();
            Vector3 up = Mathf.Abs(Vector3.Dot(direction, Vector3.up)) > 0.99f
                ? Vector3.forward
                : Vector3.up;

            context.Rigidbody.MoveRotation(Quaternion.LookRotation(direction, up));
            context.Rigidbody.linearVelocity = direction * context.Profile.Speed;
        }
    }
}
