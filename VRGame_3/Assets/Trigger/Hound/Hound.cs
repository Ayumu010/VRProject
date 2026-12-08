using UnityEngine;

/// <summary>
/// Asteroidと同じCube生成・分割・浮遊・散開操作を使用し、
/// 発射時にHoming Flight Profileへ差し替える。
/// </summary>
[CreateAssetMenu(
    fileName = "Hound",
    menuName = "Game/Triggers/Behaviours/Hound"
)]
public sealed class Hound : Asteroid
{
    [Header("Hound Projectile")]
    [SerializeField]
    private ProjectileProfile houndProjectileProfile;

    protected override ProjectileProfile ProjectileProfileForSpawn =>
        houndProjectileProfile != null
            ? houndProjectileProfile
            : base.ProjectileProfileForSpawn;
}
