/// <summary>
/// プレイヤーHPの共通インターフェース。
/// ローカル版・ネットワーク同期版で共通して使用する。
/// </summary>
public interface IPlayerHealth
{
    float MaxHealth { get; }
    float CurrentHealth { get; }
    float HealthRatio { get; }
    bool IsDead { get; }

    bool ApplyDamage(float damage);
    void RestoreToFull();
}