using UnityEngine;

/// <summary>
/// 発射時の位置・方向から軌道をワールド座標へ固定し、
/// 弧長テーブルに沿って一定速度で進む飛翔Module。
/// Rigidbodyの速度を更新するため、通常の衝突判定は維持される。
/// </summary>
[CreateAssetMenu(
    fileName = "WaypointFlight",
    menuName = "Game/Projectiles/Flight/Waypoint Path"
)]
public sealed class WaypointFlightModule : ProjectileFlightModule
{
    private enum PathPattern
    {
        Straight = 0,
        ZigZag = 1,
        CurveLeft = 2,
        CurveRight = 3,
        Spiral = 4
    }

    [Header("Path")]
    [SerializeField]
    private PathPattern pattern = PathPattern.ZigZag;

    [SerializeField, Min(1f)]
    private float forwardLength = 30f;

    [SerializeField, Range(16, 512)]
    private int sampleCount = 256;

    [Header("ZigZag")]
    [SerializeField, Min(0f)]
    private float zigZagAmplitude = 2f;

    [SerializeField, Range(1, 10)]
    private int zigZagCycles = 3;

    [Header("Curve")]
    [SerializeField, Min(0f)]
    private float curveOffset = 5f;

    [Header("Spiral")]
    [SerializeField, Min(0f)]
    private float spiralRadius = 2f;

    [SerializeField, Range(0.5f, 6f)]
    private float spiralTurns = 2f;

    [Header("Vertical Variation")]
    [SerializeField, Min(0f)]
    private float verticalAmplitude = 0.5f;

    public override IProjectileFlightRuntime CreateRuntime()
    {
        return new Runtime(this);
    }

    private void OnValidate()
    {
        forwardLength = Mathf.Max(1f, forwardLength);
        sampleCount = Mathf.Clamp(sampleCount, 16, 512);
        zigZagAmplitude = Mathf.Max(0f, zigZagAmplitude);
        zigZagCycles = Mathf.Clamp(zigZagCycles, 1, 10);
        curveOffset = Mathf.Max(0f, curveOffset);
        spiralRadius = Mathf.Max(0f, spiralRadius);
        spiralTurns = Mathf.Clamp(spiralTurns, 0.5f, 6f);
        verticalAmplitude = Mathf.Max(0f, verticalAmplitude);
    }

    private Vector3 EvaluateLocalPoint(float t)
    {
        t = Mathf.Clamp01(t);
        Vector3 point = Vector3.forward * (forwardLength * t);
        float envelope = Mathf.Sin(Mathf.PI * t);

        switch (pattern)
        {
            case PathPattern.ZigZag:
            {
                float phase = 2f * Mathf.PI * zigZagCycles * t;
                point.x = zigZagAmplitude * envelope * Mathf.Sin(phase);
                point.y = verticalAmplitude * envelope;
                break;
            }

            case PathPattern.CurveLeft:
                point.x = curveOffset * Mathf.SmoothStep(0f, 1f, t);
                point.y = verticalAmplitude * envelope;
                break;

            case PathPattern.CurveRight:
                point.x = -curveOffset * Mathf.SmoothStep(0f, 1f, t);
                point.y = verticalAmplitude * envelope;
                break;

            case PathPattern.Spiral:
            {
                float phase = 2f * Mathf.PI * spiralTurns * t;
                point.x = spiralRadius * envelope * Mathf.Sin(phase);
                point.y = spiralRadius * envelope *
                          (1f - Mathf.Cos(phase)) * 0.5f;
                break;
            }

            case PathPattern.Straight:
            default:
                point.y = 0f;
                point.x = 0f;
                break;
        }

        return point;
    }

    private sealed class Runtime : IProjectileFlightRuntime
    {
        private const float MinimumSqrMagnitude = 0.000001f;

        private readonly WaypointFlightModule settings;
        private Vector3[] worldPoints;
        private float[] cumulativeLengths;
        private float totalLength;
        private float travelledDistance;
        private Vector3 finalDirection;

