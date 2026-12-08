using UnityEngine;

/// <summary>
/// ProjectileCollisionSystemがReceiverへ通知する接触情報。
/// Point / Normal / SelfColliderは、通知を受け取るProjectile側を基準にする。
/// </summary>
public readonly struct ProjectileCollisionInfo
{
    /// <summary>接触を検知した側のシステム。</summary>
    public ProjectileCollisionSystem Self { get; }

    /// <summary>接触を検知した側のCollider。</summary>
    public Collider SelfCollider { get; }

    /// <summary>接触相手側のCollider。</summary>
    public Collider OtherCollider { get; }

    /// <summary>相手が弾なら相手側のシステム。弾以外ならnull。</summary>
    public ProjectileCollisionSystem OtherProjectile { get; }

    /// <summary>接触相手のGameObject。</summary>
    public GameObject OtherObject =>
        OtherCollider != null ? OtherCollider.gameObject : null;

    /// <summary>ワールド空間の接触位置。</summary>
    public Vector3 Point { get; }

    /// <summary>接触法線。相手側Projectileへの通知時は反転する。</summary>
    public Vector3 Normal { get; }

    public bool IsOtherProjectile => OtherProjectile != null;

    /// <summary>
    /// 旧呼び出しとの互換用。
    /// 新しい衝突処理では、接触点と法線を渡すコンストラクターを使用する。
    /// </summary>
    internal ProjectileCollisionInfo(
        ProjectileCollisionSystem self,
        Collider otherCollider,
        ProjectileCollisionSystem otherProjectile)
        : this(
            self,
            null,
            otherCollider,
            otherProjectile,
            otherCollider != null ? otherCollider.bounds.ClosestPoint(
                self != null ? self.transform.position : otherCollider.bounds.center) : Vector3.zero,
            Vector3.zero)
    {
    }

    internal ProjectileCollisionInfo(
        ProjectileCollisionSystem self,
        Collider selfCollider,
        Collider otherCollider,
        ProjectileCollisionSystem otherProjectile,
        Vector3 point,
        Vector3 normal)
    {
        Self = self;
        SelfCollider = selfCollider;
        OtherCollider = otherCollider;
        OtherProjectile = otherProjectile;
        Point = point;
        Normal = normal;
    }

    public bool TryGetOtherOwnerId(out ulong ownerId)
    {
        if (OtherProjectile != null && OtherProjectile.IsInitialized)
        {
            ownerId = OtherProjectile.OwnerId;
            return true;
        }

        ownerId = default;
        return false;
    }
}
