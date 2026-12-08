using System.Collections.Generic;
using UnityEngine;

/// <summary>
/// 刀身の前フレームから現在フレームへの移動をSweepし、
/// IScorpionDamageReceiverを実装した対象へ一振りにつき1回だけダメージを通知する。
/// </summary>
[DisallowMultipleComponent]
public sealed class ScorpionBladeAttack : MonoBehaviour
{
    private ScorpionBladeVisual bladeVisual;
    private Transform ownerRoot;
    private Transform weaponRoot;
    private TriggerSide ownerSide;

    private float damage = 10f;
    private float minimumSwingSpeed = 1.2f;
    private float sweepRadius = 0.035f;
    private float maximumSampleSpacing = 0.05f;
    private int maximumSampleCount = 96;
    private float swingResetDelay = 0.15f;
    private LayerMask damageLayers = ~0;
    private bool logHits;

    private readonly HashSet<int> hitReceiverIds = new HashSet<int>();
    private readonly Collider[] overlapBuffer = new Collider[48];
    private readonly RaycastHit[] castBuffer = new RaycastHit[48];

    private Vector3 previousBasePosition;
    private Vector3 previousTipPosition;
    private bool hasHistory;
    private bool attackWindowOpen;
    private float idleTime;
    private bool initialized;
    private int observedLengthChangeVersion;

    public bool Initialize(
        ScorpionBladeVisual visual,
        Transform playerRoot,
        TriggerSide side,
        Transform spawnedWeaponRoot,
        float damageValue,
        float minimumSpeed,
        float radius,
        float sampleSpacing,
        int sampleCount,
        float resetDelay,
        LayerMask layers,
        bool enableHitLog)
    {
        bladeVisual = visual;
        ownerRoot = playerRoot;
        ownerSide = side;
        weaponRoot = spawnedWeaponRoot != null ? spawnedWeaponRoot : transform;

        damage = Mathf.Max(0f, damageValue);
        minimumSwingSpeed = Mathf.Max(0.01f, minimumSpeed);
        sweepRadius = Mathf.Max(0.001f, radius);
        maximumSampleSpacing = Mathf.Max(0.005f, sampleSpacing);
        maximumSampleCount = Mathf.Clamp(sampleCount, 2, 128);
        swingResetDelay = Mathf.Max(0.01f, resetDelay);
        damageLayers = layers;
        logHits = enableHitLog;

        initialized = bladeVisual != null &&
                     bladeVisual.IsInitialized &&
                     bladeVisual.BladeBase != null &&
                     bladeVisual.BladeTip != null;

        ResetAttackTracking();

        if (!initialized)
        {
            Debug.LogError(
                "ScorpionBladeAttack: Blade visual is not initialized. Check the Scorpion model hierarchy.",
                this);
        }

        return initialized;
    }

    private void LateUpdate()
    {
        if (!initialized || bladeVisual == null ||
            bladeVisual.BladeBase == null || bladeVisual.BladeTip == null)
        {
            return;
        }

        // 攻撃判定を行う前に、全プレイヤーの身体Hitboxを最新位置へ同期する。
        PlayerDamageHitboxRig.SyncAllForCombat();

        Vector3 currentBase = bladeVisual.BladeBase.position;
        Vector3 currentTip = bladeVisual.BladeTip.position;

        if (!hasHistory)
        {
            previousBasePosition = currentBase;
            previousTipPosition = currentTip;
            observedLengthChangeVersion = bladeVisual.LengthChangeVersion;
            hasHistory = true;
            return;
        }

        // 長さ変更による刃先の移動は斬撃として扱わない。
        // Visual側の変更Versionを使うため、LateUpdate実行順に依存しない。
        if (observedLengthChangeVersion != bladeVisual.LengthChangeVersion)
        {
            previousBasePosition = currentBase;
            previousTipPosition = currentTip;
            observedLengthChangeVersion = bladeVisual.LengthChangeVersion;
            attackWindowOpen = false;
            idleTime = 0f;
            hitReceiverIds.Clear();
            return;
        }

        float deltaTime = Mathf.Max(Time.deltaTime, 0.0001f);
        float swingSpeed = CalculateSwingSpeed(
            previousBasePosition,
            previousTipPosition,
            currentBase,
            currentTip,
            deltaTime,
            out Vector3 swingDirection);

        if (swingSpeed >= minimumSwingSpeed)
        {
            if (!attackWindowOpen)
            {
                hitReceiverIds.Clear();
                attackWindowOpen = true;
            }

            idleTime = 0f;
            SweepBlade(
                previousBasePosition,
                previousTipPosition,
                currentBase,
                currentTip,
                swingDirection,
                swingSpeed);
        }
        else
        {
            idleTime += deltaTime;
            if (idleTime >= swingResetDelay)
            {
                attackWindowOpen = false;
                hitReceiverIds.Clear();
            }
        }

        previousBasePosition = currentBase;
        previousTipPosition = currentTip;
    }

