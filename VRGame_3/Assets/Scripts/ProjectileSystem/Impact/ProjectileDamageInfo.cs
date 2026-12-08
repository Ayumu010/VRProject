using UnityEngine;

/// <summary>
/// Projectileから被弾側へ渡すダメージ情報。
/// HitDirectionはProjectileの進行方向を正規化した値。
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
