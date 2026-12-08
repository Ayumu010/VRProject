using System.Collections.Generic;
using UnityEngine;

/// <summary>
/// 片手マンティスの物理チェーン全体を攻撃経路として判定する。
/// 通常時は判定せず、刃が十分に展開されており、かつ実際に振られている間だけダメージを与える。
/// </summary>
[DisallowMultipleComponent]
[DefaultExecutionOrder(1100)]
public sealed class ScorpionMantisDeployBladeAttack : MonoBehaviour
{
    private const int MaximumOverlapResults = 32;
    private const int MaximumCastResults = 32;
    private const int CurrentPathSegmentSamples = 28;
    private const int MovingPointSamples = 17;

    private ScorpionMantisDeployBladeVisual bladeVisual;
    private Transform ownerRoot;
    private Transform weaponRoot;
    private TriggerSide ownerSide;

    private float damage;
    private float minimumSwingSpeed;
    private float sweepRadius;
    private float swingResetDelay;
    private LayerMask damageLayers;
    private bool logHits;

    private Vector3[] previousPathPoints;
    private readonly Collider[] overlapBuffer = new Collider[MaximumOverlapResults];
    private readonly RaycastHit[] castBuffer = new RaycastHit[MaximumCastResults];
    private readonly HashSet<int> hitReceiverIds = new HashSet<int>();

    private bool hasHistory;
    private bool attackWindowOpen;
    private float idleTime;
    private bool initialized;

    private const int MaximumGrappleOverlapResults = 32;

    private readonly Collider[] grappleOverlapBuffer =
        new Collider[MaximumGrappleOverlapResults];

    private float grappleContactRadius = 0.12f;

    private Collider grappleContactCollider;
    private Vector3 grappleContactPoint;

    private bool grappleDetectionEnabled;

    // PlayerRootの親にあるCharacterControllerも自分自身として除外する。
    private Transform ownerCharacterControllerRoot;

    public bool Initialize(
        ScorpionMantisDeployBladeVisual visual,
        Transform playerRoot,
        TriggerSide side,
        Transform spawnedWeaponRoot,
        float damageValue,
        float minimumSpeed,
        float radius,
        float resetDelay,
        LayerMask layers,
        bool enableHitLog,
        float contactRadius)
    {
        bladeVisual = visual;
        ownerRoot = playerRoot;
        ownerSide = side;
        weaponRoot = spawnedWeaponRoot != null ? spawnedWeaponRoot : transform;

        CharacterController ownerController =
    ownerRoot != null
        ? ownerRoot.GetComponentInParent<CharacterController>()
        : null;

        if (ownerController == null && ownerRoot != null)
        {
            ownerController =
                ownerRoot.GetComponentInChildren<CharacterController>(true);
        }

        ownerCharacterControllerRoot =
            ownerController != null
                ? ownerController.transform
                : null;

        damage = Mathf.Max(0f, damageValue);
        minimumSwingSpeed = Mathf.Max(0.01f, minimumSpeed);
        sweepRadius = Mathf.Max(0.001f, radius);
        swingResetDelay = Mathf.Max(0.01f, resetDelay);
        damageLayers = layers;
        logHits = enableHitLog;
        grappleContactRadius = Mathf.Max(0.01f, contactRadius);

        initialized = bladeVisual != null &&
                      ownerRoot != null &&
                      bladeVisual.AttackPathPointCount >= 4;

        ResetAttackTracking();

        if (!initialized)
        {
            Debug.LogError(
                "ScorpionMantisDeployBladeAttack: visual, PlayerRoot, or blade path is missing.",
                this);
        }

        return initialized;
    }

