using System;
using UnityEngine;

/// <summary>
/// プレイヤーのHPを管理する。
///
/// 現段階ではローカル管理。
/// ネットワーク同期版も IPlayerHealth を実装することで
/// ダメージ受信側を変更せずに置き換えられる。
/// </summary>
[DisallowMultipleComponent]
public sealed class PlayerHealth : MonoBehaviour, IPlayerHealth
{
    [Header("Health Settings")]
    [SerializeField, Min(1f)]
    private float maxHealth = 100f;

    private float currentHealth;
    private bool initialized;

    public float MaxHealth => maxHealth;
    public float CurrentHealth => currentHealth;

    public float HealthRatio =>
        maxHealth > 0f
            ? currentHealth / maxHealth
            : 0f;

    public bool IsDead => currentHealth <= 0f;

    /// <summary>
    /// HP変更時に通知する。
    /// 引数：現在HP、最大HP
    /// </summary>
    public event Action<float, float> HealthChanged;

    /// <summary>
    /// HPが0になった瞬間に通知する。
    /// </summary>
    public event Action Died;

    /// <summary>
    /// 死亡状態からHPを全回復したときに通知する。
    /// </summary>
    public event Action Respawned;

    private void Awake()
    {
        Initialize();
    }

    private void Initialize()
    {
        maxHealth = Mathf.Max(1f, maxHealth);

        currentHealth = maxHealth;
        initialized = true;
    }

    /// <summary>
    /// ダメージを適用する。
    /// </summary>
    public bool ApplyDamage(float damage)
    {
        if (!initialized)
            Initialize();

        if (IsDead)
            return false;

        if (float.IsNaN(damage) ||
            float.IsInfinity(damage))
        {
            return false;
        }

        damage = Mathf.Max(0f, damage);

        if (damage <= 0f)
            return false;

        float previousHealth = currentHealth;

        currentHealth = Mathf.Clamp(
            currentHealth - damage,
            0f,
            maxHealth
        );

        if (Mathf.Approximately(previousHealth, currentHealth))
            return false;

        HealthChanged?.Invoke(
            currentHealth,
            maxHealth
        );

        // HPが0になった瞬間だけ死亡イベントを発生させる。
        if (previousHealth > 0f && currentHealth <= 0f)
        {
            Died?.Invoke();
        }

        return true;
    }

    /// <summary>
    /// HPを最大値まで回復する。
    /// 将来のリスポーン処理から使用する。
    /// </summary>
    public void RestoreToFull()
    {
        if (!initialized)
            Initialize();

        bool wasDead = IsDead;

        float previousHealth = currentHealth;
        currentHealth = maxHealth;

        if (!Mathf.Approximately(previousHealth, currentHealth))
        {
            HealthChanged?.Invoke(
                currentHealth,
                maxHealth
            );
        }

        if (wasDead)
        {
            Respawned?.Invoke();
        }
    }

    private void OnValidate()
    {
        maxHealth = Mathf.Max(1f, maxHealth);
    }
}