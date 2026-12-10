using UnityEngine;

[DisallowMultipleComponent]
[RequireComponent(typeof(Rigidbody))]
public class AsteroidCubePiece : MonoBehaviour
{
    // ==================================================
    // Inspector
    // ==================================================

    [Header("Floating Drift")]
    [SerializeField, Min(0f)]
    private float driftAmplitude = 0.012f;

    [SerializeField, Min(0f)]
    private float driftFrequency = 0.35f;

    [SerializeField, Min(0f)]
    private float hoverSpringStrength = 8f;

    [SerializeField, Min(0f)]
    private float hoverDamping = 3f;

    [SerializeField, Min(0f)]
    private float hoverLinearDamping = 0.15f;

    [SerializeField, Min(0f)]
    private float hoverAngularDamping = 1f;

    // ==================================================
    // Components
    // ==================================================

    private Rigidbody body;
    private AsteroidBulletController bulletController;

    // ==================================================
    // Original Rigidbody Settings
    // ==================================================

    private float originalLinearDamping;
    private float originalAngularDamping;

    private CollisionDetectionMode originalCollisionDetectionMode;
    private RigidbodyInterpolation originalInterpolation;

    private bool originalPhysicsCached;

    // ==================================================
    // Owner
    // ==================================================

    private bool ownerInitialized;

    private ulong runtimeOwnerId;

    private Collider[] registeredOwnerColliders;

    private bool ownerCollidersRegistered;

    private bool characterControllerContactResolved;

    // ==================================================
    // Following
    // ==================================================

    private Transform followTarget;

    // ��̉�]�ɉe������Ȃ����[���h��Ԃ̑��Έʒu
    private Vector3 followWorldOffset;

    // �Ǐ]���̉�]�͏�����Ԃ��ێ�����
    private Quaternion followWorldRotation;

    private Vector3 followVelocity;

    private float followSmoothTime;

    private bool followOffsetAnimating;

    private Vector3 followOffsetStart;
    private Vector3 followOffsetTarget;

    private float followOffsetElapsed;
    private float followOffsetDelay;
    private float followOffsetDuration;

    // ==================================================
    // Floating / Scatter
    // ==================================================

    private bool scatterAnimating;
    private bool driftActive;

    private Vector3 hoverTargetPosition;

    private Vector3 scatterStartPosition;
    private Vector3 scatterTargetPosition;

    private float scatterElapsed;
    private float scatterDuration;

    private float driftElapsed;
    private Vector3 driftPhase;

    // Grip�̒Z�����E�������𔻒肵�Ă���ԁA�Ǐ]�ʒu���ꎞ��~����
    private bool followingPaused;

    // ==================================================
    // Runtime State
    // ==================================================

    public bool IsFollowing { get; private set; }

    public bool IsFloating { get; private set; }

    public bool IsScattering => scatterAnimating;

    public bool LaunchFlag { get; private set; }

    public Vector3 LaunchDirection { get; private set; }

    public Rigidbody Body => body;

    public AsteroidBulletController BulletController =>
        bulletController;

    public Bounds WorldBounds
    {
        get
        {
            Collider[] colliders = GetComponentsInChildren<Collider>(true);
            bool found = false;
            Bounds bounds = new Bounds(transform.position, Vector3.zero);

            foreach (Collider collider in colliders)
            {
                if (collider == null || !collider.enabled || !collider.gameObject.activeInHierarchy)
                    continue;

                if (!found)
                {
                    bounds = collider.bounds;
                    found = true;
                }
                else
                {
                    bounds.Encapsulate(collider.bounds);
                }
            }

            if (found)
                return bounds;

            Renderer[] renderers = GetComponentsInChildren<Renderer>(true);
            foreach (Renderer renderer in renderers)
            {
                if (renderer == null || !renderer.enabled || !renderer.gameObject.activeInHierarchy)
                    continue;

                if (!found)
                {
                    bounds = renderer.bounds;
                    found = true;
                }
                else
                {
                    bounds.Encapsulate(renderer.bounds);
                }
            }

            return bounds;
        }
    }

    public bool SetProjectileProfile(ProjectileProfile profile)
    {
        if (LaunchFlag || bulletController == null || profile == null)
            return false;

        return bulletController.SetRuntimeProjectileProfile(profile);
    }

    // ==================================================
    // Awake
    // ==================================================

    private void Awake()
    {
        body = GetComponent<Rigidbody>();

        bulletController =
            GetComponent<AsteroidBulletController>();

        CacheOriginalPhysics();

        if (bulletController == null)
        {
            Debug.LogError(
                "AsteroidCubePiece : AsteroidBulletController is missing.",
                this
            );
        }
    }

