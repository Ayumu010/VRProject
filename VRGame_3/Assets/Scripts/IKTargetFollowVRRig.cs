
using UnityEngine;
using UnityEngine.Animations.Rigging;

[System.Serializable]
public class VRMap
{
    public Transform vrTarget;
    public Transform ikTarget;
    public Vector3 trackingPositionOffset;
    public Vector3 trackingRotationOffset;

    public void Map()
    {
        if (vrTarget == null || ikTarget == null)
            return;

        ikTarget.position =
            vrTarget.TransformPoint(trackingPositionOffset);

        ikTarget.rotation =
            vrTarget.rotation *
            Quaternion.Euler(trackingRotationOffset);
    }
}

public class IKTargetFollowVRRig : MonoBehaviour
{
    [Header("Tracking")]
    [Range(0, 1)]
    public float turnSmoothness = 0.1f;

    public VRMap head;
    public VRMap leftHand;
    public VRMap rightHand;

    public Vector3 headBodyPositionOffset;

    [Header("Head Alignment")]
    [Tooltip("モデルの左右の目の中間に配置したEyeAnchor")]
    public Transform eyeAnchor;

    // 弧月の管理コンポーネント
    // KogetsuTriggerBehaviourによって実行時に追加される。
    private KogetsuWeaponManager kogetsuWeaponManager;

    [Header("Kogetsu Arm Reach")]
    [SerializeField]
    private bool enableKogetsuArmReachLimit = true;

    [SerializeField, Range(0.5f, 1f)]
    private float maximumReachRatio = 0.98f;

    [SerializeField, Min(0f)]
    private float reachMargin = 0.005f;

    private TwoBoneIKConstraint[] armIKConstraints;

    private void LateUpdate()
    {
        // 1. VRトラッキングをIKターゲットに反映
        head?.Map();
        leftHand?.Map();
        rightHand?.Map();

        if (head == null ||
            head.ikTarget == null ||
            head.vrTarget == null)
        {
            return;
        }

        // 2. PlayerModelの位置を更新
        transform.position =
            head.ikTarget.position + headBodyPositionOffset;

        // 3. PlayerModelの水平回転を更新
        float yaw = head.vrTarget.eulerAngles.y;

        transform.rotation = Quaternion.Lerp(
            transform.rotation,
            Quaternion.Euler(
                transform.eulerAngles.x,
                yaw,
                transform.eulerAngles.z
            ),
            turnSmoothness
        );

        // 4. モデルの目の位置をMain Cameraに合わせる
        if (eyeAnchor != null &&
            eyeAnchor.IsChildOf(transform))
        {
            Vector3 positionCorrection =
                head.vrTarget.position - eyeAnchor.position;

            transform.position += positionCorrection;
        }

        // 5. 左右それぞれの弧月保持状態を反映する。
        ApplyHeldKogetsuHandPoses();
    }

    /// <summary>
    /// 左右それぞれの手について、保持中の弧月のGripAttachに
    /// 対応するIKターゲットを追従させる。
    /// </summary>
    private void ApplyHeldKogetsuHandPoses()
    {
        if (kogetsuWeaponManager == null)
        {
            kogetsuWeaponManager =
                GetComponent<KogetsuWeaponManager>();
        }

        if (kogetsuWeaponManager == null)
            return;

        ApplyHeldKogetsuHandPose(
            TriggerSide.Main,
            rightHand);

        ApplyHeldKogetsuHandPose(
            TriggerSide.Sub,
            leftHand);
    }