    private void LateUpdate()
    {
        if (!initialized || bladeVisual == null)
            return;

        PlayerDamageHitboxRig.SyncAllForCombat();

        int pointCount = bladeVisual.AttackPathPointCount;

        if (pointCount < 4)
            return;

        // Gripを握っている間だけグラップル接触判定を実行する。
        // Attack自身のLateUpdateはVisualの更新後に実行される。
        if (grappleDetectionEnabled)
        {
            UpdateGrappleContact();
        }

        if (previousPathPoints == null || previousPathPoints.Length != pointCount)
        {
            previousPathPoints = new Vector3[pointCount];
            CopyCurrentPath(previousPathPoints);
            hasHistory = true;
            return;
        }

        if (!hasHistory)
        {
            CopyCurrentPath(previousPathPoints);
            hasHistory = true;
            return;
        }

        float deltaTime = Mathf.Max(Time.deltaTime, 0.0001f);
        float maximumPointSpeed = CalculateMaximumPointSpeed(
            previousPathPoints,
            deltaTime,
            out Vector3 swingDirection);

        // 展開中・収納中の長さ変化では攻撃しない。
        if (bladeVisual.Extension < 0.98f)
        {
            ResetWindowOnly();
            CopyCurrentPath(previousPathPoints);
            return;
        }

        if (maximumPointSpeed >= minimumSwingSpeed)
        {
            if (!attackWindowOpen)
            {
                hitReceiverIds.Clear();
                attackWindowOpen = true;
            }

            idleTime = 0f;
            SweepCurrentPath(maximumPointSpeed, swingDirection);
            SweepMovingPoints(maximumPointSpeed, swingDirection);
        }
        else if (attackWindowOpen)
        {
            idleTime += deltaTime;
            if (idleTime >= swingResetDelay)
                ResetWindowOnly();
        }

        CopyCurrentPath(previousPathPoints);
    }

    private void UpdateGrappleContact()
    {
        grappleContactCollider = null;
        grappleContactPoint = Vector3.zero;

        if (bladeVisual == null)
            return;

        int pointCount = bladeVisual.AttackPathPointCount;

        if (pointCount < 2)
            return;

        float extension = Mathf.Clamp01(bladeVisual.Extension);

        if (extension <= 0.001f)
            return;

        // 表示中の刃が何区間まで展開されているか。
        float visibleSegmentPosition =
            extension * (pointCount - 1);

        int visibleSegmentCount = Mathf.Clamp(
            Mathf.CeilToInt(visibleSegmentPosition),
            0,
            pointCount - 1);

        float nearestDistanceSquared = float.MaxValue;
        float radius = Mathf.Max(0.01f, grappleContactRadius);

        // 疎な点判定ではなく、隣接する中心線同士をCapsuleとして検査する。
        // これにより刃の途中にあるColliderも検出できる。
        for (int i = 0; i < visibleSegmentCount; i++)
        {
            float segmentFraction =
                Mathf.Clamp01(visibleSegmentPosition - i);

            Vector3 start =
                bladeVisual.GetAttackPathPoint(i);

            Vector3 fullEnd =
                bladeVisual.GetAttackPathPoint(i + 1);

            Vector3 end = Vector3.Lerp(
                start,
                fullEnd,
                segmentFraction);

            int hitCount = Physics.OverlapCapsuleNonAlloc(
                start,
                end,
                radius,
                grappleOverlapBuffer,
                damageLayers,
                QueryTriggerInteraction.Collide);

            for (int j = 0; j < hitCount; j++)
            {
                Collider target = grappleOverlapBuffer[j];

                if (target == null ||
                    !target.enabled ||
                    !target.gameObject.activeInHierarchy ||
                    IsOwnObject(target.transform))
                {
                    continue;
                }

                // ColliderのBounds中心に最も近い刃の位置を求める。
                Vector3 segmentPoint = ClosestPointOnSegment(
                    start,
                    end,
                    target.bounds.center);

                Vector3 hitPoint =
                    target.ClosestPoint(segmentPoint);

                float distanceSquared =
                    (hitPoint - segmentPoint).sqrMagnitude;

                if (distanceSquared >= nearestDistanceSquared)
                    continue;

                nearestDistanceSquared = distanceSquared;
                grappleContactCollider = target;
                grappleContactPoint = hitPoint;
            }
        }
    }

    private static Vector3 ClosestPointOnSegment(
        Vector3 start,
        Vector3 end,
        Vector3 point)
    {
        Vector3 segment = end - start;

        float lengthSquared = segment.sqrMagnitude;

        if (lengthSquared <= 0.000001f)
            return start;

        float t = Vector3.Dot(
            point - start,
            segment) / lengthSquared;

        return Vector3.Lerp(
            start,
            end,
            Mathf.Clamp01(t));
    }

