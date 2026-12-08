using UnityEngine;

/// <summary>
/// Houndなどの追尾弾が探索するプレイヤーRootに追加するマーカー。
/// 誘導先にはRootの固定オフセットではなく、実際にダメージを受けるPlayerDamageHitboxのColliderを使う。
/// </summary>
[DisallowMultipleComponent]
public sealed class ProjectileHomingTarget : MonoBehaviour
{
    private static readonly System.Collections.Generic.HashSet<ProjectileHomingTarget> activeTargets =
        new System.Collections.Generic.HashSet<ProjectileHomingTarget>();

    [Header("Target Collider")]
    [SerializeField]
    [Tooltip("空欄なら子階層からPlayerDamageHitboxを持つColliderを自動検索する。指定する場合もPlayerDamageHitbox配下のColliderを設定する。")]
    private Collider preferredTargetCollider;

    [SerializeField]
    [Tooltip("設定すると、このTransformに近い被弾Colliderを優先して選ぶ。未設定なら発射弾に最も近い被弾Colliderを選ぶ。")]
    private Transform aimPoint;

    [Header("Target State")]
    [SerializeField]
    private bool isTargetable = true;

    private Collider[] cachedDamageColliders = new Collider[0];

    public Transform TargetRoot => transform;

    /// <summary>
    /// 旧実装との互換用。新しいHomingFlightModuleはこの固定点を誘導先に使用しない。
    /// </summary>
    public Vector3 AimPosition => aimPoint != null
        ? aimPoint.position
        : transform.position + Vector3.up * 1.2f;

    public bool IsTargetable =>
        isTargetable &&
        isActiveAndEnabled &&
        gameObject.activeInHierarchy;

    internal static System.Collections.Generic.HashSet<ProjectileHomingTarget> ActiveTargets =>
        activeTargets;

    [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.SubsystemRegistration)]
    private static void ResetRegistry()
    {
        activeTargets.Clear();
    }

    private void OnEnable()
    {
        activeTargets.Add(this);
        RefreshDamageColliderCache();
    }

    private void LateUpdate()
    {
        // PlayerDamageHitboxRigはAwakeでColliderを動的生成する。
        // OnEnableの実行順でまだ生成されていなかった場合、Colliderが見つかるまで再取得する。
        if (!HasValidCachedDamageCollider())
            RefreshDamageColliderCache();
    }

    private void OnDisable()
    {
        activeTargets.Remove(this);
        cachedDamageColliders = new Collider[0];
    }

    private void OnDestroy()
    {
        activeTargets.Remove(this);
    }

    /// <summary>
    /// Houndが追尾すべき被弾Colliderを選択する。
    /// aimPointがある場合はその近く、ない場合は弾に最も近いPlayerDamageHitbox Colliderを返す。
    /// </summary>
    internal bool TryGetTargetCollider(
        Vector3 projectilePosition,
        out Collider targetCollider)
    {
        targetCollider = null;

        if (!IsTargetable)
            return false;

        if (IsValidDamageCollider(preferredTargetCollider))
        {
            targetCollider = preferredTargetCollider;
            return true;
        }

        if (!HasValidCachedDamageCollider())
            RefreshDamageColliderCache();

        Vector3 selectionPosition = aimPoint != null
            ? aimPoint.position
            : projectilePosition;

        float bestDistanceSqr = float.PositiveInfinity;

        for (int i = 0; i < cachedDamageColliders.Length; i++)
        {
            Collider candidate = cachedDamageColliders[i];
            if (!IsValidDamageCollider(candidate))
                continue;

            Vector3 closestPoint = candidate.ClosestPoint(selectionPosition);
            float distanceSqr = (closestPoint - selectionPosition).sqrMagnitude;

            if (distanceSqr < bestDistanceSqr)
            {
                bestDistanceSqr = distanceSqr;
                targetCollider = candidate;
            }
        }

        return targetCollider != null;
    }

    internal static bool IsValidDamageCollider(Collider candidate)
    {
        if (candidate == null ||
            !candidate.enabled ||
            !candidate.gameObject.activeInHierarchy)
        {
            return false;
        }

        PlayerDamageHitbox hitbox =
            candidate.GetComponentInParent<PlayerDamageHitbox>();

        return hitbox != null && hitbox.isActiveAndEnabled;
    }

    private bool HasValidCachedDamageCollider()
    {
        for (int i = 0; i < cachedDamageColliders.Length; i++)
        {
            if (IsValidDamageCollider(cachedDamageColliders[i]))
                return true;
        }

        return false;
    }

    private void RefreshDamageColliderCache()
    {
        cachedDamageColliders =
            GetComponentsInChildren<Collider>(true);
    }

    private void OnValidate()
    {
        if (preferredTargetCollider != null &&
            preferredTargetCollider.transform != transform &&
            !preferredTargetCollider.transform.IsChildOf(transform))
        {
            Debug.LogWarning(
                "ProjectileHomingTarget: Preferred Target Collider must be on this object or a child.",
                this);
        }
    }
}
