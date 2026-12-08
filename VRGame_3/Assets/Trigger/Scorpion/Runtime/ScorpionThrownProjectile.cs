using UnityEngine;

/// <summary>
/// Gripで手に生成され、Gripを離した瞬間に発射される投擲スコーピオン。
/// 命中後はその場で停止して刺さった状態を維持し、所有元のScorpionBehaviourが
/// 次の武器生成または選択解除を検知したときに破棄する。
/// </summary>
[DisallowMultipleComponent]
public sealed class ScorpionThrownProjectile : MonoBehaviour, IProjectileCollisionReceiver
{
    private Rigidbody body;
    private CapsuleCollider hitCollider;
    private ProjectileCollisionSystem collisionSystem;

    private Transform playerRoot;
    private TriggerSide ownerSide;

    private float damage;
    private float shieldDamage;
    private float spinDegreesPerSecond;
    private float impactEmbedDistance;

    private Vector3 launchVelocity;
    private bool isLaunched;
    private bool isStuck;

    public bool IsLaunched => isLaunched;
    public bool IsStuck => isStuck;

    /// <summary>
    /// 手に保持している状態を準備する。
    /// Receiverを先に追加してからProjectileCollisionSystemを追加し、
    /// ProjectileCollisionSystem.Awakeの時点でReceiverとColliderを取得できるようにする。
    /// </summary>
    public bool PrepareHeld(
        Transform sourcePlayerRoot,
        TriggerSide sourceSide,
        float damageValue,
        float shieldDamageValue,
        float spinSpeed,
        float embedDistance)
    {
        if (isLaunched || isStuck)
            return false;

        if (sourcePlayerRoot == null)
        {
            Debug.LogError("ScorpionThrownProjectile: PlayerRoot is missing.", this);
            return false;
        }

        playerRoot = sourcePlayerRoot;
        ownerSide = sourceSide;
        damage = Mathf.Max(0f, damageValue);
        shieldDamage = Mathf.Max(0f, shieldDamageValue);
        spinDegreesPerSecond = Mathf.Max(0f, spinSpeed);
        impactEmbedDistance = Mathf.Max(0f, embedDistance);

        body = GetComponent<Rigidbody>();
        if (body == null)
            body = gameObject.AddComponent<Rigidbody>();

        hitCollider = GetComponent<CapsuleCollider>();
        if (hitCollider == null)
            hitCollider = gameObject.AddComponent<CapsuleCollider>();

        hitCollider.isTrigger = false;
        hitCollider.enabled = false;
        ConfigureCapsuleFromRenderers(hitCollider);

        body.isKinematic = true;
        body.useGravity = false;
        body.interpolation = RigidbodyInterpolation.Interpolate;
        body.collisionDetectionMode = CollisionDetectionMode.ContinuousDynamic;

        // ProjectileCollisionSystem.Awakeは同じGameObjectのReceiver/Colliderを検索する。
        // このコンポーネントとCapsuleColliderを先に用意しておく。
        collisionSystem = GetComponent<ProjectileCollisionSystem>();
        if (collisionSystem == null)
            collisionSystem = gameObject.AddComponent<ProjectileCollisionSystem>();

        if (collisionSystem == null)
        {
            Debug.LogError(
                "ScorpionThrownProjectile: ProjectileCollisionSystem could not be created.",
                this);
            return false;
        }

        return true;
    }

    /// <summary>
    /// 手から切り離して発射する。
    /// ownerIdはPlayerRoot.GetInstanceID()由来、ownerCollisionRootにはPlayerRootを渡す。
    /// </summary>
    public bool Launch(
        ulong ownerId,
        Transform ownerCollisionRoot,
        Vector3 velocity)
    {
        if (isLaunched || isStuck || body == null ||
            hitCollider == null || collisionSystem == null)
        {
            return false;
        }

        if (ownerCollisionRoot == null || velocity.sqrMagnitude < 0.0001f)
        {
            Debug.LogError(
                "ScorpionThrownProjectile: Owner root or launch velocity is invalid.",
                this);
            return false;
        }

        transform.SetParent(null, true);

        // Colliderを有効化してからOwnerを登録する。
        body.isKinematic = false;
        body.useGravity = false;
        body.collisionDetectionMode = CollisionDetectionMode.ContinuousDynamic;
        hitCollider.enabled = true;
        Physics.SyncTransforms();

        collisionSystem.Initialize(ownerId, ownerCollisionRoot);
        collisionSystem.RefreshOwnerCollisionIgnores();

        launchVelocity = velocity;
        body.linearVelocity = launchVelocity;
        body.angularVelocity = launchVelocity.normalized *
            (spinDegreesPerSecond * Mathf.Deg2Rad);

        isLaunched = true;
        return true;
    }

