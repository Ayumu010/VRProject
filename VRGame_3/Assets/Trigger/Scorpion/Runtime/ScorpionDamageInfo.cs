using UnityEngine;

/// <summary>
/// スコーピオンの近接攻撃・投擲攻撃が対象へ渡す不変のダメージ情報。
/// </summary>
public readonly struct ScorpionDamageInfo
{
    public GameObject WeaponObject { get; }
    public Transform PlayerRoot { get; }
    public TriggerSide OwnerSide { get; }
    public Vector3 HitPoint { get; }
    public Vector3 HitDirection { get; }
    public float Damage { get; }
    public float SwingSpeed { get; }
    public bool IsThrownProjectile { get; }
    public Vector3 ProjectileVelocity { get; }

    /// <summary>従来の近接攻撃用コンストラクタ。既存呼び出しとの互換性を維持する。</summary>
    public ScorpionDamageInfo(
        GameObject weaponObject,
        Transform playerRoot,
        TriggerSide ownerSide,
        Vector3 hitPoint,
        Vector3 hitDirection,
        float damage,
        float swingSpeed)
        : this(
            weaponObject,
            playerRoot,
            ownerSide,
            hitPoint,
            hitDirection,
            damage,
            swingSpeed,
            false,
            Vector3.zero)
    {
    }

    /// <summary>投擲攻撃を含む完全なダメージ情報。</summary>
    public ScorpionDamageInfo(
        GameObject weaponObject,
        Transform playerRoot,
        TriggerSide ownerSide,
        Vector3 hitPoint,
        Vector3 hitDirection,
        float damage,
        float swingSpeed,
        bool isThrownProjectile,
        Vector3 projectileVelocity)
    {
        WeaponObject = weaponObject;
        PlayerRoot = playerRoot;
        OwnerSide = ownerSide;
        HitPoint = hitPoint;
        HitDirection = hitDirection;
        Damage = damage;
        SwingSpeed = swingSpeed;
        IsThrownProjectile = isThrownProjectile;
        ProjectileVelocity = projectileVelocity;
    }
}
