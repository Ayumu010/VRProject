using System.Collections.Generic;
using UnityEngine;

[CreateAssetMenu(
    fileName = "ScorpionBehaviour",
    menuName = "Game/Triggers/Behaviours/Scorpion"
)]
public class ScorpionTriggerBehaviour : TriggerBehaviour
{
    [Header("Normal Scorpion")]
    [SerializeField]
    private GameObject scorpionPrefab;

    [SerializeField]
    private Vector3 handLocalPosition = Vector3.zero;

    [SerializeField]
    private Vector3 handLocalEulerAngles = Vector3.zero;

    [Header("Blade Length Detection")]
    [SerializeField]
    private ScorpionBladeVisual.LocalAxis lengthAxis = ScorpionBladeVisual.LocalAxis.Auto;

    [SerializeField]
    private ScorpionBladeVisual.BaseEnd bladeBaseEnd = ScorpionBladeVisual.BaseEnd.NearestToPivot;

    [SerializeField, Min(0.05f)]
    private float minimumLengthMultiplier = 0.65f;

    [SerializeField, Min(0.05f)]
    private float maximumLengthMultiplier = 1.5f;

    [SerializeField, Min(0f)]
    private float lengthSmoothTime = 0.05f;

    [Header("Melee Damage")]
    [SerializeField, Min(0f)]
    private float damage = 10f;

    [SerializeField, Min(0.01f)]
    private float minimumSwingSpeed = 1.2f;

    [SerializeField, Min(0.001f)]
    private float sweepRadius = 0.035f;

    [SerializeField, Min(0.005f)]
    private float maximumSampleSpacing = 0.05f;

    [SerializeField, Range(2, 128)]
    private int maximumSampleCount = 96;

    [SerializeField, Min(0.01f)]
    private float swingResetDelay = 0.15f;

    [SerializeField]
    private LayerMask damageLayers = ~0;

    [Header("Thrown Scorpion")]
    [SerializeField]
    private GameObject throwScorpionPrefab;

    [SerializeField]
    private Vector3 throwHandLocalPosition = Vector3.zero;

    [SerializeField]
    private Vector3 throwHandLocalEulerAngles = Vector3.zero;

    [SerializeField, Range(0f, 1f)]
    private float throwCreateGripThreshold = 0.8f;

    [SerializeField, Range(0f, 1f)]
    private float throwReleaseGripThreshold = 0.2f;

    [SerializeField, Min(0.01f)]
    private float throwVelocitySampleDuration = 0.08f;

    [SerializeField, Min(0f)]
    private float minimumThrowSpeed = 12f;

    [SerializeField, Min(0f)]
    private float maximumThrowSpeed = 30f;

    [SerializeField, Min(0f)]
    private float throwDamage = 15f;

    [SerializeField, Min(0f)]
    private float throwShieldDamage = 10f;

    [SerializeField, Min(0f)]
    private float throwSpinDegreesPerSecond = 720f;

    [SerializeField, Min(0f)]
    private float throwImpactEmbedDistance = 0.02f;

    [Header("Branch Blade")]
    [SerializeField]
    private GameObject branchBladePrefab;

    [SerializeField]
    private ScorpionBladeVisual.LocalAxis branchBladeLengthAxis = ScorpionBladeVisual.LocalAxis.X;

    [SerializeField]
    private ScorpionBladeVisual.BaseEnd branchBladeBaseEnd = ScorpionBladeVisual.BaseEnd.NearestToPivot;

    [SerializeField, Min(0f)]
    private float branchBladeOutsideOffset = 0.04f;

    [SerializeField]
    private float branchBladeForwardOffset = 0.02f;

    [SerializeField]
    private float branchBladeUpOffset = 0f;

    [SerializeField, Min(0f)]
    private float branchBladeForwardWeight = 1f;

    [SerializeField, Min(0f)]
    private float branchBladeOutwardWeight = 1f;

    [SerializeField, Min(0f)]
    private float branchBladeUpWeight = 0.15f;

    [SerializeField]
    private float branchBladeRollOffset = 0f;

    [Tooltip("枝刃の自動整列後に適用する、キャラクターのローカル座標系を基準にした追加Euler角度補正。")]
    [SerializeField]
    private Vector3 branchBladeDirectionEulerOffset = Vector3.zero;

    [SerializeField, Min(0f)]
    private float branchBladeDamage = 10f;

    [Header("Mantis Blade")]
    [SerializeField]
    private Material mantisBladeMaterial;

    [SerializeField, Min(0.1f)]
    private float mantisBladeLength = 3.6f;

    [SerializeField, Min(0.002f)]
    private float mantisBladeWidth = 0.055f;

    [SerializeField, Min(0.001f)]
    private float mantisBladeThickness = 0.012f;

    [SerializeField]
    private Vector3 mantisBladeLocalPosition = new Vector3(0f, 0f, 0.06f);

