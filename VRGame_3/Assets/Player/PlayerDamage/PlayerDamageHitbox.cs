using UnityEngine;

/// <summary>
/// 身体部位のColliderに付ける共通ダメージ受信コンポーネント。
/// 弧月とスコーピオンの既存ダメージ通知をPlayerHealthへ統一する。
/// </summary>
[DisallowMultipleComponent]
public sealed class PlayerDamageHitbox : MonoBehaviour,
    IKogetsuDamageReceiver,
    IScorpionDamageReceiver
{
    [Header("Hitbox Region")]
    [SerializeField]
    private PlayerBodyPart bodyPart = PlayerBodyPart.Torso;

    [SerializeField]
    [Tooltip("胴体の急所など、頭部以外で即死する部位にのみ有効化する。頭部は常に即死扱い。")]
    private bool isVitalPoint;

    [Header("Damage System")]
    [SerializeField]
    [Tooltip("空欄の場合は親階層からIPlayerDamageSystemを自動検索する。")]
    private MonoBehaviour damageSystemComponent;

    [SerializeField]
    [Tooltip("空欄の場合は親階層からPlayerTrionLeakageEffectを自動検索する。")]
    private PlayerTrionLeakageEffect leakageEffect;

    private IPlayerDamageSystem damageSystem;
    private bool warnedMissingDamageSystem;

    public PlayerBodyPart BodyPart => bodyPart;
    public bool IsVitalPoint => isVitalPoint || bodyPart == PlayerBodyPart.Head;

    private void Awake()
    {
        ResolveDamageSystem();
        ResolveLeakageEffect();
    }


    /// <summary>
    /// 自動生成されたHitboxの部位情報を設定する。
    /// </summary>
    public void ConfigureRuntime(
        PlayerBodyPart part,
        bool vitalPoint)
    {
        bodyPart = part;

        isVitalPoint =
            vitalPoint ||
            part == PlayerBodyPart.Head;

        ResolveDamageSystem();
        ResolveLeakageEffect();
    }


    public void ReceiveKogetsuDamage(KogetsuDamageInfo damageInfo)
    {
        ApplyDamage(
            damageInfo.Damage,
            damageInfo.PlayerRoot,
            damageInfo.HitPoint,
            damageInfo.HitDirection);
    }

    public void ReceiveScorpionDamage(ScorpionDamageInfo damageInfo)
    {
        ApplyDamage(
            damageInfo.Damage,
            damageInfo.PlayerRoot,
            damageInfo.HitPoint,
            damageInfo.HitDirection);
    }

    private void ApplyDamage(
        float damage,
        Transform attackerRoot,
        Vector3 hitPoint,
        Vector3 hitDirection)
    {
        if (!isActiveAndEnabled || !ResolveDamageSystem())
        {
            if (!warnedMissingDamageSystem)
            {
                Debug.LogError(
                    "PlayerDamageHitbox: IPlayerDamageSystem was not found. " +
                    "Assign PlayerHealth or a compatible damage system.",
                    this);
                warnedMissingDamageSystem = true;
            }

            return;
        }

        if (IsOwnPlayer(attackerRoot))
            return;

        PlayerDamageRequest request = new PlayerDamageRequest(
            bodyPart,
            damage,
            IsVitalPoint,
            hitPoint,
            hitDirection,
            attackerRoot);

        if (!_Apply(request))
            return;

        ResolveLeakageEffect();

        Vector3 outwardDirection = hitDirection.sqrMagnitude > 0.000001f
            ? -hitDirection.normalized
            : transform.forward;

        leakageEffect?.ShowLeak(
            bodyPart,
            hitPoint,
            outwardDirection);
    }

    private bool _Apply(PlayerDamageRequest request)
    {
        return damageSystem != null && damageSystem.ApplyDamage(request);
    }

    private bool ResolveDamageSystem()
    {
        if (damageSystem != null)
            return true;

        if (damageSystemComponent != null)
        {
            damageSystem = damageSystemComponent as IPlayerDamageSystem;
            if (damageSystem != null)
                return true;

            Debug.LogError(
                "PlayerDamageHitbox: Assigned component does not implement IPlayerDamageSystem.",
                this);
            damageSystemComponent = null;
        }

        MonoBehaviour[] components =
            GetComponentsInParent<MonoBehaviour>(true);

        for (int i = 0; i < components.Length; i++)
        {
            if (components[i] is IPlayerDamageSystem found)
            {
                damageSystemComponent = components[i];
                damageSystem = found;
                return true;
            }
        }

        return false;
    }

    private void ResolveLeakageEffect()
    {
        if (leakageEffect != null)
            return;

        leakageEffect =
            GetComponentInParent<PlayerTrionLeakageEffect>();
    }

    private bool IsOwnPlayer(Transform attackerRoot)
    {
        if (attackerRoot == null || damageSystemComponent == null)
            return false;

        Transform targetRoot = damageSystemComponent.transform;

        return attackerRoot == targetRoot ||
               attackerRoot.IsChildOf(targetRoot) ||
               targetRoot.IsChildOf(attackerRoot);
    }

    private void OnValidate()
    {
        if (bodyPart == PlayerBodyPart.Head)
            isVitalPoint = true;
    }
}
