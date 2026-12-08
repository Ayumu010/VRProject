using UnityEngine;

/// <summary>
/// Asteroidと同じCube生成・分割・浮遊・散開操作を使用し、
/// 発射時にViper用のWaypoint Flight Profileへ差し替える。
/// </summary>
[CreateAssetMenu(
    fileName = "Viper",
    menuName = "Game/Triggers/Behaviours/Viper"
)]
public sealed class Viper : Asteroid
{
    [Header("Viper Projectile")]
    [SerializeField]
    private ProjectileProfile viperProjectileProfile;

    protected override ProjectileProfile ProjectileProfileForSpawn =>
        viperProjectileProfile != null
            ? viperProjectileProfile
            : base.ProjectileProfileForSpawn;
}
