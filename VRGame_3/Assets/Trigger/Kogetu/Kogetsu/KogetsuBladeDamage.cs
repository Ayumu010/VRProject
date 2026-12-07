
using System.Collections.Generic;
using UnityEngine;

/// <summary>
/// 刀身の前フレームから現在フレームへの移動を複数点でスイープし、
/// IKogetsuDamageReceiver を実装した対象へ一振りにつき一度だけ通知する。
/// 物理押し合い用Colliderとは別の判定経路であり、ColliderをTrigger化する必要はない。
/// </summary>
[DisallowMultipleComponent]
public sealed class KogetsuBladeDamage : MonoBehaviour
{
    [Header("Blade Points")]
    [SerializeField]
    private Transform bladeBase;

    [SerializeField]
    private Transform bladeTip;

    [Header("Damage")]
    [SerializeField, Min(0f)]
    private float baseDamage = 10f;

    [SerializeField, Min(0f)]
    private float minimumSwingSpeed = 1f;

    [SerializeField, Min(0.001f)]
    private float sweepRadius = 0.035f;

    [SerializeField, Min(0.01f)]
    private float maximumSampleSpacing = 0.07f;

    [SerializeField, Range(2, 128)]
    private int maximumSampleCount = 96;

    [SerializeField, Min(0.01f)]
    private float swingResetDelay = 0.15f;

    [SerializeField]
    private LayerMask damageLayers = ~0;

    [Header("Debug")]
    [SerializeField]
    private bool logDamageHits;

    [Header("Senku Trajectory")]
    [SerializeField, Min(0.01f)]
    private float senkuFilterMinCutoff = 2f;

    [SerializeField, Min(0f)]
    private float senkuFilterBeta = 0.7f;

    [SerializeField, Min(0.01f)]
    private float senkuFilterDerivativeCutoff = 1f;

    [SerializeField, Min(0.01f)]
    private float senkuCurveSampleSpacing = 0.08f;

    [SerializeField, Range(1, 12)]
    private int senkuMaximumCurveSubdivisions = 12;

    [SerializeField, Min(0.001f)]
    private float senkuSweepRadius = 0.12f;

    private KogetsuSenkuSlashVisual senkuSlashVisual;

    private readonly OneEuroFilter3D senkuTipFilter =
        new OneEuroFilter3D();

    private bool hasSenkuTrajectoryHistory;

    private Vector3 previousSenkuFilteredTip;
    private Vector3 previousSenkuFilteredVelocity;

    private float senkuIdleTime;

    private readonly HashSet<int> hitReceiverIds = new HashSet<int>();
    private readonly Collider[] overlapBuffer = new Collider[48];
    private readonly RaycastHit[] castBuffer = new RaycastHit[48];
    private readonly List<MonoBehaviour> receiverBehaviourBuffer =
        new List<MonoBehaviour>(8);

    private Vector3[] previousSamplePoints;
    private Vector3[] currentSamplePoints;
    private int currentSampleCount;

    private KogetsuWeapon weapon;
    private KogetsuWeaponManager weaponManager;

    private float senkuExtensionLength;
    private float currentDamageMultiplier = 1f;

    // 前フレームの実際の刀身位置。
    // 旋空の延長が有効になっても、この履歴は維持する。
    private Vector3 previousBasePosition;
    private Vector3 previousTipPosition;

    private bool senkuActive;
    private float currentSenkuTrailMinimumSwingSpeed = 1.5f;

    private bool hasHistory;
    private bool attackWindowOpen;
    private float idleTime;

    private void Awake()
    {
        if (weapon == null)
            weapon = GetComponent<KogetsuWeapon>();
    }