    [SerializeField]
    private Vector3 mantisBladeLocalDirection = Vector3.forward;

    [Tooltip("刃の蛇行幅。大きくするとS字の振れ幅が大きくなる。")]
    [SerializeField, Min(0f)]
    private float mantisSnakeAmplitude = 0.11f;

    [Tooltip("刃の長さ方向に何周期の蛇行を作るか。")]
    [SerializeField, Min(0f)]
    private float mantisSnakeCycles = 2.2f;

    [Tooltip("刃に伝わる蛇行波の速度。")]
    [SerializeField, Min(0f)]
    private float mantisSnakeWaveSpeed = 4f;

    [Tooltip("下方向へ働く重力の強さ。")]
    [SerializeField, Min(0f)]
    private float mantisBladeGravity = 0.12f;

    [Tooltip("蛇行形状へ戻る力。小さいほど手の動きによる慣性が強く残る。")]
    [SerializeField, Min(0f)]
    private float mantisWaveStiffness = 48f;

    [Header("Mantis Bending")]

    [Tooltip("隣接する節が1箇所で曲がれる最大角度。小さいほど硬くなる。")]
    [SerializeField, Range(5f, 45f)]
    private float mantisMaximumBendAngle = 18f;

    [Tooltip("目標とする曲げ形状を維持する強さ。")]
    [SerializeField, Range(0f, 1f)]
    private float mantisBendConstraintStrength = 0.3f;

    [Tooltip("物理チェーンの速度減衰。1に近いほど鞭の余韻が長くなる。")]
    [SerializeField, Range(0.8f, 1f)]
    private float mantisVelocityDamping = 0.97f;

    [SerializeField, Range(12, 64)]
    private int mantisBladeMeshResolution = 48;

    [SerializeField, Min(0.01f)]
    private float mantisDeployDuration = 0.12f;

    [SerializeField, Min(0f)]
    private float mantisActiveDuration = 0.8f;

    [SerializeField, Min(0.01f)]
    private float mantisRetractDuration = 0.18f;

    [Header("Mantis Damage")]
    [SerializeField, Min(0f)]
    private float mantisDamage = 15f;

    [SerializeField, Min(0.01f)]
    private float mantisMinimumSwingSpeed = 1.2f;

    [SerializeField, Min(0.001f)]
    private float mantisSweepRadius = 0.04f;

    [SerializeField, Min(0.01f)]
    private float mantisSwingResetDelay = 0.15f;

    [Header("Mantis Grapple")]

    [SerializeField, Range(0f, 1f)]
    private float mantisGrappleGripThreshold = 0.75f;

    [SerializeField, Min(0.01f)]
    private float mantisGrappleContactRadius = 0.07f;

    [SerializeField, Min(0.1f)]
    private float mantisGrapplePullSpeed = 12f;

    [SerializeField, Min(0.05f)]
    private float mantisGrapplePullDuration = 0.35f;

    [SerializeField, Min(0.1f)]
    private float mantisGrappleStopDistance = 0.65f;

    [Header("Debug")]
    [SerializeField]
    private bool logStateChanges;

    [SerializeField]
    private bool logDamageHits;

    // TriggerSlotManagerが生成した実行用ScriptableObjectインスタンスだけが保持する状態。
    [System.NonSerialized]
    private ScorpionPlayerCoordinator coordinator;

    [System.NonSerialized]
    private GameObject normalBladeInstance;

    [System.NonSerialized]
    private ScorpionBladeVisual bladeVisual;

    [System.NonSerialized]
    private ScorpionBladeAttack bladeAttack;

    [System.NonSerialized]
    private bool triggerTouched;

    [System.NonSerialized]
    private float triggerValue;

    [System.NonSerialized]
    private bool spawnConfigurationErrorLogged;

    [System.NonSerialized]
    private GameObject throwScorpionInstance;

    [System.NonSerialized]
    private ScorpionThrownProjectile throwProjectile;

    // 発射済み投擲物を手ごとに1つだけ追跡する。
    // 次の武器生成またはScorpion選択解除で破棄する。
    [System.NonSerialized]
    private GameObject launchedThrowScorpionInstance;

    [System.NonSerialized]
    private bool isThrowGripHeld;

    [System.NonSerialized]
    private bool branchBladeTouched;

    [System.NonSerialized]
    private GameObject branchBladeInstance;

    [System.NonSerialized]
    private ScorpionBladeAttack branchBladeAttack;

    [System.NonSerialized]
    private float gripValue;

    [System.NonSerialized]
    private readonly List<HandPositionSample> handPositionSamples =
        new List<HandPositionSample>(24);

    private struct HandPositionSample
    {
        public float Time;
        public Vector3 Position;

        public HandPositionSample(float time, Vector3 position)
        {
            Time = time;
            Position = position;
        }
    }

