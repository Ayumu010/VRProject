/// <summary>
/// Existing digital trigger inputs. Keep the original values stable so existing
/// TriggerBehaviour implementations continue to receive the same controls.
/// </summary>
public enum TriggerControl
{
    Trigger,
    Grip,
    Primary,
    Secondary,
    ThumbstickPress
}

/// <summary>Continuous 0-1 controller values.</summary>
public enum TriggerValueControl
{
    Trigger,
    Grip
}

/// <summary>Capacitive touch states. These are separate from digital button presses.</summary>
public enum TriggerTouchControl
{
    Trigger,
    Primary,
    Secondary
}
