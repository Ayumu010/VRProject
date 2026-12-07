using UnityEngine;

/// <summary>
/// ダメージを受ける身体部位。
/// Mainは右手、Subは左手に対応する。
/// </summary>
public enum PlayerBodyPart
{
    Head,
    Torso,
    LeftHand,
    RightHand,
    LeftFoot,
    RightFoot
}

/// <summary>
/// 手を使うトリガー側の要求精度。
/// </summary>
public enum PlayerHandUsage
{
    /// <summary>通常の入力。手の損傷が極端に大きい場合のみ制限。</summary>
    BasicTrigger,

    /// <summary>細かな操作を必要とするトリガー。</summary>
    PrecisionTrigger,

    /// <summary>弧月など、武器を保持する操作。</summary>
    WeaponGrip
}

/// <summary>
/// トリガー入力自体に必要な操作精度。
/// 実際の武器保持制限とは独立している。
/// </summary>
public enum PlayerTriggerUsage
{
    BasicTrigger,
    PrecisionTrigger
}

public enum PlayerDeathReason
{
    None,
    HealthDepleted,
    TrionDepleted,
    VitalPointHit
}

/// <summary>
/// 武器側から共通のプレイヤー損傷管理へ渡すダメージ情報。
/// </summary>
public readonly struct PlayerDamageRequest
{
    public PlayerBodyPart BodyPart { get; }
    public float Damage { get; }
    public bool IsVitalPoint { get; }
    public Vector3 HitPoint { get; }
    public Vector3 HitDirection { get; }
    public Transform AttackerRoot { get; }

    public PlayerDamageRequest(
        PlayerBodyPart bodyPart,
        float damage,
        bool isVitalPoint,
        Vector3 hitPoint,
        Vector3 hitDirection,
        Transform attackerRoot)
    {
        BodyPart = bodyPart;
        Damage = damage;
        IsVitalPoint = isVitalPoint;
        HitPoint = hitPoint;
        HitDirection = hitDirection;
        AttackerRoot = attackerRoot;
    }
}

/// <summary>
/// 部位ごとの耐久値・損傷率を保持するシリアライズ可能な状態。
/// </summary>
[System.Serializable]
public sealed class PlayerBodyPartStatus
{
    [SerializeField]
    private PlayerBodyPart bodyPart;

    [SerializeField, Min(1f)]
    private float maxDurability = 100f;

    [SerializeField, Min(0f)]
    private float accumulatedDamage;

    [SerializeField, Range(0.01f, 1f)]
    private float disabledAtDamageRatio = 0.8f;

    public PlayerBodyPart BodyPart => bodyPart;
    public float MaxDurability => Mathf.Max(1f, maxDurability);
    public float AccumulatedDamage => accumulatedDamage;
    public float RemainingDurability => Mathf.Max(0f, MaxDurability - accumulatedDamage);
    public float DamageRatio => Mathf.Clamp01(accumulatedDamage / MaxDurability);
    public bool IsDisabled => DamageRatio >= disabledAtDamageRatio;

    public PlayerBodyPartStatus()
    {
        bodyPart = PlayerBodyPart.Torso;
        maxDurability = 100f;
        accumulatedDamage = 0f;
        disabledAtDamageRatio = 0.8f;
    }

    public PlayerBodyPartStatus(
        PlayerBodyPart part,
        float durability,
        float disableRatio)
    {
        bodyPart = part;
        maxDurability = Mathf.Max(1f, durability);
        accumulatedDamage = 0f;
        disabledAtDamageRatio = Mathf.Clamp(disableRatio, 0.01f, 1f);
    }

    public void ApplyDamage(float damage)
    {
        if (float.IsNaN(damage) || float.IsInfinity(damage))
            return;

        accumulatedDamage = Mathf.Clamp(
            accumulatedDamage + Mathf.Max(0f, damage),
            0f,
            MaxDurability);
    }

    public void Restore()
    {
        accumulatedDamage = 0f;
    }

    public void Validate()
    {
        maxDurability = Mathf.Max(1f, maxDurability);
        accumulatedDamage = Mathf.Clamp(accumulatedDamage, 0f, maxDurability);
        disabledAtDamageRatio = Mathf.Clamp(disabledAtDamageRatio, 0.01f, 1f);
    }
}