    /// <summary>
    /// 弧月の移動先が腕の最大到達距離を超えないように補正する。
    /// KogetsuCollisionGrabTransformer.Processから呼び出される。
    /// </summary>
    public bool ConstrainKogetsuWeaponReach(
        KogetsuWeapon weapon,
        ref Pose weaponPose)
    {
        if (!enableKogetsuArmReachLimit ||
            weapon == null ||
            !weapon.IsHeld ||
            !weapon.CurrentHolderSide.HasValue)
        {
            return false;
        }

        if (kogetsuWeaponManager == null)
            kogetsuWeaponManager = GetComponent<KogetsuWeaponManager>();

        if (kogetsuWeaponManager == null)
            return false;

        TriggerSide holderSide = weapon.CurrentHolderSide.Value;

        // 実際にその手で保持している弧月か確認する。
        if (kogetsuWeaponManager.GetHeldWeapon(holderSide) != weapon)
            return false;

        VRMap handMap =
            holderSide == TriggerSide.Main ? rightHand : leftHand;

        if (handMap == null || handMap.ikTarget == null)
            return false;

        Transform grip = weapon.GripAttachTransform;

        if (grip == null)
            return false;

        TwoBoneIKConstraint constraint =
            FindArmConstraint(handMap.ikTarget);

        if (constraint == null)
            return false;

        var data = constraint.data;

        if (data.root == null ||
            data.mid == null ||
            data.tip == null)
        {
            return false;
        }

        // 上腕と前腕の実際の長さを取得する。
        float upperArmLength =
            Vector3.Distance(data.root.position, data.mid.position);

        float forearmLength =
            Vector3.Distance(data.mid.position, data.tip.position);

        float totalArmLength =
            upperArmLength + forearmLength;

        if (totalArmLength <= 0.001f)
            return false;

        float allowedDistance =
            totalArmLength * Mathf.Clamp(maximumReachRatio, 0.5f, 1f)
            - Mathf.Max(0f, reachMargin);

        allowedDistance = Mathf.Max(0.01f, allowedDistance);

        // GripAttachから手のIKターゲットまでのローカル位置を取得する。
        // ApplyHeldKogetsuHandPoseと同じオフセットを使用する。
        Vector3 currentHandTarget =
            grip.TransformPoint(handMap.trackingPositionOffset);

        Vector3 weaponLocalTarget =
            weapon.transform.InverseTransformPoint(currentHandTarget);

        // 今回の移動先Poseにおける手のIKターゲット位置を予測する。
        Vector3 predictedHandTarget =
            weaponPose.position +
            weaponPose.rotation *
            Vector3.Scale(
                weaponLocalTarget,
                weapon.transform.lossyScale);

        // 肩からIKターゲットまでの距離を検査する。
        Vector3 shoulderPosition = data.root.position;

        Vector3 shoulderToHand =
            predictedHandTarget - shoulderPosition;

        float targetDistance = shoulderToHand.magnitude;

        if (targetDistance <= allowedDistance)
            return false;

        if (targetDistance <= 0.0001f)
            return false;

        // 腕の最大到達距離上に手を収める。
        Vector3 clampedHandTarget =
            shoulderPosition +
            shoulderToHand / targetDistance * allowedDistance;

        // 武器全体を同じ量だけ移動させる。
        // 回転は変更しない。
        weaponPose.position +=
            clampedHandTarget - predictedHandTarget;

        return true;
    }

    /// <summary>
    /// IKターゲットに対応するTwo Bone IK Constraintを取得する。
    /// </summary>
    private TwoBoneIKConstraint FindArmConstraint(Transform target)
    {
        if (target == null)
            return null;

        if (armIKConstraints == null ||
            armIKConstraints.Length == 0)
        {
            armIKConstraints =
                GetComponentsInChildren<TwoBoneIKConstraint>(true);
        }

        foreach (TwoBoneIKConstraint constraint in armIKConstraints)
        {
            if (constraint == null ||
                !constraint.isActiveAndEnabled)
            {
                continue;
            }

            if (constraint.data.target == target)
                return constraint;
        }

        return null;
    }


    private void ApplyHeldKogetsuHandPose(
        TriggerSide holderSide,
        VRMap handMap)
    {
        if (handMap == null ||
            handMap.ikTarget == null)
        {
            return;
        }

        KogetsuWeapon weapon =
            kogetsuWeaponManager.GetHeldWeapon(holderSide);

        if (weapon == null ||
            !weapon.IsHeld)
        {
            return;
        }

        Transform grip =
            weapon.GripAttachTransform;

        if (grip == null)
            return;

        // 既存のVRMapと同じ位置・回転オフセットを維持する。
        // GripAttachをControllerの代わりの基準Transformとして扱う。
        handMap.ikTarget.SetPositionAndRotation(
            grip.TransformPoint(handMap.trackingPositionOffset),
            grip.rotation *
            Quaternion.Euler(handMap.trackingRotationOffset)
        );
    }
}