    private void CacheOriginalPhysics()
    {
        if (originalPhysicsCached || body == null)
            return;

        originalLinearDamping = body.linearDamping;
        originalAngularDamping = body.angularDamping;

        originalCollisionDetectionMode =
            body.collisionDetectionMode;

        originalInterpolation = body.interpolation;

        originalPhysicsCached = true;
    }



    private void RestoreOriginalDamping()
    {
        CacheOriginalPhysics();

        if (body == null)
            return;

        body.linearDamping = originalLinearDamping;
        body.angularDamping = originalAngularDamping;

        body.collisionDetectionMode =
            originalCollisionDetectionMode;

        body.interpolation = originalInterpolation;
    }

        /// <summary>
    /// このキューブから発射する弾の威力倍率を設定する。
    /// </summary>
    public bool SetRuntimeDamageMultiplier(float multiplier)
    {
        if (bulletController == null)
        {
            bulletController = GetComponent<AsteroidBulletController>();
        }

        if (bulletController == null)
            return false;

        return bulletController.SetRuntimeDamageMultiplier(multiplier);
    }


    // ==================================================
    // Owner Initialization
    // ==================================================

    public bool InitializeOwner(
        ulong ownerId,
        Transform ownerRoot,
        ProjectileProfile projectileProfile)
    {
        if (ownerRoot == null)
        {
            Debug.LogError(
                "AsteroidCubePiece : Owner Root is missing.",
                this);

            return false;
        }

        if (bulletController == null)
        {
            bulletController =
                GetComponent<AsteroidBulletController>();
        }

        if (bulletController == null)
        {
            Debug.LogError(
                "AsteroidCubePiece : AsteroidBulletController is missing.",
                this);

            return false;
        }

        // 以前のOwner登録があれば解除する
        UnregisterOwnerColliders();

        // Owner情報を保持
        runtimeOwnerId = ownerId;

        // 発射制御側にもOwner情報を渡す
        bulletController.InitializeOwner(
            ownerId,
            ownerRoot,
            projectileProfile);

        ownerInitialized = true;

        // Cube自身のColliderをOwnerのColliderとして登録
        RegisterOwnerColliders();

        return true;
    }


      // ==================================================
    // Owner Collision Registration
    // ==================================================

    private void RegisterOwnerColliders()
    {
        if (!ownerInitialized || ownerCollidersRegistered)
            return;

        registeredOwnerColliders =
            GetComponentsInChildren<Collider>(true);

        foreach (Collider col in registeredOwnerColliders)
        {
            if (col == null)
                continue;

            ProjectileCollisionSystem.RegisterOwnerCollider(
                runtimeOwnerId,
                col);
        }

        ownerCollidersRegistered = true;
    }

    private void UnregisterOwnerColliders()
    {
        if (!ownerCollidersRegistered)
            return;

        if (registeredOwnerColliders != null)
        {
            foreach (Collider col in registeredOwnerColliders)
            {
                if (col == null)
                    continue;

                ProjectileCollisionSystem.UnregisterOwnerCollider(
                    runtimeOwnerId,
                    col);
            }
        }

        registeredOwnerColliders = null;
        ownerCollidersRegistered = false;
    }

    private void OnEnable()
    {
        RegisterOwnerColliders();
    }

    private void OnDisable()
    {
        UnregisterOwnerColliders();
    }

    private void OnDestroy()
    {
        UnregisterOwnerColliders();
    }


    // ==================================================
    // Begin Following
    // ==================================================

    /// <summary>
    /// ��̈ʒu�ɒǏ]����B
    /// ��̉�]�͒Ǐ]�ʒu�ɔ��f���Ȃ��B
    /// </summary>
    public bool BeginFollowing(
        Transform target,
        float smoothTime,
        float rotationSpeed)
    {
        if (target == null)
        {
            Debug.LogError(
                "AsteroidCubePiece : Follow Target is missing.",
                this
            );

            return false;
        }

        if (body == null)
            body = GetComponent<Rigidbody>();

        if (body == null)
            return false;

        // ���[���h��ԂŊǗ�����
        transform.SetParent(null, true);

        StopScatter();
        StopFollowOffsetAnimation();

        followTarget = target;

        // ��̈ʒu���猩�����[���h��Ԃ̑��Έʒu
        // Transform.InverseTransformPoint�͎g�p���Ȃ��B
        followWorldOffset =
            transform.position - target.position;

        characterControllerContactResolved = false;

        // ��̉�]�ɒǏ]�������A���݂̃��[���h��]���ێ�
        followWorldRotation = transform.rotation;

        followSmoothTime = Mathf.Max(0f, smoothTime);

        followVelocity = Vector3.zero;

        IsFollowing = true;
        IsFloating = false;
        followingPaused = false;

        RestoreOriginalDamping();

        body.linearVelocity = Vector3.zero;
        body.angularVelocity = Vector3.zero;

        body.isKinematic = true;
        body.useGravity = false;

        LaunchFlag = false;
        LaunchDirection = Vector3.zero;

        return true;
    }

