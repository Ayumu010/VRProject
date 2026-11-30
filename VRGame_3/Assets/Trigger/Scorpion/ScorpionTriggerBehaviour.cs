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

    [SerializeField, Min(0.1f)]
    private float throwFlightLifetime = 5f;

    [SerializeField, Min(0f)]
    private float throwSpinDegreesPerSecond = 720f;

    [SerializeField, Min(0f)]
    private float throwImpactDestroyDelay = 0.02f;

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

    [System.NonSerialized]
    private bool isThrowGripHeld;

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
    /// Trigger Touchは通常刃の生成・収納専用。
    /// Trigger Floatとは別入力経路で処理する。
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
    /// Trigger Floatは通常刃の長さ、Grip Floatは投擲スコーピオンに使用する。
    /// bool入力には変換しない。
    /// </summary>
    protected override void OnValueInput(TriggerValueControl control, float value)
    {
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
        gripValue = 0f;
        isThrowGripHeld = false;

        // 選択解除・強制入力解除では、保持中の投擲物を発射せずに破棄する。
        CancelHeldThrowScorpion();
        DestroyNormalBlade();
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

        CancelHeldThrowScorpion();
        DestroyNormalBlade();
        handPositionSamples.Clear();
        coordinator = null;
        spawnConfigurationErrorLogged = false;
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

    // ==================================================
    // Thrown Scorpion
    // ==================================================

    private void HandleThrowGripValue(float value)
    {
        if (!IsSelected)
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
        if (throwScorpionInstance != null || !IsSelected)
            return;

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
                    throwFlightLifetime,
                    throwSpinDegreesPerSecond,
                    throwImpactDestroyDelay))
            {
                instance.SetActive(false);
                Destroy(instance);
                LogSpawnConfigurationError(
                    "Scorpion: Failed to prepare ThrowScorpion.prefab for Rigidbody flight.");
                return;
            }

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

        // 発射後はBehaviourから所有参照を外す。弾は独立して飛翔・衝突・寿命管理を行う。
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
