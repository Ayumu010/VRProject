using System;
using System.Collections.Generic;
using UnityEngine;

/// <summary>
/// プレイヤー全身のトリオン残量と、部位ごとの損傷状態を管理する。
///
/// 全身HP・全身トリオン・部位ごとの耐久値を独立して管理する。
/// 1回の通常被弾で、対象部位の耐久値、全身HP、全身トリオンがそれぞれ減少する。
/// 旧IPlayerHealthのMaxHealth / CurrentHealth APIも維持する。
/// </summary>
[DisallowMultipleComponent]
public sealed class PlayerHealth : MonoBehaviour, IPlayerDamageSystem
{
    [Header("Global HP and Trion")]
    [SerializeField, Min(1f)]
    [Tooltip("全身HPの最大値。")]
    private float maxHealth = 100f;

    [SerializeField, Min(1f)]
    [Tooltip("全身トリオンの最大値。")]
    private float maxTrion = 100f;

    [SerializeField, Min(0f)]
    [Tooltip("ゲーム開始時のトリオン残量。最大値を超える場合は最大値に丸める。")]
    private float startingTrion = 100f;

    [Header("Debug")]
    [SerializeField]
    [Tooltip("デバッグ専用。ONにするとトリオンを消費せず、被弾でもトリオンが減らない。トリオン枯渇後の死亡は解除しないため、死亡前に有効化すること。")]
    private bool debugInfiniteTrion = false;

    [SerializeField, Min(0f)]
    [Tooltip("受けたHPダメージに対して消費するトリオン量の倍率。通常は1。")]
    private float trionCostMultiplier = 1f;

    [Header("Body Part Durability")]
    [SerializeField]
    private PlayerBodyPartStatus[] bodyParts =
    {
        new PlayerBodyPartStatus(PlayerBodyPart.Head, 100f, 1f),
        new PlayerBodyPartStatus(PlayerBodyPart.Torso, 100f, 1f),
        new PlayerBodyPartStatus(PlayerBodyPart.LeftHand, 60f, 0.8f),
        new PlayerBodyPartStatus(PlayerBodyPart.RightHand, 60f, 0.8f),
        new PlayerBodyPartStatus(PlayerBodyPart.LeftFoot, 80f, 0.8f),
        new PlayerBodyPartStatus(PlayerBodyPart.RightFoot, 80f, 0.8f)
    };

    [Header("Hand Restriction Thresholds")]
    [SerializeField, Range(0.01f, 1f)]
    [Tooltip("この損傷率以上で通常トリガー入力も使用不可。")]
    private float basicTriggerDisableRatio = 0.95f;

    [SerializeField, Range(0.01f, 1f)]
    [Tooltip("この損傷率以上で精密操作を必要とするトリガーを使用不可。")]
    private float precisionTriggerDisableRatio = 0.5f;

    [SerializeField, Range(0.01f, 1f)]
    [Tooltip("この損傷率以上で弧月などの武器保持を使用不可。")]
    private float weaponGripDisableRatio = 0.75f;

    [Header("Movement Injury")]
    [SerializeField, Range(0f, 0.5f)]
    [Tooltip("左右の足が両方とも完全損傷した場合に減少する移動速度割合。")]
    private float movementPenaltyPerFoot = 0.35f;

    private readonly Dictionary<PlayerBodyPart, PlayerBodyPartStatus> partLookup =
        new Dictionary<PlayerBodyPart, PlayerBodyPartStatus>(6);

    private float currentHealth;
    private float currentTrion;
    private bool initialized;
    private bool isDead;

    public float MaxHealth => maxHealth;
    public float CurrentHealth => currentHealth;
    public float HealthRatio => maxHealth > 0f ? currentHealth / maxHealth : 0f;
    public bool IsDead => isDead;

    public float MaxTrion => maxTrion;

    // 無制限モード中は最大値を表示上の残量として返す。
    public float CurrentTrion => debugInfiniteTrion ? maxTrion : currentTrion;

    public float TrionRatio =>
        debugInfiniteTrion
            ? 1f
            : maxTrion > 0f ? currentTrion / maxTrion : 0f;