    public void Initialize(
        KogetsuWeapon ownerWeapon,
        KogetsuWeaponManager manager)
    {
        weapon = ownerWeapon;
        weaponManager = manager;

        KogetsuBladeExtensionVisual extension =
            ownerWeapon != null
                ? ownerWeapon.GetComponentInChildren
                    <KogetsuBladeExtensionVisual>(true)
                : null;

        if (extension != null)
            extension.Initialize();

        senkuSlashVisual =
            ownerWeapon != null
                ? ownerWeapon.GetComponent<KogetsuSenkuSlashVisual>()
                : null;

        if (senkuSlashVisual != null)
        {
            senkuSlashVisual.Initialize(
                extension != null ? extension.SenkuTrail : null);
        }
        else
        {
            Debug.LogError(
                "KogetsuBladeDamage: " +
                "KogetsuSenkuSlashVisual is missing on KogetsuSword.",
                ownerWeapon);
        }

        ResetSampling();
    }

    /// <summary>
    /// 旋空の攻撃・表示パラメータを設定する。
    /// サンプリング履歴はリセットしない。
    /// </summary>
    public void SetSenkuParameters(
        bool active,
        float extensionLength,
        float damageMultiplier,
        float senkuMinimumSwingSpeed)
    {
        bool wasActive = senkuActive;

        senkuActive = active;

        senkuExtensionLength = active
            ? Mathf.Max(0f, extensionLength)
            : 0f;

        currentDamageMultiplier = active
            ? Mathf.Max(0.01f, damageMultiplier)
            : 1f;

        currentSenkuTrailMinimumSwingSpeed = active
            ? Mathf.Max(0f, senkuMinimumSwingSpeed)
            : 0f;

        if (active && !wasActive)
        {
            ResetSenkuTrajectoryState();
        }

        if (!active)
        {
            senkuSlashVisual?.EndStroke();
            ResetSenkuTrajectoryState();
        }
    }