    /// <summary>
    /// ���Ăяo���Ƃ̌݊��p�B
    /// </summary>
    public bool BeginFollowing()
    {
        Transform target = transform.parent;

        if (target == null)
            return false;

        return BeginFollowing(
            target,
            0.12f,
            12f
        );
    }

    // ==================================================
    // Follow Offset Animation
    // ==================================================

    /// <summary>
    /// �肩��̃��[���h��ԑ��Έʒu���A�j���[�V�����ŕύX����B
    /// targetWorldOffset�́A��̈ʒu����̃��[���h��Ԃ̍����B
    /// </summary>
    public void AnimateFollowOffset(
        Vector3 targetWorldOffset,
        float duration,
        float delay)
    {
        if (!IsFollowing || followTarget == null)
            return;

        followOffsetStart = followWorldOffset;
        followOffsetTarget = targetWorldOffset;

        followOffsetElapsed = 0f;
        followOffsetDelay = Mathf.Max(0f, delay);
        followOffsetDuration = Mathf.Max(0f, duration);

        if (followOffsetDuration <= 0f &&
            followOffsetDelay <= 0f)
        {
            followWorldOffset = followOffsetTarget;
            followOffsetAnimating = false;
            return;
        }

        followOffsetAnimating = true;
    }

    private void UpdateFollowOffsetAnimation(float deltaTime)
    {
        if (!followOffsetAnimating)
            return;

        if (followOffsetDelay > 0f)
        {
            followOffsetDelay -= deltaTime;
            return;
        }

        followOffsetElapsed += deltaTime;

        float t = followOffsetDuration <= 0f
            ? 1f
            : Mathf.Clamp01(
                followOffsetElapsed / followOffsetDuration
            );

        // SmoothStep
        float easedT = t * t * (3f - 2f * t);

        followWorldOffset = Vector3.Lerp(
            followOffsetStart,
            followOffsetTarget,
            easedT
        );

        if (t >= 1f)
        {
            followWorldOffset = followOffsetTarget;
            followOffsetAnimating = false;
        }
    }

    private void StopFollowOffsetAnimation()
    {
        followOffsetAnimating = false;

        followOffsetElapsed = 0f;
        followOffsetDelay = 0f;
        followOffsetDuration = 0f;
    }

    // ==================================================
    // Late Update
    // ==================================================

    private void LateUpdate()
    {
        if (!IsFollowing)
            return;

        if (followTarget == null)
        {
            DetachAndHold();
            return;
        }

        // �Z�����E�������̔��蒆�͒Ǐ]�ʒu���ێ�����
        if (followingPaused)
            return;

        float deltaTime = Time.deltaTime;

        UpdateFollowOffsetAnimation(deltaTime);

        Vector3 targetPosition =
            followTarget.position + followWorldOffset;

        if (followSmoothTime <= 0f)
        {
            transform.position = targetPosition;
            followVelocity = Vector3.zero;
        }
        else
        {
            transform.position = Vector3.SmoothDamp(
                transform.position,
                targetPosition,
                ref followVelocity,
                followSmoothTime,
                Mathf.Infinity,
                deltaTime
            );
        }

        transform.rotation = followWorldRotation;
    }

    /// <summary>
    /// ���݈ʒu�Ŏ�ւ̒Ǐ]���ꎞ��~����B
    /// followTarget�Ȃǂ̏��͕ێ�����B
    /// </summary>
    public void PauseFollowingAtCurrentPosition()
    {
        if (!IsFollowing || followTarget == null)
            return;

        followingPaused = true;
        followVelocity = Vector3.zero;
    }

    /// <summary>
    /// �ꎞ��~���Ă�����ւ̒Ǐ]���ĊJ����B
    /// </summary>
    public void ResumeFollowing()
    {
        if (!IsFollowing || followTarget == null)
            return;

        followingPaused = false;
        followVelocity = Vector3.zero;
    }

    // ==================================================
    // Character Controller Contact
    // ==================================================

