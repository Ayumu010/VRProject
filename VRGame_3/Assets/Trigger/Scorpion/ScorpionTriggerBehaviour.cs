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

    [Header("Mantis Blade Settings")]
    [SerializeField]
    private Material mantisBladeMaterial;

    [SerializeField, Min(0.1f)]
    private float mantisBladeLength = 1.8f;

    [SerializeField, Min(0.002f)]
    private float mantisBladeWidth = 0.055f;

    [SerializeField, Min(0.001f)]
    private float mantisBladeThickness = 0.012f;

    [SerializeField]
    private Vector3 mantisBladeLocalPosition = new Vector3(0f, 0f, 0.06f);

    [SerializeField]
    private Vector3 mantisBladeLocalDirection = Vector3.forward;

    [SerializeField, Min(0f)]
    private float mantisBladeFlexResponseTime = 0.075f;

    [SerializeField, Min(0f)]
    private float mantisBladeSagAmount = 0.12f;

    [SerializeField, Range(8, 64)]
    private int mantisBladeMeshResolution = 24;

    [SerializeField, Min(0.01f)]
    private float mantisDeployDuration = 0.12f;

    [SerializeField, Min(0f)]
    private float mantisActiveDuration = 0.4f;

    [SerializeField, Min(0.01f)]
    private float mantisRetractDuration = 0.18f;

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

    internal float MantisDeployDuration => Mathf.Max(0.01f, mantisDeployDuration);
    internal float MantisActiveDuration => Mathf.Max(0f, mantisActiveDuration);
    internal float MantisRetractDuration => Mathf.Max(0.01f, mantisRetractDuration);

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

        // Mantisモード中は所有側のTrigger入力をMantisControllerへ渡す。
        // Gripなどの入力は後続Phaseで刺突・グラップリング用に利用する。
        if (coordinator != null && coordinator.IsMantisModeEnabled)
        {
            coordinator.HandleMantisInput(this, control, pressed);
            return;
        }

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

    /// <summary>
    /// MantisControllerが展開刃の実行インスタンスを生成する。
    /// 刃はこのBehaviourが所有する手のアタッチポイントの子として配置する。
    /// </summary>
    internal ScorpionMantisDeployBladeVisual CreateMantisBladeVisual()
    {
        if (HandAttachPoint == null)
        {
            Debug.LogError(
                $"Scorpion Mantis: HandAttachPoint is missing ({Side}).",
                this);
            return null;
        }

        GameObject bladeObject = new GameObject($"ScorpionMantisBlade_{Side}_Runtime");
        bladeObject.transform.SetParent(HandAttachPoint, false);

        ScorpionMantisDeployBladeVisual visual =
            bladeObject.AddComponent<ScorpionMantisDeployBladeVisual>();

        bool initialized = visual.Initialize(
            HandAttachPoint,
            PlayerRoot,
            mantisBladeLocalPosition,
            mantisBladeLocalDirection,
            mantisBladeLength,
            mantisBladeWidth,
            mantisBladeThickness,
            mantisBladeFlexResponseTime,
            mantisBladeSagAmount,
            mantisBladeMeshResolution,
            mantisBladeMaterial);

        if (!initialized)
        {
            DestroySpawned(bladeObject);
            return null;
        }

        visual.SetExtension(0f);
        return visual;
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

        // 通常Scorpion側の追加処理は既存仕様を維持する。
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
