using UnityEngine;

/// <summary>
/// Projectileから被弾側へ渡すダメージ情報。
/// HitDirectionは被弾位置から攻撃方向（爆発の場合は爆心地）へ向かう方向。
/// </summary>
public readonly struct ProjectileDamageInfo
{
    public float Damage { get; }
    public Transform AttackerRoot { get; }
    public Vector3 HitPoint { get; }
    public Vector3 HitDirection { get; }

    public ProjectileDamageInfo(
        float damage,
        Transform attackerRoot,
        Vector3 hitPoint,
        Vector3 hitDirection)
    {
        Damage = damage;
        AttackerRoot = attackerRoot;
        HitPoint = hitPoint;
        HitDirection = hitDirection.sqrMagnitude > 0.000001f
            ? hitDirection.normalized
            : Vector3.zero;
    }
}

/// <summary>
/// Projectileによるダメージを受け取れるオブジェクトの共通契約。
/// Player以外のターゲットにも実装できる。
/// </summary>
public interface IProjectileDamageReceiver
{
    void ReceiveProjectileDamage(ProjectileDamageInfo damageInfo);
}

/// <summary>
/// Area Damageで同じターゲットを複数回処理しないためのグルーピング契約。
/// PlayerDamageHitboxは同じPlayerHealthをGroupKeyにし、Player Rootを遮蔽判定に使う。
/// </summary>
public interface IProjectileDamageReceiverTarget
{
    /// <summary>同じターゲットかどうかを判定する一意キー。PlayerDamageHitboxではPlayerHealth。</summary>
    UnityEngine.Object ProjectileDamageGroupKey { get; }

    /// <summary>遮蔽判定時に、対象自身のColliderを無視するためのPlayer Root。</summary>
    Transform ProjectileDamageOcclusionRoot { get; }
}
