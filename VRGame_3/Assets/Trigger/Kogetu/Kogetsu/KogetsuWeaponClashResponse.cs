using System.Collections.Generic;
using UnityEngine;

/// <summary>
/// 弧月同士が接触した際の押し返しを管理する。
///
/// 保持中:
/// KogetsuCollisionGrabTransformer に渡す
/// 一時的な位置オフセットを生成する。
///
/// 落下中:
/// Rigidbody に Impulse を与える。
///
/// 通常の環境衝突判定や攻撃判定とは独立している。
/// </summary>
[DisallowMultipleComponent]
[RequireComponent(typeof(Rigidbody))]
[RequireComponent(typeof(KogetsuWeapon))]
public sealed class KogetsuWeaponClashResponse : MonoBehaviour
{
    [Header("Clash Settings")]

    [SerializeField]
    private bool enableClashResponse = true;

    [Tooltip("これ以下の接近速度では押し返しを発生させない")]
    [SerializeField, Min(0f)]
    private float minimumApproachSpeed = 0.35f;

    [Tooltip("接近速度に対する反応速度の倍率")]
    [SerializeField, Range(0f, 1f)]
    private float responseStrength = 0.28f;

    [Tooltip("一度の接触で発生する最大反応速度")]
    [SerializeField, Min(0f)]
    private float maximumReactionSpeed = 1.2f;

    [Tooltip("再接触と判断するまでの猶予時間")]
    [SerializeField, Min(0.01f)]
    private float contactRearmDelay = 0.12f;


    [Header("Held Weapon Response")]

    [Tooltip("反動を元に戻すバネ係数")]
    [SerializeField, Min(0f)]
    private float returnSpring = 90f;

    [Tooltip("反動の減衰係数")]
    [SerializeField, Min(0f)]
    private float returnDamping = 18f;

    [Tooltip("保持中の剣に許容する最大位置オフセット")]
    [SerializeField, Min(0f)]
    private float maximumPoseOffset = 0.06f;

    [Tooltip("保持中の剣に蓄積できる最大反応速度")]
    [SerializeField, Min(0f)]
    private float maximumStoredReactionSpeed = 2f;


    [Header("Dropped Weapon Response")]

    [SerializeField]
    private bool applyImpulseToDroppedWeapon = true;


    private KogetsuWeapon weapon;
    private Rigidbody weaponBody;

    // 保持中の剣に適用する一時的な位置補正。
    private Vector3 poseOffset;

    // 反動速度。
    private Vector3 poseOffsetVelocity;

    // 相手の速度を計算するための履歴。
    private Vector3 estimatedLinearVelocity;
    private Vector3 estimatedAngularVelocity;

    // 同一フレームで複数回減衰処理しないための管理。
    private int lastOffsetUpdateFrame = -1;

    // 相手の武器InstanceIDごとの最終接触時刻。
    private readonly Dictionary<int, float> contactTimes =
        new Dictionary<int, float>(4);


    public bool IsEnabled => enableClashResponse;

    private void Awake()
    {
        CacheReferences();
    }

    private void CacheReferences()
    {
        if (weapon == null)
            weapon = GetComponent<KogetsuWeapon>();

        if (weaponBody == null)
            weaponBody = GetComponent<Rigidbody>();
    }

    /// <summary>
    /// Transformerから現在の移動速度を受け取る。
    /// 保持中の剣は物理速度だけでは正確に取得できないため、
    /// XRの目標Poseから速度を推定する。
    /// </summary>
    public void SetMotionEstimate(
        Vector3 linearVelocity,
        Vector3 angularVelocity)
    {
        estimatedLinearVelocity = linearVelocity;
        estimatedAngularVelocity = angularVelocity;
    }

    /// <summary>
    /// 指定位置における剣の速度を取得する。
    /// </summary>
    public Vector3 GetPointVelocity(Vector3 worldPoint)
    {
        CacheReferences();

        if (weaponBody != null &&
            !weaponBody.isKinematic &&
            (weapon == null || !weapon.IsHeld))
        {
            return weaponBody.GetPointVelocity(worldPoint);
        }

        Vector3 rotationalVelocity =
            Vector3.Cross(
                estimatedAngularVelocity,
                worldPoint - transform.position
            );

        return estimatedLinearVelocity + rotationalVelocity;
    }

