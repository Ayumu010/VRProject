
using UnityEngine;

[CreateAssetMenu(
    fileName = "GrasshopperBehaviour",
    menuName = "Game/Triggers/Behaviours/Grasshopper"
)]
public sealed class GrasshopperTriggerBehaviour : TriggerBehaviour
{
    // トリガーシステムに登録されたとき
    protected override void OnRegistered()
    {
        Debug.Log(
            $"Grasshopper Registered : {Side} / Slot {SlotIndex + 1}"
        );
    }

    // 選択されたとき
    protected override void OnSelected()
    {
        Debug.Log(
            $"Grasshopper Selected : {Side}"
        );
    }

    // 選択解除されたとき
    protected override void OnDeselected()
    {
        Debug.Log(
            $"Grasshopper Deselected : {Side}"
        );
    }
}
