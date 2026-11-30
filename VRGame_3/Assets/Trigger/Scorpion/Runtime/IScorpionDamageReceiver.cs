/// <summary>
/// スコーピオンの近接攻撃を受け取る側が実装するインターフェース。
/// 既存プロジェクトに汎用ダメージ受信APIがないため、敵HP側との接続点として定義する。
/// </summary>
public interface IScorpionDamageReceiver
{
    void ReceiveScorpionDamage(ScorpionDamageInfo damageInfo);
}
