using UnityEngine;

/// <summary>
/// 弾1種類の静的設定を保持するProfile。
/// 実行中の状態は保持せず、各ProjectileControllerがRuntime Moduleを生成する。
/// </summary>
[CreateAssetMenu(
    fileName = "ProjectileProfile",
    menuName = "Game/Projectiles/Projectile Profile"
)]
public sealed class ProjectileProfile : ScriptableObject
{
    [Header("Projectile")]
    [SerializeField]
    private GameObject projectilePrefab;

    [Header("Flight")]
    [SerializeField, Min(0.01f)]
    private float speed = 20f;

    [SerializeField, Min(0.01f)]
    private float lifetime = 5f;

    [SerializeField]
    private ProjectileFlightModule flightModule;

    [Header("Impact")]
    [SerializeField, Min(0f)]
    private float damage = 10f;

    [SerializeField, Min(0f)]
    private float shieldDamage = 10f;

    [SerializeField]
    private ProjectileImpactModule impactModule;

    [Header("Trion")]
    [SerializeField, Min(0f)]
    private float trionCost;

    public GameObject ProjectilePrefab => projectilePrefab;
    public float Speed => speed;
    public float Lifetime => lifetime;
    public ProjectileFlightModule FlightModule => flightModule;
    public float Damage => damage;
    public float ShieldDamage => shieldDamage;
    public ProjectileImpactModule ImpactModule => impactModule;
    public float TrionCost => trionCost;

    private void OnValidate()
    {
        speed = Mathf.Max(0.01f, speed);
        lifetime = Mathf.Max(0.01f, lifetime);
        damage = Mathf.Max(0f, damage);
        shieldDamage = Mathf.Max(0f, shieldDamage);
        trionCost = Mathf.Max(0f, trionCost);
    }
}
