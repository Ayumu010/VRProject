using System.Collections.Generic;
using UnityEngine;

/// <summary>
/// TriggerSlotManager単位で、左右のScorpionBehaviourとマンティス所有権を管理する。
/// ネットワークや武器固有の実装には依存しない。
/// </summary>
[DisallowMultipleComponent]
[RequireComponent(typeof(TriggerSlotManager))]
public sealed class ScorpionPlayerCoordinator : MonoBehaviour
{
    private readonly HashSet<ScorpionTriggerBehaviour> registeredBehaviours =
        new HashSet<ScorpionTriggerBehaviour>();

    private readonly List<ScorpionTriggerBehaviour> behaviourSnapshot =
        new List<ScorpionTriggerBehaviour>(8);

    private TriggerSlotManager slotManager;
    private ScorpionMantisController mantisController;
    private bool initialized;
    private bool shuttingDown;

    public bool IsMantisModeEnabled =>
        mantisController != null && mantisController.IsModeEnabled;

    public TriggerSide? MantisOwnerSide =>
        mantisController != null ? mantisController.OwnerSide : null;

    public ScorpionMantisState MantisState =>
        mantisController != null ? mantisController.State : ScorpionMantisState.Off;

    /// <summary>
    /// TriggerSlotManager上にCoordinator/Controllerを一度だけ生成する。
    /// </summary>
    public static ScorpionPlayerCoordinator GetOrCreate(TriggerSlotManager manager)
    {
        if (manager == null)
            return null;

        ScorpionPlayerCoordinator coordinator =
            manager.GetComponent<ScorpionPlayerCoordinator>();

        if (coordinator == null)
            coordinator = manager.gameObject.AddComponent<ScorpionPlayerCoordinator>();

        coordinator.Initialize(manager);
        return coordinator;
    }

    private void Initialize(TriggerSlotManager manager)
    {
        if (initialized && slotManager == manager)
            return;

        slotManager = manager;

        mantisController = GetComponent<ScorpionMantisController>();
        if (mantisController == null)
            mantisController = gameObject.AddComponent<ScorpionMantisController>();

        mantisController.Initialize(this);
        initialized = true;
        shuttingDown = false;
    }

    internal void RegisterBehaviour(ScorpionTriggerBehaviour behaviour)
    {
        if (shuttingDown || behaviour == null)
            return;

        registeredBehaviours.Add(behaviour);

        // 実行中にScorpionスロットが追加された場合も、現在のモードを反映する。
        if (IsMantisModeEnabled)
            behaviour.SetMantisModeSuppressed(true);
    }

    internal void UnregisterBehaviour(ScorpionTriggerBehaviour behaviour)
    {
        if (behaviour == null)
            return;

        mantisController?.NotifyBehaviourUnregistered(behaviour);
        registeredBehaviours.Remove(behaviour);
    }

    internal void NotifyBehaviourDeselected(ScorpionTriggerBehaviour behaviour)
    {
        mantisController?.NotifyBehaviourDeselected(behaviour);
    }

    internal bool TryToggleMantisMode(ScorpionTriggerBehaviour requester)
    {
        if (shuttingDown || mantisController == null)
            return false;

        return mantisController.TryToggleMode(requester);
    }


    internal void HandleMantisGripValue(
    ScorpionTriggerBehaviour requester,
    float value)
    {
        if (shuttingDown || mantisController == null)
            return;

        mantisController.HandleOwnerGripValue(
            requester,
            value);
    }

    internal CharacterController ResolvePlayerCharacterController()
    {
        Transform playerRoot =
            slotManager != null ? slotManager.PlayerRoot : null;

        if (playerRoot == null)
            return null;

        CharacterController controller =
            playerRoot.GetComponentInParent<CharacterController>();

        if (controller == null)
        {
            controller =
                playerRoot.GetComponentInChildren<CharacterController>(true);
        }

        return controller;
    }

    /// <summary>
    /// Mantisモード中の所有側入力をMantisControllerへ転送する。
    /// TriggerSlotManagerが入力を各RuntimeInstanceへ配信する構成でも、
    /// Controller側で所有Behaviourを再確認する。
    /// </summary>
    internal void HandleMantisInput(
        ScorpionTriggerBehaviour requester,
        TriggerControl control,
        bool pressed)
    {
        if (shuttingDown || mantisController == null)
            return;

        mantisController.HandleOwnerInput(requester, control, pressed);
    }

    /// <summary>
    /// マンティス所有側以外のTrigger入力を遮断する。
    /// TriggerSlotManagerのbool/touch/float各ルートから共通で呼ぶ。
    /// </summary>
    public bool ShouldBlockInput(TriggerSide inputSide)
    {
        if (!IsMantisModeEnabled ||
            !MantisOwnerSide.HasValue ||
            inputSide == MantisOwnerSide.Value ||
            slotManager == null)
        {
            return false;
        }

        // 他カテゴリのTrigger（Asteroid/Kogetsuなど）はマンティスの排他対象にしない。
        // 反対側でScorpionBehaviourが選択されている場合だけ、その入力を遮断する。
        return slotManager.GetSelectedTrigger(inputSide) is ScorpionTriggerBehaviour;
    }

    internal void OnMantisModeChanged(bool enabled, TriggerSide ownerSide)
    {
        if (shuttingDown)
            return;

        behaviourSnapshot.Clear();
        behaviourSnapshot.AddRange(registeredBehaviours);

        for (int i = 0; i < behaviourSnapshot.Count; i++)
        {
            ScorpionTriggerBehaviour behaviour = behaviourSnapshot[i];
            if (behaviour != null)
                behaviour.SetMantisModeSuppressed(enabled);
        }

        // モード開始時に反対側の保持中入力を一度解除し、入力状態の取り残しを防ぐ。
        if (enabled && slotManager != null)
        {
            TriggerSide blockedSide = ownerSide == TriggerSide.Main
                ? TriggerSide.Sub
                : TriggerSide.Main;

            if (ShouldBlockInput(blockedSide))
                slotManager.ReleaseInputs(blockedSide);
        }
    }

    /// <summary>
    /// TriggerSlotManagerのOnDestroy先頭から呼び出す。
    /// 終了処理中に通常Scorpionを再生成しないようにする。
    /// </summary>
    internal void BeginShutdown()
    {
        shuttingDown = true;
        mantisController?.ResetForShutdown();
        registeredBehaviours.Clear();
        behaviourSnapshot.Clear();
    }

    private void OnDestroy()
    {
        BeginShutdown();
    }
}