    public void SetGrappleDetectionEnabled(bool enabled)
    {
        grappleDetectionEnabled = enabled;

        if (!enabled)
        {
            grappleContactCollider = null;
            grappleContactPoint = Vector3.zero;
        }
    }

    /// <summary>
    /// Trigger解放直前に現在の物理状態から接触判定を取り直す。
    /// LateUpdateで保存した1フレーム前の情報だけに依存しない。
    /// </summary>
    public void RefreshGrappleContactNow()
    {
        if (!initialized ||
            !grappleDetectionEnabled ||
            bladeVisual == null)
        {
            return;
        }

        Physics.SyncTransforms();
        UpdateGrappleContact();
    }

    public bool TryGetGrappleContact(
        out Collider target,
        out Vector3 hitPoint)
    {
        target = grappleContactCollider;
        hitPoint = grappleContactPoint;

        return target != null &&
               target.enabled &&
               target.gameObject.activeInHierarchy;
    }

    private float CalculateMaximumPointSpeed(
        Vector3[] previousPoints,
        float deltaTime,
        out Vector3 swingDirection)
    {
        swingDirection = Vector3.zero;
        float maximumSpeed = 0f;
        int count = bladeVisual.AttackPathPointCount;

        for (int i = 0; i < count; i++)
        {
            Vector3 current = bladeVisual.GetAttackPathPoint(i);
            Vector3 movement = current - previousPoints[i];
            float distance = movement.magnitude;
            float speed = distance / deltaTime;

            if (speed > maximumSpeed)
            {
                maximumSpeed = speed;
                if (distance > 0.0001f)
                    swingDirection = movement / distance;
            }
        }

        return maximumSpeed;
    }

    private void SweepCurrentPath(float swingSpeed, Vector3 swingDirection)
    {
        // 曲線を14区間にサンプリングし、各区間をカプセルとして検査する。
        // Questで全32区間を毎フレーム検査するよりPhysics Query数を抑える。
        for (int i = 0; i < CurrentPathSegmentSamples; i++)
        {
            float t0 = i / (float)CurrentPathSegmentSamples;
            float t1 = (i + 1) / (float)CurrentPathSegmentSamples;
            Vector3 start = GetPathPoint(t0);
            Vector3 end = GetPathPoint(t1);

            int hitCount = Physics.OverlapCapsuleNonAlloc(
                start,
                end,
                sweepRadius,
                overlapBuffer,
                damageLayers,
                QueryTriggerInteraction.Collide);

            Vector3 samplePoint = (start + end) * 0.5f;
            for (int hitIndex = 0; hitIndex < hitCount; hitIndex++)
            {
                Collider target = overlapBuffer[hitIndex];
                if (target == null)
                    continue;

                Vector3 hitPoint = target.ClosestPoint(samplePoint);
                TryApplyDamage(target, hitPoint, swingDirection, swingSpeed);
            }
        }
    }

    private void SweepMovingPoints(float swingSpeed, Vector3 fallbackDirection)
    {
        int pointCount = bladeVisual.AttackPathPointCount;

        // 刃の移動も代表点でSphereCastし、速い振りでのすり抜けを抑える。
        for (int sample = 0; sample < MovingPointSamples; sample++)
        {
            int index = MovingPointSamples <= 1
                ? 0
                : Mathf.RoundToInt(sample * (pointCount - 1f) / (MovingPointSamples - 1f));

            Vector3 from = previousPathPoints[index];
            Vector3 to = bladeVisual.GetAttackPathPoint(index);
            Vector3 movement = to - from;
            float distance = movement.magnitude;

            if (distance <= 0.0001f)
                continue;

            Vector3 direction = movement / distance;
            int hitCount = Physics.SphereCastNonAlloc(
                from,
                sweepRadius,
                direction,
                castBuffer,
                distance,
                damageLayers,
                QueryTriggerInteraction.Collide);

            for (int hitIndex = 0; hitIndex < hitCount; hitIndex++)
            {
                RaycastHit hit = castBuffer[hitIndex];
                if (hit.collider == null)
                    continue;

                TryApplyDamage(
                    hit.collider,
                    hit.point,
                    direction.sqrMagnitude > 0.0001f ? direction : fallbackDirection,
                    swingSpeed);
            }
        }
    }

