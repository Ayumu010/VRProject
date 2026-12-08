using UnityEngine;

/// <summary>
/// Rigidbodyの速度を一定方向に設定する基本直進Module。
/// </summary>
[CreateAssetMenu(
    fileName = "StraightFlight",
    menuName = "Game/Projectiles/Flight/Straight"
)]
public sealed class StraightFlightModule : ProjectileFlightModule
{
    public override IProjectileFlightRuntime CreateRuntime()
    {
        // ScriptableObject内にRuntime状態を持たせず、発射ごとに生成する。
        return new Runtime();
    }

    private sealed class Runtime : IProjectileFlightRuntime
    {
        public void Initialize(
            ProjectileRuntimeContext context,
            Vector3 initialDirection)
        {
            if (context.Rigidbody == null || context.Profile == null)
                return;

            context.Rigidbody.linearVelocity =
                initialDirection.normalized * context.Profile.Speed;
        }

        public void FixedTick(
            ProjectileRuntimeContext context,
            float deltaTime)
        {
            // 直進中は速度を変えない。
        }
    }
}