        public Runtime(WaypointFlightModule settings)
        {
            this.settings = settings;
        }

        public void Initialize(
            ProjectileRuntimeContext context,
            Vector3 initialDirection)
        {
            if (context.Rigidbody == null ||
                context.Transform == null ||
                context.Profile == null)
            {
                return;
            }

            Vector3 forward = initialDirection.sqrMagnitude > MinimumSqrMagnitude
                ? initialDirection.normalized
                : context.Transform.forward;

            Vector3 upReference = Vector3.up;
            if (Mathf.Abs(Vector3.Dot(forward, upReference)) > 0.98f)
                upReference = Vector3.forward;

            Quaternion launchRotation = Quaternion.LookRotation(forward, upReference);
            int count = Mathf.Clamp(settings.sampleCount, 16, 512);
            worldPoints = new Vector3[count];
            cumulativeLengths = new float[count];
            totalLength = 0f;
            travelledDistance = 0f;

            Vector3 launchPosition = context.Transform.position;
            for (int i = 0; i < count; i++)
            {
                float t = i / (float)(count - 1);
                Vector3 localPoint = settings.EvaluateLocalPoint(t);
                worldPoints[i] = launchPosition + launchRotation * localPoint;

                if (i > 0)
                {
                    totalLength += Vector3.Distance(
                        worldPoints[i - 1],
                        worldPoints[i]);
                }

                cumulativeLengths[i] = totalLength;
            }

            finalDirection = GetSegmentDirection(count - 1);

            // 共通Projectile Prefabの直進用回転Freezeを解除し、軌道接線へ弾の向きを合わせる。
            context.Rigidbody.constraints &= ~(
                RigidbodyConstraints.FreezeRotationX |
                RigidbodyConstraints.FreezeRotationY |
                RigidbodyConstraints.FreezeRotationZ);
            context.Rigidbody.angularVelocity = Vector3.zero;

            ApplyVelocityAndRotation(context, forward);
        }

        public void FixedTick(
            ProjectileRuntimeContext context,
            float deltaTime)
        {
            if (context.Rigidbody == null ||
                context.Profile == null ||
                deltaTime <= 0f ||
                cumulativeLengths == null ||
                cumulativeLengths.Length < 2 ||
                totalLength <= 0.0001f)
            {
                return;
            }

            // 次の物理ステップで進む弧長の中点を使い、曲線区間の接線を近似する。
            // 弧長は速度×時間で進めるため、曲率が変わってもProfile.Speedを維持する。
            float stepDistance = context.Profile.Speed * deltaTime;
            float midpointDistance = Mathf.Min(
                travelledDistance + stepDistance * 0.5f,
                totalLength);

            Vector3 direction = GetDirectionAtDistance(midpointDistance);
            if (direction.sqrMagnitude < MinimumSqrMagnitude)
                direction = finalDirection;

            ApplyVelocityAndRotation(context, direction);
            travelledDistance = Mathf.Min(
                travelledDistance + stepDistance,
                totalLength);
        }

        private Vector3 GetDirectionAtDistance(float distance)
        {
            int lastIndex = cumulativeLengths.Length - 1;
            if (distance >= totalLength)
                return finalDirection;

            int low = 1;
            int high = lastIndex;

            // distance以上となる最初の弧長サンプルを二分探索する。
            while (low < high)
            {
                int middle = low + (high - low) / 2;
                if (cumulativeLengths[middle] < distance)
                    low = middle + 1;
                else
                    high = middle;
            }

            return GetSegmentDirection(low);
        }

        private Vector3 GetSegmentDirection(int endIndex)
        {
            if (worldPoints == null || worldPoints.Length < 2)
                return Vector3.forward;

            int end = Mathf.Clamp(endIndex, 1, worldPoints.Length - 1);
            Vector3 segment = worldPoints[end] - worldPoints[end - 1];
            return segment.sqrMagnitude > MinimumSqrMagnitude
                ? segment.normalized
                : Vector3.forward;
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
