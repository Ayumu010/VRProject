using UnityEngine;

/// <summary>
/// ProjectileHomingTargetを探索し、Rigidbodyの速度方向を滑らかに旋回させる飛翔Module。
/// Search Priority CurveとSteering Rate Curveは独立して調整できる。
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

    [Header("Steering")]
    [SerializeField, Min(0f)]
    private float maximumTurnRateDegreesPerSecond = 240f;

    [SerializeField]
    [Tooltip("横軸=目標との角度/180度。値が旋回速度倍率になる。")]
    private AnimationCurve steeringRateByAngle = new AnimationCurve(
        new Keyframe(0f, 0.35f),
        new Keyframe(0.25f, 0.65f),
        new Keyframe(0.6f, 1f),
        new Keyframe(1f, 1.2f));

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
                new Keyframe(0f, 0.35f),
                new Keyframe(0.25f, 0.65f),
                new Keyframe(0.6f, 1f),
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

        private readonly HomingFlightModule settings;
        private readonly RaycastHit[] raycastBuffer = new RaycastHit[RaycastBufferSize];

        private ProjectileHomingTarget currentTarget;
        private Vector3 currentDirection;
        private float searchTimer;

        public Runtime(HomingFlightModule settings)
        {
            this.settings = settings;
        }

        public void Initialize(
            ProjectileRuntimeContext context,
            Vector3 initialDirection)
        {
            if (context.Rigidbody == null || context.Profile == null)
                return;

            currentDirection = initialDirection.sqrMagnitude > 0.000001f
                ? initialDirection.normalized
                : context.Transform.forward;

            searchTimer = 0f;
            currentTarget = null;

            // AsteroidProjectileEffect prefab freezes Rigidbody rotation for straight shots.
            // Hound alone releases those rotation constraints so the visual can face its curved velocity.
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
            if (velocity.sqrMagnitude > 0.000001f)
                currentDirection = velocity.normalized;

            if (!IsCurrentTargetValid(context))
            {
                currentTarget = null;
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
                Vector3 toTarget = currentTarget.AimPosition - context.Transform.position;
                if (toTarget.sqrMagnitude > 0.000001f)
                {
                    Vector3 desiredDirection = toTarget.normalized;
                    float angle = Vector3.Angle(currentDirection, desiredDirection);
                    float normalizedAngle = Mathf.Clamp01(angle / 180f);

                    float steeringMultiplier = Mathf.Max(
                        0f,
                        settings.EvaluateSteeringRate(normalizedAngle));

                    float turnRateRadians =
                        settings.maximumTurnRateDegreesPerSecond *
                        steeringMultiplier *
                        Mathf.Deg2Rad *
                        deltaTime;

                    currentDirection = Vector3.RotateTowards(
                        currentDirection,
                        desiredDirection,
                        turnRateRadians,
                        0f).normalized;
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

            return (currentTarget.AimPosition - context.Transform.position).sqrMagnitude <=
                   maximumDistance * maximumDistance;
        }

        private void SearchForTarget(ProjectileRuntimeContext context)
        {
            currentTarget = null;

            float searchRadius = settings.searchRadius;
            float searchRadiusSqr = searchRadius * searchRadius;
            float halfAngle = settings.searchHalfAngle;
            float bestScore = float.NegativeInfinity;
            float bestDistanceSqr = float.PositiveInfinity;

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
                float distancePriority =
                    settings.EvaluateSearchPriority(distanceRatio);

                // 同程度の距離なら、進行方向に近い対象を少し優先する。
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
                    currentTarget = candidate;
                }
            }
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
                direction.sqrMagnitude < 0.000001f)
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
