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

    [Header("Debug")]
    [SerializeField]
    private bool logStateChanges;

    [SerializeField]
    private bool logDamageHits;

    // 以下はTriggerSlotManagerが生成した実行用ScriptableObjectインスタンスだけが保持する。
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

    protected override void OnRegistered()
    {
        ResolveCoordinator();
    }

    protected override void OnSelected()
    {
        ResolveCoordinator();

        if (logStateChanges)
            Debug.Log($"Scorpion selected: {Side}", this);
    }

    /// <summary>
    /// 通常刃の生成・収納はTriggerの静電Touchで行う。
    /// Trigger Floatの押し込み量とは別経路で扱う。
    /// </summary>
    protected override void OnTouchInput(TriggerTouchControl control, bool touched)
    {
        if (control != TriggerTouchControl.Trigger)
            return;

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
    }

    /// <summary>
    /// Trigger Floatの0-1を刀身長へマッピングする。
    /// boolのTrigger入力には変換しない。
    /// </summary>
    protected override void OnValueInput(TriggerValueControl control, float value)
    {
        if (control != TriggerValueControl.Trigger)
            return;

        triggerValue = Mathf.Clamp01(value);
        ApplyCurrentLength();
    }

    protected override void OnTick(float deltaTime)
    {
        if (!IsSelected)
            return;

        ApplyCurrentLength();
    }

    protected override void OnDeselected()
    {
        triggerTouched = false;
        DestroyNormalBlade();

        if (logStateChanges)
            Debug.Log($"Scorpion deselected: {Side}", this);
    }

    protected override void OnUnregistered()
    {
        triggerTouched = false;
        triggerValue = 0f;
        DestroyNormalBlade();
        coordinator = null;
        spawnConfigurationErrorLogged = false;
    }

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
            // アバター全体のScaleには触れず、Prefab自身の子階層Scaleを維持する。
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

            // MainとSubは別枠で登録する。反対側に通常刃があっても生成を拒否しない。
            if (!coordinator.TryRegisterNormalBlade(this, Side, instance, visual))
            {
                Destroy(instance);
                LogSpawnConfigurationError(
                    $"Scorpion: A normal blade is already registered for this hand ({Side}).");
                return;
            }

            registeredWithCoordinator = true;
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

    private void LogSpawnConfigurationError(string message)
    {
        if (spawnConfigurationErrorLogged)
            return;

        Debug.LogError(message, this);
        spawnConfigurationErrorLogged = true;
    }
}
