using UnityEngine;

/// <summary>
/// マンティスの状態。
/// Phase 1ではOff/Readyまでを実装し、刃の展開以降は後続Phaseで接続する。
/// </summary>
public enum ScorpionMantisState
{
    Off,
    Ready,
    Deploying,
    Active,
    Embedded,
    GrappleHeld,
    Grappling,
    Retracting
}

/// <summary>
/// マンティスのモードと状態遷移を管理する。
/// 武器メッシュ・攻撃判定・グラップリング処理には依存しない。
/// </summary>
[DisallowMultipleComponent]
public sealed class ScorpionMantisController : MonoBehaviour
{
    [SerializeField]
    private bool logStateChanges = true;

    private ScorpionPlayerCoordinator coordinator;
    private ScorpionTriggerBehaviour ownerBehaviour;
    private TriggerSide ownerSide;
    private bool modeEnabled;
    private bool initialized;

    public ScorpionMantisState State { get; private set; } = ScorpionMantisState.Off;
    public bool IsModeEnabled => modeEnabled;
    public TriggerSide? OwnerSide => modeEnabled ? ownerSide : (TriggerSide?)null;

    internal void Initialize(ScorpionPlayerCoordinator ownerCoordinator)
    {
        if (initialized && coordinator == ownerCoordinator)
            return;

        coordinator = ownerCoordinator;
        initialized = coordinator != null;
    }

    /// <summary>
    /// Thumbstick Pressから呼び出す。
    /// 未使用時はモードON、所有側からの再入力時はモードOFFにする。
    /// 反対側からの入力では所有権を変更しない。
    /// </summary>
    internal bool TryToggleMode(ScorpionTriggerBehaviour requester)
    {
        if (requester == null || !requester.IsRegistered || !requester.IsSelected)
            return false;

        if (modeEnabled)
        {
            if (ownerBehaviour != requester)
            {
                if (logStateChanges)
                {
                    Debug.Log(
                        $"Scorpion Mantis is already owned by {ownerSide}; request from {requester.RuntimeSide} was ignored.",
                        this);
                }

                return false;
            }

            DisableMode("Thumbstick Press");
            return true;
        }

        ownerBehaviour = requester;
        ownerSide = requester.RuntimeSide;
        modeEnabled = true;
        ChangeState(ScorpionMantisState.Ready);

        coordinator?.OnMantisModeChanged(true, ownerSide);

        if (logStateChanges)
            Debug.Log($"Scorpion Mantis mode enabled: {ownerSide}", this);

        return true;
    }

    internal bool IsOwner(ScorpionTriggerBehaviour behaviour)
    {
        return modeEnabled && ownerBehaviour == behaviour;
    }

    internal void NotifyBehaviourDeselected(ScorpionTriggerBehaviour behaviour)
    {
        if (IsOwner(behaviour))
            DisableMode("Owner trigger deselected");
    }

    internal void NotifyBehaviourUnregistered(ScorpionTriggerBehaviour behaviour)
    {
        if (IsOwner(behaviour))
            DisableMode("Owner trigger unregistered");
    }

    private void DisableMode(string reason)
    {
        if (!modeEnabled)
            return;

        TriggerSide previousOwnerSide = ownerSide;

        // Coordinatorへ通知する前にOFFへ変更し、通常武器の再生成を許可する。
        modeEnabled = false;
        ownerBehaviour = null;
        ChangeState(ScorpionMantisState.Off);

        coordinator?.OnMantisModeChanged(false, previousOwnerSide);

        if (logStateChanges)
            Debug.Log($"Scorpion Mantis mode disabled: {previousOwnerSide} ({reason})", this);
    }

    private void ChangeState(ScorpionMantisState nextState)
    {
        if (State == nextState)
            return;

        ScorpionMantisState previousState = State;
        State = nextState;

        if (logStateChanges)
            Debug.Log($"Scorpion Mantis state: {previousState} -> {nextState}", this);
    }

    /// <summary>
    /// TriggerSlotManagerの破棄開始時に呼ばれる。
    /// 武器の再生成などの通知を行わず、状態だけを初期化する。
    /// </summary>
    internal void ResetForShutdown()
    {
        modeEnabled = false;
        ownerBehaviour = null;
        State = ScorpionMantisState.Off;
        coordinator = null;
        initialized = false;
    }
}
