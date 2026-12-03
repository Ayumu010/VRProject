using UnityEngine;

/// <summary>マンティスの動作状態。</summary>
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
/// マンティスの所有者と展開・自動収納の状態を管理する。
/// 現段階では片手から伸びる蛇行刃の生成と通常攻撃判定までを担当する。
/// </summary>
[DisallowMultipleComponent]
public sealed class ScorpionMantisController : MonoBehaviour
{
    [SerializeField]
    private bool logStateChanges = true;

    private ScorpionPlayerCoordinator coordinator;
    private ScorpionTriggerBehaviour ownerBehaviour;
    private TriggerSide ownerSide;
    private ScorpionMantisDeployBladeVisual activeBlade;

    private bool modeEnabled;
    private bool initialized;
    private float phaseElapsed;
    private float deployDuration = 0.12f;
    private float activeDuration = 0.4f;
    private float retractDuration = 0.18f;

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

        if (!requester.CanEnterMantisMode)
        {
            if (logStateChanges)
            {
                Debug.LogWarning(
                    "Scorpion Mantis activation was rejected because a Branch Blade or held Throw Scorpion is active.",
                    requester);
            }

            return false;
        }

        ownerBehaviour = requester;
        ownerSide = requester.RuntimeSide;
        modeEnabled = true;
        phaseElapsed = 0f;
        ChangeState(ScorpionMantisState.Ready);

        coordinator?.OnMantisModeChanged(true, ownerSide);

        if (logStateChanges)
            Debug.Log($"Scorpion Mantis mode enabled: {ownerSide}", this);

        return true;
    }

    /// <summary>
    /// 所有Behaviourからの入力を受け取る。Trigger Pressだけを展開要求として扱う。
    /// Trigger releaseでは収納せず、展開完了後の保持時間経過で自動収納する。
    /// </summary>
    internal void HandleOwnerInput(
        ScorpionTriggerBehaviour requester,
        TriggerControl control,
        bool pressed)
    {
        if (!modeEnabled || requester == null || requester != ownerBehaviour)
            return;

        if (control != TriggerControl.Trigger || !pressed)
            return;

        // Deploying/Active/Retracting中の連打でタイマーや展開率をリセットしない。
        if (State != ScorpionMantisState.Ready)
            return;

        BeginDeployment();
    }

    /// <summary>
    /// 所有Behaviourが選択解除されたときの通知。
    /// 反対側のScorpionが選択解除されても、所有者でなければ解除しない。
    /// </summary>
    internal void NotifyBehaviourDeselected(ScorpionTriggerBehaviour behaviour)
    {
        if (!modeEnabled || behaviour == null || behaviour != ownerBehaviour)
            return;

        DisableMode("Owner behaviour deselected");
    }

    /// <summary>所有Behaviourがスロットから登録解除されたときの通知。</summary>
    internal void NotifyBehaviourUnregistered(ScorpionTriggerBehaviour behaviour)
    {
        if (!modeEnabled || behaviour == null || behaviour != ownerBehaviour)
            return;

        DisableMode("Owner behaviour unregistered");
    }

    private void BeginDeployment()
    {
        if (ownerBehaviour == null)
            return;

        activeBlade = ownerBehaviour.CreateMantisBladeVisual();
        if (activeBlade == null)
        {
            Debug.LogError("Scorpion Mantis: Failed to create the snake-like blade visual.", this);
            return;
        }

        deployDuration = ownerBehaviour.MantisDeployDuration;
        activeDuration = ownerBehaviour.MantisActiveDuration;
        retractDuration = ownerBehaviour.MantisRetractDuration;
        phaseElapsed = 0f;
        activeBlade.SetExtension(0f);
        ChangeState(ScorpionMantisState.Deploying);
    }

    private void Update()
    {
        if (!modeEnabled)
            return;

        switch (State)
        {
            case ScorpionMantisState.Deploying:
                UpdateDeploying();
                break;

            case ScorpionMantisState.Active:
                UpdateActive();
                break;

            case ScorpionMantisState.Retracting:
                UpdateRetracting();
                break;
        }
    }

    private void UpdateDeploying()
    {
        if (activeBlade == null)
        {
            ChangeState(ScorpionMantisState.Ready);
            return;
        }

        phaseElapsed += Time.deltaTime;
        float normalizedTime = Mathf.Clamp01(phaseElapsed / deployDuration);
        activeBlade.SetExtension(EaseOutCubic(normalizedTime));

        if (normalizedTime >= 1f)
        {
            activeBlade.SetExtension(1f);
            phaseElapsed = 0f;
            ChangeState(ScorpionMantisState.Active);
        }
    }

    private void UpdateActive()
    {
        if (activeBlade == null)
        {
            phaseElapsed = 0f;
            ChangeState(ScorpionMantisState.Ready);
            return;
        }

        activeBlade.SetExtension(1f);
        phaseElapsed += Time.deltaTime;

        if (phaseElapsed >= activeDuration)
            BeginRetraction();
    }

    private void BeginRetraction()
    {
        if (activeBlade == null)
        {
            phaseElapsed = 0f;
            ChangeState(ScorpionMantisState.Ready);
            return;
        }

        phaseElapsed = 0f;
        ChangeState(ScorpionMantisState.Retracting);
    }

    private void UpdateRetracting()
    {
        if (activeBlade == null)
        {
            phaseElapsed = 0f;
            ChangeState(ScorpionMantisState.Ready);
            return;
        }

        phaseElapsed += Time.deltaTime;
        float normalizedTime = Mathf.Clamp01(phaseElapsed / retractDuration);
        float remainingExtension = 1f - EaseInOutSine(normalizedTime);
        activeBlade.SetExtension(remainingExtension);

        if (normalizedTime >= 1f)
        {
            DestroyActiveBlade();
            phaseElapsed = 0f;
            ChangeState(ScorpionMantisState.Ready);
        }
    }

    private void DisableMode(string reason)
    {
        if (!modeEnabled)
            return;

        TriggerSide previousOwnerSide = ownerSide;

        // 通常Scorpionを再生成する前に、展開中のMantis刃を即時非表示・破棄する。
        DestroyActiveBlade();
        phaseElapsed = 0f;

        modeEnabled = false;
        ownerBehaviour = null;
        ChangeState(ScorpionMantisState.Off);

        coordinator?.OnMantisModeChanged(false, previousOwnerSide);

        if (logStateChanges)
            Debug.Log($"Scorpion Mantis mode disabled: {previousOwnerSide} ({reason})", this);
    }

    private void DestroyActiveBlade()
    {
        if (activeBlade == null)
            return;

        GameObject bladeObject = activeBlade.gameObject;
        activeBlade = null;

        // Destroyはフレーム終端なので、先に無効化して表示・攻撃判定を即時停止する。
        bladeObject.SetActive(false);
        Destroy(bladeObject);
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

    private static float EaseOutCubic(float value)
    {
        float inverse = 1f - value;
        return 1f - inverse * inverse * inverse;
    }

    private static float EaseInOutSine(float value)
    {
        return -(Mathf.Cos(Mathf.PI * value) - 1f) * 0.5f;
    }

    /// <summary>
    /// TriggerSlotManagerの破棄開始時に呼ばれる。
    /// 後続Behaviourの終了処理より先にMantis刃を破棄する。
    /// </summary>
    internal void ResetForShutdown()
    {
        DestroyActiveBlade();
        phaseElapsed = 0f;
        modeEnabled = false;
        ownerBehaviour = null;
        State = ScorpionMantisState.Off;
        coordinator = null;
        initialized = false;
    }

    private void OnDestroy()
    {
        DestroyActiveBlade();
    }
}
