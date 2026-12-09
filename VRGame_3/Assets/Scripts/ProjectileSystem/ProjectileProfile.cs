
using UnityEngine;

/// <summary>
/// 弾1種類の静的設定を保持するProfile。
/// CompositeProjectileProfileが組み合わせ元の設定を解決できるよう、取得プロパティはvirtualにする。
/// 実行中の状態は保持せず、各ProjectileControllerがRuntime Moduleを生成する。
/// </summary>
[CreateAssetMenu(
    fileName = "ProjectileProfile",
    menuName = "Game/Projectiles/Projectile Profile"
)]
public class ProjectileProfile : ScriptableObject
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
    [Tooltip("キューブの新規生成時にだけ消費する。発射・分割・合成では追加消費しない。")]
    private float trionCost;

    public virtual GameObject ProjectilePrefab => projectilePrefab;
    public virtual float Speed => speed;
    public virtual float Lifetime => lifetime;
    public virtual ProjectileFlightModule FlightModule => flightModule;
    public virtual float Damage => damage;
    public virtual float ShieldDamage => shieldDamage;
    public virtual ProjectileImpactModule ImpactModule => impactModule;
    public virtual float TrionCost => trionCost;

    protected virtual void OnValidate()
    {
        speed = Mathf.Max(0.01f, speed);
        lifetime = Mathf.Max(0.01f, lifetime);
        damage = Mathf.Max(0f, damage);
        shieldDamage = Mathf.Max(0f, shieldDamage);
        trionCost = Mathf.Max(0f, trionCost);
    }
}
