
using System.Collections.Generic;
using UnityEngine;

/// <summary>
/// Humanoidの骨格からプレイヤーの部位別ダメージ判定を生成・管理する。
///
/// Colliderは専用の子オブジェクトとして生成するため、
/// 元の骨格やIKコンポーネントを変更しない。
///
/// 攻撃判定直前にSyncAllForCombat()を呼び出し、
/// 最新の骨格位置をPhysicsへ反映する。
/// </summary>
[DisallowMultipleComponent]
public sealed class PlayerDamageHitboxRig : MonoBehaviour
{
    private const string HitboxRootName =
        "__PlayerDamageHitboxes_Runtime";

    private static readonly List<PlayerDamageHitboxRig> ActiveRigs =
        new List<PlayerDamageHitboxRig>(4);

    private static int lastPhysicsSyncFrame = -1;

    [Header("References")]
    [SerializeField]
    private Animator animator;

    [Header("Hitbox Radius (World Meters)")]

    [SerializeField, Min(0.01f)]
    private float headRadius = 0.115f;

    [SerializeField, Min(0.01f)]
    private float torsoRadius = 0.17f;

    [SerializeField, Min(0.01f)]
    private float handRadius = 0.065f;

    [SerializeField, Min(0.01f)]
    private float footRadius = 0.075f;

    [Header("Hitbox Position")]

    [SerializeField]
    private float headCenterOffset = 0.065f;

    [SerializeField]
    private float torsoStartOffset = 0.035f;

    [SerializeField]
    private float torsoEndOffset = -0.025f;

    [Header("Fallback Length")]

    [SerializeField, Min(0.01f)]
    private float torsoFallbackLength = 0.55f;

    [SerializeField, Min(0.01f)]
    private float handFallbackLength = 0.11f;

    [SerializeField, Min(0.01f)]
    private float footFallbackLength = 0.20f;

    [Header("Debug")]
    [SerializeField]
    private bool showSetupLog = true;

    private sealed class HitboxBinding
    {
        public Transform HitboxTransform;

        public Transform StartBone;
        public Transform EndBone;

        public Collider Collider;

        public bool IsSphere;

        public float Radius;

        public float StartOffsetUp;
        public float EndOffsetUp;
        public float SphereOffsetUp;

        public float FallbackLength;

        public bool FallbackAlongUp;
    }

    private readonly List<HitboxBinding> hitboxes =
        new List<HitboxBinding>(6);

    private Transform hitboxRoot;

    private bool isBuilt;

    // ==================================================
    // Lifecycle
    // ==================================================

    private void Awake()
    {
        BuildHitboxes();
    }

    private void OnEnable()
    {
        if (!ActiveRigs.Contains(this))
            ActiveRigs.Add(this);

        SetHitboxesEnabled(true);
    }

    private void OnDisable()
    {
        ActiveRigs.Remove(this);

        SetHitboxesEnabled(false);
    }

    private void OnDestroy()
    {
        ActiveRigs.Remove(this);

        if (hitboxRoot != null)
            Destroy(hitboxRoot.gameObject);
    }

    // ==================================================
    // Setup
    // ==================================================