    /// <summary>
    /// プレイヤー身体Hitboxなど、Trigger Colliderに対する命中処理。
    /// 通常のOnCollisionEnterではTrigger Colliderを検出できないため、
    /// 投擲スコーピオン側で補完する。
    /// </summary>
    private void OnTriggerEnter(Collider otherCollider)
    {
        if (!isLaunched ||
            isStuck ||
            otherCollider == null ||
            collisionSystem == null)
        {
            return;
        }

        // 発射者自身の身体には命中させない。
        if (playerRoot != null &&
            (otherCollider.transform == playerRoot ||
             otherCollider.transform.IsChildOf(playerRoot)))
        {
            return;
        }

        // 無関係なTriggerには刺さらないようにする。
        bool isShield =
            otherCollider.GetComponentInParent<ShieldSurface>() != null;

        bool hasDamageReceiver =
            FindDamageReceiver(otherCollider) != null;

        if (!isShield && !hasDamageReceiver)
            return;

        ProjectileCollisionInfo collisionInfo =
            new ProjectileCollisionInfo(
                collisionSystem,
                otherCollider,
                null);

        OnProjectileCollision(collisionInfo);
    }

    public void OnProjectileCollision(ProjectileCollisionInfo collisionInfo)
    {
        if (!isLaunched || isStuck || collisionInfo.OtherCollider == null)
            return;

        Collider otherCollider = collisionInfo.OtherCollider;

        // シールドは既存の耐久システムへ通知する。
        // シールド本体が破壊される場合があるため、投擲物はシールドの子にはしない。
        ShieldSurface shield = otherCollider.GetComponentInParent<ShieldSurface>();
        if (shield != null)
        {
            shield.ReceiveProjectileHit(shieldDamage, collisionInfo.Self);
            // 耐久が残っているシールドには追従させる。破壊されたシールドには親子付けしない。
            StickAtImpact(otherCollider, !shield.IsBroken);
            return;
        }

        IScorpionDamageReceiver receiver = FindDamageReceiver(otherCollider);
        Component receiverComponent = receiver as Component;
        if (receiverComponent != null && receiverComponent.gameObject.activeInHierarchy &&
            (!(receiverComponent is Behaviour behaviour) || behaviour.isActiveAndEnabled))
        {
            Vector3 direction = launchVelocity.sqrMagnitude > 0.0001f
                ? launchVelocity.normalized
                : transform.forward;

            Vector3 hitPoint = otherCollider.ClosestPoint(transform.position);
            ScorpionDamageInfo info = new ScorpionDamageInfo(
                gameObject,
                playerRoot,
                ownerSide,
                hitPoint,
                direction,
                damage,
                launchVelocity.magnitude,
                true,
                launchVelocity);

            try
            {
                receiver.ReceiveScorpionDamage(info);
            }
            catch (System.Exception exception)
            {
                Debug.LogException(exception, receiverComponent);
            }
        }

        // 敵・壁・床など、最初に衝突した場所で停止する。
        // ダメージ受信側がない環境物との接触でも刺さった状態を維持する。
        // 弾同士は相互に親子付けすると循環するため、命中位置で独立して停止させる。
        bool parentToHitObject = !collisionInfo.IsOtherProjectile &&
                                 otherCollider != null &&
                                 otherCollider.gameObject.activeInHierarchy;
        StickAtImpact(otherCollider, parentToHitObject);
    }

    private static IScorpionDamageReceiver FindDamageReceiver(Collider targetCollider)
    {
        if (targetCollider == null)
            return null;

        MonoBehaviour[] behaviours =
            targetCollider.GetComponentsInParent<MonoBehaviour>(true);

        for (int i = 0; i < behaviours.Length; i++)
        {
            if (behaviours[i] is IScorpionDamageReceiver receiver)
                return receiver;
        }

        return null;
    }

