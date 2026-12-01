//using System;
//using System.Diagnostics;
//using UnityEngine;

///// <summary>
///// プレイヤーが弧月のダメージを受け取るためのコンポーネント。
/////
///// KogetsuBladeDamageから呼び出され、
///// IPlayerHealthを実装したHP管理コンポーネントへダメージを渡す。
///// </summary>
//[DisallowMultipleComponent]
//public sealed class KogetsuPlayerDamageReceiver :
//    MonoBehaviour,
//    IKogetsuDamageReceiver
//{
//    [Header("Player Health")]
//    [SerializeField]
//    private MonoBehaviour healthComponent;

//    private IPlayerHealth playerHealth;

//    private bool warnedMissingHealth;
//    private bool warnedInvalidHealth;

//    /// <summary>
//    /// ダメージが正常に適用されたときに通知する。
//    /// </summary>
//    public event Action<KogetsuDamageInfo> DamageReceived;

//    private void Awake()
//    {
//        ResolveHealth();
//    }

//    /// <summary>
//    /// 弧月からダメージを受け取る。
//    /// </summary>
//    public void ReceiveKogetsuDamage(
//        KogetsuDamageInfo damageInfo)
//    {
//        if (!isActiveAndEnabled)
//            return;

//        if (!ResolveHealth())
//        {
//            if (!warnedMissingHealth)
//            {
//                Debug.LogError(
//                    "KogetsuPlayerDamageReceiver: " +
//                    "IPlayerHealth implementation is missing.",
//                    this);

//                warnedMissingHealth = true;
//            }

//            return;
//        }

//        // 自分自身の剣からのダメージを除外する。
//        if (IsOwnPlayer(damageInfo.PlayerRoot))
//            return;

//        // HP管理側へダメージを渡す。
//        bool applied = playerHealth.ApplyDamage(
//            damageInfo.Damage
//        );

//        if (!applied)
//            return;

//        DamageReceived?.Invoke(damageInfo);
//    }

//    /// <summary>
//    /// HP管理コンポーネントを取得する。
//    /// Inspector参照がない場合は自分自身と親階層から探す。
//    /// </summary>
//    private bool ResolveHealth()
//    {
//        if (playerHealth != null)
//            return true;

//        if (healthComponent != null)
//        {
//            if (healthComponent is IPlayerHealth assignedHealth)
//            {
//                playerHealth = assignedHealth;
//                return true;
//            }

//            if (!warnedInvalidHealth)
//            {
//                Debug.LogError(
//                    "KogetsuPlayerDamageReceiver: " +
//                    "Health Component does not implement IPlayerHealth.",
//                    this);

//                warnedInvalidHealth = true;
//            }

//            healthComponent = null;
//        }

//        MonoBehaviour[] components =
//            GetComponentsInParent<MonoBehaviour>(true);

//        foreach (MonoBehaviour component in components)
//        {
//            if (component == null)
//                continue;

//            if (component is IPlayerHealth foundHealth)
//            {
//                healthComponent = component;
//                playerHealth = foundHealth;
//                return true;
//            }
//        }

//        return false;
//    }

//    /// <summary>
//    /// 攻撃者と受信側が同じプレイヤー階層に属していないか確認する。
//    /// </summary>
//    private bool IsOwnPlayer(Transform attackerRoot)
//    {
//        if (attackerRoot == null || healthComponent == null)
//            return false;

//        Transform targetRoot =
//            healthComponent.transform;

//        return attackerRoot == targetRoot ||
//               attackerRoot.IsChildOf(targetRoot) ||
//               targetRoot.IsChildOf(attackerRoot);
//    }
//}