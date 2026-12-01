
using UnityEngine;
using UnityEngine.Events;
using UnityEngine.InputSystem;
using UnityEngine.InputSystem.Controls;

[System.Serializable]
public class SlotConfirmedEvent : UnityEvent<int>
{
}

public class CombatMenuController : MonoBehaviour
{
    [Header("Input")]
    [SerializeField]
    private InputActionAsset inputActions;

    [SerializeField]
    private string actionMapName = "CombatMenu";

    [Tooltip("Right hand: MenuHoldRight / Left hand: MenuHoldLeft")]
    [SerializeField]
    private string menuActionName;

    [Header("Tracking")]
    [SerializeField]
    private Transform handTransform;

    [SerializeField]
    private Transform headTransform;

    [Header("Menu")]
    [SerializeField]
    private Transform menuAnchor;

    [SerializeField]
    private GameObject menuCanvasRoot;

    [SerializeField]
    private float forwardOffset = 0.25f;

    [SerializeField]
    private float verticalOffset = 0.04f;

    [Header("Components")]
    [SerializeField]
    private CombatHandPositionSelector selector;

    [SerializeField]
    private CombatMenuUI menuUI;

    [Header("Events")]
    [SerializeField]
    private SlotConfirmedEvent onSlotConfirmed =
        new SlotConfirmedEvent();

    private InputActionMap actionMap;
    private InputAction menuHoldAction;

    private bool enabledActionByThisComponent;
    private bool wasMenuPressed;
    private bool isOpen;
    private bool warnedNoControls;

    // =====================================================
    // Initialization
    // =====================================================

    private void Awake()
    {
        if (menuCanvasRoot != null)
            menuCanvasRoot.SetActive(false);
    }


    private void OnEnable()
    {
        ResolveInputAction();

        if (menuHoldAction == null)
            return;

        if (!menuHoldAction.enabled)
        {
            menuHoldAction.Enable();
            enabledActionByThisComponent = true;
        }

        wasMenuPressed = false;
    }

    private void OnDisable()
    {
        if (menuHoldAction != null &&
            enabledActionByThisComponent &&
            menuHoldAction.enabled)
        {
            menuHoldAction.Disable();
        }

        enabledActionByThisComponent = false;
        wasMenuPressed = false;

        CancelMenu();
    }

    private void ResolveInputAction()
    {
        actionMap = null;
        menuHoldAction = null;

        if (inputActions == null)
        {
            Debug.LogError(
                "CombatMenuController: InputActionAsset is not assigned.",
                this);

            return;
        }

        actionMap = inputActions.FindActionMap(
            actionMapName,
            false);

        if (actionMap == null)
        {
            Debug.LogError(
                $"CombatMenuController: Action Map '{actionMapName}' was not found.",
                this);

            return;
        }

        if (string.IsNullOrWhiteSpace(menuActionName))
        {
            Debug.LogError(
                "CombatMenuController: Menu Action Name is empty.",
                this);

            return;
        }

        menuHoldAction = actionMap.FindAction(
            menuActionName,
            false);

        if (menuHoldAction == null)
        {
            Debug.LogError(
                $"CombatMenuController: Action '{actionMapName}/{menuActionName}' was not found.",
                this);
        }
    }

    // =====================================================
    // Input
    // =====================================================

    private void Update()
    {
        if (menuHoldAction == null || !menuHoldAction.enabled)
        {
            if (isOpen)
                CancelMenu();

            wasMenuPressed = false;
            return;
        }

        if (menuHoldAction.controls.Count == 0)
        {
            if (!warnedNoControls)
            {
                Debug.LogError(
                    $"CombatMenuController: No controls resolved for '{menuActionName}'.",
                    this);

                warnedNoControls = true;
            }

            wasMenuPressed = false;
            return;
        }

        warnedNoControls = false;

        bool isPressed = ReadButton(menuHoldAction);

        // Button down: open menu.
        if (isPressed && !wasMenuPressed)
        {
            OpenMenu();
        }
        // Button up: confirm selection and close menu.
        else if (!isPressed && wasMenuPressed)
        {
            ConfirmAndClose();
        }

        wasMenuPressed = isPressed;
    }

    private static bool ReadButton(InputAction action)
    {
        if (action == null || !action.enabled)
            return false;

        var controls = action.controls;

        for (int i = 0; i < controls.Count; i++)
        {
            ButtonControl button = controls[i] as ButtonControl;

            if (button != null && button.isPressed)
                return true;
        }

        return false;
    }

    // =====================================================
    // Selection Update
    // =====================================================

    private void LateUpdate()
    {
        if (!isOpen)
            return;

        if (handTransform == null ||
            selector == null ||
            menuUI == null)
        {
            CancelMenu();
            return;
        }

        int selected =
            selector.UpdateSelection(handTransform.position);

        menuUI.SetSelected(selected);
    }

    // =====================================================
    // Open
    // =====================================================

    private void OpenMenu()
    {
        if (isOpen)
            return;

        if (handTransform == null ||
            headTransform == null ||
            menuAnchor == null ||
            menuCanvasRoot == null ||
            selector == null ||
            menuUI == null)
        {
            Debug.LogError(
                "Combat Menu references are incomplete.",
                this);

            return;
        }

        Vector3 forward =
            Vector3.ProjectOnPlane(
                headTransform.forward,
                Vector3.up);

        if (forward.sqrMagnitude < 0.0001f)
            forward = Vector3.forward;

        forward.Normalize();

        Vector3 displayPosition =
            handTransform.position +
            forward * forwardOffset +
            Vector3.up * verticalOffset;

        Quaternion displayRotation =
            Quaternion.LookRotation(
                forward,
                Vector3.up);

        menuAnchor.SetPositionAndRotation(
            displayPosition,
            displayRotation);

        selector.Begin(
            handTransform.position,
            headTransform.right);

        menuCanvasRoot.SetActive(true);
        menuUI.SetSelected(-1);

        isOpen = true;
    }

    // =====================================================
    // Confirm
    // =====================================================

    private void ConfirmAndClose()
    {
        if (!isOpen)
            return;

        int selectedSlot = selector.SelectedSlot;

        isOpen = false;

        menuCanvasRoot.SetActive(false);

        if (selectedSlot >= 0)
        {
            Debug.Log(
                $"Combat Menu Selected: Slot {selectedSlot + 1}");

            onSlotConfirmed?.Invoke(selectedSlot);
        }
        else
        {
            Debug.Log("Combat Menu: No slot selected.");
        }
    }

    // =====================================================
    // Cancel
    // =====================================================

    private void CancelMenu()
    {
        isOpen = false;

        if (menuCanvasRoot != null)
            menuCanvasRoot.SetActive(false);
    }
}