    internal TriggerSide RuntimeSide => Side;
    internal float MantisDeployDuration => Mathf.Max(0.01f, mantisDeployDuration);
    internal float MantisActiveDuration => Mathf.Max(0f, mantisActiveDuration);
    internal float MantisRetractDuration => Mathf.Max(0.01f, mantisRetractDuration);

    /// <summary>
    /// Mantis起動中に競合する枝刃・保持中投擲物がないことを確認する。
    /// 通常刃の有無は条件にしない。Mantis自体が片手から刃を生成するため。
    /// </summary>
    internal bool CanEnterMantisMode =>
        IsRegistered &&
        IsSelected &&
        branchBladeInstance == null &&
        !branchBladeTouched &&
        !isThrowGripHeld &&
        throwScorpionInstance == null;

    internal float MantisGrappleGripThreshold =>
    Mathf.Clamp01(mantisGrappleGripThreshold);

    internal float MantisGrapplePullSpeed =>
        Mathf.Max(0.1f, mantisGrapplePullSpeed);

    internal float MantisGrapplePullDuration =>
        Mathf.Max(0.05f, mantisGrapplePullDuration);

    internal float MantisGrappleStopDistance =>
        Mathf.Max(0.1f, mantisGrappleStopDistance);

    protected override void OnRegistered()
    {
        ResolveCoordinator();
        coordinator?.RegisterBehaviour(this);
    }

    protected override void OnSelected()
    {
        ResolveCoordinator();
        handPositionSamples.Clear();
        SampleHandPosition();

        if (logStateChanges)
            Debug.Log($"Scorpion selected: {Side}", this);
    }

    /// <summary>
    /// Thumbstick PressはMantisのON/OFF切り替え専用。
    /// Mantisモード中の所有側Trigger PressはControllerへ転送する。
    /// </summary>
    protected override void OnInput(TriggerControl control, bool pressed)
    {
        if (control == TriggerControl.ThumbstickPress)
        {
            if (pressed)
            {
                ResolveCoordinator();
                coordinator?.TryToggleMantisMode(this);
            }

            return;
        }

        if (coordinator != null && coordinator.IsMantisModeEnabled)
        {
            coordinator.HandleMantisInput(this, control, pressed);
        }
    }

    /// <summary>
    /// Trigger Touchは通常刃の生成・収納、Primary TouchはBranch Bladeに使用する。
    /// Mantis中は生成を止め、入力状態だけ保持して解除後に必要なら復帰する。
    /// </summary>
    protected override void OnTouchInput(TriggerTouchControl control, bool touched)
    {
        bool mantisActive = coordinator != null && coordinator.IsMantisModeEnabled;

        switch (control)
        {
            case TriggerTouchControl.Trigger:
                triggerTouched = touched;
                if (mantisModeSuppressed || mantisActive)
                    return;

                if (touched)
                    TryCreateNormalBlade();
                else
                {
                    DestroyNormalBlade();
                    spawnConfigurationErrorLogged = false;
                }
                break;

            case TriggerTouchControl.Primary:
                branchBladeTouched = touched;
                if (mantisModeSuppressed || mantisActive)
                    return;

                if (touched)
                    TryCreateBranchBlade();
                else
                {
                    DestroyBranchBlade();
                    spawnConfigurationErrorLogged = false;
                }
                break;
        }
    }

    /// <summary>
    /// Trigger Floatは通常刃の長さ、Grip Floatは投擲スコーピオンに使用する。
    /// bool入力には変換しない。Mantis中のGripは将来のグラップリング用に予約する。
    /// </summary>
    protected override void OnValueInput(
        TriggerValueControl control,
        float value)
    {
        value = Mathf.Clamp01(value);

        if (coordinator != null &&
            coordinator.IsMantisModeEnabled)
        {
            if (control == TriggerValueControl.Trigger)
            {
                triggerValue = value;
            }
            else if (control == TriggerValueControl.Grip)
            {
                gripValue = value;

                coordinator.HandleMantisGripValue(
                    this,
                    value);
            }

            return;
        }

        if (control == TriggerValueControl.Trigger)
        {
            triggerValue = value;
            ApplyCurrentLength();
            return;
        }

        if (control == TriggerValueControl.Grip)
        {
            gripValue = value;
            HandleThrowGripValue(value);
        }
    }

    protected override void OnTick(float deltaTime)
    {
        if (!IsSelected)
            return;

        SampleHandPosition();
        ApplyCurrentLength();
    }

