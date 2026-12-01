using UnityEngine;
using UnityEngine.XR.Interaction.Toolkit;
using UnityEngine.XR.Interaction.Toolkit.Interactables;
using UnityEngine.XR.Interaction.Toolkit.Interactors;

/// <summary>
/// 弧月専用のXRGrabInteractable。
/// 手で持つときと、鞘に収納するときでAttach位置を切り替える。
/// </summary>
public sealed class KogetsuGrabInteractable : XRGrabInteractable
{
    [Header("Scabbard Attachment")]
    [SerializeField]
    private Transform scabbardAttachTransform;

    public Transform ScabbardAttachTransform =>
        scabbardAttachTransform;

    /// <summary>
    /// 手で持つ場合は通常のGripAttach、
    /// 鞘のSocketから選択された場合はScabbardAttachを使用する。
    /// </summary>
    public override Transform GetAttachTransform(IXRInteractor interactor)
    {
        if (interactor is XRSocketInteractor &&
            scabbardAttachTransform != null)
        {
            return scabbardAttachTransform;
        }

        return base.GetAttachTransform(interactor);
    }
}