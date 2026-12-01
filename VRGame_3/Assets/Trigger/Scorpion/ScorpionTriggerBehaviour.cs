using System.Collections.Generic;
using UnityEngine;

[CreateAssetMenu(
    fileName = "ScorpionBehaviour",
    menuName = "Game/Triggers/Behaviours/Scorpion"
)]
public sealed class ScorpionTriggerBehaviour : TriggerBehaviour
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

    [Header("Mantis")]
    [Tooltip("マンティスのON/OFF入力を受け付ける手。Main=右手、Sub=左手。")]
    [SerializeField]
    private TriggerSide mantisActivationSide = TriggerSide.Main;

    [Tooltip("通常刃の先端から、マンティス曲線の制御点を伸ばす距離。原作の固定値ではなく調整用。")]
    [SerializeField, Min(0.05f)]
    private float mantisTangentLength = 2f;

    [Tooltip("マンティス中央部の追従遅延。大きいほど鞭のような遅れが強くなる。")]
    [SerializeField, Min(0f)]
    private float mantisFlexResponseTime = 0.06f;

    [SerializeField, Range(8, 96)]
    private int mantisCurveResolution = 32;

    [SerializeField, Min(0.005f)]
    private float mantisBladeWidth = 0.045f;

    [SerializeField, Min(0.001f)]
    private float mantisBladeThickness = 0.012f;

    [SerializeField, Min(0f)]
    private float mantisDamage = 15f;

    [SerializeField, Min(0.01f)]
    private float mantisMinimumSwingSpeed = 1.2f;

    [SerializeField, Min(0.001f)]
    private float mantisSweepRadius = 0.04f;

    [SerializeField, Min(0.01f)]
    private float mantisSwingResetDelay = 0.15f;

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

    protected override void OnRegistered()
    {
        ResolveCoordinator();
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
    /// Thumbstick PressはマンティスのON/OFF切り替え専用。
    /// 入力元の手はInspectorでMain/右またはSub/左を選ぶ。
    /// </summary>
    protected override void OnInput(TriggerControl control, bool pressed)
    {
        if (control != TriggerControl.ThumbstickPress ||
            !pressed ||
            Side != mantisActivationSide)
        {
            return;
        }

        ResolveCoordinator();
        if (coordinator == null)
            return;

        if (coordinator.IsMantisActive)
        {
            coordinator.StopMantis();
            if (logStateChanges)
                Debug.Log("Scorpion Mantis disabled.", this);
            return;
        }

        bool started = coordinator.TryStartMantis(
            Side,
            PlayerRoot,
            mantisTangentLength,
            mantisFlexResponseTime,
            mantisCurveResolution,
            mantisBladeWidth,
            mantisBladeThickness,
            mantisDamage,
            mantisMinimumSwingSpeed,
            mantisSweepRadius,
            mantisSwingResetDelay,
            damageLayers,
            logDamageHits);

        if (started && logStateChanges)
            Debug.Log($"Scorpion Mantis enabled by {Side}.", this);
    }

    /// <summary>
    /// Trigger Touchは通常刃の生成・収納専用。
    /// Trigger Floatとは別入力経路で処理する。
    /// </summary>
    protected override void OnTouchInput(TriggerTouchControl control, bool touched)
    {
        switch (control)
        {
            case TriggerTouchControl.Trigger:
                triggerTouched = touched;
                if (touched)
                {
                    TryCreateNormalBlade();
                }
                else
                {
                    DestroyNormalBlade();
                    spawnConfigurationErrorLogged = false;
                }
                break;

            case TriggerTouchControl.Primary:
                if (coordinator != null && coordinator.IsMantisActive)
                {
                    branchBladeTouched = false;
                    return;
                }

                branchBladeTouched = touched;
                if (touched)
                {
                    TryCreateBranchBlade();
                }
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
    /// bool入力には変換しない。
    /// </summary>
    protected override void OnValueInput(TriggerValueControl control, float value)
    {
        // マンティス中のTrigger/Grip Floatは専用仕様が未確定のため受け付けない。
        // Trigger値は有効化前の値を保持し、解除時に通常刃の長さへ戻す。
        if (coordinator != null && coordinator.IsMantisActive)
        {
            // Trigger Floatは使用中に反映しないが、解除後に戻す値として保持する。
            if (control == TriggerValueControl.Trigger)
                triggerValue = Mathf.Clamp01(value);
            return;
        }

        value = Mathf.Clamp01(value);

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
        coordinator = null;
        spawnConfigurationErrorLogged = false;
    }

    /// <summary>
    /// Coordinatorがマンティスを開始できるか確認する。
    /// 左右それぞれに通常刃があり、枝刃・投擲準備と競合していないことが条件。
    /// </summary>
    internal bool CanStartMantis =>
        IsRegistered &&
        IsSelected &&
        normalBladeInstance != null &&
        normalBladeInstance.activeInHierarchy &&
        bladeVisual != null &&
        bladeVisual.IsInitialized &&
        branchBladeInstance == null &&
        !branchBladeTouched &&
        !isThrowGripHeld &&
        throwScorpionInstance == null;

    /// <summary>
    /// マンティス中は通常刃を最大長にし、単独刃の攻撃判定を停止する。
    /// 解除時は現在保存されているTrigger Float値へ戻す。
    /// </summary>
    internal void SetMantisMode(bool active)
    {
        if (normalBladeInstance == null || bladeVisual == null)
            return;

        if (bladeAttack != null)
        {
            if (active)
            {
                bladeAttack.ResetAttackTracking();
                bladeAttack.enabled = false;
            }
            else
            {
                bladeAttack.enabled = true;
                bladeAttack.ResetAttackTracking();
            }
        }

        bladeVisual.SetNormalizedLength(active ? 1f : triggerValue);
    }

    // ==================================================
    // Normal Blade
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
        if (!IsRegistered || !IsSelected || !triggerTouched || normalBladeInstance != null)
            return;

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

        ResolveCoordinator();
        if (coordinator == null)
            return;

        GameObject instance = null;
        bool registeredWithCoordinator = false;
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
                Destroy(instance);
                LogSpawnConfigurationError(
                    "Scorpion: Failed to initialize the normal blade attack component.");
                return;
            }

            // Main/Subは独立した登録枠を使用する。左右同時生成を許可する。
            if (!coordinator.TryRegisterNormalBlade(this, Side, instance, visual))
            {
                Destroy(instance);
                LogSpawnConfigurationError(
                    $"Scorpion: A normal blade is already registered for this hand ({Side}).");
                return;
            }

            registeredWithCoordinator = true;
            DestroyLaunchedThrowScorpion();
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
            if (registeredWithCoordinator)
                coordinator.UnregisterNormalBlade(this, Side);
            Debug.LogException(exception, this);
        }
    }

    private void ApplyCurrentLength()
    {
        if (normalBladeInstance == null || bladeVisual == null)
            return;

        if (coordinator != null && coordinator.IsMantisActive)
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

        if (coordinator != null)
            coordinator.UnregisterNormalBlade(this, Side);
    }

    // ==================================================
    // Branch Blade
    // ==================================================

    private void TryCreateBranchBlade()
    {
        if (!IsRegistered || !IsSelected || !branchBladeTouched || branchBladeInstance != null)
            return;

        if (coordinator != null && coordinator.IsMantisActive)
            return;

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

        // 前方・外側の基準方向を作った後、キャラクターのローカル座標系で
        // 追加のEuler補正を適用する。左右どちらでも同じ調整値を使える。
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

            // BranchBladeは固定長。Visualは攻撃判定の根元・先端アンカー取得に使う。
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

            // Prefabのローカル長手方向を、肘の外側から前方へ向かう方向に合わせる。
            // 回転後もBladeBaseが肘の指定位置に残るよう、rootからの基準オフセットを補正する。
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

            // 新しい剣が生成されたため、同じ手で以前に投げて刺さっている投擲物を片付ける。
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
        if (!IsSelected || (coordinator != null && coordinator.IsMantisActive))
            return;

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
        if (throwScorpionInstance != null ||
            !IsSelected ||
            (coordinator != null && coordinator.IsMantisActive))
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

            // 新しい投擲剣を生成したため、同じ手の前回投擲物を破棄する。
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
            LogSpawnConfigurationError(
                "Scorpion: PlayerRoot is missing. Throw was canceled.");
            CancelHeldThrowScorpion();
            isThrowGripHeld = false;
            return;
        }

        // Asteroidと同じ方式で、現在のUnity実行中に一意なPlayerRoot InstanceIDをOwnerIdにする。
        // PlayerIdentityの仮debugOwnerIdは複数プレイヤーで重複するため使用しない。
        ulong ownerId = unchecked((ulong)(uint)PlayerRoot.GetInstanceID());

        // Prefabのモデル向き補正を維持しつつ、root.forwardだけを投擲方向へ合わせる。
        Vector3 launchDirection = launchVelocity.normalized;
        if (launchDirection.sqrMagnitude > 0.0001f)
        {
            Quaternion alignRotation =
                Quaternion.FromToRotation(throwScorpionInstance.transform.forward, launchDirection);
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

        // 発射後も所有参照を保持し、次の剣生成または選択解除時に破棄できるようにする。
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