    protected override void OnDeselected()
    {
        // SetSelected(false)後に呼ばれるため、Mantis解除時にこの手の武器を再生成しない。
        coordinator?.NotifyBehaviourDeselected(this);

        triggerTouched = false;
        branchBladeTouched = false;
        gripValue = 0f;
        isThrowGripHeld = false;

        // 選択解除時は保持中の投擲物を発射せず、発射済み・刺さり中の物も破棄する。
        CancelHeldThrowScorpion();
        DestroyLaunchedThrowScorpion();
        DestroyNormalBlade();
        DestroyBranchBlade();
        handPositionSamples.Clear();

        if (logStateChanges)
            Debug.Log($"Scorpion deselected: {Side}", this);
    }

    protected override void OnUnregistered()
    {
        // Coordinator側で所有者かどうかを確認してからMantisを解除する。
        coordinator?.UnregisterBehaviour(this);
        coordinator = null;

        triggerTouched = false;
        triggerValue = 0f;
        gripValue = 0f;
        isThrowGripHeld = false;
        branchBladeTouched = false;

        CancelHeldThrowScorpion();
        DestroyLaunchedThrowScorpion();
        DestroyNormalBlade();
        DestroyBranchBlade();
        handPositionSamples.Clear();
        mantisModeSuppressed = false;
        spawnConfigurationErrorLogged = false;
    }

    // ==================================================
    // Mantis integration
    // ==================================================

    private bool mantisModeSuppressed;

    /// <summary>
    /// Coordinatorから呼ばれる。通常刃・枝刃・保持中投擲物の競合を止める。
    /// Mantis解除時は、まだTouch中の武器だけ復帰させる。
    /// </summary>
    internal void SetMantisModeSuppressed(bool suppressed)
    {
        mantisModeSuppressed = suppressed;

        if (suppressed)
        {
            CancelHeldThrowScorpion();
            isThrowGripHeld = false;
            DestroyNormalBlade();
            DestroyBranchBlade();
            return;
        }

        if (!IsSelected)
            return;

        if (triggerTouched)
            TryCreateNormalBlade();

        if (branchBladeTouched)
            TryCreateBranchBlade();
    }

    /// <summary>
    /// MantisControllerが展開刃と攻撃判定の実行インスタンスを生成する。
    /// </summary>
    internal ScorpionMantisDeployBladeVisual CreateMantisBladeVisual()
    {
        if (!IsRegistered || !IsSelected || HandAttachPoint == null)
        {
            Debug.LogError(
                $"Scorpion Mantis: Behaviour is not active or HandAttachPoint is missing ({Side}).",
                this);
            return null;
        }

        GameObject bladeObject = new GameObject($"ScorpionMantisSnakeBlade_{Side}_Runtime");
        bladeObject.transform.SetParent(HandAttachPoint, false);

        ScorpionMantisDeployBladeVisual visual =
            bladeObject.AddComponent<ScorpionMantisDeployBladeVisual>();

        bool visualInitialized = visual.Initialize(
            HandAttachPoint,
            PlayerRoot,
            mantisBladeLocalPosition,
            mantisBladeLocalDirection,
            mantisBladeLength,
            mantisBladeWidth,
            mantisBladeThickness,
            mantisSnakeAmplitude,
            mantisSnakeCycles,
            mantisSnakeWaveSpeed,
            mantisBladeGravity,
            mantisWaveStiffness,
            mantisMaximumBendAngle,
            mantisBendConstraintStrength,
            mantisVelocityDamping,
            mantisBladeMeshResolution,
            mantisBladeMaterial);

        if (!visualInitialized)
        {
            bladeObject.SetActive(false);
            DestroySpawned(bladeObject);
            return null;
        }

        ScorpionMantisDeployBladeAttack attack =
            bladeObject.AddComponent<ScorpionMantisDeployBladeAttack>();

        if (!attack.Initialize(
                visual,
                PlayerRoot,
                Side,
                bladeObject.transform,
                mantisDamage,
                mantisMinimumSwingSpeed,
                mantisSweepRadius,
                mantisSwingResetDelay,
                damageLayers,
                logDamageHits,
                mantisGrappleContactRadius))
        {
            bladeObject.SetActive(false);
            DestroySpawned(bladeObject);
            return null;
        }

        visual.SetExtension(0f);
        return visual;
    }

    // ==================================================
    // Coordinator / Normal Blade
    // ==================================================

    private void ResolveCoordinator()
    {
        if (coordinator != null)
            return;

        if (Manager == null)
        {
            LogSpawnConfigurationError(
                "Scorpion: TriggerSlotManager is missing from TriggerRuntimeContext.");
            return;
        }

        coordinator = ScorpionPlayerCoordinator.GetOrCreate(Manager);
    }

