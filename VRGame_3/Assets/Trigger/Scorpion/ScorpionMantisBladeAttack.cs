using System.Collections.Generic;
using UnityEngine;

/// <summary>
/// マンティスの連結刀身全体を攻撃経路として扱う。
/// 現在の曲線上のOverlapと、前フレームから移動した曲線点のSphereCastを併用し、
/// 高速な鞭状攻撃のすり抜けを抑える。
/// </summary>
[DisallowMultipleComponent]
[DefaultExecutionOrder(1100)]
public sealed class ScorpionMantisBladeAttack : MonoBehaviour
{
    private const int MaximumOverlapResults = 48;
    private const int MaximumCastResults = 48;
    private const int SweptPointCount = 13;

    private ScorpionMantisBladeVisual bladeVisual;
    private Transform ownerRoot;
    private Transform mainWeaponRoot;
    private Transform subWeaponRoot;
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

    public bool Initialize(
        ScorpionMantisBladeVisual visual,
        Transform playerRoot,
        Transform mainBladeRoot,
        Transform subBladeRoot,
        TriggerSide side,
        float damageValue,
        float minimumSpeed,
        float radius,
        float resetDelay,
        LayerMask layers,
        bool enableHitLog)
    {
        bladeVisual = visual;
        ownerRoot = playerRoot;
        mainWeaponRoot = mainBladeRoot;
        subWeaponRoot = subBladeRoot;
        ownerSide = side;

        damage = Mathf.Max(0f, damageValue);
        minimumSwingSpeed = Mathf.Max(0.01f, minimumSpeed);
        sweepRadius = Mathf.Max(0.001f, radius);
        swingResetDelay = Mathf.Max(0.01f, resetDelay);
        damageLayers = layers;
        logHits = enableHitLog;

        initialized = bladeVisual != null &&
                      ownerRoot != null &&
                      mainWeaponRoot != null &&
                      subWeaponRoot != null &&
                      bladeVisual.AttackPathPointCount >= 4;

        ResetAttackTracking();

        if (!initialized)
        {
            Debug.LogError(
                "ScorpionMantisBladeAttack: visual, owner root, or weapon roots are missing.",
                this);
        }

        return initialized;
    }

    private void LateUpdate()
    {
        if (!initialized || bladeVisual == null)
            return;

        int pointCount = bladeVisual.AttackPathPointCount;
        if (pointCount < 4)
            return;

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

        if (maximumPointSpeed >= minimumSwingSpeed)
        {
            if (!attackWindowOpen)
            {
                hitReceiverIds.Clear();
                attackWindowOpen = true;
            }

            idleTime = 0f;
            SweepCurrentPath(maximumPointSpeed, swingDirection);
            SweepMovingSamples(maximumPointSpeed, swingDirection);
        }
        else if (attackWindowOpen)
        {
            idleTime += deltaTime;
            if (idleTime >= swingResetDelay)
            {
                attackWindowOpen = false;
                hitReceiverIds.Clear();
            }
        }

        CopyCurrentPath(previousPathPoints);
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
        int count = bladeVisual.AttackPathPointCount;

        // 現在のマンティス形状全体をカプセル列で検査する。
        for (int i = 0; i < count - 1; i++)
        {
            Vector3 start = bladeVisual.GetAttackPathPoint(i);
            Vector3 end = bladeVisual.GetAttackPathPoint(i + 1);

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

    private void SweepMovingSamples(float swingSpeed, Vector3 fallbackDirection)
    {
        int count = bladeVisual.AttackPathPointCount;
        int sampleCount = Mathf.Min(SweptPointCount, count);

        // 全点をSphereCastするとQuest上の物理クエリ数が増えるため、
        // 経路全体から等間隔に代表点を取り、前フレームからの移動をSweepする。
        for (int sample = 0; sample < sampleCount; sample++)
        {
            int index = sampleCount <= 1
                ? 0
                : Mathf.RoundToInt(sample * (count - 1f) / (sampleCount - 1f));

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
            mainWeaponRoot != null ? mainWeaponRoot.gameObject : gameObject,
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

        if (mainWeaponRoot != null &&
            (target == mainWeaponRoot || target.IsChildOf(mainWeaponRoot)))
        {
            return true;
        }

        if (subWeaponRoot != null &&
            (target == subWeaponRoot || target.IsChildOf(subWeaponRoot)))
        {
            return true;
        }

        if (target == transform || target.IsChildOf(transform))
            return true;

        return false;
    }

    private static IScorpionDamageReceiver FindDamageReceiver(Collider targetCollider)
    {
        MonoBehaviour[] behaviours =
            targetCollider.GetComponentsInParent<MonoBehaviour>(true);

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

    public void ResetAttackTracking()
    {
        hasHistory = false;
        attackWindowOpen = false;
        idleTime = 0f;
        hitReceiverIds.Clear();
        previousPathPoints = null;
    }

    private void OnDisable()
    {
        ResetAttackTracking();
    }
}
