
using UnityEngine;

[CreateAssetMenu(
    fileName = "GrasshopperBehaviour",
    menuName = "Game/Triggers/Behaviours/Grasshopper"
)]
public sealed class GrasshopperTriggerBehaviour : TriggerBehaviour
{
    protected override void OnRegistered()
    {
        Debug.Log(
            $"Grasshopper Registered : {Side} / Slot {SlotIndex + 1}"
        );
    }

    protected override void OnSelected()
    {
        Debug.Log(
            $"Grasshopper Selected : {Side}"
        );

        SetGrasshopperActive(true);
    }

    protected override void OnDeselected()
    {
        Debug.Log(
            $"Grasshopper Deselected : {Side}"
        );

        // 選択解除時はプレビューだけをキャンセルする。
        CancelPanelPreview();

        SetGrasshopperActive(false);
    }

    protected override void OnUnregistered()
    {
        CancelPanelPreview();
        SetGrasshopperActive(false);
    }

    /// <summary>
    /// Trigger入力。
    /// 押下でプレビュー、解放で設置確定。
    /// </summary>
    protected override void OnInput(
        TriggerControl control,
        bool pressed)
    {
        if (control != TriggerControl.Trigger)
            return;

        GrasshopperPanelSystem panelSystem =
            GetPanelSystem();

        if (panelSystem == null)
        {
            if (pressed)
            {
                Debug.LogError(
                    "GrasshopperTriggerBehaviour: " +
                    "GrasshopperPanelSystem is missing.",
                    this
                );
            }

            return;
        }

        if (pressed)
        {
            panelSystem.BeginPreview(
                Side,
                HandAttachPoint
            );
        }
        else
        {
            // 強制解放の場合は設置せずキャンセルする。
            if (IsForceReleasingInput)
            {
                panelSystem.CancelPreview(Side);
                return;
            }

            panelSystem.CommitPreview(
                Side,
                HandAttachPoint
            );
        }
    }

    private void SetGrasshopperActive(bool active)
    {
        if (Manager == null)
            return;

        GrasshopperJumpController controller =
            Manager.GetComponent<GrasshopperJumpController>();

        if (controller == null)
        {
            if (active)
            {
                Debug.LogError(
                    "GrasshopperJumpController is missing. " +
                    "Add it to the TriggerSystem GameObject.",
                    this
                );
            }

            return;
        }

        controller.SetGrasshopperSelected(
            Side,
            active
        );
    }

    private GrasshopperPanelSystem GetPanelSystem()
    {
        if (Manager == null)
            return null;

        return Manager.GetComponent<GrasshopperPanelSystem>();
    }

    private void CancelPanelPreview()
    {
        GrasshopperPanelSystem panelSystem =
            GetPanelSystem();

        if (panelSystem != null)
        {
            panelSystem.CancelPreview(Side);
        }
    }
}
