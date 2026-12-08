using UnityEngine;

/// <summary>
/// Asteroidと同じCube生成・分割・浮遊・散開操作を使用し、
/// 発射時のProjectileProfileだけをMeteor用に差し替える。
/// </summary>
[CreateAssetMenu(
    fileName = "Meteor",
    menuName = "Game/Triggers/Behaviours/Meteor"
)]
public sealed class Meteor : Asteroid
{
    [Header("Meteor Projectile")]
    [SerializeField]
    private ProjectileProfile meteorProjectileProfile;

    protected override ProjectileProfile ProjectileProfileForSpawn =>
        meteorProjectileProfile != null
            ? meteorProjectileProfile
            : base.ProjectileProfileForSpawn;
}
