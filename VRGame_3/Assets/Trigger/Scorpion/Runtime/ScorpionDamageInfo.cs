using UnityEngine;

/// <summary>
/// スコーピオンの近接攻撃が対象へ渡す不変のダメージ情報。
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

    public ScorpionDamageInfo(
        GameObject weaponObject,
        Transform playerRoot,
        TriggerSide ownerSide,
        Vector3 hitPoint,
        Vector3 hitDirection,
        float damage,
        float swingSpeed)
    {
        WeaponObject = weaponObject;
        PlayerRoot = playerRoot;
        OwnerSide = ownerSide;
        HitPoint = hitPoint;
        HitDirection = hitDirection;
        Damage = damage;
        SwingSpeed = swingSpeed;
    }
}