    private void TryCreateNormalBlade()
    {
        if (!IsRegistered || !IsSelected || !triggerTouched ||
            mantisModeSuppressed ||
            (coordinator != null && coordinator.IsMantisModeEnabled) ||
            normalBladeInstance != null)
        {
            return;
        }

        if (scorpionPrefab == null)
        {
            LogSpawnConfigurationError(
                "Scorpion: Scorpion Prefab is not assigned on ScorpionBehaviour.asset.");
            return;
        }

        if (HandAttachPoint == null)
        {
            LogSpawnConfigurationError($"Scorpion: HandAttachPoint is missing ({Side}).");
            return;
        }

        GameObject instance = null;
        try
        {
            instance = Instantiate(scorpionPrefab, HandAttachPoint, false);
            if (instance == null)
                return;

            instance.name = $"Scorpion_Normal_{Side}_Runtime";
            instance.transform.localPosition = handLocalPosition;
            instance.transform.localRotation = Quaternion.Euler(handLocalEulerAngles);
            instance.transform.localScale = Vector3.one;

            ScorpionBladeVisual visual = instance.GetComponent<ScorpionBladeVisual>();
            if (visual == null)
                visual = instance.AddComponent<ScorpionBladeVisual>();

            if (!visual.InitializeAuto(
                    instance.transform,
                    lengthAxis,
                    bladeBaseEnd,
                    minimumLengthMultiplier,
                    maximumLengthMultiplier,
                    lengthSmoothTime))
            {
                instance.SetActive(false);
                Destroy(instance);
                LogSpawnConfigurationError(
                    "Scorpion: The Scorpion prefab has no usable mesh. Check its imported model hierarchy.");
                return;
            }

            visual.SetNormalizedLength(triggerValue);

            ScorpionBladeAttack attack = instance.GetComponent<ScorpionBladeAttack>();
            if (attack == null)
                attack = instance.AddComponent<ScorpionBladeAttack>();

            if (!attack.Initialize(
                    visual,
                    PlayerRoot,
                    Side,
                    instance.transform,
                    damage,
                    minimumSwingSpeed,
                    sweepRadius,
                    maximumSampleSpacing,
                    maximumSampleCount,
                    swingResetDelay,
                    damageLayers,
                    logDamageHits))
            {
                instance.SetActive(false);
                Destroy(instance);
                LogSpawnConfigurationError(
                    "Scorpion: Failed to initialize the normal blade attack component.");
                return;
            }

            DestroyLaunchedThrowScorpion();

            // 旋空を受け止めるための防御登録。
            SenkuSlashDefense defense =
                instance.GetComponent<SenkuSlashDefense>();

            if (defense == null)
            {
                defense =
                    instance.AddComponent<SenkuSlashDefense>();
            }

            if (!defense.Initialize(
                    visual.BladeBase,
                    visual.BladeTip,
                    PlayerRoot,
                    null))
            {
                Debug.LogWarning(
                    "Scorpion: Senku defense initialization failed.",
                    instance);
            }

            normalBladeInstance = instance;
            bladeVisual = visual;
            bladeAttack = attack;
            spawnConfigurationErrorLogged = false;

            if (logStateChanges)
                Debug.Log($"Scorpion normal blade generated: {Side}", instance);
        }
        catch (System.Exception exception)
        {
            if (instance != null)
            {
                instance.SetActive(false);
                Destroy(instance);
            }

            normalBladeInstance = null;
            bladeVisual = null;
            bladeAttack = null;
            Debug.LogException(exception, this);
        }
    }

    private void ApplyCurrentLength()
    {
        if (normalBladeInstance == null || bladeVisual == null || mantisModeSuppressed)
            return;

        if (coordinator != null && coordinator.IsMantisModeEnabled)
            return;

        bladeVisual.SetNormalizedLength(triggerValue);
    }

    private void DestroyNormalBlade()
    {
        if (bladeAttack != null)
            bladeAttack.ResetAttackTracking();

        if (normalBladeInstance != null)
        {
            normalBladeInstance.SetActive(false);
            Destroy(normalBladeInstance);
        }

        normalBladeInstance = null;
        bladeVisual = null;
        bladeAttack = null;
    }

    // ==================================================
    // Branch Blade
    // ==================================================