    /// <summary>
    /// Grasshopper中にCharacterControllerが接触した場合の補正。
    /// Colliderは無効化せず、接触位置だけを調整する。
    /// </summary>
    public void ResolveCharacterControllerContact(
        CharacterController characterController,
        Collider contactedCollider,
        Vector3 contactNormal)
    {
        if (LaunchFlag ||
            characterController == null ||
            contactedCollider == null ||
            body == null ||
            characterControllerContactResolved)
        {
            return;
        }

        // キューブをプレイヤーから離す方向。
        // ComputePenetrationが失敗した場合は接触法線を使う。
        Vector3 separationDirection = -contactNormal;

        float separationPadding =
            Mathf.Max(0.02f, characterController.skinWidth + 0.02f);

        float separationDistance = separationPadding;

        // Collider同士が重なっている場合は正確な分離量を取得する。
        if (Physics.ComputePenetration(
                contactedCollider,
                contactedCollider.transform.position,
                contactedCollider.transform.rotation,
                characterController,
                characterController.transform.position,
                characterController.transform.rotation,
                out Vector3 penetrationDirection,
                out float penetrationDistance))
        {
            if (penetrationDirection.sqrMagnitude > 0.0001f)
            {
                separationDirection = penetrationDirection;

                separationDistance =
                    penetrationDistance + separationPadding;
            }
        }

        // 接触面から少しだけ離す。
        if (separationDirection.sqrMagnitude > 0.0001f)
        {
            Vector3 offset =
                separationDirection.normalized *
                Mathf.Clamp(separationDistance, 0.02f, 0.35f);

            if (IsFollowing && followTarget != null)
            {
                // 追従中なら、補正後の位置を追従オフセットにも反映する。
                followWorldOffset += offset;

                transform.position += offset;

                followVelocity = Vector3.zero;
            }
            else
            {
                // 浮遊・散開済みならRigidbodyの位置を補正する。
                body.position += offset;
            }
        }

        // 散開中の復元力がプレイヤーとの接触を繰り返さないようにする。
        if (!body.isKinematic && driftActive)
        {
            StopScatter();

            body.linearVelocity = Vector3.zero;
            body.angularVelocity = Vector3.zero;

            // Dynamicのまま維持する。
            // Colliderも有効なままなので、他の物体との物理接触は可能。
        }

        characterControllerContactResolved = true;
    }

    // ==================================================
    // Detach / Hold
    // ==================================================

    /// <summary>
    /// ��ւ̒Ǐ]���������A���̏�ŕ��V������B
    /// </summary>
    public void DetachAndHold()
    {
        if (transform.parent != null)
        {
            transform.SetParent(null, true);
        }

        IsFollowing = false;
        IsFloating = true;
        followingPaused = false;

        characterControllerContactResolved = false;

        followTarget = null;
        followVelocity = Vector3.zero;

        StopFollowOffsetAnimation();
        StopScatter();

        if (body == null)
            body = GetComponent<Rigidbody>();

        if (body == null)
            return;

        RestoreOriginalDamping();

        body.linearVelocity = Vector3.zero;
        body.angularVelocity = Vector3.zero;

        body.isKinematic = true;
        body.useGravity = false;
    }

    // ==================================================
    // Drop / Hold
    // ==================================================

    /// <summary>
    /// ���݈ʒu�ɕ��V�����܂ܕێ�����B
    /// </summary>
    public void DropAtCurrentPosition()
    {
        DetachAndHold();

        LaunchFlag = false;
        LaunchDirection = Vector3.zero;
    }

    // ==================================================
    // Scatter
    // ==================================================

