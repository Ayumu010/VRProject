using System.Collections.Generic;
using UnityEngine;

public abstract class TriggerBehaviour : ScriptableObject
{
    private TriggerRuntimeContext context;

    private readonly HashSet<TriggerControl> pressedControls =
        new HashSet<TriggerControl>();

    private readonly HashSet<TriggerTouchControl> touchedControls =
        new HashSet<TriggerTouchControl>();

    private readonly Dictionary<TriggerValueControl, float> currentValues =
        new Dictionary<TriggerValueControl, float>();

    private bool isRegistered;
    private bool isSelected;
    private bool isForceReleasingInput;

    [Header("Hand Injury Restriction")]
    [SerializeField]
    private PlayerTriggerUsage inputUsageRequirement =
    PlayerTriggerUsage.BasicTrigger;

    private PlayerHealth playerHealth;

    public bool IsRegistered => isRegistered;
    public bool IsSelected => isSelected;

    /// <summary>True while input states are being cleared by a lifecycle transition.</summary>
    protected bool IsForceReleasingInput => isForceReleasingInput;

    /// <summary>
    /// 非選択状態でも入力を受け取るオプショントリガーかどうか。
    /// </summary>
    protected virtual bool ReceivesInputWhenNotSelected => false;

    protected TriggerSlotManager Manager => context?.Manager;
    protected TriggerDefinition Definition => context?.Definition;
    protected TriggerSide Side => context.Side;
    protected int SlotIndex => context.SlotIndex;
    protected Transform HandAttachPoint => context?.HandAttachPoint;
    protected Transform PlayerRoot => context?.PlayerRoot;
    protected Transform MenuAnchor => context?.MenuAnchor;

    // -----------------------------------------------------------------
    // Lifecycle
    // -----------------------------------------------------------------

    internal void Initialize(TriggerRuntimeContext runtimeContext)
    {
        context = runtimeContext;

        playerHealth = ResolvePlayerHealth();

        pressedControls.Clear();
        touchedControls.Clear();
        currentValues.Clear();

        isForceReleasingInput = false;
        isRegistered = true;
        isSelected = false;

        OnRegistered();
    }

    internal void SetSelected(bool selected)
    {
        if (!isRegistered || isSelected == selected)
            return;

        if (!selected)
        {
            ReleaseAllInputs();
            isSelected = false;
            OnDeselected();
        }
        else
        {
            isSelected = true;
            OnSelected();
        }
    }

    // -----------------------------------------------------------------
    // Existing digital input route (unchanged semantics)
    // -----------------------------------------------------------------

    internal void ReceiveInput(TriggerControl control, bool pressed)
    {
        if (!isRegistered)
            return;

        if (pressed)
        {
            if ((!isSelected && !ReceivesInputWhenNotSelected) ||
                !CanReceiveHandInput())
            {
                return;
            }

            if (!pressedControls.Add(control))
                return;

            OnInput(control, true);
        }
        else
        {
            // 使用制限が発生していても解除入力は必ず通す。
            if (!pressedControls.Remove(control))
                return;

            OnInput(control, false);
        }
    }

    // -----------------------------------------------------------------
    // New capacitive touch route
    // -----------------------------------------------------------------

    internal void ReceiveTouchInput(TriggerTouchControl control, bool touched)
    {
        if (!isRegistered)
            return;

        if (touched)
        {
            if ((!isSelected && !ReceivesInputWhenNotSelected) ||
                !CanReceiveHandInput() ||
                !touchedControls.Add(control))
            {
                return;
            }

            OnTouchInput(control, true);
        }
        else
        {
            if (!touchedControls.Remove(control))
                return;

            OnTouchInput(control, false);
        }
    }

    // -----------------------------------------------------------------
    // New continuous float route
    // -----------------------------------------------------------------

