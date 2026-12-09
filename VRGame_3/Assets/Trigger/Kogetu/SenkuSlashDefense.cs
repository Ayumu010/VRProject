using System.Collections.Generic;
using UnityEngine;

[DisallowMultipleComponent]
public sealed class SenkuSlashDefense : MonoBehaviour
{
    private static readonly List<SenkuSlashDefense> activeDefenses =
        new List<SenkuSlashDefense>(4);

    public static IReadOnlyList<SenkuSlashDefense> ActiveDefenses =>
        activeDefenses;

    [Header("Defense Settings")]

    [SerializeField, Min(0.001f)]
    private float bladeRadius = 0.045f;

    [Tooltip("斬撃の進行方向と刀身方向の平行度。これ以下なら防御可能")]
    [SerializeField, Range(0f, 1f)]
    private float maximumParallelDot = 0.65f;

    [SerializeField, Min(0f)]
    private float kogetsuReactionSpeed = 0.65f;

    private Transform bladeBase;
    private Transform bladeTip;
    private Transform ownerRoot;

    private KogetsuWeapon kogetsuWeapon;

    public Transform OwnerRoot => ownerRoot;

    public bool Initialize(
        Transform baseTransform,
        Transform tipTransform,
        Transform playerRoot,
        KogetsuWeapon weapon)
    {
        if (baseTransform == null ||
            tipTransform == null ||
            playerRoot == null)
        {
            Debug.LogError(
                "SenkuSlashDefense: Required references are missing.",
                this);

            return false;
        }

        bladeBase = baseTransform;
        bladeTip = tipTransform;
        ownerRoot = playerRoot;

        kogetsuWeapon = weapon;

        if (!activeDefenses.Contains(this))
            activeDefenses.Add(this);

        return true;
    }

    /// <summary>
    /// 旋空の中心線と刀身の線分が交差するか判定する。
    /// </summary>
    public bool TryGetBlockContact(
        Vector3 slashFrom,
        Vector3 slashTo,
        float slashRadius,
        Vector3 incomingDirection,
        Transform attackerRoot,
        out float movementFraction,
        out Vector3 contactPoint)
    {
        movementFraction = 1f;
        contactPoint = Vector3.zero;

        if (!isActiveAndEnabled ||
            bladeBase == null ||
            bladeTip == null ||
            ownerRoot == null)
        {
            return false;
        }

        if (attackerRoot == ownerRoot ||
            (attackerRoot != null &&
             attackerRoot.IsChildOf(ownerRoot)))
        {
            return false;
        }

        // 弧月は保持中のみ防御できる。
        if (kogetsuWeapon != null &&
            !kogetsuWeapon.IsHeld)
        {
            return false;
        }

        Vector3 bladeDirection =
            bladeTip.position - bladeBase.position;

        if (bladeDirection.sqrMagnitude < 0.0001f)
            return false;

        bladeDirection.Normalize();

        float parallel = Mathf.Abs(
            Vector3.Dot(
                bladeDirection,
                incomingDirection.normalized));

        // 刀身が斬撃とほぼ平行なら防御にならない。
        if (parallel > maximumParallelDot)
            return false;

        ClosestPointsOnSegments(
            slashFrom,
            slashTo,
            bladeBase.position,
            bladeTip.position,
            out Vector3 slashPoint,
            out Vector3 bladePoint,
            out float fraction);

        float combinedRadius =
            slashRadius + bladeRadius;

        if ((slashPoint - bladePoint).sqrMagnitude >
            combinedRadius * combinedRadius)
        {
            return false;
        }

        movementFraction = fraction;
        contactPoint = (slashPoint + bladePoint) * 0.5f;

        return true;
    }

    public void NotifyBlocked(
        Vector3 incomingDirection,
        Vector3 contactPoint)
    {
        if (kogetsuWeapon == null)
            return;

        KogetsuWeaponClashResponse response =
            kogetsuWeapon.GetComponent<KogetsuWeaponClashResponse>();

        if (response == null)
            return;

        response.ApplySenkuBlockReaction(
            incomingDirection,
            contactPoint,
            kogetsuReactionSpeed);
    }

    private static void ClosestPointsOnSegments(
        Vector3 p1,
        Vector3 p2,
        Vector3 q1,
        Vector3 q2,
        out Vector3 closestP,
        out Vector3 closestQ,
        out float fraction)
    {
        Vector3 d1 = p2 - p1;
        Vector3 d2 = q2 - q1;
        Vector3 r = p1 - q1;

        float a = Vector3.Dot(d1, d1);
        float e = Vector3.Dot(d2, d2);
        float f = Vector3.Dot(d2, r);

        float s;
        float t;

        if (a <= 0.000001f && e <= 0.000001f)
        {
            s = 0f;
            t = 0f;
        }
        else if (a <= 0.000001f)
        {
            s = 0f;
            t = Mathf.Clamp01(f / e);
        }
        else
        {
            float c = Vector3.Dot(d1, r);

            if (e <= 0.000001f)
            {
                t = 0f;
                s = Mathf.Clamp01(-c / a);
            }
            else
            {
                float b = Vector3.Dot(d1, d2);
                float denominator = a * e - b * b;

                s = denominator != 0f
                    ? Mathf.Clamp01((b * f - c * e) / denominator)
                    : 0f;

                t = (b * s + f) / e;

                if (t < 0f)
                {
                    t = 0f;
                    s = Mathf.Clamp01(-c / a);
                }
                else if (t > 1f)
                {
                    t = 1f;
                    s = Mathf.Clamp01((b - c) / a);
                }
            }
        }

        closestP = p1 + d1 * s;
        closestQ = q1 + d2 * t;

        fraction = s;
    }

    private void OnEnable()
    {
        if (bladeBase == null ||
            bladeTip == null ||
            ownerRoot == null)
        {
            return;
        }

        if (!activeDefenses.Contains(this))
            activeDefenses.Add(this);
    }

    private void OnDisable()
    {
        activeDefenses.Remove(this);
    }

    private void OnDestroy()
    {
        activeDefenses.Remove(this);
    }

    private void OnValidate()
    {
        bladeRadius = Mathf.Max(0.001f, bladeRadius);
        maximumParallelDot = Mathf.Clamp01(maximumParallelDot);
        kogetsuReactionSpeed = Mathf.Max(0f, kogetsuReactionSpeed);
    }
}