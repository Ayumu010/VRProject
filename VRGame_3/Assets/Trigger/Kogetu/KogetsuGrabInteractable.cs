
using UnityEngine;
using UnityEngine.XR.Interaction.Toolkit;
using UnityEngine.XR.Interaction.Toolkit.Interactables;
using UnityEngine.XR.Interaction.Toolkit.Interactors;

/// <summary>
/// 弧月専用のXRGrabInteractable。
///
/// ・手で持つ場合はGripAttachを使用
/// ・鞘のSocketではScabbardAttachを使用
/// ・手の損傷で保持禁止の場合は選択を拒否
/// </summary>
public sealed class KogetsuGrabInteractable : XRGrabInteractable
{
    [Header("Scabbard Attachment")]
    [SerializeField]
    private Transform scabbardAttachTransform;

    private KogetsuWeapon cachedWeapon;

    public Transform ScabbardAttachTransform =>
        scabbardAttachTransform;

    private KogetsuWeapon Weapon
    {
        get
        {
            if (cachedWeapon == null)
                cachedWeapon = GetComponent<KogetsuWeapon>();

            return cachedWeapon;
        }
    }

    /// <summary>
    /// 損傷した手による弧月の取得を禁止する。
    /// 鞘のSocketによる選択には保持制限を適用しない。
    /// </summary>
    public override bool IsSelectableBy(
        IXRSelectInteractor interactor)
    {
        if (!base.IsSelectableBy(interactor))
            return false;

        if (interactor == null ||
            interactor is XRSocketInteractor)
        {
            return true;
        }

        XRBaseInteractor baseInteractor =
            interactor as XRBaseInteractor;

        // 左右の手を判別できないInteractorは従来どおり扱う。
        if (baseInteractor == null)
            return true;

        TriggerSide holderSide;

        switch (baseInteractor.handedness)
        {
            case InteractorHandedness.Left:
                holderSide = TriggerSide.Sub;
                break;

            case InteractorHandedness.Right:
                holderSide = TriggerSide.Main;
                break;

            default:
                return true;
        }

        KogetsuWeapon weapon = Weapon;

        return weapon == null ||
               weapon.CanBeHeldBy(holderSide);
    }

    /// <summary>
    /// 手で持つ場合は通常のGripAttach、
    /// 鞘のSocketから選択された場合はScabbardAttachを使用する。
    /// </summary>
    public override Transform GetAttachTransform(
        IXRInteractor interactor)
    {
        if (interactor is XRSocketInteractor &&
            scabbardAttachTransform != null)
        {
            return scabbardAttachTransform;
        }

        return base.GetAttachTransform(interactor);
    }
}
