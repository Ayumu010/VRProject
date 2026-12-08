using UnityEngine;

/// <summary>
/// Projectileの通常命中処理。
/// ShieldSurfaceを優先し、それ以外ではIProjectileDamageReceiverへダメージを渡す。
/// ダメージ受信機能を持たないTrigger Colliderは通過する。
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

            // ShieldはPlayer Hitboxより先に処理し、貫通させない。
            ShieldSurface shield =
                otherCollider.GetComponentInParent<ShieldSurface>();

            if (shield != null)
            {
                shield.ReceiveProjectileHit(
                    context.ShieldDamage,
                    context.CollisionInfo.Self);

                return ProjectileImpactResponse.Stop;
            }

            IProjectileDamageReceiver receiver =
                FindDamageReceiver(otherCollider);

            if (receiver != null)
            {
                Vector3 hitDirection = context.Projectile != null
                    ? context.Projectile.ImpactDirection
                    : Vector3.zero;

                receiver.ReceiveProjectileDamage(
                    new ProjectileDamageInfo(
                        context.Damage,
                        context.OwnerRoot,
                        context.HitPoint,
                        hitDirection));

                return ProjectileImpactResponse.Stop;
            }

            // PlayerDamageHitboxRigなどの被弾Trigger以外は通過させる。
            // 通常Collider（壁・床など）は従来どおり弾を停止させる。
            return otherCollider.isTrigger
                ? ProjectileImpactResponse.Continue
                : ProjectileImpactResponse.Stop;
        }

        private static IProjectileDamageReceiver FindDamageReceiver(
            Collider targetCollider)
        {
            if (targetCollider == null)
                return null;

            MonoBehaviour[] components =
                targetCollider.GetComponentsInParent<MonoBehaviour>(true);

            for (int i = 0; i < components.Length; i++)
            {
                MonoBehaviour component = components[i];
                if (component == null || !component.isActiveAndEnabled)
                    continue;

                if (component is IProjectileDamageReceiver receiver)
                    return receiver;
            }

            return null;
        }
    }
}