    private void TryCreateBranchBlade()
    {
        if (!IsRegistered || !IsSelected || !branchBladeTouched ||
            mantisModeSuppressed ||
            (coordinator != null && coordinator.IsMantisModeEnabled) ||
            branchBladeInstance != null)
        {
            return;
        }

        if (branchBladePrefab == null)
        {
            LogSpawnConfigurationError(
                "Scorpion: Branch Blade Prefab is not assigned on ScorpionBehaviour.asset.");
            return;
        }

        if (PlayerRoot == null)
        {
            LogSpawnConfigurationError("Scorpion: PlayerRoot is missing for Branch Blade.");
            return;
        }

        Animator animator = ResolveHumanoidAnimator();
        if (animator == null)
        {
            LogSpawnConfigurationError(
                "Scorpion: Humanoid Animator was not found above or below PlayerRoot. Branch Blade needs a Humanoid Avatar.");
            return;
        }

        HumanBodyBones lowerArmBone = Side == TriggerSide.Main
            ? HumanBodyBones.RightLowerArm
            : HumanBodyBones.LeftLowerArm;

        Transform elbowAttach = animator.GetBoneTransform(lowerArmBone);
        if (elbowAttach == null)
        {
            LogSpawnConfigurationError(
                $"Scorpion: {lowerArmBone} is missing. Check the Humanoid Avatar bone mapping.");
            return;
        }

        Transform centerBone = animator.GetBoneTransform(HumanBodyBones.Chest);
        if (centerBone == null)
            centerBone = animator.GetBoneTransform(HumanBodyBones.UpperChest);
        if (centerBone == null)
            centerBone = animator.GetBoneTransform(HumanBodyBones.Hips);

        Vector3 characterUp = animator.transform.up;
        Vector3 characterForward = Vector3.ProjectOnPlane(animator.transform.forward, characterUp);
        if (characterForward.sqrMagnitude < 0.0001f)
            characterForward = animator.transform.forward;
        characterForward.Normalize();

        Vector3 expectedOutward = animator.transform.right *
            (Side == TriggerSide.Main ? 1f : -1f);

        Vector3 outward = centerBone != null
            ? Vector3.ProjectOnPlane(elbowAttach.position - centerBone.position, characterUp)
            : expectedOutward;

        if (outward.sqrMagnitude < 0.0001f)
            outward = expectedOutward;
        else
            outward.Normalize();

        if (Vector3.Dot(outward, expectedOutward) < 0f)
            outward = -outward;

        Vector3 desiredDirection =
            characterForward * Mathf.Max(0f, branchBladeForwardWeight) +
            outward * Mathf.Max(0f, branchBladeOutwardWeight) +
            characterUp * branchBladeUpWeight;

        if (desiredDirection.sqrMagnitude < 0.0001f)
            desiredDirection = characterForward + outward;
        if (desiredDirection.sqrMagnitude < 0.0001f)
            desiredDirection = characterForward;
        desiredDirection.Normalize();

        if (branchBladeDirectionEulerOffset.sqrMagnitude > 0.0001f)
        {
            Vector3 localDirection = animator.transform.InverseTransformDirection(desiredDirection);
            localDirection = Quaternion.Euler(branchBladeDirectionEulerOffset) * localDirection;
            desiredDirection = animator.transform.TransformDirection(localDirection).normalized;
        }

        Vector3 targetBasePosition =
            elbowAttach.position +
            outward * branchBladeOutsideOffset +
            characterForward * branchBladeForwardOffset +
            characterUp * branchBladeUpOffset;

        GameObject instance = null;
        try
        {
            instance = Instantiate(branchBladePrefab, elbowAttach, false);
            if (instance == null)
                return;

            instance.name = $"Scorpion_BranchBlade_{Side}_Runtime";
            instance.transform.localScale = Vector3.one;
            instance.transform.position = targetBasePosition;

            ScorpionBladeVisual visual = instance.GetComponent<ScorpionBladeVisual>();
            if (visual == null)
                visual = instance.AddComponent<ScorpionBladeVisual>();

            if (!visual.InitializeAuto(
                    instance.transform,
                    branchBladeLengthAxis,
                    branchBladeBaseEnd,
                    1f,
                    1f,
                    0f))
            {
                instance.SetActive(false);
                Destroy(instance);
                LogSpawnConfigurationError(
                    "Scorpion: BranchBlade.prefab has no detectable mesh. Check its nested Blade prefab.");
                return;
            }

            Vector3 currentBladeAxis = visual.BladeTip.position - visual.BladeBase.position;
            if (currentBladeAxis.sqrMagnitude < 0.0001f)
            {
                instance.SetActive(false);
                Destroy(instance);
                LogSpawnConfigurationError(
                    "Scorpion: Branch Blade base/tip could not be resolved. Check Branch Blade Length Axis and Base End.");
                return;
            }

            Vector3 baseOffsetLocal = instance.transform.InverseTransformVector(
                visual.BladeBase.position - instance.transform.position);

            Quaternion alignRotation = Quaternion.FromToRotation(
                currentBladeAxis.normalized,
                desiredDirection);

            instance.transform.rotation = alignRotation * instance.transform.rotation;
            if (Mathf.Abs(branchBladeRollOffset) > 0.001f)
            {
                instance.transform.rotation = Quaternion.AngleAxis(
                    branchBladeRollOffset,
                    desiredDirection) * instance.transform.rotation;
            }

            instance.transform.position = targetBasePosition -
                instance.transform.TransformVector(baseOffsetLocal);

            ScorpionBladeAttack attack = instance.GetComponent<ScorpionBladeAttack>();
            if (attack == null)
                attack = instance.AddComponent<ScorpionBladeAttack>();

            if (!attack.Initialize(
                    visual,
                    PlayerRoot,
                    Side,
                    instance.transform,
                    branchBladeDamage,
                    minimumSwingSpeed,
                    sweepRadius,
                    maximumSampleSpacing,
                    maximumSampleCount,
                    swingResetDelay,
                    damageLayers,
                    logDamageHits))
            {
                instance.SetActive(false);
                Destroy(instance);
                LogSpawnConfigurationError(
                    "Scorpion: Failed to initialize Branch Blade attack detection.");
                return;
            }

            DestroyLaunchedThrowScorpion();
            branchBladeInstance = instance;
            branchBladeAttack = attack;
            spawnConfigurationErrorLogged = false;

            if (logStateChanges)
                Debug.Log($"Scorpion branch blade generated: {Side}, elbow={elbowAttach.name}", instance);
        }
        catch (System.Exception exception)
        {
            if (instance != null)
            {
                instance.SetActive(false);
                Destroy(instance);
            }

            branchBladeInstance = null;
            branchBladeAttack = null;
            Debug.LogException(exception, this);
        }
    }

