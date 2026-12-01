using UnityEngine;

/// <summary>
/// Scorpion近接ダメージ経路を確認するためのテスト専用ターゲット。
/// 実際の敵HPへ接続した後は、このコンポーネントを本番Prefabに付けないこと。
/// </summary>
public sealed class ScorpionDamageDebugTarget : MonoBehaviour, IScorpionDamageReceiver
{
    [SerializeField, Min(0f)]
    private float hitPoints = 100f;

    public float HitPoints => hitPoints;

    public void ReceiveScorpionDamage(ScorpionDamageInfo damageInfo)
    {
        hitPoints = Mathf.Max(0f, hitPoints - damageInfo.Damage);
        Debug.Log(
            $"Scorpion hit: damage={damageInfo.Damage:F1}, speed={damageInfo.SwingSpeed:F2}m/s, HP={hitPoints:F1}",
            this);
    }
}