    private bool BuildHitboxes()
    {
        if (isBuilt)
            return true;

        if (animator == null)
            animator = GetComponentInParent<Animator>();

        if (animator == null)
            animator = GetComponentInChildren<Animator>(true);

        if (animator == null)
        {
            Debug.LogError(
                "PlayerDamageHitboxRig: Animator was not found.",
                this);

            return false;
        }

        if (!animator.isHuman)
        {
            Debug.LogError(
                "PlayerDamageHitboxRig: Animator Avatar must be Humanoid.",
                this);

            return false;
        }

        CreateHitboxRoot();

        Vector3 up = animator.transform.up;

        // --------------------------------------------------
        // Head
        // --------------------------------------------------

        Transform head =
            animator.GetBoneTransform(HumanBodyBones.Head);

        if (head != null)
        {
            AddSphereHitbox(
                PlayerBodyPart.Head,
                "Head",
                head,
                headRadius,
                headCenterOffset,
                true);
        }
        else
        {
            Debug.LogWarning(
                "PlayerDamageHitboxRig: Head bone was not found.",
                this);
        }

        // --------------------------------------------------
        // Torso
        // --------------------------------------------------

        Transform hips =
            animator.GetBoneTransform(HumanBodyBones.Hips);

        Transform chest =
            animator.GetBoneTransform(HumanBodyBones.UpperChest);

        if (chest == null)
            chest = animator.GetBoneTransform(HumanBodyBones.Chest);

        if (chest == null)
            chest = animator.GetBoneTransform(HumanBodyBones.Spine);

        if (hips != null)
        {
            AddCapsuleHitbox(
                PlayerBodyPart.Torso,
                "Torso",
                hips,
                chest,
                torsoRadius,
                torsoStartOffset,
                torsoEndOffset,
                torsoFallbackLength,
                true);
        }
        else
        {
            Debug.LogWarning(
                "PlayerDamageHitboxRig: Hips bone was not found.",
                this);
        }

        // --------------------------------------------------
        // Left Hand
        // --------------------------------------------------

        Transform leftHand =
            animator.GetBoneTransform(HumanBodyBones.LeftHand);

        Transform leftMiddle =
            animator.GetBoneTransform(
                HumanBodyBones.LeftMiddleProximal);

        if (leftHand != null)
        {
            AddCapsuleHitbox(
                PlayerBodyPart.LeftHand,
                "LeftHand",
                leftHand,
                leftMiddle,
                handRadius,
                0f,
                0f,
                handFallbackLength,
                false);
        }

        // --------------------------------------------------
        // Right Hand
        // --------------------------------------------------

        Transform rightHand =
            animator.GetBoneTransform(HumanBodyBones.RightHand);

        Transform rightMiddle =
            animator.GetBoneTransform(
                HumanBodyBones.RightMiddleProximal);

        if (rightHand != null)
        {
            AddCapsuleHitbox(
                PlayerBodyPart.RightHand,
                "RightHand",
                rightHand,
                rightMiddle,
                handRadius,
                0f,
                0f,
                handFallbackLength,
                false);
        }

        // --------------------------------------------------
        // Left Foot
        // --------------------------------------------------

        Transform leftFoot =
            animator.GetBoneTransform(HumanBodyBones.LeftFoot);

        Transform leftToes =
            animator.GetBoneTransform(HumanBodyBones.LeftToes);

        if (leftFoot != null)
        {
            AddCapsuleHitbox(
                PlayerBodyPart.LeftFoot,
                "LeftFoot",
                leftFoot,
                leftToes,
                footRadius,
                0f,
                0f,
                footFallbackLength,
                false);
        }

        // --------------------------------------------------
        // Right Foot
        // --------------------------------------------------

        Transform rightFoot =
            animator.GetBoneTransform(HumanBodyBones.RightFoot);

        Transform rightToes =
            animator.GetBoneTransform(HumanBodyBones.RightToes);

        if (rightFoot != null)
        {
            AddCapsuleHitbox(
                PlayerBodyPart.RightFoot,
                "RightFoot",
                rightFoot,
                rightToes,
                footRadius,
                0f,
                0f,
                footFallbackLength,
                false);
        }

        isBuilt = hitboxes.Count > 0;

        if (!isBuilt)
        {
            Debug.LogError(
                "PlayerDamageHitboxRig: No hitboxes could be created.",
                this);

            return false;
        }

        SyncHitboxes();
        Physics.SyncTransforms();

        if (showSetupLog)
        {
            Debug.Log(
                $"PlayerDamageHitboxRig: Created {hitboxes.Count}/6 hitboxes.",
                this);
        }

        if (hitboxes.Count < 6)
        {
            Debug.LogWarning(
                $"PlayerDamageHitboxRig: Only {hitboxes.Count}/6 hitboxes were created. Check the Avatar bone mapping.",
                this);
        }

        return true;
    }

    private void CreateHitboxRoot()
    {
        hitboxRoot = transform.Find(HitboxRootName);

        if (hitboxRoot == null)
        {
            GameObject rootObject =
                new GameObject(HitboxRootName);

            rootObject.layer = gameObject.layer;

            hitboxRoot = rootObject.transform;

            hitboxRoot.SetParent(transform, false);
        }

        hitboxRoot.localPosition = Vector3.zero;
        hitboxRoot.localRotation = Quaternion.identity;

        UpdateHitboxRootScale();
    }

    // ==================================================
    // Hitbox Creation
    // ==================================================

    private void AddSphereHitbox(
        PlayerBodyPart bodyPart,
        string objectName,
        Transform bone,
        float radius,
        float centerOffsetUp,
        bool vitalPoint)
    {
        GameObject hitboxObject =
            CreateHitboxObject(bodyPart, objectName, vitalPoint);

        SphereCollider sphere =
            hitboxObject.AddComponent<SphereCollider>();

        sphere.isTrigger = true;
        sphere.radius = radius;

        hitboxes.Add(new HitboxBinding
        {
            HitboxTransform = hitboxObject.transform,

            StartBone = bone,

            Collider = sphere,

            IsSphere = true,

            Radius = radius,

            SphereOffsetUp = centerOffsetUp
        });
    }

    private void AddCapsuleHitbox(
        PlayerBodyPart bodyPart,
        string objectName,
        Transform startBone,
        Transform endBone,
        float radius,
        float startOffsetUp,
        float endOffsetUp,
        float fallbackLength,
        bool fallbackAlongUp)
    {
        GameObject hitboxObject =
            CreateHitboxObject(bodyPart, objectName, false);

        CapsuleCollider capsule =
            hitboxObject.AddComponent<CapsuleCollider>();

        capsule.isTrigger = true;
        capsule.direction = 1;
        capsule.radius = radius;
        capsule.height = radius * 2f;

        hitboxes.Add(new HitboxBinding
        {
            HitboxTransform = hitboxObject.transform,

            StartBone = startBone,
            EndBone = endBone,

            Collider = capsule,

            IsSphere = false,

            Radius = radius,

            StartOffsetUp = startOffsetUp,
            EndOffsetUp = endOffsetUp,

            FallbackLength = fallbackLength,
            FallbackAlongUp = fallbackAlongUp
        });
    }

