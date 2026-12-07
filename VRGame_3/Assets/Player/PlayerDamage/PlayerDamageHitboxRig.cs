
using System.Collections.Generic;
using UnityEngine;

/// <summary>
/// Humanoidの骨格から部位別のダメージ判定を生成・管理する。
///
/// 1つの身体部位につきPlayerDamageHitboxを1つ持ち、
/// 複数のColliderを同じ受信コンポーネントに紐付ける。
///
/// Colliderは元の骨格から独立した子オブジェクトとして生成する。
/// ワールド単位の大きさを維持するため親のScaleを補正する。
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

    [Header("Head - World Meters")]
    [SerializeField, Min(0.01f)]
    private float headRadius = 0.13f;

    [SerializeField]
    private float headCenterOffset = 0.04f;

    [Header("Torso - World Meters")]
    [SerializeField, Min(0.01f)]
    private float torsoPelvisRadius = 0.17f;

    [SerializeField, Min(0.01f)]
    private float torsoAbdomenRadius = 0.16f;

    [SerializeField, Min(0.01f)]
    private float torsoChestRadius = 0.18f;

    [SerializeField, Min(0.01f)]
    private float torsoNeckRadius = 0.11f;

    [Header("Arm - World Meters")]
    [SerializeField, Min(0.01f)]
    private float upperArmRadius = 0.065f;

    [SerializeField, Min(0.01f)]
    private float forearmRadius = 0.055f;

    [SerializeField, Min(0.01f)]
    private float palmRadius = 0.075f;

    [SerializeField, Min(0.005f)]
    private float fingerRadius = 0.022f;

    [Header("Leg - World Meters")]
    [SerializeField, Min(0.01f)]
    private float thighRadius = 0.095f;

    [SerializeField, Min(0.01f)]
    private float shinRadius = 0.075f;

    [SerializeField, Min(0.01f)]
    private float footRadius = 0.085f;

    [Header("Debug")]
    [SerializeField]
    private bool showSetupLog = true;

    private sealed class CapsuleBinding
    {
        public Transform StartBone;
        public Transform EndBone;

        public CapsuleCollider Collider;

        public float Radius;
    }

    private sealed class SphereBinding
    {
        public Transform Bone;
        public SphereCollider Collider;

        public float Radius;
        public float OffsetUp;
    }

    private readonly List<CapsuleBinding> capsules =
        new List<CapsuleBinding>(32);

    private readonly List<SphereBinding> spheres =
        new List<SphereBinding>(24);

    private readonly List<Collider> generatedColliders =
        new List<Collider>(64);

    private Transform hitboxRoot;

    private bool isBuilt;
    private int createdRegionCount;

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

        lastPhysicsSyncFrame = -1;

        SetHitboxesEnabled(true);
    }

    private void LateUpdate()
    {
        if (isBuilt)
            SyncHitboxes();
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

        if (animator == null || !animator.isHuman)
        {
            Debug.LogError(
                "PlayerDamageHitboxRig: A valid Humanoid Animator is required.",
                this);

            return false;
        }

        CreateHitboxRoot();

        BuildHead();
        BuildTorso();

        BuildArm(false);
        BuildArm(true);

        BuildLeg(false);
        BuildLeg(true);

        isBuilt = generatedColliders.Count > 0;

        if (!isBuilt)
        {
            Debug.LogError(
                "PlayerDamageHitboxRig: No hitboxes were generated.",
                this);

            return false;
        }

        SyncHitboxes();
        Physics.SyncTransforms();

        if (showSetupLog)
        {
            Debug.Log(
                $"PlayerDamageHitboxRig: Created " +
                $"{createdRegionCount}/6 regions, " +
                $"{generatedColliders.Count} colliders.",
                this);
        }

        if (createdRegionCount < 6)
        {
            Debug.LogWarning(
                $"PlayerDamageHitboxRig: Only " +
                $"{createdRegionCount}/6 regions were generated. " +
                "Check the Humanoid Avatar bone mapping.",
                this);
        }

        return true;
    }

    private void CreateHitboxRoot()
    {
        GameObject rootObject =
            new GameObject(HitboxRootName);

        rootObject.layer = gameObject.layer;

        hitboxRoot = rootObject.transform;

        hitboxRoot.SetParent(transform, false);
        hitboxRoot.localPosition = Vector3.zero;
        hitboxRoot.localRotation = Quaternion.identity;

        UpdateHitboxRootScale();
    }

    // ==================================================
    // Region Creation
    // ==================================================

    private Transform CreateRegion(
        PlayerBodyPart bodyPart,
        string regionName,
        bool vitalPoint = false)
    {
        GameObject regionObject =
            new GameObject($"DamageRegion_{regionName}");

        regionObject.layer = gameObject.layer;

        Transform region =
            regionObject.transform;

        region.SetParent(hitboxRoot, false);

        PlayerDamageHitbox receiver =
            regionObject.AddComponent<PlayerDamageHitbox>();

        receiver.ConfigureRuntime(
            bodyPart,
            vitalPoint);

        createdRegionCount++;

        return region;
    }

    // ==================================================
    // Collider Creation
    // ==================================================

    private void AddCapsule(
        Transform region,
        string objectName,
        Transform startBone,
        Transform endBone,
        float radius)
    {
        if (startBone == null || endBone == null)
            return;

        GameObject colliderObject =
            new GameObject(objectName);

        colliderObject.layer = region.gameObject.layer;

        Transform colliderTransform =
            colliderObject.transform;

        colliderTransform.SetParent(region, false);
        colliderTransform.localScale = Vector3.one;

        CapsuleCollider collider =
            colliderObject.AddComponent<CapsuleCollider>();

        collider.direction = 1;
        collider.center = Vector3.zero;
        collider.radius = radius;
        collider.height = radius * 2f;
        collider.isTrigger = true;

        capsules.Add(new CapsuleBinding
        {
            StartBone = startBone,
            EndBone = endBone,
            Collider = collider,
            Radius = radius
        });

        generatedColliders.Add(collider);
    }

    private void AddSphere(
        Transform region,
        string objectName,
        Transform bone,
        float radius,
        float offsetUp = 0f)
    {
        if (bone == null)
            return;

        GameObject colliderObject =
            new GameObject(objectName);

        colliderObject.layer = region.gameObject.layer;

        Transform colliderTransform =
            colliderObject.transform;

        colliderTransform.SetParent(region, false);
        colliderTransform.localScale = Vector3.one;

        SphereCollider collider =
            colliderObject.AddComponent<SphereCollider>();

        collider.radius = radius;
        collider.isTrigger = true;

        spheres.Add(new SphereBinding
        {
            Bone = bone,
            Collider = collider,
            Radius = radius,
            OffsetUp = offsetUp
        });

        generatedColliders.Add(collider);
    }

    // ==================================================
    // Head
    // ==================================================

    private void BuildHead()
    {
        Transform head =
            animator.GetBoneTransform(HumanBodyBones.Head);

        if (head == null)
        {
            Debug.LogWarning(
                "PlayerDamageHitboxRig: Head bone is missing.",
                this);

            return;
        }

        Transform region =
            CreateRegion(
                PlayerBodyPart.Head,
                "Head",
                true);

        AddSphere(
            region,
            "Skull",
            head,
            headRadius,
            headCenterOffset);
    }

    // ==================================================
    // Torso
    // ==================================================

    private void BuildTorso()
    {
        Transform hips =
            animator.GetBoneTransform(HumanBodyBones.Hips);

        Transform spine =
            animator.GetBoneTransform(HumanBodyBones.Spine);

        Transform chest =
            animator.GetBoneTransform(HumanBodyBones.Chest);

        Transform upperChest =
            animator.GetBoneTransform(HumanBodyBones.UpperChest);

        Transform neck =
            animator.GetBoneTransform(HumanBodyBones.Neck);

        if (hips == null &&
            spine == null &&
            chest == null &&
            upperChest == null)
        {
            Debug.LogWarning(
                "PlayerDamageHitboxRig: Torso bones are missing.",
                this);

            return;
        }

        Transform region =
            CreateRegion(
                PlayerBodyPart.Torso,
                "Torso");

        // 骨盤から背骨
        if (hips != null && spine != null)
        {
            AddCapsule(
                region,
                "PelvisToSpine",
                hips,
                spine,
                torsoPelvisRadius);
        }

        // 背骨から胸部
        if (spine != null && chest != null)
        {
            AddCapsule(
                region,
                "SpineToChest",
                spine,
                chest,
                torsoAbdomenRadius);
        }
        else if (hips != null && chest != null && spine == null)
        {
            AddCapsule(
                region,
                "PelvisToChest",
                hips,
                chest,
                torsoAbdomenRadius);
        }

        // 胸部から上胸部
        if (chest != null && upperChest != null)
        {
            AddCapsule(
                region,
                "ChestToUpperChest",
                chest,
                upperChest,
                torsoChestRadius);
        }
        else if (spine != null &&
                 upperChest != null &&
                 chest == null)
        {
            AddCapsule(
                region,
                "SpineToUpperChest",
                spine,
                upperChest,
                torsoChestRadius);
        }

        // 首の付け根
        Transform upperTorso =
            upperChest != null ? upperChest : chest;

        if (upperTorso != null && neck != null)
        {
            AddCapsule(
                region,
                "UpperChestToNeck",
                upperTorso,
                neck,
                torsoNeckRadius);
        }

        // 骨盤と胸部の幅を補うSphere
        AddSphere(
            region,
            "PelvisVolume",
            hips,
            torsoPelvisRadius * 0.9f);

        Transform chestVolume =
            upperChest != null
                ? upperChest
                : (chest != null ? chest : spine);

        AddSphere(
            region,
            "ChestVolume",
            chestVolume,
            torsoChestRadius);
    }

    // ==================================================
    // Arms and Hands
    // ==================================================

    private void BuildArm(bool right)
    {
        HumanBodyBones shoulderId =
            right ? HumanBodyBones.RightShoulder
                  : HumanBodyBones.LeftShoulder;

        HumanBodyBones upperArmId =
            right ? HumanBodyBones.RightUpperArm
                  : HumanBodyBones.LeftUpperArm;

        HumanBodyBones lowerArmId =
            right ? HumanBodyBones.RightLowerArm
                  : HumanBodyBones.LeftLowerArm;

        HumanBodyBones handId =
            right ? HumanBodyBones.RightHand
                  : HumanBodyBones.LeftHand;

        Transform shoulder =
            animator.GetBoneTransform(shoulderId);

        Transform upperArm =
            animator.GetBoneTransform(upperArmId);

        Transform lowerArm =
            animator.GetBoneTransform(lowerArmId);

        Transform hand =
            animator.GetBoneTransform(handId);

        if (shoulder == null &&
            upperArm == null &&
            lowerArm == null &&
            hand == null)
        {
            return;
        }

        PlayerBodyPart bodyPart =
            right
                ? PlayerBodyPart.RightHand
                : PlayerBodyPart.LeftHand;

        string name =
            right ? "RightHand" : "LeftHand";

        Transform region =
            CreateRegion(bodyPart, name);

        int colliderCountBefore =
            generatedColliders.Count;

        // 肩から上腕
        if (shoulder != null && upperArm != null)
        {
            AddCapsule(
                region,
                "ShoulderToUpperArm",
                shoulder,
                upperArm,
                upperArmRadius);
        }

        // 上腕
        if (upperArm != null && lowerArm != null)
        {
            AddCapsule(
                region,
                "UpperArm",
                upperArm,
                lowerArm,
                upperArmRadius);
        }
        else if (shoulder != null && lowerArm != null)
        {
            AddCapsule(
                region,
                "ShoulderToLowerArm",
                shoulder,
                lowerArm,
                upperArmRadius);
        }

        // 前腕
        if (lowerArm != null && hand != null)
        {
            AddCapsule(
                region,
                "Forearm",
                lowerArm,
                hand,
                forearmRadius);
        }
        else if (upperArm != null && hand != null)
        {
            AddCapsule(
                region,
                "UpperArmToHand",
                upperArm,
                hand,
                forearmRadius);
        }

        // 手のひら
        AddSphere(
            region,
            "Palm",
            hand,
            palmRadius);

        // 指
        if (right)
        {
            BuildFingers(
                region,
                HumanBodyBones.RightThumbProximal,
                HumanBodyBones.RightIndexProximal,
                HumanBodyBones.RightMiddleProximal,
                HumanBodyBones.RightRingProximal,
                HumanBodyBones.RightLittleProximal,
                HumanBodyBones.RightThumbIntermediate,
                HumanBodyBones.RightIndexIntermediate,
                HumanBodyBones.RightMiddleIntermediate,
                HumanBodyBones.RightRingIntermediate,
                HumanBodyBones.RightLittleIntermediate,
                HumanBodyBones.RightThumbDistal,
                HumanBodyBones.RightIndexDistal,
                HumanBodyBones.RightMiddleDistal,
                HumanBodyBones.RightRingDistal,
                HumanBodyBones.RightLittleDistal);
        }
        else
        {
            BuildFingers(
                region,
                HumanBodyBones.LeftThumbProximal,
                HumanBodyBones.LeftIndexProximal,
                HumanBodyBones.LeftMiddleProximal,
                HumanBodyBones.LeftRingProximal,
                HumanBodyBones.LeftLittleProximal,
                HumanBodyBones.LeftThumbIntermediate,
                HumanBodyBones.LeftIndexIntermediate,
                HumanBodyBones.LeftMiddleIntermediate,
                HumanBodyBones.LeftRingIntermediate,
                HumanBodyBones.LeftLittleIntermediate,
                HumanBodyBones.LeftThumbDistal,
                HumanBodyBones.LeftIndexDistal,
                HumanBodyBones.LeftMiddleDistal,
                HumanBodyBones.LeftRingDistal,
                HumanBodyBones.LeftLittleDistal);
        }

        // 指のAvatar設定がない場合の保険
        if (generatedColliders.Count == colliderCountBefore &&
            hand == null &&
            upperArm != null)
        {
            AddSphere(
                region,
                "UpperArmFallback",
                upperArm,
                upperArmRadius);
        }
    }

    private void BuildFingers(
        Transform region,
        HumanBodyBones thumbProximal,
        HumanBodyBones indexProximal,
        HumanBodyBones middleProximal,
        HumanBodyBones ringProximal,
        HumanBodyBones littleProximal,
        HumanBodyBones thumbIntermediate,
        HumanBodyBones indexIntermediate,
        HumanBodyBones middleIntermediate,
        HumanBodyBones ringIntermediate,
        HumanBodyBones littleIntermediate,
        HumanBodyBones thumbDistal,
        HumanBodyBones indexDistal,
        HumanBodyBones middleDistal,
        HumanBodyBones ringDistal,
        HumanBodyBones littleDistal)
    {
        AddFinger(
            region, "Thumb",
            thumbProximal,
            thumbIntermediate,
            thumbDistal);

        AddFinger(
            region, "Index",
            indexProximal,
            indexIntermediate,
            indexDistal);

        AddFinger(
            region, "Middle",
            middleProximal,
            middleIntermediate,
            middleDistal);

        AddFinger(
            region, "Ring",
            ringProximal,
            ringIntermediate,
            ringDistal);

        AddFinger(
            region, "Little",
            littleProximal,
            littleIntermediate,
            littleDistal);
    }

    private void AddFinger(
        Transform region,
        string name,
        HumanBodyBones proximalId,
        HumanBodyBones intermediateId,
        HumanBodyBones distalId)
    {
        Transform proximal =
            animator.GetBoneTransform(proximalId);

        Transform intermediate =
            animator.GetBoneTransform(intermediateId);

        Transform distal =
            animator.GetBoneTransform(distalId);

        AddCapsule(
            region,
            $"{name}_Proximal",
            proximal,
            intermediate,
            fingerRadius);

        AddCapsule(
            region,
            $"{name}_Distal",
            intermediate,
            distal,
            fingerRadius * 0.9f);
    }

    // ==================================================
    // Legs and Feet
    // ==================================================

    private void BuildLeg(bool right)
    {
        HumanBodyBones upperLegId =
            right ? HumanBodyBones.RightUpperLeg
                  : HumanBodyBones.LeftUpperLeg;

        HumanBodyBones lowerLegId =
            right ? HumanBodyBones.RightLowerLeg
                  : HumanBodyBones.LeftLowerLeg;

        HumanBodyBones footId =
            right ? HumanBodyBones.RightFoot
                  : HumanBodyBones.LeftFoot;

        HumanBodyBones toesId =
            right ? HumanBodyBones.RightToes
                  : HumanBodyBones.LeftToes;

        Transform upperLeg =
            animator.GetBoneTransform(upperLegId);

        Transform lowerLeg =
            animator.GetBoneTransform(lowerLegId);

        Transform foot =
            animator.GetBoneTransform(footId);

        Transform toes =
            animator.GetBoneTransform(toesId);

        if (upperLeg == null &&
            lowerLeg == null &&
            foot == null)
        {
            return;
        }

        PlayerBodyPart bodyPart =
            right
                ? PlayerBodyPart.RightFoot
                : PlayerBodyPart.LeftFoot;

        Transform region =
            CreateRegion(
                bodyPart,
                right ? "RightFoot" : "LeftFoot");

        int colliderCountBefore =
            generatedColliders.Count;

        // 太もも
        if (upperLeg != null && lowerLeg != null)
        {
            AddCapsule(
                region,
                "Thigh",
                upperLeg,
                lowerLeg,
                thighRadius);
        }

        // すね
        if (lowerLeg != null && foot != null)
        {
            AddCapsule(
                region,
                "Shin",
                lowerLeg,
                foot,
                shinRadius);
        }
        else if (upperLeg != null && foot != null)
        {
            AddCapsule(
                region,
                "UpperLegToFoot",
                upperLeg,
                foot,
                shinRadius);
        }

        // 足
        if (foot != null && toes != null)
        {
            AddCapsule(
                region,
                "Foot",
                foot,
                toes,
                footRadius);
        }

        // 足の甲
        AddSphere(
            region,
            "FootVolume",
            foot,
            footRadius);

        // 最低限の保険
        if (generatedColliders.Count == colliderCountBefore)
        {
            Transform fallback =
                lowerLeg != null ? lowerLeg : upperLeg;

            AddSphere(
                region,
                "LegFallback",
                fallback,
                thighRadius);
        }
    }

    // ==================================================
    // Collider Pose Update
    // ==================================================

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

        // Capsule Colliders
        for (int i = 0; i < capsules.Count; i++)
        {
            CapsuleBinding binding = capsules[i];

            if (binding.Collider == null ||
                binding.StartBone == null ||
                binding.EndBone == null)
            {
                continue;
            }

            Vector3 start =
                binding.StartBone.position;

            Vector3 end =
                binding.EndBone.position;

            Vector3 axis = end - start;
            float length = axis.magnitude;

            if (length < 0.0001f)
            {
                binding.Collider.enabled = false;
                continue;
            }

            binding.Collider.enabled = true;

            Transform colliderTransform =
                binding.Collider.transform;

            colliderTransform.SetPositionAndRotation(
                (start + end) * 0.5f,
                Quaternion.FromToRotation(
                    Vector3.up,
                    axis / length));

            CapsuleCollider capsule =
                binding.Collider;

            capsule.direction = 1;
            capsule.center = Vector3.zero;
            capsule.radius = binding.Radius;

            // CapsuleCollider.heightは球端を含む全長。
            capsule.height = Mathf.Max(
                length + binding.Radius * 2f,
                binding.Radius * 2f);
        }

        // Sphere Colliders
        for (int i = 0; i < spheres.Count; i++)
        {
            SphereBinding binding = spheres[i];

            if (binding.Collider == null ||
                binding.Bone == null)
            {
                continue;
            }

            binding.Collider.enabled = true;

            binding.Collider.transform.SetPositionAndRotation(
                binding.Bone.position + up * binding.OffsetUp,
                binding.Bone.rotation);

            binding.Collider.radius = binding.Radius;
        }
    }

    // ==================================================
    // Combat Synchronization
    // ==================================================

    /// <summary>
    /// 攻撃判定直前に全プレイヤーのColliderを同期する。
    /// 同一フレーム内でPhysics.SyncTransformsを重複実行しない。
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

            if (!rig.isActiveAndEnabled || !rig.isBuilt)
                continue;

            rig.SyncHitboxes();
            updated = true;
        }

        if (updated)
            Physics.SyncTransforms();

        lastPhysicsSyncFrame = Time.frameCount;
    }

    // ==================================================
    // Scale Compensation
    // ==================================================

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
        return Mathf.Abs(value) < 0.0001f
            ? 1f
            : 1f / value;
    }

    // ==================================================
    // Enable / Disable
    // ==================================================

    private void SetHitboxesEnabled(bool enabled)
    {
        for (int i = 0; i < generatedColliders.Count; i++)
        {
            Collider collider = generatedColliders[i];

            if (collider != null)
                collider.enabled = enabled;
        }
    }

    private void OnValidate()
    {
        headRadius = Mathf.Max(0.01f, headRadius);

        torsoPelvisRadius = Mathf.Max(0.01f, torsoPelvisRadius);
        torsoAbdomenRadius = Mathf.Max(0.01f, torsoAbdomenRadius);
        torsoChestRadius = Mathf.Max(0.01f, torsoChestRadius);
        torsoNeckRadius = Mathf.Max(0.01f, torsoNeckRadius);

        upperArmRadius = Mathf.Max(0.01f, upperArmRadius);
        forearmRadius = Mathf.Max(0.01f, forearmRadius);
        palmRadius = Mathf.Max(0.01f, palmRadius);
        fingerRadius = Mathf.Max(0.005f, fingerRadius);

        thighRadius = Mathf.Max(0.01f, thighRadius);
        shinRadius = Mathf.Max(0.01f, shinRadius);
        footRadius = Mathf.Max(0.01f, footRadius);
    }
}
