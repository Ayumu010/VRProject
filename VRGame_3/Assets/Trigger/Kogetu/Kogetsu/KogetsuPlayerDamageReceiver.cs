
using System;
using UnityEngine;

/// <summary>
/// プレイヤーが弧月のダメージを受け取るためのコンポーネント。
///
/// KogetsuBladeDamageからダメージ情報を受け取り、
/// IPlayerHealthを実装したHP管理コンポーネントへ渡す。
/// </summary>
[DisallowMultipleComponent]
public sealed class KogetsuPlayerDamageReceiver :
    MonoBehaviour,
    IKogetsuDamageReceiver
{
    [Header("Player Health")]
    [SerializeField]
    private MonoBehaviour healthComponent;

    private IPlayerHealth playerHealth;
    private MonoBehaviour cachedHealthComponent;

    private bool warnedMissingHealth;
    private bool warnedInvalidHealth;

    /// <summary>
    /// ダメージが正常に適用されたときに通知する。
    /// </summary>
    public event Action<KogetsuDamageInfo> DamageReceived;

    private void Awake()
    {
        ResolveHealth();
    }

    /// <summary>
    /// 弧月からダメージを受け取る。
    /// </summary>
    public void ReceiveKogetsuDamage(
        KogetsuDamageInfo damageInfo)
    {
        if (!isActiveAndEnabled)
            return;

        if (!ResolveHealth())
        {
            if (!warnedMissingHealth)
            {
                Debug.LogError(
                    "KogetsuPlayerDamageReceiver: " +
                    "IPlayerHealth implementation is missing.",
                    this);

                warnedMissingHealth = true;
            }

            return;
        }

        // 自分自身の剣からのダメージを除外する。
        if (IsOwnPlayer(damageInfo.PlayerRoot))
            return;

        // HP管理側へダメージを渡す。
        bool applied = playerHealth.ApplyDamage(
            damageInfo.Damage);

        if (!applied)
            return;

        DamageReceived?.Invoke(damageInfo);
    }

    /// <summary>
    /// HP管理コンポーネントを取得する。
    ///
    /// Inspector参照が設定されていない場合は、
    /// 自分自身と親階層から自動検索する。
    /// </summary>
    private bool ResolveHealth()
    {
        if (cachedHealthComponent != null &&
            cachedHealthComponent.isActiveAndEnabled &&
            playerHealth != null)
        {
            return true;
        }

        cachedHealthComponent = null;
        playerHealth = null;

        // Inspectorに設定されているコンポーネントを優先する。
        if (healthComponent != null)
        {
            if (TryAssignHealth(healthComponent))
                return true;

            if (!warnedInvalidHealth)
            {
                Debug.LogError(
                    "KogetsuPlayerDamageReceiver: " +
                    "Health Component does not implement " +
                    "IPlayerHealth or is disabled.",
                    this);

                warnedInvalidHealth = true;
            }
        }

        // 同じGameObjectと親階層から検索する。
        MonoBehaviour[] components =
            GetComponentsInParent<MonoBehaviour>(true);

        foreach (MonoBehaviour component in components)
        {
            if (component == null)
                continue;

            if (TryAssignHealth(component))
                return true;
        }

        return false;
    }

    /// <summary>
    /// IPlayerHealthを実装したコンポーネントを登録する。
    /// </summary>
    private bool TryAssignHealth(MonoBehaviour component)
    {
        if (component == null ||
            !component.isActiveAndEnabled)
        {
            return false;
        }

        if (!(component is IPlayerHealth health))
            return false;

        healthComponent = component;
        cachedHealthComponent = component;
        playerHealth = health;

        return true;
    }

    /// <summary>
    /// 攻撃者と受信側が同じプレイヤー階層に属していないか確認する。
    /// </summary>
    private bool IsOwnPlayer(Transform attackerRoot)
    {
        if (attackerRoot == null ||
            cachedHealthComponent == null)
        {
            return false;
        }

        Transform targetRoot =
            cachedHealthComponent.transform;

        return attackerRoot == targetRoot ||
               attackerRoot.IsChildOf(targetRoot) ||
               targetRoot.IsChildOf(attackerRoot);
    }
}