    private GameObject CreateHitboxObject(
        PlayerBodyPart bodyPart,
        string objectName,
        bool vitalPoint)
    {
        GameObject hitboxObject =
            new GameObject(
                $"DamageHitbox_{objectName}");

        hitboxObject.layer = gameObject.layer;

        Transform hitboxTransform =
            hitboxObject.transform;

        hitboxTransform.SetParent(
            hitboxRoot,
            false);

        hitboxTransform.localScale = Vector3.one;

        PlayerDamageHitbox receiver =
            hitboxObject.AddComponent<PlayerDamageHitbox>();

        receiver.ConfigureRuntime(
            bodyPart,
            vitalPoint);

        return hitboxObject;
    }

    // ==================================================
    // Physics Synchronization
    // ==================================================

    /// <summary>
    /// 攻撃判定前に全プレイヤーの被弾判定を更新する。
    /// 同一フレームでは一度だけPhysics.SyncTransformsを実行する。
    /// </summary>
    public static void SyncAllForCombat()
    {
        if (lastPhysicsSyncFrame == Time.frameCount)
            return;

        bool updated = false;

        for (int i = ActiveRigs.Count - 1; i >= 0; i--)
        {
            PlayerDamageHitboxRig rig = ActiveRigs[i];

            if (rig == null)
            {
                ActiveRigs.RemoveAt(i);
                continue;
            }

            if (!rig.isActiveAndEnabled ||
                !rig.isBuilt)
            {
                continue;
            }

            rig.SyncHitboxes();
            updated = true;
        }

        if (updated)
            Physics.SyncTransforms();

        lastPhysicsSyncFrame = Time.frameCount;
    }

    private void SyncHitboxes()
    {
        if (!isBuilt ||
            animator == null ||
            hitboxRoot == null)
        {
            return;
        }

        UpdateHitboxRootScale();

        Vector3 up = animator.transform.up;
        Vector3 forward = animator.transform.forward;

        for (int i = 0; i < hitboxes.Count; i++)
        {
            HitboxBinding binding = hitboxes[i];

            if (binding.StartBone == null ||
                binding.HitboxTransform == null ||
                binding.Collider == null)
            {
                continue;
            }

            Vector3 start =
                binding.StartBone.position +
                up * binding.StartOffsetUp;

            // Sphere
            if (binding.IsSphere)
            {
                Vector3 center =
                    binding.StartBone.position +
                    up * binding.SphereOffsetUp;

                binding.HitboxTransform.SetPositionAndRotation(
                    center,
                    animator.transform.rotation);

                continue;
            }

            // Capsule
            Vector3 end;

            if (binding.EndBone != null)
            {
                end =
                    binding.EndBone.position +
                    up * binding.EndOffsetUp;
            }
            else
            {
                Vector3 fallbackDirection =
                    binding.FallbackAlongUp
                        ? up
                        : forward;

                end =
                    start +
                    fallbackDirection *
                    binding.FallbackLength;
            }

            Vector3 axis = end - start;

            // 骨格の距離が極端に短い場合の保護。
            if (axis.sqrMagnitude < 0.000001f)
            {
                Vector3 fallbackDirection =
                    binding.FallbackAlongUp
                        ? up
                        : forward;

                axis =
                    fallbackDirection *
                    Mathf.Max(
                        binding.FallbackLength,
                        0.01f);

                end = start + axis;
            }

            float length = axis.magnitude;

            Quaternion rotation =
                Quaternion.FromToRotation(
                    Vector3.up,
                    axis.normalized);

            binding.HitboxTransform.SetPositionAndRotation(
                (start + end) * 0.5f,
                rotation);

            CapsuleCollider capsule =
                binding.Collider as CapsuleCollider;

            if (capsule == null)
                continue;

            capsule.direction = 1;
            capsule.center = Vector3.zero;
            capsule.radius = binding.Radius;

            capsule.height = Mathf.Max(
                length + binding.Radius * 2f,
                binding.Radius * 2f);
        }
    }

    private void UpdateHitboxRootScale()
    {
        if (hitboxRoot == null)
            return;

        Vector3 scale = transform.lossyScale;

        hitboxRoot.localScale = new Vector3(
            SafeInverseScale(scale.x),
            SafeInverseScale(scale.y),
            SafeInverseScale(scale.z));
    }

    private static float SafeInverseScale(float value)
    {
        value = Mathf.Abs(value);

        return value < 0.0001f
            ? 1f
            : 1f / value;
    }

    private void SetHitboxesEnabled(bool enabled)
    {
        for (int i = 0; i < hitboxes.Count; i++)
        {
            Collider collider = hitboxes[i].Collider;

            if (collider != null)
                collider.enabled = enabled;
        }
    }
}
