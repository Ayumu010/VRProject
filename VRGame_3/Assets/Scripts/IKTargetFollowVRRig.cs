
using UnityEngine;

[System.Serializable]
public class VRMap
{
    public Transform vrTarget;
    public Transform ikTarget;
    public Vector3 trackingPositionOffset;
    public Vector3 trackingRotationOffset;

    public void Map()
    {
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

    private void LateUpdate()
    {
        // 1. VRトラッキングをIKターゲットに反映
        head.Map();
        leftHand.Map();
        rightHand.Map();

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
            head.vrTarget != null &&
            eyeAnchor.IsChildOf(transform))
        {
            Vector3 positionCorrection =
                head.vrTarget.position - eyeAnchor.position;

            transform.position += positionCorrection;
        }

        // 5. 弧月保持中は、保持中の手だけGripAttachに追従させる。
        ApplyHeldKogetsuHandPose();
    }

    /// <summary>
    /// 弧月を保持している場合、アバターの手のIKターゲットを
    /// 衝突制限後のGripAttach位置に合わせる。
    /// </summary>
    private void ApplyHeldKogetsuHandPose()
    {
        // ManagerはAnimatorと同じGameObjectに追加される。
        // Awake時に存在しない場合もあるため、取得できるまで再検索する。
        if (kogetsuWeaponManager == null)
        {
            kogetsuWeaponManager =
                GetComponent<KogetsuWeaponManager>();
        }

        if (kogetsuWeaponManager == null)
            return;

        KogetsuWeapon weapon =
            kogetsuWeaponManager.CurrentWeapon;

        if (weapon == null ||
            !weapon.IsHeld ||
            !weapon.CurrentHolderSide.HasValue)
        {
            return;
        }

        Transform grip =
            weapon.GripAttachTransform;

        if (grip == null)
            return;

        VRMap handMap =
            weapon.CurrentHolderSide.Value == TriggerSide.Main
                ? rightHand
                : leftHand;

        if (handMap == null ||
            handMap.ikTarget == null)
        {
            return;
        }

        // 既存のVRMapと同じ位置・回転オフセットを維持する。
        // GripAttachをControllerの代わりの基準Transformとして扱う。
        handMap.ikTarget.SetPositionAndRotation(
            grip.TransformPoint(handMap.trackingPositionOffset),
            grip.rotation *
            Quaternion.Euler(handMap.trackingRotationOffset)
        );
    }
}
