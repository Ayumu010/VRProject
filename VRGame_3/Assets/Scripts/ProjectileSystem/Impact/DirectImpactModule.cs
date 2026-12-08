using UnityEngine;

/// <summary>
/// 現行Asteroidと同じ通常命中処理。
/// 現段階ではShieldSurfaceへのダメージを担当する。
/// PlayerDamageHitboxとの接続はMeteor実装前のPhase 1で追加する。
/// </summary>
[CreateAssetMenu(
    fileName = "DirectImpact",
    menuName = "Game/Projectiles/Impact/Direct"
)]
public sealed class DirectImpactModule : ProjectileImpactModule
{
    public override IProjectileImpactRuntime CreateRuntime()
    {
        return new Runtime();
    }

    private sealed class Runtime : IProjectileImpactRuntime
    {
        public ProjectileImpactResponse OnImpact(
            ProjectileImpactContext context)
        {
            Collider otherCollider = context.CollisionInfo.OtherCollider;
            if (otherCollider == null)
                return ProjectileImpactResponse.Stop;

            ShieldSurface shield =
                otherCollider.GetComponentInParent<ShieldSurface>();

            if (shield != null)
            {
                shield.ReceiveProjectileHit(
                    context.ShieldDamage,
                    context.CollisionInfo.Self);
            }

            return ProjectileImpactResponse.Stop;
        }
    }
}