    /// <summary>
    /// 保持中の剣に適用する位置オフセットを取得する。
    ///
    /// Dynamicでのみ減衰を進める。
    /// OnBeforeRenderから複数回呼ばれても二重更新しない。
    /// </summary>
    public Vector3 GetPoseOffset(bool advance)
    {
        if (!advance ||
            lastOffsetUpdateFrame == Time.frameCount)
        {
            return poseOffset;
        }

        lastOffsetUpdateFrame = Time.frameCount;

        float deltaTime = Mathf.Clamp(
            Time.deltaTime,
            0f,
            0.05f
        );

        if (deltaTime <= 0f)
            return poseOffset;

        // フレーム落ち時も安定して減衰させるため細分化する。
        int steps = Mathf.Max(
            1,
            Mathf.CeilToInt(deltaTime / 0.01f)
        );

        float stepDeltaTime = deltaTime / steps;

        for (int i = 0; i < steps; i++)
        {
            Vector3 acceleration =
                -poseOffset * returnSpring
                - poseOffsetVelocity * returnDamping;

            poseOffsetVelocity +=
                acceleration * stepDeltaTime;

            poseOffset +=
                poseOffsetVelocity * stepDeltaTime;

            ClampPoseOffset();
        }

        if (poseOffset.sqrMagnitude < 0.000001f &&
            poseOffsetVelocity.sqrMagnitude < 0.0001f)
        {
            poseOffset = Vector3.zero;
            poseOffsetVelocity = Vector3.zero;
        }

        return poseOffset;
    }

    /// <summary>
    /// 相手の弧月との接触を登録する。
    /// </summary>
    public bool TryRegisterClash(
        KogetsuWeapon otherWeapon,
        Vector3 contactPoint,
        Vector3 contactNormal,
        Vector3 ownPointVelocity)
    {
        CacheReferences();

        if (!enableClashResponse ||
            weapon == null ||
            !weapon.IsHeld ||
            otherWeapon == null ||
            otherWeapon == weapon ||
            !otherWeapon.isActiveAndEnabled)
        {
            return false;
        }

        KogetsuWeaponClashResponse otherResponse =
            otherWeapon.GetComponent<KogetsuWeaponClashResponse>();

        if (otherResponse == null ||
            !otherResponse.isActiveAndEnabled ||
            !otherResponse.enableClashResponse)
        {
            return false;
        }

        otherResponse.CacheReferences();

        if (contactNormal.sqrMagnitude < 0.0001f)
            return false;

        contactNormal.Normalize();

        float currentTime = Time.unscaledTime;

        int otherId = otherWeapon.GetInstanceID();
        int ownId = weapon.GetInstanceID();

        // 双方に同じ接触履歴を登録する。
        // これにより両方のTransformerから検出されても
        // 押し返しが二重に発生しない。
        bool ownContactEnter =
            MarkContact(otherId, currentTime);

        bool otherContactEnter =
            otherResponse.MarkContact(ownId, currentTime);

        if (!ownContactEnter && !otherContactEnter)
            return false;

        Vector3 otherPointVelocity =
            otherResponse.GetPointVelocity(contactPoint);

        Vector3 relativeVelocity =
            ownPointVelocity - otherPointVelocity;

        // contactNormalは相手から自分へ向かう方向。
        float approachSpeed =
            -Vector3.Dot(relativeVelocity, contactNormal);

        if (approachSpeed < minimumApproachSpeed)
            return false;

        float reactionSpeed = Mathf.Min(
            approachSpeed * responseStrength,
            maximumReactionSpeed
        );

        if (reactionSpeed <= 0f)
            return false;

        // 自分の剣を相手から遠ざける。
        ApplyReaction(
            contactNormal,
            reactionSpeed,
            contactPoint
        );

        // 相手の剣にも反対方向の反応を与える。
        otherResponse.ApplyReaction(
            -contactNormal,
            reactionSpeed,
            contactPoint
        );

        return true;
    }

    /// <summary>
    /// 接触の開始・継続を判定する。
    ///
    /// 接触が続いている間は反応を再発生させない。
    /// 一定時間接触が検出されなければ次回を新しい接触とする。
    /// </summary>
    private bool MarkContact(
        int otherWeaponId,
        float currentTime)
    {
        bool isNewContact =
            !contactTimes.TryGetValue(
                otherWeaponId,
                out float previousTime
            )
            ||
            currentTime - previousTime >= contactRearmDelay;

        contactTimes[otherWeaponId] = currentTime;

        // 古い接触履歴を整理する。
        if (contactTimes.Count > 32)
        {
            List<int> removeIds = new List<int>();

            foreach (var pair in contactTimes)
            {
                if (currentTime - pair.Value >= contactRearmDelay)
                    removeIds.Add(pair.Key);
            }

            for (int i = 0; i < removeIds.Count; i++)
                contactTimes.Remove(removeIds[i]);
        }

        return isNewContact;
    }

