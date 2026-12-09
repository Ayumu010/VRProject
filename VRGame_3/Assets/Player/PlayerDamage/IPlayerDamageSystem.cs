using System;

/// <summary>
/// 部位損傷、全身HP、トリオンを管理する共通インターフェース。
/// ローカル版・将来のネットワーク権威版で共通して利用する。
/// </summary>
public interface IPlayerDamageSystem : IPlayerHealth
{
    float MaxTrion { get; }
    float CurrentTrion { get; }
    float TrionRatio { get; }
    float MovementSpeedMultiplier { get; }

    event Action HealthRestored;

    bool ApplyDamage(PlayerDamageRequest request);

    bool TryConsumeTrion(float amount);

    float GetPartDamageRatio(PlayerBodyPart part);
    bool IsPartDisabled(PlayerBodyPart part);
    float GetHandControlMultiplier(TriggerSide side);
    bool CanUseHand(TriggerSide side, PlayerHandUsage usage);
}
