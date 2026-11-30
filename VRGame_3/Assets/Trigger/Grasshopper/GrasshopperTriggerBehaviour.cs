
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

        SetGrasshopperActive(false);
    }

    protected override void OnUnregistered()
    {
        // ìoò^âèúéûÇ…Ç‡ïKÇ∏ñ≥å¯âªÇ∑ÇÈÅB
        SetGrasshopperActive(false);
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
}