    private void SweepBlade(
        Vector3 previousBase,
        Vector3 previousTip,
        Vector3 currentBase,
        Vector3 currentTip,
        Vector3 swingDirection,
        float swingSpeed)
    {
        float bladeLength = Mathf.Max(
            Vector3.Distance(previousBase, previousTip),
            Vector3.Distance(currentBase, currentTip));

        int sampleCount = CalculateSampleCount(bladeLength);

        int overlapCount = Physics.OverlapCapsuleNonAlloc(
            currentBase,
            currentTip,
            sweepRadius,
            overlapBuffer,
            damageLayers,
            QueryTriggerInteraction.Collide);

        for (int i = 0; i < overlapCount; i++)
        {
            Collider target = overlapBuffer[i];
            if (target == null)
                continue;

            Vector3 hitPoint = target.ClosestPoint((currentBase + currentTip) * 0.5f);
            TryApplyDamage(target, hitPoint, swingDirection, swingSpeed);
        }

        for (int i = 0; i < sampleCount; i++)
        {
            float t = i / (float)(sampleCount - 1);
            Vector3 from = Vector3.Lerp(previousBase, previousTip, t);
            Vector3 to = Vector3.Lerp(currentBase, currentTip, t);
            Vector3 movement = to - from;
            float distance = movement.magnitude;

            if (distance <= 0.0001f)
                continue;

            int hitCount = Physics.SphereCastNonAlloc(
                from,
                sweepRadius,
                movement / distance,
                castBuffer,
                distance,
                damageLayers,
                QueryTriggerInteraction.Collide);

            for (int hitIndex = 0; hitIndex < hitCount; hitIndex++)
            {
                RaycastHit hit = castBuffer[hitIndex];
                if (hit.collider == null)
                    continue;

                TryApplyDamage(hit.collider, hit.point, swingDirection, swingSpeed);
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

        if (receiverComponent == null || !receiverComponent.gameObject.activeInHierarchy ||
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
                $"Scorpion hit: target={receiverComponent.name}, damage={damage:F1}, speed={swingSpeed:F2}",
                receiverComponent);
        }
    }

    private bool IsOwnObject(Transform target)
    {
        if (target == null)
            return true;

        if (weaponRoot != null &&
            (target == weaponRoot || target.IsChildOf(weaponRoot)))
        {
            return true;
        }

        if (ownerRoot != null &&
            (target == ownerRoot || target.IsChildOf(ownerRoot)))
        {
            return true;
        }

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

    private int CalculateSampleCount(float bladeLength)
    {
        float spacing = Mathf.Max(0.005f, Mathf.Min(maximumSampleSpacing, sweepRadius * 2f));
        int required = Mathf.CeilToInt(bladeLength / spacing) + 1;
        return Mathf.Clamp(required, 2, maximumSampleCount);
    }

    private static float CalculateSwingSpeed(
        Vector3 previousBase,
        Vector3 previousTip,
        Vector3 currentBase,
        Vector3 currentTip,
        float deltaTime,
        out Vector3 swingDirection)
    {
        swingDirection = Vector3.zero;
        float maximumSpeed = 0f;

        // 根元・中央・先端の3点を比較し、突きと回転斬りの両方を拾う。
        for (int i = 0; i < 3; i++)
        {
            float t = i * 0.5f;
            Vector3 previous = Vector3.Lerp(previousBase, previousTip, t);
            Vector3 current = Vector3.Lerp(currentBase, currentTip, t);
            Vector3 movement = current - previous;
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

    public void ResetAttackTracking()
    {
        hasHistory = false;
        attackWindowOpen = false;
        idleTime = 0f;
        hitReceiverIds.Clear();
        observedLengthChangeVersion = bladeVisual != null
            ? bladeVisual.LengthChangeVersion
            : -1;
    }

    private void OnDisable()
    {
        ResetAttackTracking();
    }
}
