using System.Collections.Generic;
using UnityEngine;

/// <summary>
/// Gimlet-style high-penetration hit runtime.
/// Each damage group is affected once; the projectile continues through hitboxes
/// until the configured number of unique targets has been hit. Shields and solid
/// world geometry still stop the projectile.
/// </summary>
[CreateAssetMenu(
    fileName = "GimletImpact",
    menuName = "Game/Projectiles/Impact/Gimlet Penetrating")]
public sealed class GimletImpactModule : ProjectileImpactModule
{
    [SerializeField, Min(1)]
    [Tooltip("Maximum number of unique damage targets this projectile can penetrate.")]
    private int maximumPenetratedTargets = 3;

    public override IProjectileImpactRuntime CreateRuntime()
    {
        return new Runtime(Mathf.Max(1, maximumPenetratedTargets));
    }

    private sealed class Runtime : IProjectileImpactRuntime
    {
        private readonly int maximumTargets;
        private readonly HashSet<Object> hitTargets = new HashSet<Object>();

        public Runtime(int maximumTargets)
        {
            this.maximumTargets = maximumTargets;
        }

        public ProjectileImpactResponse OnImpact(ProjectileImpactContext context)
        {
            Collider other = context.CollisionInfo.OtherCollider;
            if (other == null)
                return ProjectileImpactResponse.Stop;

            ShieldSurface shield = other.GetComponentInParent<ShieldSurface>();
            if (shield != null)
            {
                shield.ReceiveProjectileHit(
                    context.ShieldDamage,
                    context.CollisionInfo.Self);
                return ProjectileImpactResponse.Stop;
            }

            IProjectileDamageReceiver receiver = FindDamageReceiver(other);
            if (receiver != null)
            {
                Component receiverComponent = receiver as Component;
                if (receiverComponent == null)
                    return ProjectileImpactResponse.Continue;

                IProjectileDamageReceiverTarget grouped =
                    receiver as IProjectileDamageReceiverTarget;

                Object groupKey = grouped != null
                    ? grouped.ProjectileDamageGroupKey
                    : receiverComponent;

                if (groupKey == null)
                    groupKey = receiverComponent;

                if (hitTargets.Add(groupKey))
                {
                    Vector3 direction = context.Projectile != null
                        ? context.Projectile.ImpactDirection
                        : Vector3.zero;

                    receiver.ReceiveProjectileDamage(
                        new ProjectileDamageInfo(
                            context.Damage,
                            context.OwnerRoot,
                            context.HitPoint,
                            direction));

                    if (hitTargets.Count >= maximumTargets)
                        return ProjectileImpactResponse.Stop;
                }

                return ProjectileImpactResponse.Continue;
            }

            // Unknown trigger volumes are not solid surfaces; keep travelling.
            return other.isTrigger
                ? ProjectileImpactResponse.Continue
                : ProjectileImpactResponse.Stop;
        }

        private static IProjectileDamageReceiver FindDamageReceiver(Collider target)
        {
            MonoBehaviour[] components =
                target.GetComponentsInParent<MonoBehaviour>(true);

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
