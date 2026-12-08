using UnityEngine;

/// <summary>
/// 1発のProjectileに属する飛翔Runtime用コンテキスト。
/// Profileは共有設定、RigidbodyやOwnerはProjectileごとの実行状態。
/// </summary>
public readonly struct ProjectileRuntimeContext
{
    public ProjectileController Controller { get; }
    public Rigidbody Rigidbody { get; }
    public Transform Transform { get; }
    public ProjectileProfile Profile { get; }
    public ProjectileCollisionSystem CollisionSystem { get; }
    public ulong OwnerId { get; }
    public Transform OwnerRoot { get; }

    public ProjectileRuntimeContext(
        ProjectileController controller,
        Rigidbody rigidbody,
        Transform transform,
        ProjectileProfile profile,
        ProjectileCollisionSystem collisionSystem)
    {
        Controller = controller;
        Rigidbody = rigidbody;
        Transform = transform;
        Profile = profile;
        CollisionSystem = collisionSystem;
        OwnerId = collisionSystem != null ? collisionSystem.OwnerId : 0UL;
        OwnerRoot = collisionSystem != null ? collisionSystem.OwnerRoot : null;
    }
}

/// <summary>
/// 1発のProjectileに属する命中Runtime用コンテキスト。
/// </summary>
public readonly struct ProjectileImpactContext
{
    public ProjectileController Projectile { get; }
    public ProjectileProfile Profile { get; }
    public ProjectileCollisionInfo CollisionInfo { get; }
    public ulong OwnerId { get; }
    public Transform OwnerRoot { get; }
    public float Damage { get; }
    public float ShieldDamage { get; }

    public Vector3 HitPoint => CollisionInfo.Point;
    public Vector3 HitNormal => CollisionInfo.Normal;

    public ProjectileImpactContext(
        ProjectileController projectile,
        ProjectileProfile profile,
        ProjectileCollisionInfo collisionInfo,
        ulong ownerId,
        Transform ownerRoot,
        float damage,
        float shieldDamage)
    {
        Projectile = projectile;
        Profile = profile;
        CollisionInfo = collisionInfo;
        OwnerId = ownerId;
        OwnerRoot = ownerRoot;
        Damage = damage;
        ShieldDamage = shieldDamage;
    }
}