    private Animator ResolveHumanoidAnimator()
    {
        if (PlayerRoot == null)
            return null;

        Animator animator = PlayerRoot.GetComponentInParent<Animator>();
        if (animator == null)
            animator = PlayerRoot.GetComponentInChildren<Animator>(true);

        return animator;
    }

    private void DestroyBranchBlade()
    {
        if (branchBladeAttack != null)
            branchBladeAttack.ResetAttackTracking();

        if (branchBladeInstance != null)
        {
            branchBladeInstance.SetActive(false);
            Destroy(branchBladeInstance);
        }

        branchBladeInstance = null;
        branchBladeAttack = null;
    }

    // ==================================================
    // Thrown Scorpion
    // ==================================================

    private void HandleThrowGripValue(float value)
    {
        if (!IsSelected || mantisModeSuppressed ||
            (coordinator != null && coordinator.IsMantisModeEnabled))
        {
            return;
        }

        if (!isThrowGripHeld && value >= Mathf.Clamp01(throwCreateGripThreshold))
        {
            TryCreateHeldThrowScorpion();
            return;
        }

        if (isThrowGripHeld && value <= Mathf.Clamp01(throwReleaseGripThreshold))
        {
            if (IsForceReleasingInput)
            {
                CancelHeldThrowScorpion();
                isThrowGripHeld = false;
            }
            else
            {
                ReleaseThrowScorpion();
            }
        }
    }

    private void TryCreateHeldThrowScorpion()
    {
        if (throwScorpionInstance != null || !IsSelected || mantisModeSuppressed ||
            (coordinator != null && coordinator.IsMantisModeEnabled))
        {
            return;
        }

        if (throwScorpionPrefab == null)
        {
            LogSpawnConfigurationError(
                "Scorpion: Throw Scorpion Prefab is not assigned on ScorpionBehaviour.asset.");
            return;
        }

        if (HandAttachPoint == null)
        {
            LogSpawnConfigurationError(
                $"Scorpion: HandAttachPoint is missing for thrown scorpion ({Side}).");
            return;
        }

        GameObject instance = null;
        try
        {
            instance = Instantiate(throwScorpionPrefab, HandAttachPoint, false);
            if (instance == null)
                return;

            instance.name = $"Scorpion_Throw_Held_{Side}_Runtime";
            instance.transform.localPosition = throwHandLocalPosition;
            instance.transform.localRotation = Quaternion.Euler(throwHandLocalEulerAngles);
            instance.transform.localScale = Vector3.one;

            ScorpionThrownProjectile projectile =
                instance.GetComponent<ScorpionThrownProjectile>();
            if (projectile == null)
                projectile = instance.AddComponent<ScorpionThrownProjectile>();

            if (!projectile.PrepareHeld(
                    PlayerRoot,
                    Side,
                    throwDamage,
                    throwShieldDamage,
                    throwSpinDegreesPerSecond,
                    throwImpactEmbedDistance))
            {
                instance.SetActive(false);
                Destroy(instance);
                LogSpawnConfigurationError(
                    "Scorpion: Failed to prepare ThrowScorpion.prefab for Rigidbody flight.");
                return;
            }

            DestroyLaunchedThrowScorpion();

            throwScorpionInstance = instance;
            throwProjectile = projectile;
            isThrowGripHeld = true;
            SampleHandPosition();

            if (logStateChanges)
                Debug.Log($"Scorpion throw held: {Side}", instance);
        }
        catch (System.Exception exception)
        {
            if (instance != null)
            {
                instance.SetActive(false);
                Destroy(instance);
            }

            throwScorpionInstance = null;
            throwProjectile = null;
            isThrowGripHeld = false;
            Debug.LogException(exception, this);
        }
    }