    public bool IsTrionInfinite => debugInfiniteTrion;
    
    public PlayerDeathReason DeathReason { get; private set; }

    public float MovementSpeedMultiplier => CalculateMovementSpeedMultiplier();

    /// <summary>全身HPの変更。引数は現在HP、最大HP。</summary>
    public event Action<float, float> HealthChanged;

    /// <summary>トリオン残量の変更。引数は現在量、最大量。</summary>
    public event Action<float, float> TrionChanged;

    /// <summary>部位の損傷変更。引数は部位、損傷率、残耐久値。</summary>
    public event Action<PlayerBodyPart, float, float> PartDamageChanged;
    public event Action<PlayerBodyPart> PartDisabled;
    public event Action<PlayerBodyPart> PartRecovered;

    public event Action<PlayerDamageRequest> DamageApplied;
    public event Action Died;
    public event Action Respawned;
    public event Action HealthRestored;

    private void Awake()
    {
        Initialize();
    }

    private void Initialize()
    {
        if (initialized)
            return;

        maxHealth = Mathf.Max(1f, maxHealth);
        maxTrion = Mathf.Max(1f, maxTrion);
        startingTrion = Mathf.Clamp(startingTrion, 0f, maxTrion);

        BuildPartLookup();

        currentHealth = maxHealth;
        currentTrion = debugInfiniteTrion ? maxTrion : startingTrion;

        isDead = !debugInfiniteTrion && currentTrion <= 0f;
        DeathReason = isDead
            ? PlayerDeathReason.TrionDepleted
            : PlayerDeathReason.None;
        initialized = true;
    }

    private void EnsureInitialized()
    {
        if (!initialized)
            Initialize();
    }

    /// <summary>
    /// トリオンを消費する。
    /// 不足している場合は消費せずfalseを返す。
    /// </summary>
    public bool TryConsumeTrion(float amount)
    {
        EnsureInitialized();

        if (isDead ||
            float.IsNaN(amount) ||
            float.IsInfinity(amount) ||
            amount < 0f)
        {
            return false;
        }

        if (amount <= 0f)
            return true;

        // デバッグ無制限モードでは消費を行わない。
        if (debugInfiniteTrion)
            return true;

        // 不足している場合は何も変更しない
        if (currentTrion < amount)
            return false;

        float previousTrion = currentTrion;

        currentTrion = Mathf.Max(
            0f,
            currentTrion - amount
        );

        if (!Mathf.Approximately(previousTrion, currentTrion))
        {
            TrionChanged?.Invoke(
                currentTrion,
                maxTrion
            );
        }

        // トリオンが尽きた場合は既存の死亡仕様に合わせる
        if (currentTrion <= 0f && !isDead)
        {
            DeathReason = PlayerDeathReason.TrionDepleted;
            isDead = true;

            Died?.Invoke();
        }

        return true;
    }

    private void BuildPartLookup()
    {
        partLookup.Clear();

        List<PlayerBodyPartStatus> normalized =
            new List<PlayerBodyPartStatus>(6);

        if (bodyParts != null)
        {
            for (int i = 0; i < bodyParts.Length; i++)
            {
                PlayerBodyPartStatus status = bodyParts[i];
                if (status == null || partLookup.ContainsKey(status.BodyPart))
                    continue;

                status.Validate();
                partLookup.Add(status.BodyPart, status);
                normalized.Add(status);
            }
        }

        foreach (PlayerBodyPart part in Enum.GetValues(typeof(PlayerBodyPart)))
        {
            if (partLookup.ContainsKey(part))
                continue;

            PlayerBodyPartStatus created = CreateDefaultPartStatus(part);
            partLookup.Add(part, created);
            normalized.Add(created);
        }

        bodyParts = normalized.ToArray();
    }

    private static PlayerBodyPartStatus CreateDefaultPartStatus(PlayerBodyPart part)
    {
        switch (part)
        {
            case PlayerBodyPart.LeftHand:
            case PlayerBodyPart.RightHand:
                return new PlayerBodyPartStatus(part, 60f, 0.8f);

            case PlayerBodyPart.LeftFoot:
            case PlayerBodyPart.RightFoot:
                return new PlayerBodyPartStatus(part, 80f, 0.8f);

            default:
                return new PlayerBodyPartStatus(part, 100f, 1f);
        }
    }