    /// <summary>
    /// 旋空を弧月で受け止めた際の反動。
    /// </summary>
    public void ApplySenkuBlockReaction(
        Vector3 incomingDirection,
        Vector3 contactPoint,
        float reactionSpeed)
    {
        CacheReferences();

        if (!enableClashResponse ||
            weapon == null ||
            !weapon.IsHeld ||
            incomingDirection.sqrMagnitude < 0.0001f)
        {
            return;
        }

        // 斬撃の進行方向と逆向きに反動を与える。
        ApplyReaction(
            -incomingDirection.normalized,
            Mathf.Min(
                reactionSpeed,
                maximumReactionSpeed),
            contactPoint);
    }

    /// <summary>
    /// 剣への反応を適用する。
    /// </summary>
    private void ApplyReaction(
        Vector3 direction,
        float reactionSpeed,
        Vector3 contactPoint)
    {
        if (weapon != null && weapon.IsHeld)
        {
            // 接触反応が発生したフレームは減衰を進めない。
            // 相手側だけ先に反動が反映されることを防ぐ。
            lastOffsetUpdateFrame = Time.frameCount;

            poseOffsetVelocity +=
                direction.normalized * reactionSpeed;

            poseOffsetVelocity =
                Vector3.ClampMagnitude(
                    poseOffsetVelocity,
                    maximumStoredReactionSpeed
                );
        }
        else
        {
            // 落下中の剣は通常の物理挙動を使用する。
            if (!applyImpulseToDroppedWeapon ||
                weaponBody == null ||
                weaponBody.isKinematic)
            {
                return;
            }

            Vector3 impulse =
                direction.normalized *
                (weaponBody.mass * reactionSpeed);

            weaponBody.AddForceAtPosition(
                impulse,
                contactPoint,
                ForceMode.Impulse
            );
        }
    }

    private void ClampPoseOffset()
    {
        if (maximumPoseOffset <= 0f)
        {
            poseOffset = Vector3.zero;
            poseOffsetVelocity = Vector3.zero;
            return;
        }

        if (poseOffset.sqrMagnitude <=
            maximumPoseOffset * maximumPoseOffset)
        {
            return;
        }

        poseOffset =
            Vector3.ClampMagnitude(
                poseOffset,
                maximumPoseOffset
            );

        // 上限に到達した方向への速度だけを取り除く。
        Vector3 outwardDirection = poseOffset.normalized;

        float outwardSpeed =
            Vector3.Dot(
                poseOffsetVelocity,
                outwardDirection
            );

        if (outwardSpeed > 0f)
        {
            poseOffsetVelocity -=
                outwardDirection * outwardSpeed;
        }
    }

    /// <summary>
    /// 抜刀・納刀・保持変更時などの状態初期化。
    /// </summary>
    public void ResetReactionState()
    {
        poseOffset = Vector3.zero;
        poseOffsetVelocity = Vector3.zero;

        estimatedLinearVelocity = Vector3.zero;
        estimatedAngularVelocity = Vector3.zero;

        contactTimes.Clear();

        lastOffsetUpdateFrame = Time.frameCount;
    }

    private void OnDisable()
    {
        ResetReactionState();
    }

    private void OnValidate()
    {
        minimumApproachSpeed =
            Mathf.Max(0f, minimumApproachSpeed);

        responseStrength =
            Mathf.Clamp01(responseStrength);

        maximumReactionSpeed =
            Mathf.Max(0f, maximumReactionSpeed);

        contactRearmDelay =
            Mathf.Max(0.01f, contactRearmDelay);

        returnSpring =
            Mathf.Max(0f, returnSpring);

        returnDamping =
            Mathf.Max(0f, returnDamping);

        maximumPoseOffset =
            Mathf.Max(0f, maximumPoseOffset);

        maximumStoredReactionSpeed =
            Mathf.Max(0f, maximumStoredReactionSpeed);
    }
}