    /// <summary>
    /// 最初の命中位置でRigidbodyをKinematicにし、回転と位置を固定する。
    /// 破棄は呼び出し元Behaviourの所有権管理に任せる。
    /// </summary>
    private void StickAtImpact(Collider surfaceCollider, bool parentToSurface)
    {
        if (isStuck)
            return;

        // 進行方向へわずかに押し込み、刃先が表面に触れるだけでなく刺さって見えるようにする。
        if (surfaceCollider != null && impactEmbedDistance > 0f)
        {
            Vector3 closestPoint = surfaceCollider.ClosestPoint(transform.position);
            Vector3 outsideDirection = transform.position - closestPoint;
            Vector3 intoSurface = launchVelocity.sqrMagnitude > 0.0001f
                ? launchVelocity.normalized
                : -outsideDirection.normalized;

            if (outsideDirection.sqrMagnitude > 0.000001f &&
                Vector3.Dot(intoSurface, -outsideDirection.normalized) > 0.25f)
            {
                transform.position += intoSurface * impactEmbedDistance;
            }
        }

        isLaunched = false;
        isStuck = true;

        if (body != null)
        {
            body.linearVelocity = Vector3.zero;
            body.angularVelocity = Vector3.zero;
            body.useGravity = false;
            body.isKinematic = true;
        }

        // 動く敵などに命中した場合は対象Transformへ追従させる。
        // ShieldSurfaceは破壊時に自身をDestroyするため親子付けしない。
        if (parentToSurface && surfaceCollider != null)
            transform.SetParent(surfaceCollider.transform, true);

        Physics.SyncTransforms();

        Debug.Log($"Scorpion throw stuck: {SideName(ownerSide)}", this);
    }

    private static string SideName(TriggerSide side)
    {
        return side == TriggerSide.Main ? "Main/Right" : "Sub/Left";
    }

    /// <summary>
    /// FBXのRenderer boundsをProjectile rootのローカル空間へ変換し、
    /// 最長軸方向のCapsuleColliderを実行時に構成する。
    /// </summary>
    private void ConfigureCapsuleFromRenderers(CapsuleCollider capsule)
    {
        if (capsule == null)
            return;

        Renderer[] renderers = GetComponentsInChildren<Renderer>(true);
        bool found = false;
        Bounds localBounds = new Bounds();

        for (int rendererIndex = 0; rendererIndex < renderers.Length; rendererIndex++)
        {
            Renderer renderer = renderers[rendererIndex];
            if (renderer == null)
                continue;

            Bounds worldBounds = renderer.bounds;
            Vector3 min = worldBounds.min;
            Vector3 max = worldBounds.max;

            for (int x = 0; x < 2; x++)
            {
                for (int y = 0; y < 2; y++)
                {
                    for (int z = 0; z < 2; z++)
                    {
                        Vector3 worldPoint = new Vector3(
                            x == 0 ? min.x : max.x,
                            y == 0 ? min.y : max.y,
                            z == 0 ? min.z : max.z);

                        Vector3 localPoint = transform.InverseTransformPoint(worldPoint);
                        if (!found)
                        {
                            localBounds = new Bounds(localPoint, Vector3.zero);
                            found = true;
                        }
                        else
                        {
                            localBounds.Encapsulate(localPoint);
                        }
                    }
                }
            }
        }

        if (!found || localBounds.size.sqrMagnitude <= 0.000001f)
        {
            capsule.direction = 2;
            capsule.center = Vector3.zero;
            capsule.radius = 0.06f;
            capsule.height = 0.25f;
            return;
        }

        Vector3 size = localBounds.size;
        int longestAxis = size.x >= size.y && size.x >= size.z
            ? 0
            : size.y >= size.x && size.y >= size.z
                ? 1
                : 2;

        float axisLength = GetAxis(size, longestAxis);
        float crossA = longestAxis == 0 ? size.y : size.x;
        float crossB = longestAxis == 2 ? size.y : size.z;
        if (longestAxis == 1)
            crossB = size.z;

        float radius = Mathf.Max(0.025f, Mathf.Max(crossA, crossB) * 0.45f);
        radius = Mathf.Min(radius, Mathf.Max(0.025f, axisLength * 0.5f));

        capsule.direction = longestAxis;
        capsule.center = localBounds.center;
        capsule.radius = radius;
        capsule.height = Mathf.Max(axisLength, radius * 2f);

        if (body != null)
            body.centerOfMass = localBounds.center;
    }

    private static float GetAxis(Vector3 value, int axis)
    {
        if (axis == 0) return value.x;
        if (axis == 1) return value.y;
        return value.z;
    }
}