    /// <summary>
    /// �U�J��֕����I�Ɉړ����A��������������Y���B
    /// Rigidbody��Dynamic�AUseGravity��OFF�B
    /// </summary>
    public void Scatter(
        float positionRadius,
        float duration)
    {
        DetachAndHold();

        if (body == null)
            return;

        if (positionRadius <= 0f)
            return;

        // �L���Ȕ�Trigger Collider���m�F
        Collider[] colliders =
            GetComponentsInChildren<Collider>(true);

        bool hasSolidCollider = false;

        foreach (Collider col in colliders)
        {
            if (col != null &&
                col.enabled &&
                !col.isTrigger)
            {
                hasSolidCollider = true;
                break;
            }
        }

        if (!hasSolidCollider)
        {
            Debug.LogWarning(
                "AsteroidCubePiece : Scatter��ɏՓ˂ŉ�����悤�ɂ���ɂ́A" +
                "�L����Is Trigger OFF��Collider���K�v�ł��B",
                this
            );
        }

        // �������Z�ŉ�����悤Dynamic�ɂ���
        body.isKinematic = false;
        body.useGravity = false;

        body.linearDamping = hoverLinearDamping;
        body.angularDamping = hoverAngularDamping;

        body.collisionDetectionMode =
            CollisionDetectionMode.ContinuousDynamic;

        body.interpolation =
            RigidbodyInterpolation.Interpolate;

        body.linearVelocity = Vector3.zero;
        body.angularVelocity = Vector3.zero;

        body.WakeUp();

        Vector3 currentPosition = body.position;

        scatterStartPosition = currentPosition;

        scatterTargetPosition =
            currentPosition +
            Random.insideUnitSphere * positionRadius;

        hoverTargetPosition = currentPosition;

        scatterElapsed = 0f;
        scatterDuration = Mathf.Max(0f, duration);

        // �L���[�u���ƂɈႤ�Y�����ɂ���
        driftPhase = new Vector3(
            Random.Range(0f, Mathf.PI * 2f),
            Random.Range(0f, Mathf.PI * 2f),
            Random.Range(0f, Mathf.PI * 2f)
        );

        driftElapsed = Random.Range(0f, 10f);

        scatterAnimating = scatterDuration > 0f;
        driftActive = true;

        IsFollowing = false;
        IsFloating = true;

        followTarget = null;

        LaunchFlag = false;
        LaunchDirection = Vector3.zero;
    }

    private void FixedUpdate()
    {
        if (!driftActive ||
            body == null ||
            body.isKinematic)
        {
            return;
        }

        float deltaTime = Time.fixedDeltaTime;

        driftElapsed += deltaTime;

        // ----------------------------------------------
        // �U�J���F�ڕW�ʒu�����炩�Ɉړ�������
        // ----------------------------------------------

        if (scatterAnimating)
        {
            scatterElapsed += deltaTime;

            float t = scatterDuration <= 0f
                ? 1f
                : Mathf.Clamp01(
                    scatterElapsed / scatterDuration
                );

            // Ease Out Cubic
            float easedT =
                1f - Mathf.Pow(1f - t, 3f);

            hoverTargetPosition = Vector3.Lerp(
                scatterStartPosition,
                scatterTargetPosition,
                easedT
            );

            if (t >= 1f)
            {
                hoverTargetPosition =
                    scatterTargetPosition;

                scatterAnimating = false;
            }
        }

        // ----------------------------------------------
        // �U�J��F�������Y���ڕW�ʒu�����
        // ----------------------------------------------

        float angularFrequency =
            driftFrequency * Mathf.PI * 2f;

        Vector3 driftOffset = new Vector3(
            Mathf.Sin(
                driftElapsed * angularFrequency +
                driftPhase.x
            ),

            Mathf.Sin(
                driftElapsed * angularFrequency * 0.83f +
                driftPhase.y
            ),

            Mathf.Sin(
                driftElapsed * angularFrequency * 1.17f +
                driftPhase.z
            )
        ) * driftAmplitude;

        Vector3 desiredPosition =
            hoverTargetPosition + driftOffset;

        // ----------------------------------------------
        // �ア�����͂ŖڕW�ʒu�֋߂Â���
        //
        // �Փ˂ŉ����ꂽ�ꍇ�́A���̈ʒu����
        // ������茳�̕��V�ʒu�֖߂�B
        // ----------------------------------------------

        Vector3 positionError =
            desiredPosition - body.position;

        Vector3 acceleration =
            positionError * hoverSpringStrength -
            body.linearVelocity * hoverDamping;

        body.AddForce(
            acceleration,
            ForceMode.Acceleration
        );
    }

    private void StopScatter()
    {
        scatterAnimating = false;
        driftActive = false;

        scatterElapsed = 0f;
        scatterDuration = 0f;
        driftElapsed = 0f;
    }

    // ==================================================
    // Launch
    // ==================================================

    /// <summary>
    /// �Ǐ]���E���V���E�U�J���̂ǂ̏�Ԃ���ł����ˉ\�B
    /// </summary>
    public bool RequestLaunch(Vector3 direction)
    {
        if (LaunchFlag)
            return true;

        if (!ownerInitialized)
        {
            Debug.LogError(
                "AsteroidCubePiece : Owner is not initialized.",
                this
            );

            return false;
        }

        if (bulletController == null)
            return false;

        if (direction.sqrMagnitude < 0.0001f)
        {
            direction = transform.forward;
        }

        LaunchDirection = direction.normalized;

        // �Ǐ]�E�Y���E�U�J���~
        DetachAndHold();

        LaunchFlag = true;

        bulletController.RequestFire(
            LaunchDirection
        );

        Debug.Log(
            $"AsteroidCubePiece : Launch Requested - {name}",
            this
        );

        return true;
    }
}