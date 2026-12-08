using System.Collections.Generic;
using UnityEngine;

/// <summary>
/// Homing projectileが探索する対象Rootに追加するターゲットマーカー。
/// PlayerIdentityを持つプレイヤーRootなどに配置し、必要ならAimPointを指定する。
/// </summary>
[DisallowMultipleComponent]
public sealed class ProjectileHomingTarget : MonoBehaviour
{
    private static readonly HashSet<ProjectileHomingTarget> activeTargets =
        new HashSet<ProjectileHomingTarget>();

    [Header("Target Point")]
    [SerializeField]
    [Tooltip("設定すると、このTransformの位置を照準点にする。空欄ならRootからのLocal Aim Offsetを使う。")]
    private Transform aimPoint;

    [SerializeField]
    [Tooltip("AimPoint未設定時に使用するRootローカル座標。人型なら胸～頭付近を指定する。")]
    private Vector3 localAimOffset = new Vector3(0f, 1.2f, 0f);

    [Header("Target State")]
    [SerializeField]
    private bool isTargetable = true;

    public Transform TargetRoot => transform;

    public Vector3 AimPosition => aimPoint != null
        ? aimPoint.position
        : transform.TransformPoint(localAimOffset);

    public bool IsTargetable =>
        isTargetable &&
        isActiveAndEnabled &&
        gameObject.activeInHierarchy;

    internal static HashSet<ProjectileHomingTarget> ActiveTargets =>
        activeTargets;

    [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.SubsystemRegistration)]
    private static void ResetRegistry()
    {
        activeTargets.Clear();
    }

    private void OnEnable()
    {
        activeTargets.Add(this);
    }

    private void OnDisable()
    {
        activeTargets.Remove(this);
    }

    private void OnDestroy()
    {
        activeTargets.Remove(this);
    }

    private void OnValidate()
    {
        if (float.IsNaN(localAimOffset.x) || float.IsInfinity(localAimOffset.x))
            localAimOffset.x = 0f;
        if (float.IsNaN(localAimOffset.y) || float.IsInfinity(localAimOffset.y))
            localAimOffset.y = 1.2f;
        if (float.IsNaN(localAimOffset.z) || float.IsInfinity(localAimOffset.z))
            localAimOffset.z = 0f;
    }
}
