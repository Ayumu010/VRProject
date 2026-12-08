using UnityEngine;
using UnityEngine.XR.Interaction.Toolkit.Samples.StarterAssets;

/// <summary>
/// 足の損傷状態をDynamicMoveProviderの移動速度へ反映する。
///
/// DynamicMoveProvider自体は変更せず、
/// PlayerHealthが計算した移動速度倍率を適用する。
/// </summary>
[DisallowMultipleComponent]
[RequireComponent(typeof(DynamicMoveProvider))]
public sealed class PlayerMovementInjuryController : MonoBehaviour
{
    [Header("References")]
    [SerializeField]
    [Tooltip("既存のDynamicMoveProvider。未設定なら同じGameObjectから取得する。")]
    private DynamicMoveProvider moveProvider;

    [SerializeField]
    [Tooltip("PlayerHealthなど、IPlayerDamageSystemを実装したコンポーネントを設定する。")]
    private MonoBehaviour damageSystemComponent;

    private IPlayerDamageSystem damageSystem;

    // DynamicMoveProviderに設定されていた元の移動速度。
    private float baseMoveSpeed;

    private bool initialized;
    private bool warnedInvalidMultiplier;

    private void Awake()
    {
        if (moveProvider == null)
            moveProvider = GetComponent<DynamicMoveProvider>();

        if (moveProvider == null)
        {
            Debug.LogError(
                "PlayerMovementInjuryController: DynamicMoveProvider is missing.",
                this);

            enabled = false;
            return;
        }

        if (damageSystemComponent == null)
        {
            Debug.LogError(
                "PlayerMovementInjuryController: " +
                "Damage System Component is not assigned. " +
                "Assign PlayerHealth or another IPlayerDamageSystem.",
                this);

            enabled = false;
            return;
        }

        damageSystem = damageSystemComponent as IPlayerDamageSystem;

        if (damageSystem == null)
        {
            Debug.LogError(
                "PlayerMovementInjuryController: " +
                "Assigned component does not implement IPlayerDamageSystem.",
                this);

            enabled = false;
            return;
        }

        // Inspectorで設定されている移動速度を基準値として保存する。
        baseMoveSpeed = moveProvider.moveSpeed;
        initialized = true;
    }

    private void Update()
    {
        if (!initialized ||
            moveProvider == null ||
            damageSystem == null)
        {
            return;
        }

        ApplyMovementSpeed();
    }

    /// <summary>
    /// 足の損傷率に応じて移動速度を変更する。
    /// </summary>
    private void ApplyMovementSpeed()
    {
        float multiplier = damageSystem.MovementSpeedMultiplier;

        // 不正な値が返った場合は通常速度に戻す。
        if (float.IsNaN(multiplier) ||
            float.IsInfinity(multiplier))
        {
            if (!warnedInvalidMultiplier)
            {
                Debug.LogWarning(
                    "PlayerMovementInjuryController: " +
                    "MovementSpeedMultiplier is invalid. Using 1.0.",
                    this);

                warnedInvalidMultiplier = true;
            }

            multiplier = 1f;
        }

        multiplier = Mathf.Max(0f, multiplier);

        float targetSpeed = baseMoveSpeed * multiplier;

        if (!Mathf.Approximately(
                moveProvider.moveSpeed,
                targetSpeed))
        {
            moveProvider.moveSpeed = targetSpeed;
        }
    }

    private void OnDisable()
    {
        // コンポーネントを無効化したら元の速度に戻す。
        if (initialized && moveProvider != null)
            moveProvider.moveSpeed = baseMoveSpeed;
    }

    private void OnValidate()
    {
        if (moveProvider == null)
            moveProvider = GetComponent<DynamicMoveProvider>();
    }
}