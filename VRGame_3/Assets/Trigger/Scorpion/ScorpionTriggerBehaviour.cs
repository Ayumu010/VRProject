using System;
using UnityEngine;

[CreateAssetMenu(
    fileName = "ScorpionBehaviour",
    menuName = "Game/Triggers/Behaviours/Scorpion"
)]
public class ScorpionTriggerBehaviour : TriggerBehaviour
{
    [Header("Scorpion Settings")]
    [SerializeField]
    private GameObject scorpionPrefab;

    // ScriptableObjectのアセット本体ではなく、TriggerSlotManagerが生成した
    // 実行インスタンスごとに保持する状態。
    [NonSerialized]
    private GameObject scorpionInstance;

    [NonSerialized]
    private float chargeTime;

    [NonSerialized]
    private ScorpionPlayerCoordinator coordinator;

    [NonSerialized]
    private bool mantisModeSuppressed;

    internal TriggerSide RuntimeSide => Side;

    protected override void OnRegistered()
    {
        if (Manager == null)
        {
            Debug.LogError(
                "ScorpionTriggerBehaviour: TriggerSlotManager is missing from TriggerRuntimeContext.",
                this);
            return;
        }

        coordinator = ScorpionPlayerCoordinator.GetOrCreate(Manager);
        coordinator?.RegisterBehaviour(this);

        mantisModeSuppressed = coordinator != null && coordinator.IsMantisModeEnabled;
    }

    // --------------------------------------------------
    // 選択されたとき
    // --------------------------------------------------

    protected override void OnSelected()
    {
        Debug.Log($"Scorpion Selected: {Side}", this);

        if (coordinator != null && coordinator.IsMantisModeEnabled)
            mantisModeSuppressed = true;

        if (!mantisModeSuppressed)
            CreateNormalScorpion();
    }

    // --------------------------------------------------
    // 選択解除されたとき
    // --------------------------------------------------

    protected override void OnDeselected()
    {
        // モード所有側の選択が解除されたらマンティスモードも終了する。
        coordinator?.NotifyBehaviourDeselected(this);

        Debug.Log($"Scorpion Deselected: {Side}", this);
        DestroyNormalScorpion();
        chargeTime = 0f;
    }

    // --------------------------------------------------
    // コントローラー操作
    // --------------------------------------------------

    protected override void OnInput(
        TriggerControl control,
        bool pressed)
    {
        if (control == TriggerControl.ThumbstickPress)
        {
            if (pressed)
                coordinator?.TryToggleMantisMode(this);

            return;
        }

        // マンティスモード中は所有側のTriggerもマンティス専用入力として予約する。
        // 展開動作そのものはPhase 2でScorpionMantisBladeへ接続する。
        if (coordinator != null && coordinator.IsMantisModeEnabled)
            return;

        if (control == TriggerControl.Trigger)
        {
            if (pressed)
                StartAttack();
            else
                EndAttack();

            return;
        }

        if (control == TriggerControl.Grip)
        {
            if (pressed)
                StartCharge();
            else
                EndCharge();

            return;
        }

        if (control == TriggerControl.Primary && pressed)
            Debug.Log($"Scorpion Primary Action: {Side}", this);
    }

    // --------------------------------------------------
    // Mantis integration
    // --------------------------------------------------

    /// <summary>
    /// Coordinatorから呼ばれる。通常Scorpionの生成を止め、モード解除時に復帰させる。
    /// </summary>
    internal void SetMantisModeSuppressed(bool suppressed)
    {
        mantisModeSuppressed = suppressed;

        if (suppressed)
        {
            chargeTime = 0f;
            DestroyNormalScorpion();
            return;
        }

        if (IsSelected)
            CreateNormalScorpion();
    }

    private void CreateNormalScorpion()
    {
        if (!IsSelected || mantisModeSuppressed || scorpionInstance != null)
            return;

        if (scorpionPrefab == null)
        {
            Debug.LogWarning(
                "ScorpionTriggerBehaviour: Scorpion Prefab is not assigned.",
                this);
            return;
        }

        scorpionInstance = SpawnOnHand(scorpionPrefab);
    }

    private void DestroyNormalScorpion()
    {
        if (scorpionInstance != null)
        {
            // Destroy is deferred until the end of the frame, so deactivate first
            // to stop rendering/collision immediately when Mantis takes ownership.
            scorpionInstance.SetActive(false);
            DestroySpawned(scorpionInstance);
        }

        scorpionInstance = null;
    }

    // --------------------------------------------------
    // 攻撃
    // --------------------------------------------------

    private void StartAttack()
    {
        Debug.Log($"Scorpion Attack Start: {Side}", this);
        // 既存プロジェクトの旧実装では攻撃判定は未接続。
    }

    private void EndAttack()
    {
        Debug.Log($"Scorpion Attack End: {Side}", this);
    }

    // --------------------------------------------------
    // チャージ
    // --------------------------------------------------

    private void StartCharge()
    {
        Debug.Log($"Scorpion Charge Start: {Side}", this);
        chargeTime = 0f;
    }

    private void EndCharge()
    {
        Debug.Log($"Scorpion Charge Time: {chargeTime:F2}s ({Side})", this);
    }

    // --------------------------------------------------
    // 毎フレーム処理
    // --------------------------------------------------

    protected override void OnTick(float deltaTime)
    {
        if (!IsSelected || mantisModeSuppressed)
            return;

        // チャージ中の処理などを後続実装で追加する。
    }

    // --------------------------------------------------
    // 登録解除
    // --------------------------------------------------

    protected override void OnUnregistered()
    {
        coordinator?.UnregisterBehaviour(this);
        coordinator = null;

        DestroyNormalScorpion();
        mantisModeSuppressed = false;
        chargeTime = 0f;
    }
}