    private void ReleaseThrowScorpion()
    {
        if (!isThrowGripHeld || throwScorpionInstance == null || throwProjectile == null)
        {
            CancelHeldThrowScorpion();
            isThrowGripHeld = false;
            return;
        }

        SampleHandPosition();
        Vector3 launchVelocity = CalculateThrowVelocity();

        if (PlayerRoot == null)
        {
            LogSpawnConfigurationError("Scorpion: PlayerRoot is missing. Throw was canceled.");
            CancelHeldThrowScorpion();
            isThrowGripHeld = false;
            return;
        }

        ulong ownerId = unchecked((ulong)(uint)PlayerRoot.GetInstanceID());

        Vector3 launchDirection = launchVelocity.normalized;
        if (launchDirection.sqrMagnitude > 0.0001f)
        {
            Quaternion alignRotation = Quaternion.FromToRotation(
                throwScorpionInstance.transform.forward,
                launchDirection);
            throwScorpionInstance.transform.rotation =
                alignRotation * throwScorpionInstance.transform.rotation;
        }

        bool launched = throwProjectile.Launch(
            ownerId,
            PlayerRoot,
            launchVelocity);

        if (!launched)
        {
            LogSpawnConfigurationError(
                "Scorpion: ThrowScorpion launch failed. Check PlayerRoot and projectile physics setup.");
            CancelHeldThrowScorpion();
            isThrowGripHeld = false;
            return;
        }

        if (logStateChanges)
        {
            Debug.Log(
                $"Scorpion throw launched: {Side}, speed={launchVelocity.magnitude:F1}m/s, direction={launchDirection}",
                throwScorpionInstance);
        }

        launchedThrowScorpionInstance = throwScorpionInstance;
        throwScorpionInstance = null;
        throwProjectile = null;
        isThrowGripHeld = false;
    }

    private void CancelHeldThrowScorpion()
    {
        if (throwScorpionInstance != null)
        {
            throwScorpionInstance.SetActive(false);
            Destroy(throwScorpionInstance);
        }

        throwScorpionInstance = null;
        throwProjectile = null;
    }

    private void DestroyLaunchedThrowScorpion()
    {
        if (launchedThrowScorpionInstance != null)
        {
            launchedThrowScorpionInstance.SetActive(false);
            Destroy(launchedThrowScorpionInstance);
        }

        launchedThrowScorpionInstance = null;
    }

    private void SampleHandPosition()
    {
        if (HandAttachPoint == null)
            return;

        float now = Time.time;
        Vector3 position = HandAttachPoint.position;

        if (handPositionSamples.Count == 0 ||
            now - handPositionSamples[handPositionSamples.Count - 1].Time >= 0.005f)
        {
            handPositionSamples.Add(new HandPositionSample(now, position));
        }

        float keepDuration = Mathf.Max(0.25f, throwVelocitySampleDuration * 3f);
        float cutoff = now - keepDuration;
        while (handPositionSamples.Count > 2 && handPositionSamples[0].Time < cutoff)
            handPositionSamples.RemoveAt(0);
    }

    private Vector3 CalculateThrowVelocity()
    {
        Vector3 fallbackDirection = HandAttachPoint != null
            ? HandAttachPoint.forward
            : PlayerRoot != null
                ? PlayerRoot.forward
                : Vector3.forward;

        float now = Time.time;
        float targetTime = now - Mathf.Max(0.01f, throwVelocitySampleDuration);

        int sampleIndex = -1;
        for (int i = 0; i < handPositionSamples.Count; i++)
        {
            if (handPositionSamples[i].Time <= targetTime)
                sampleIndex = i;
            else
                break;
        }

        Vector3 direction = fallbackDirection;
        float measuredSpeed = 0f;

        if (sampleIndex >= 0 && HandAttachPoint != null)
        {
            HandPositionSample sample = handPositionSamples[sampleIndex];
            float elapsed = now - sample.Time;
            if (elapsed > 0.001f)
            {
                Vector3 displacement = HandAttachPoint.position - sample.Position;
                if (displacement.sqrMagnitude > 0.0004f)
                {
                    direction = displacement.normalized;
                    measuredSpeed = displacement.magnitude / elapsed;
                }
            }
        }

        if (direction.sqrMagnitude < 0.0001f)
            direction = Vector3.forward;
        direction.Normalize();

        float minSpeed = Mathf.Max(0f, minimumThrowSpeed);
        float maxSpeed = Mathf.Max(minSpeed, maximumThrowSpeed);
        float finalSpeed = Mathf.Clamp(measuredSpeed, minSpeed, maxSpeed);

        return direction * finalSpeed;
    }

    private void LogSpawnConfigurationError(string message)
    {
        if (spawnConfigurationErrorLogged)
            return;

        Debug.LogError(message, this);
        spawnConfigurationErrorLogged = true;
    }
}
