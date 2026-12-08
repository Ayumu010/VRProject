using UnityEngine;

/// <summary>
/// 2種類のProjectileProfileから、飛翔特性を1つ、命中特性を1つ選んで合成するProfile。
/// Rigidbodyを同時に操作するFlight Moduleを複数実行しないため、Flightは必ず片方だけを使う。
/// Impactも1つだけ選択し、同一命中に複数のDamage処理が重複することを避ける。
/// </summary>
[CreateAssetMenu(
    fileName = "CompositeProjectileProfile",
    menuName = "Game/Projectiles/Composite Projectile Profile"
)]
public sealed class CompositeProjectileProfile : ProjectileProfile
{
    public enum ProfileSource
    {
        Primary = 0,
        Secondary = 1
    }

    [Header("Composition Sources")]
    [SerializeField]
    [Tooltip("1つ目の弾Profile。例：Houndの追尾特性。")]
    private ProjectileProfile primaryProfile;

    [SerializeField]
    [Tooltip("2つ目の弾Profile。例：Meteorの爆発特性。")]
    private ProjectileProfile secondaryProfile;

    [Header("Selected Properties")]
    [SerializeField]
    [Tooltip("Projectile Prefab・Speed・Lifetime・Flight ModuleをどちらのProfileから取得するか。")]
    private ProfileSource flightSource = ProfileSource.Primary;

    [SerializeField]
    [Tooltip("Impact Module・Damage・Shield DamageをどちらのProfileから取得するか。")]
    private ProfileSource impactSource = ProfileSource.Secondary;

    [Header("Composition Tuning")]
    [SerializeField, Min(0f)]
    [Tooltip("合成時に追加するTrion Cost。元Profile 2つのTrion Costは自動で合算される。")]
    private float additionalTrionCost;

    [SerializeField, Min(0f)]
    private float damageMultiplier = 1f;

    [SerializeField, Min(0f)]
    private float shieldDamageMultiplier = 1f;

    private ProjectileProfile FlightProfile =>
        ResolveSource(
            flightSource == ProfileSource.Primary
                ? primaryProfile
                : secondaryProfile);

    private ProjectileProfile ImpactProfile =>
        ResolveSource(
            impactSource == ProfileSource.Primary
                ? primaryProfile
                : secondaryProfile);

    private ProjectileProfile ResolveSource(ProjectileProfile source)
    {
        // Nested composites are deliberately unsupported; guard at runtime as well as OnValidate.
        return source != null &&
               source != this &&
               !(source is CompositeProjectileProfile)
            ? source
            : null;
    }

    public override GameObject ProjectilePrefab =>
        FlightProfile != null ? FlightProfile.ProjectilePrefab : base.ProjectilePrefab;

    public override float Speed =>
        FlightProfile != null ? FlightProfile.Speed : base.Speed;

    public override float Lifetime =>
        FlightProfile != null ? FlightProfile.Lifetime : base.Lifetime;

    public override ProjectileFlightModule FlightModule =>
        FlightProfile != null ? FlightProfile.FlightModule : base.FlightModule;

    public override float Damage =>
        (ImpactProfile != null ? ImpactProfile.Damage : base.Damage) * damageMultiplier;

    public override float ShieldDamage =>
        (ImpactProfile != null ? ImpactProfile.ShieldDamage : base.ShieldDamage) * shieldDamageMultiplier;

    public override ProjectileImpactModule ImpactModule =>
        ImpactProfile != null ? ImpactProfile.ImpactModule : base.ImpactModule;

    public override float TrionCost =>
        (ResolveSource(primaryProfile) != null ? ResolveSource(primaryProfile).TrionCost : 0f) +
        (ResolveSource(secondaryProfile) != null ? ResolveSource(secondaryProfile).TrionCost : 0f) +
        additionalTrionCost;

    protected override void OnValidate()
    {
        base.OnValidate();

        additionalTrionCost = Mathf.Max(0f, additionalTrionCost);
        damageMultiplier = Mathf.Max(0f, damageMultiplier);
        shieldDamageMultiplier = Mathf.Max(0f, shieldDamageMultiplier);

        if (primaryProfile == this)
        {
            Debug.LogError("CompositeProjectileProfile: Primary Profile cannot reference itself.", this);
            primaryProfile = null;
        }

        if (secondaryProfile == this)
        {
            Debug.LogError("CompositeProjectileProfile: Secondary Profile cannot reference itself.", this);
            secondaryProfile = null;
        }

        if (primaryProfile is CompositeProjectileProfile)
        {
            Debug.LogWarning(
                "CompositeProjectileProfile: Nested composite sources are not supported. Primary Profile was cleared.",
                this);
            primaryProfile = null;
        }

        if (secondaryProfile is CompositeProjectileProfile)
        {
            Debug.LogWarning(
                "CompositeProjectileProfile: Nested composite sources are not supported. Secondary Profile was cleared.",
                this);
            secondaryProfile = null;
        }

        if (primaryProfile != null && primaryProfile == secondaryProfile)
        {
            Debug.LogWarning(
                "CompositeProjectileProfile: Primary and Secondary refer to the same Profile. This is allowed but does not combine two different sources.",
                this);
        }
    }
}