    internal void ReceiveValueInput(TriggerValueControl control, float value)
    {
        if (!isRegistered ||
            (!isSelected &&
             !ReceivesInputWhenNotSelected &&
             !isForceReleasingInput))
        {
            return;
        }

        if (float.IsNaN(value) || float.IsInfinity(value))
            value = 0f;

        value = Mathf.Clamp01(value);

        bool hadPreviousValue =
            currentValues.TryGetValue(control, out float previousValue);

        if (hadPreviousValue && Mathf.Approximately(previousValue, value))
            return;

        // 手の損傷などで使用制限された場合、継続中の入力を0へ戻す。
        if (value > 0.0001f && !CanReceiveHandInput())
        {
            if (currentValues.Remove(control))
                OnValueInput(control, 0f);

            return;
        }

        // 0付近は入力終了として扱う。
        // それまで値を受け取っていた場合に限り、終了通知を送る。
        if (value <= 0.0001f)
        {
            if (currentValues.Remove(control))
                OnValueInput(control, 0f);

            return;
        }

        // ここが現行HEADで欠落している処理。
        // 状態を保存してから派生Behaviourへ値を通知する。
        currentValues[control] = value;
        OnValueInput(control, value);
    }

    // -----------------------------------------------------------------
    // Forced release
    // -----------------------------------------------------------------

    internal void ReleaseAllInputs()
    {
        TriggerControl[] digitalControls = new TriggerControl[pressedControls.Count];
        pressedControls.CopyTo(digitalControls);

        TriggerTouchControl[] touchControls = new TriggerTouchControl[touchedControls.Count];
        touchedControls.CopyTo(touchControls);

        TriggerValueControl[] valueControls = new TriggerValueControl[currentValues.Count];
        currentValues.Keys.CopyTo(valueControls, 0);

        bool previousState = isForceReleasingInput;
        isForceReleasingInput = true;

        try
        {
            foreach (TriggerControl control in digitalControls)
                ReceiveInput(control, false);

            foreach (TriggerTouchControl control in touchControls)
                ReceiveTouchInput(control, false);

            foreach (TriggerValueControl control in valueControls)
                ReceiveValueInput(control, 0f);
        }
        finally
        {
            isForceReleasingInput = previousState;
        }
    }

    // -----------------------------------------------------------------
    // Tick / shutdown
    // -----------------------------------------------------------------

    internal void Tick(float deltaTime)
    {
        if (!isRegistered)
            return;

        // 操作中に手の使用制限へ到達した場合、
        // 押下・タッチ・アナログ入力をすべて解除する。
        if (HasTrackedInput && !CanReceiveHandInput())
        {
            ReleaseAllInputs();
        }

        OnTick(deltaTime);
    }

    internal void Shutdown()
    {
        if (!isRegistered)
            return;

        SetSelected(false);
        ReleaseAllInputs();

        OnUnregistered();

        isRegistered = false;
        context = null;
        playerHealth = null;

        pressedControls.Clear();
        touchedControls.Clear();
        currentValues.Clear();
    }

    // -----------------------------------------------------------------
    // Extension points
    // -----------------------------------------------------------------

    protected virtual void OnRegistered() { }
    protected virtual void OnSelected() { }
    protected virtual void OnDeselected() { }

    protected virtual void OnInput(TriggerControl control, bool pressed) { }
    protected virtual void OnTouchInput(TriggerTouchControl control, bool touched) { }
    protected virtual void OnValueInput(TriggerValueControl control, float value) { }

    protected virtual void OnTick(float deltaTime) { }
    protected virtual void OnUnregistered() { }

    // -----------------------------------------------------------------
    // Common helpers
    // -----------------------------------------------------------------

    protected GameObject SpawnOnHand(GameObject prefab)
    {
        if (prefab == null || HandAttachPoint == null)
        {
            Debug.LogWarning("Prefab or HandAttachPoint is missing.", this);
            return null;
        }

        return Instantiate(prefab, HandAttachPoint, false);
    }

    private PlayerHealth ResolvePlayerHealth()
    {
        if (playerHealth != null)
            return playerHealth;

        if (PlayerRoot == null)
            return null;

        playerHealth =
            PlayerRoot.GetComponentInParent<PlayerHealth>();

        if (playerHealth == null)
        {
            playerHealth =
                PlayerRoot.GetComponentInChildren<PlayerHealth>(true);
        }

        return playerHealth;
    }

    private bool CanReceiveHandInput()
    {
        PlayerHealth health = ResolvePlayerHealth();

        // HP管理システムがない既存環境では従来どおり使用可能。
        return health == null ||
               health.CanUseTrigger(
                   Side,
                   inputUsageRequirement);
    }

    private bool HasTrackedInput =>
        pressedControls.Count > 0 ||
        touchedControls.Count > 0 ||
        currentValues.Count > 0;

    protected void DestroySpawned(GameObject instance)
    {
        if (instance != null)
            Destroy(instance);
    }
}