    private PlayerBodyPartStatus GetPartStatus(PlayerBodyPart part)
    {
        EnsureInitialized();

        if (partLookup.TryGetValue(part, out PlayerBodyPartStatus status))
            return status;

        return null;
    }

    /// <summary>
    /// 旧APIとの互換性用。
    /// 部位情報のないダメージは胴体への通常ダメージとして扱う。
    /// </summary>
    public bool ApplyDamage(float damage)
    {
        return ApplyDamage(new PlayerDamageRequest(
            PlayerBodyPart.Torso,
            damage,
            false,
            Vector3.zero,
            Vector3.zero,
            null));
    }

    /// <summary>
    /// 指定された部位に損傷を与え、同時に全身HPとトリオンを消費する。
    /// 頭部または急所への命中は即死扱い。
    /// </summary>
    public bool ApplyDamage(PlayerDamageRequest request)
    {
        EnsureInitialized();

        if (isDead ||
            float.IsNaN(request.Damage) ||
            float.IsInfinity(request.Damage) ||
            request.Damage <= 0f)
        {
            return false;
        }

        PlayerBodyPartStatus status = GetPartStatus(request.BodyPart);
        if (status == null)
            return false;

        float previousHealth = currentHealth;
        float previousTrion = currentTrion;
        bool wasDisabled = status.IsDisabled;

        status.ApplyDamage(request.Damage);

        bool isVitalHit =
            request.IsVitalPoint ||
            request.BodyPart == PlayerBodyPart.Head;

        if (isVitalHit)
        {
            currentHealth = 0f;

            if (!debugInfiniteTrion)
                currentTrion = 0f;

            DeathReason = PlayerDeathReason.VitalPointHit;
        }
        else
        {
            // HPは通常通り減少する。
            currentHealth = Mathf.Clamp(
                currentHealth - request.Damage,
                0f,
                maxHealth);

            // 無制限モード中は被弾によるトリオン減少を行わない。
            if (!debugInfiniteTrion)
            {
                float trionDamage = request.Damage * trionCostMultiplier;

                currentTrion = Mathf.Clamp(
                    currentTrion - trionDamage,
                    0f,
                    maxTrion);
            }

            if (currentHealth <= 0f ||
                (!debugInfiniteTrion && currentTrion <= 0f))
            {
                DeathReason = currentHealth <= 0f
                    ? PlayerDeathReason.HealthDepleted
                    : PlayerDeathReason.TrionDepleted;
            }
        }

        PartDamageChanged?.Invoke(
            request.BodyPart,
            status.DamageRatio,
            status.RemainingDurability);

        if (!wasDisabled && status.IsDisabled)
            PartDisabled?.Invoke(request.BodyPart);

        DamageApplied?.Invoke(request);

        if (!Mathf.Approximately(previousHealth, currentHealth))
            HealthChanged?.Invoke(currentHealth, maxHealth);

        if (!Mathf.Approximately(previousTrion, currentTrion))
            TrionChanged?.Invoke(currentTrion, maxTrion);

        if ((currentHealth <= 0f ||
                   (!debugInfiniteTrion && currentTrion <= 0f)) && !isDead)
        {
            isDead = true;
            Died?.Invoke();
        }

        return true;
    }

    public float GetPartDamageRatio(PlayerBodyPart part)
    {
        PlayerBodyPartStatus status = GetPartStatus(part);
        return status != null ? status.DamageRatio : 0f;
    }

    public bool IsPartDisabled(PlayerBodyPart part)
    {
        PlayerBodyPartStatus status = GetPartStatus(part);
        return status != null && status.IsDisabled;
    }

