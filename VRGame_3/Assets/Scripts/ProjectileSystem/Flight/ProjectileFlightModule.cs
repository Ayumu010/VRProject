using UnityEngine;

/// <summary>
/// 飛翔方式の静的定義。ScriptableObject自身に実行中の状態を保存しない。
/// </summary>
public abstract class ProjectileFlightModule : ScriptableObject
{
    public abstract IProjectileFlightRuntime CreateRuntime();
}

/// <summary>
/// 1発ごとに生成される飛翔Runtime。
/// </summary>
public interface IProjectileFlightRuntime
{
    void Initialize(
        ProjectileRuntimeContext context,
        Vector3 initialDirection);

    void FixedTick(
        ProjectileRuntimeContext context,
        float deltaTime);
}