    private Vector3 GetPathPoint(float normalizedPosition)
    {
        int count = bladeVisual.AttackPathPointCount;
        float indexPosition = Mathf.Clamp01(normalizedPosition) * (count - 1);
        int lower = Mathf.FloorToInt(indexPosition);
        int upper = Mathf.Min(lower + 1, count - 1);
        float blend = indexPosition - lower;

        return Vector3.Lerp(
            bladeVisual.GetAttackPathPoint(lower),
            bladeVisual.GetAttackPathPoint(upper),
            blend);
    }

    private void TryApplyDamage(
        Collider targetCollider,
        Vector3 hitPoint,
        Vector3 hitDirection,
        float swingSpeed)
    {
        if (targetCollider == null || IsOwnObject(targetCollider.transform))
            return;

        IScorpionDamageReceiver receiver = FindDamageReceiver(targetCollider);
        Component receiverComponent = receiver as Component;
        if (receiverComponent == null ||
            !receiverComponent.gameObject.activeInHierarchy ||
            (receiverComponent is Behaviour behaviour && !behaviour.isActiveAndEnabled))
        {
            return;
        }

        int receiverId = receiverComponent.GetInstanceID();
        if (!hitReceiverIds.Add(receiverId))
            return;

        Vector3 direction = hitDirection.sqrMagnitude > 0.000001f
            ? hitDirection.normalized
            : transform.forward;

        ScorpionDamageInfo info = new ScorpionDamageInfo(
            weaponRoot != null ? weaponRoot.gameObject : gameObject,
            ownerRoot,
            ownerSide,
            hitPoint,
            direction,
            damage,
            swingSpeed);

        try
        {
            receiver.ReceiveScorpionDamage(info);
        }
        catch (System.Exception exception)
        {
            Debug.LogException(exception, receiverComponent);
        }

        if (logHits)
        {
            Debug.Log(
                $"Scorpion Mantis hit: target={receiverComponent.name}, damage={damage:F1}, speed={swingSpeed:F2}",
                receiverComponent);
        }
    }

    private bool IsOwnObject(Transform target)
    {
        if (target == null)
            return true;

        if (ownerRoot != null &&
            (target == ownerRoot || target.IsChildOf(ownerRoot)))
        {
            return true;
        }

        // PlayerRootの親にあるCharacterControllerも除外する。
        if (ownerCharacterControllerRoot != null &&
            (target == ownerCharacterControllerRoot ||
             target.IsChildOf(ownerCharacterControllerRoot)))
        {
            return true;
        }

        return target == transform ||
               target.IsChildOf(transform);
    }

    private static IScorpionDamageReceiver FindDamageReceiver(Collider targetCollider)
    {
        MonoBehaviour[] behaviours = targetCollider.GetComponentsInParent<MonoBehaviour>(true);
        for (int i = 0; i < behaviours.Length; i++)
        {
            if (behaviours[i] is IScorpionDamageReceiver receiver)
                return receiver;
        }

        return null;
    }

    private void CopyCurrentPath(Vector3[] destination)
    {
        int count = Mathf.Min(destination.Length, bladeVisual.AttackPathPointCount);
        for (int i = 0; i < count; i++)
            destination[i] = bladeVisual.GetAttackPathPoint(i);
    }

    private void ResetWindowOnly()
    {
        attackWindowOpen = false;
        idleTime = 0f;
        hitReceiverIds.Clear();
    }

    public void ResetAttackTracking()
    {
        hasHistory = false;
        ResetWindowOnly();
        previousPathPoints = null;
        grappleContactCollider = null;
         grappleDetectionEnabled = false;
       grappleContactPoint = Vector3.zero;
    }

    private void OnDisable()
    {
        ResetAttackTracking();
    }
}