    /// <summary>
    /// Main=右手、Sub=左手。損傷率から入力操作の可否を返す。
    /// </summary>
    public bool CanUseHand(TriggerSide side, PlayerHandUsage usage)
    {
        EnsureInitialized();

        if (isDead)
            return false;

        PlayerBodyPart part = side == TriggerSide.Main
            ? PlayerBodyPart.RightHand
            : PlayerBodyPart.LeftHand;

        float ratio = GetPartDamageRatio(part);
        float limit;

        switch (usage)
        {
            case PlayerHandUsage.PrecisionTrigger:
                limit = precisionTriggerDisableRatio;
                break;

            case PlayerHandUsage.WeaponGrip:
                limit = weaponGripDisableRatio;
                break;

            default:
                limit = basicTriggerDisableRatio;
                break;
        }

        return ratio < limit;
    }

    /// <summary>
    /// トリガーごとの要求精度に基づいて入力を許可する。
    /// 武器を実際に保持できるかどうかは別途CanGripWeaponで判定する。
    /// </summary>
    public bool CanUseTrigger(
        TriggerSide side,
        PlayerTriggerUsage usage)
    {
        PlayerHandUsage handUsage =
            usage == PlayerTriggerUsage.PrecisionTrigger
                ? PlayerHandUsage.PrecisionTrigger
                : PlayerHandUsage.BasicTrigger;

        return CanUseHand(side, handUsage);
    }

    public float GetHandControlMultiplier(TriggerSide side)
    {
        PlayerBodyPart part = side == TriggerSide.Main
            ? PlayerBodyPart.RightHand
            : PlayerBodyPart.LeftHand;

        return Mathf.Clamp01(1f - GetPartDamageRatio(part) * 0.85f);
    }

    public bool CanGripWeapon(TriggerSide side)
    {
        return CanUseHand(side, PlayerHandUsage.WeaponGrip);
    }

    private float CalculateMovementSpeedMultiplier()
    {
        float leftDamage = GetPartDamageRatio(PlayerBodyPart.LeftFoot);
        float rightDamage = GetPartDamageRatio(PlayerBodyPart.RightFoot);

        float penalty =
            (leftDamage + rightDamage) * movementPenaltyPerFoot;

        return Mathf.Clamp01(1f - penalty);
    }

    /// <summary>
    /// トリオンと全身の部位耐久値を最大まで戻す。
    /// </summary>
    public void RestoreToFull()
    {
        EnsureInitialized();

        bool wasDead = isDead;
        float previousHealth = currentHealth;
        float previousTrion = currentTrion;

        foreach (PlayerBodyPartStatus status in bodyParts)
        {
            if (status == null)
                continue;

            bool wasDisabled = status.IsDisabled;
            status.Restore();

            if (wasDisabled)
                PartRecovered?.Invoke(status.BodyPart);

            PartDamageChanged?.Invoke(
                status.BodyPart,
                status.DamageRatio,
                status.RemainingDurability);
        }

        currentHealth = maxHealth;
        currentTrion = maxTrion;
        isDead = false;
        DeathReason = PlayerDeathReason.None;

        if (!Mathf.Approximately(previousHealth, currentHealth))
            HealthChanged?.Invoke(currentHealth, maxHealth);

        if (!Mathf.Approximately(previousTrion, currentTrion))
            TrionChanged?.Invoke(currentTrion, maxTrion);

        HealthRestored?.Invoke();

        if (wasDead)
            Respawned?.Invoke();
    }

    private void OnValidate()
    {
        maxHealth = Mathf.Max(1f, maxHealth);
        maxTrion = Mathf.Max(1f, maxTrion);
        startingTrion = Mathf.Clamp(startingTrion, 0f, maxTrion);
        trionCostMultiplier = Mathf.Max(0f, trionCostMultiplier);
        basicTriggerDisableRatio = Mathf.Clamp(basicTriggerDisableRatio, 0.01f, 1f);
        precisionTriggerDisableRatio = Mathf.Clamp(precisionTriggerDisableRatio, 0.01f, 1f);
        weaponGripDisableRatio = Mathf.Clamp(weaponGripDisableRatio, 0.01f, 1f);
        movementPenaltyPerFoot = Mathf.Clamp(movementPenaltyPerFoot, 0f, 0.5f);

        if (bodyParts != null)
        {
            for (int i = 0; i < bodyParts.Length; i++)
                bodyParts[i]?.Validate();
        }
    }
}