    private void LateUpdate()
    {
        // 攻撃判定前に全プレイヤーのHitboxを最新状態にする。
        PlayerDamageHitboxRig.SyncAllForCombat();

        if (weapon == null ||
            weaponManager == null ||
            bladeBase == null ||
            bladeTip == null ||
            !weapon.CanDealDamageNow())
        {
            ResetSampling();
            return;
        }

        Vector3 currentBasePosition = bladeBase.position;
        Vector3 currentTipPosition = bladeTip.position;

        Vector3 currentDirection =
            (currentTipPosition - currentBasePosition).normalized;

        if (currentDirection.sqrMagnitude < 0.0001f)
        {
            ResetSampling();
            return;
        }

        if (!hasHistory)
        {
            previousBasePosition = currentBasePosition;
            previousTipPosition = currentTipPosition;

            hasHistory = true;
            return;
        }

        float deltaTime = Mathf.Max(Time.deltaTime, 0.0001f);

        // 実際の刀身から剣速を取得する。
        // 旋空の仮想的な延長距離は速度計算に含めない。
        float swingSpeed = CalculatePhysicalSwingSpeed(
            previousBasePosition,
            previousTipPosition,
            currentBasePosition,
            currentTipPosition,
            deltaTime,
            out Vector3 swingDirection);

        // Armed中で速度条件を満たした場合は旋空を発動。
        if (swingSpeed >= 0.05f)
        {
            weaponManager.TryActivateArmedSenku(
                weapon,
                swingSpeed);
        }

        bool senkuMotion =
            senkuActive &&
            swingSpeed >= Mathf.Max(
                0.05f,
                currentSenkuTrailMinimumSwingSpeed);

        // 通常攻撃判定用のサンプルは、実際の刀身だけで構築する。
        float bladeLength = Mathf.Max(
            Vector3.Distance(
                previousBasePosition,
                previousTipPosition),
            Vector3.Distance(
                currentBasePosition,
                currentTipPosition));

        EnsureSampleCapacity(bladeLength);

        BuildBladeSamples(
            previousBasePosition,
            previousTipPosition,
            previousSamplePoints);

        BuildBladeSamples(
            currentBasePosition,
            currentTipPosition,
            currentSamplePoints);

        float requiredDamageSpeed =
            Mathf.Max(0.05f, minimumSwingSpeed);

        bool physicalAttackMotion =
            swingSpeed >= requiredDamageSpeed;

        // 通常攻撃または旋空攻撃のどちらかが動作していれば、
        // 同一斬撃内のヒット対象リストを維持する。
        if (physicalAttackMotion || senkuMotion)
        {
            if (!attackWindowOpen)
            {
                hitReceiverIds.Clear();
                attackWindowOpen = true;
            }

            idleTime = 0f;

            // 通常の弧月は実際の刀身だけで判定する。
            if (physicalAttackMotion)
            {
                SweepBlade(
                    swingSpeed,
                    swingDirection);
            }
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

        // 旋空は仮想先端の軌道から独立して攻撃する。
        if (senkuMotion)
        {
            ProcessSenkuTrajectory(
                currentTipPosition,
                currentDirection,
                deltaTime,
                swingSpeed);
        }
        else if (senkuActive)
        {
            senkuIdleTime += deltaTime;

            if (senkuIdleTime >= swingResetDelay)
            {
                EndSenkuStroke();
            }
        }

        // 次フレーム用に実際の刀身位置を保存する。
        previousBasePosition = currentBasePosition;
        previousTipPosition = currentTipPosition;
    }

    /// <summary>
    /// 補間済みの旋空軌道に沿って攻撃判定を行う。
    /// </summary>
    private void SweepSenkuSegment(
        Vector3 from,
        Vector3 to,
        Vector3 hitDirection,
        float swingSpeed)
    {
        Vector3 delta = to - from;
        float distance = delta.magnitude;

        // 軌道に沿ったSphereCast。
        if (distance > 0.0001f)
        {
            int hitCount = Physics.SphereCastNonAlloc(
                from,
                senkuSweepRadius,
                delta / distance,
                castBuffer,
                distance,
                damageLayers,
                QueryTriggerInteraction.Collide);

            for (int i = 0; i < hitCount; i++)
            {
                RaycastHit hit = castBuffer[i];

                if (hit.collider == null)
                    continue;

                TryApplyDamage(
                    hit.collider,
                    hit.point,
                    hitDirection,
                    swingSpeed);
            }
        }

        // 軌道の終点が既にCollider内部にある場合にも対応する。
        int overlapCount = Physics.OverlapSphereNonAlloc(
            to,
            senkuSweepRadius,
            overlapBuffer,
            damageLayers,
            QueryTriggerInteraction.Collide);

        for (int i = 0; i < overlapCount; i++)
        {
            Collider collider = overlapBuffer[i];

            if (collider == null)
                continue;

            Vector3 hitPoint = collider.ClosestPoint(to);

            TryApplyDamage(
                collider,
                hitPoint,
                hitDirection,
                swingSpeed);
        }
    }

    /// <summary>
    /// 旋空の斬撃終了処理。
    /// </summary>
    private void EndSenkuStroke()
    {
        if (!hasSenkuTrajectoryHistory)
            return;

        senkuSlashVisual?.EndStroke();

        ResetSenkuTrajectoryState();
    }

    /// <summary>
    /// 旋空のフィルターと軌道履歴を初期化する。
    /// </summary>
    private void ResetSenkuTrajectoryState()
    {
        hasSenkuTrajectoryHistory = false;

        previousSenkuFilteredTip = Vector3.zero;
        previousSenkuFilteredVelocity = Vector3.zero;

        senkuIdleTime = 0f;

        senkuTipFilter.Reset();
    }

    private void SweepBlade(
        float swingSpeed,
        Vector3 swingDirection)
    {
        // SphereCastだけでは開始点がCollider内にあるケースを検出しない。
        // そこで前フレームと現在フレームの刀身体積もOverlapCapsuleで検査し、
        // スイング開始時の接触や、相手側の移動による接触を拾う。
        CheckBladeVolume(
            previousSamplePoints[0],
            previousSamplePoints[currentSampleCount - 1],
            swingDirection,
            swingSpeed);

        CheckBladeVolume(
            currentSamplePoints[0],
            currentSamplePoints[currentSampleCount - 1],
            swingDirection,
            swingSpeed);

        // 刀身を一定間隔でサンプリングする。
        // 各サンプルを前フレームから現在フレームへSphereCastし、
        // 高速移動や回転中の攻撃範囲をカバーする。
        for (int i = 0; i < currentSampleCount; i++)
        {
            Vector3 from = previousSamplePoints[i];
            Vector3 to = currentSamplePoints[i];

            Vector3 delta = to - from;
            float distance = delta.magnitude;

            if (distance <= 0.0001f)
                continue;

            int hitCount = Physics.SphereCastNonAlloc(
                from,
                sweepRadius,
                delta / distance,
                castBuffer,
                distance,
                damageLayers,
                QueryTriggerInteraction.Collide);

            for (int hitIndex = 0; hitIndex < hitCount; hitIndex++)
            {
                RaycastHit hit = castBuffer[hitIndex];

                if (hit.collider != null)
                {
                    TryApplyDamage(
                        hit.collider,
                        hit.point,
                        swingDirection,
                        swingSpeed);
                }
            }
        }
    }

    private void CheckBladeVolume(
        Vector3 basePosition,
        Vector3 tipPosition,
        Vector3 swingDirection,
        float swingSpeed)
    {
        Vector3 midpoint =
            (basePosition + tipPosition) * 0.5f;

        int overlapCount = Physics.OverlapCapsuleNonAlloc(
            basePosition,
            tipPosition,
            sweepRadius,
            overlapBuffer,
            damageLayers,
            QueryTriggerInteraction.Collide);

        for (int i = 0; i < overlapCount; i++)
        {
            Collider collider = overlapBuffer[i];

            if (collider != null)
            {
                Vector3 hitPoint =
                    collider.ClosestPoint(midpoint);

                TryApplyDamage(
                    collider,
                    hitPoint,
                    swingDirection,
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
        if (targetCollider == null ||
            weapon == null ||
            weaponManager == null)
        {
            return;
        }

        // 自分の剣に対する判定を除外する。
        if (targetCollider.attachedRigidbody == weapon.Rigidbody)
            return;

        // 自分のプレイヤーに対する判定を除外する。
        if (weaponManager.IsOwnPlayerTransform(targetCollider.transform))
            return;

        IKogetsuDamageReceiver receiver =
            FindDamageReceiver(targetCollider);

        if (receiver == null)
            return;

        MonoBehaviour receiverComponent =
            receiver as MonoBehaviour;

        if (receiverComponent == null ||
            !receiverComponent.isActiveAndEnabled)
        {
            return;
        }

        int receiverId =
            receiverComponent.GetInstanceID();

        if (!weapon.CanDealDamageNow() ||
            !weapon.CurrentHolderSide.HasValue ||
            !hitReceiverIds.Add(receiverId))
        {
            return;
        }

        // ヒット判定生成後にスロットが切り替わる可能性があるため、
        // ダメージ通知の直前でもう一度選択状態と保持手を検査する。
        if (!weapon.CanDealDamageNow() ||
            !weapon.CurrentHolderSide.HasValue)
        {
            hitReceiverIds.Remove(receiverId);
            return;
        }

        TriggerSide holderSide =
            weapon.CurrentHolderSide.Value;

        KogetsuDamageInfo info = new KogetsuDamageInfo(
            weapon,
            weaponManager.PlayerRoot,
            weapon.SourceSide,
            holderSide,
            hitPoint,
            hitDirection.normalized,
            baseDamage * currentDamageMultiplier,
            swingSpeed,
            senkuActive);

        receiver.ReceiveKogetsuDamage(info);

        if (logDamageHits)
        {
            Debug.Log(
                $"Kogetsu hit: damage={info.Damage:F1}, " +
                $"speed={swingSpeed:F2}, senku={senkuActive}",
                receiverComponent);
        }
    }

    private IKogetsuDamageReceiver FindDamageReceiver(
        Collider targetCollider)
    {
        receiverBehaviourBuffer.Clear();

        targetCollider.GetComponentsInParent<MonoBehaviour>(
            true,
            receiverBehaviourBuffer);

        for (int i = 0;
             i < receiverBehaviourBuffer.Count;
             i++)
        {
            if (receiverBehaviourBuffer[i] is IKogetsuDamageReceiver receiver)
                return receiver;
        }

        return null;
    }

    private int CalculateSampleCount(float effectiveBladeLength)
    {
        maximumSampleCount =
            Mathf.Clamp(maximumSampleCount, 2, 128);

        maximumSampleSpacing =
            Mathf.Max(0.01f, maximumSampleSpacing);

        float effectiveSampleSpacing =
            Mathf.Min(
                maximumSampleSpacing,
                sweepRadius * 2f);

        int requiredCount =
            Mathf.CeilToInt(
                effectiveBladeLength / effectiveSampleSpacing) + 1;

        return Mathf.Clamp(
            requiredCount,
            2,
            maximumSampleCount);
    }

    private void EnsureSampleCapacity(float effectiveBladeLength)
    {
        int targetCount =
            CalculateSampleCount(effectiveBladeLength);

        if (previousSamplePoints == null ||
            previousSamplePoints.Length != targetCount)
        {
            previousSamplePoints = new Vector3[targetCount];
            currentSamplePoints = new Vector3[targetCount];
        }

        currentSampleCount = targetCount;

        // 配列を再確保してもhasHistoryはfalseにしない。
        // 前フレームの実位置から配列を再構築できるため。
    }

    private void BuildBladeSamples(
        Vector3 basePosition,
        Vector3 tipPosition,
        Vector3[] targetPoints)
    {
        for (int i = 0; i < currentSampleCount; i++)
        {
            float t =
                i / (float)(currentSampleCount - 1);

            targetPoints[i] = Vector3.Lerp(
                basePosition,
                tipPosition,
                t);
        }
    }

    /// <summary>
    /// 旋空の仮想先端位置を取得し、
    /// 平滑化・曲線補間・攻撃判定を行う。
    /// </summary>
    private void ProcessSenkuTrajectory(
        Vector3 currentTipPosition,
        Vector3 bladeDirection,
        float deltaTime,
        float swingSpeed)
    {
        deltaTime = Mathf.Max(deltaTime, 0.0001f);

        // 刀身の先端から延長距離分だけ進んだ仮想位置。
        Vector3 rawVirtualTip =
            currentTipPosition +
            bladeDirection * senkuExtensionLength;

        // One Euro Filterで位置と速度を平滑化する。
        Vector3 filteredTip = senkuTipFilter.Filter(
            rawVirtualTip,
            deltaTime,
            senkuFilterMinCutoff,
            senkuFilterBeta,
            senkuFilterDerivativeCutoff,
            out Vector3 filteredVelocity);

        // 最初の点は履歴として保存する。
        if (!hasSenkuTrajectoryHistory)
        {
            previousSenkuFilteredTip = filteredTip;
            previousSenkuFilteredVelocity = filteredVelocity;

            hasSenkuTrajectoryHistory = true;
            senkuIdleTime = 0f;

            senkuSlashVisual?.BeginStroke();
            senkuSlashVisual?.AppendPoint(filteredTip);

            return;
        }

        Vector3 p0 = previousSenkuFilteredTip;
        Vector3 p1 = filteredTip;

        float chordLength = Vector3.Distance(p0, p1);

        senkuIdleTime = 0f;

        if (chordLength <= 0.0001f)
        {
            previousSenkuFilteredTip = filteredTip;
            previousSenkuFilteredVelocity = filteredVelocity;
            return;
        }

        // フィルター後の速度をHermite接線として使用する。
        Vector3 tangent0 =
            previousSenkuFilteredVelocity * deltaTime;

        Vector3 tangent1 =
            filteredVelocity * deltaTime;

        // 曲線が極端に膨らまないよう接線を制限する。
        Vector3 chordDirection = (p1 - p0).normalized;

        float maxTangentLength = chordLength * 1.5f;

        tangent0 = LimitHermiteTangent(
            tangent0,
            chordDirection,
            maxTangentLength);

        tangent1 = LimitHermiteTangent(
            tangent1,
            chordDirection,
            maxTangentLength);

        float estimatedLength = Mathf.Max(
            chordLength,
            (tangent0.magnitude + tangent1.magnitude) * 0.5f);

        int subdivisions = Mathf.Clamp(
            Mathf.CeilToInt(
                estimatedLength /
                Mathf.Max(0.01f, senkuCurveSampleSpacing)),
            1,
            senkuMaximumCurveSubdivisions);

        Vector3 previousPoint = p0;

        // 生成した曲線点を表示と攻撃判定の両方に使用する。
        for (int i = 1; i <= subdivisions; i++)
        {
            float t = i / (float)subdivisions;

            Vector3 currentPoint = EvaluateHermite(
                p0,
                p1,
                tangent0,
                tangent1,
                t);

            Vector3 segmentDelta =
                currentPoint - previousPoint;

            Vector3 segmentDirection =
                segmentDelta.sqrMagnitude > 0.000001f
                    ? segmentDelta.normalized
                    : chordDirection;

            // 攻撃判定。
            SweepSenkuSegment(
                previousPoint,
                currentPoint,
                segmentDirection,
                swingSpeed);

            // 見た目も完全に同じ曲線点を使用する。
            senkuSlashVisual?.AppendPoint(currentPoint);

            previousPoint = currentPoint;
        }

        previousSenkuFilteredTip = filteredTip;
        previousSenkuFilteredVelocity = filteredVelocity;
    }

    /// <summary>
    /// Hermite接線の逆方向成分と長さを制限する。
    /// </summary>
    private static Vector3 LimitHermiteTangent(
        Vector3 tangent,
        Vector3 chordDirection,
        float maximumLength)
    {
        float forward =
            Vector3.Dot(tangent, chordDirection);

        // 逆方向へ引っ張る接線成分を除去。
        if (forward < 0f)
        {
            tangent -= chordDirection * forward;
        }

        return Vector3.ClampMagnitude(
            tangent,
            maximumLength);
    }

    /// <summary>
    /// Cubic Hermite補間。
    /// </summary>
    private static Vector3 EvaluateHermite(
        Vector3 p0,
        Vector3 p1,
        Vector3 m0,
        Vector3 m1,
        float t)
    {
        float t2 = t * t;
        float t3 = t2 * t;

        float h00 = 2f * t3 - 3f * t2 + 1f;
        float h10 = t3 - 2f * t2 + t;
        float h01 = -2f * t3 + 3f * t2;
        float h11 = t3 - t2;

        return
            h00 * p0 +
            h10 * m0 +
            h01 * p1 +
            h11 * m1;
    }

    /// <summary>
    /// 実際の刀身だけを使って移動速度を計算する。
    /// 旋空による延長距離は速度計測に含めない。
    /// </summary>
    private float CalculatePhysicalSwingSpeed(
        Vector3 previousBase,
        Vector3 previousTip,
        Vector3 currentBase,
        Vector3 currentTip,
        float deltaTime,
        out Vector3 swingDirection)
    {
        swingDirection =
            (currentTip - currentBase).normalized;

        float previousLength =
            Vector3.Distance(previousBase, previousTip);

        float currentLength =
            Vector3.Distance(currentBase, currentTip);

        float bladeLength =
            Mathf.Max(previousLength, currentLength);

        int sampleCount =
            CalculateSampleCount(bladeLength);

        float maximumSpeed = 0f;

        for (int i = 0; i < sampleCount; i++)
        {
            float t =
                i / (float)(sampleCount - 1);

            Vector3 previousPoint = Vector3.Lerp(
                previousBase,
                previousTip,
                t);

            Vector3 currentPoint = Vector3.Lerp(
                currentBase,
                currentTip,
                t);

            Vector3 movement =
                currentPoint - previousPoint;

            float distance =
                movement.magnitude;

            float speed =
                distance / deltaTime;

            if (speed > maximumSpeed)
            {
                maximumSpeed = speed;

                if (distance > 0.0001f)
                    swingDirection = movement / distance;
            }
        }

        return maximumSpeed;
    }

    /// <summary>
    /// サンプリング履歴と攻撃ウィンドウをリセットする。
    /// 同時にTrailのEmissionも確実に停止する。
    /// </summary>
    private void ResetSampling()
    {
        hasHistory = false;
        attackWindowOpen = false;
        idleTime = 0f;

        hitReceiverIds.Clear();

        ResetSenkuTrajectoryState();

        senkuSlashVisual?.ClearImmediately();
    }

    private void OnDisable()
    {
        // コンポーネント無効化時にもTrailを停止し、
        // 次回有効化時に古いサンプリング履歴を使わない。
        ResetSampling();
    }

    private void OnValidate()
    {
        baseDamage = Mathf.Max(0f, baseDamage);
        minimumSwingSpeed = Mathf.Max(0f, minimumSwingSpeed);
        sweepRadius = Mathf.Max(0.001f, sweepRadius);
        maximumSampleSpacing = Mathf.Max(0.01f, maximumSampleSpacing);
        maximumSampleCount = Mathf.Clamp(maximumSampleCount, 2, 128);
        swingResetDelay = Mathf.Max(0.01f, swingResetDelay);

        senkuFilterMinCutoff =
    Mathf.Max(0.01f, senkuFilterMinCutoff);

        senkuFilterBeta =
            Mathf.Max(0f, senkuFilterBeta);

        senkuFilterDerivativeCutoff =
            Mathf.Max(0.01f, senkuFilterDerivativeCutoff);

        senkuCurveSampleSpacing =
            Mathf.Max(0.01f, senkuCurveSampleSpacing);

        senkuMaximumCurveSubdivisions =
            Mathf.Clamp(senkuMaximumCurveSubdivisions, 1, 12);

        senkuSweepRadius =
            Mathf.Max(0.001f, senkuSweepRadius);
    }

    /// <summary>
    /// 位置・速度に応じて平滑化の強さを変更するOne Euro Filter。
    /// </summary>
    private sealed class OneEuroFilter3D
    {
        private bool initialized;

        private Vector3 previousRaw;
        private Vector3 previousFiltered;
        private Vector3 previousFilteredDerivative;

        public Vector3 Filter(
            Vector3 value,
            float deltaTime,
            float minCutoff,
            float beta,
            float derivativeCutoff,
            out Vector3 filteredVelocity)
        {
            deltaTime = Mathf.Max(deltaTime, 0.0001f);
            minCutoff = Mathf.Max(0.01f, minCutoff);
            derivativeCutoff = Mathf.Max(0.01f, derivativeCutoff);
            beta = Mathf.Max(0f, beta);

            if (!initialized)
            {
                initialized = true;

                previousRaw = value;
                previousFiltered = value;
                previousFilteredDerivative = Vector3.zero;

                filteredVelocity = Vector3.zero;

                return value;
            }

            // 未処理の位置変化から速度を求める。
            Vector3 rawDerivative =
                (value - previousRaw) / deltaTime;

            // 速度自体も平滑化する。
            float derivativeAlpha = CalculateAlpha(
                derivativeCutoff,
                deltaTime);

            Vector3 filteredDerivative = Vector3.Lerp(
                previousFilteredDerivative,
                rawDerivative,
                derivativeAlpha);

            // 速度が大きいほどカットオフ周波数を上げ、
            // 高速な斬撃への追従性を高める。
            float cutoff =
                minCutoff +
                beta * filteredDerivative.magnitude;

            float positionAlpha = CalculateAlpha(
                cutoff,
                deltaTime);

            Vector3 filtered = Vector3.Lerp(
                previousFiltered,
                value,
                positionAlpha);

            filteredVelocity =
                (filtered - previousFiltered) / deltaTime;

            previousRaw = value;
            previousFiltered = filtered;
            previousFilteredDerivative = filteredDerivative;

            return filtered;
        }

        private static float CalculateAlpha(
            float cutoff,
            float deltaTime)
        {
            float tau =
                1f / (2f * Mathf.PI * Mathf.Max(cutoff, 0.001f));

            return 1f / (1f + tau / deltaTime);
        }

        public void Reset()
        {
            initialized = false;

            previousRaw = Vector3.zero;
            previousFiltered = Vector3.zero;
            previousFilteredDerivative = Vector3.zero;
        }
    }

}
