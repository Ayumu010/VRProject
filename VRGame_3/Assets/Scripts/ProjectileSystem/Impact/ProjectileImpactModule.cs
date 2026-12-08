using UnityEngine;

public enum ProjectileImpactResponse
{
    /// <summary>命中処理後にProjectileControllerを停止する。</summary>
    Stop,

    /// <summary>命中処理後も飛翔を継続する（貫通など）。</summary>
    Continue
}

/// <summary>
/// 命中後の効果を定義する静的Module。
/// </summary>
public abstract class ProjectileImpactModule : ScriptableObject
{
    public abstract IProjectileImpactRuntime CreateRuntime();
}

/// <summary>
/// 1発ごとに生成される命中Runtime。
/// </summary>
public interface IProjectileImpactRuntime
{
    ProjectileImpactResponse OnImpact(ProjectileImpactContext context);
}
