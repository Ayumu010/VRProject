using UnityEngine;

/// <summary>
/// Gripで手に生成され、Gripを離した瞬間に発射される投擲スコーピオン。
/// ProjectileCollisionSystemを利用して、所有者自身・同一Ownerの弾との衝突を除外する。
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
    private float lifetime;
    private float spinDegreesPerSecond;
    private float destroyDelay;

    private float flightElapsed;
    private Vector3 launchVelocity;
    private bool isLaunched;
    private bool isFinished;

    public bool IsLaunched => isLaunched;

    /// <summary>
    /// 手に保持している状態を準備する。
    /// receiverを先に追加してからProjectileCollisionSystemを追加し、
    /// ProjectileCollisionSystem.Awakeの時点でReceiverを取得できるようにする。
    /// </summary>
    public bool PrepareHeld(
        Transform sourcePlayerRoot,
        TriggerSide sourceSide,
        float damageValue,
        float shieldDamageValue,
        float flightLifetime,
        float spinSpeed,
        float impactDestroyDelay)
    {
        if (isLaunched || isFinished)
            return false;

        playerRoot = sourcePlayerRoot;
        ownerSide = sourceSide;
        damage = Mathf.Max(0f, damageValue);
        shieldDamage = Mathf.Max(0f, shieldDamageValue);
        lifetime = Mathf.Max(0.1f, flightLifetime);
        spinDegreesPerSecond = Mathf.Max(0f, spinSpeed);
        destroyDelay = Mathf.Max(0f, impactDestroyDelay);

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

        // ProjectileCollisionSystemはAwakeで同一GameObjectのReceiverとColliderを検索する。
        // このコンポーネントが先に存在していることが重要。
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
    /// ownerIdはPlayerRoot.GetInstanceID()から作り、ownerCollisionRootにはPlayerRootを渡す。
    /// </summary>
    public bool Launch(
        ulong ownerId,
        Transform ownerCollisionRoot,
        Vector3 launchVelocity)
    {
        if (isLaunched || isFinished || body == null ||
            hitCollider == null || collisionSystem == null)
        {
            return false;
        }

        if (ownerCollisionRoot == null || launchVelocity.sqrMagnitude < 0.0001f)
        {
            Debug.LogError(
                "ScorpionThrownProjectile: Owner root or launch velocity is invalid.",
                this);
            return false;
        }

        transform.SetParent(null, true);
        flightElapsed = 0f;

        // 先にColliderを有効化してからCollisionSystemへOwnerを登録する。
        body.isKinematic = false;
        body.useGravity = false;
        body.collisionDetectionMode = CollisionDetectionMode.ContinuousDynamic;
        hitCollider.enabled = true;
        Physics.SyncTransforms();

        collisionSystem.Initialize(ownerId, ownerCollisionRoot);
        collisionSystem.RefreshOwnerCollisionIgnores();

        this.launchVelocity = launchVelocity;
        body.linearVelocity = launchVelocity;
        body.angularVelocity = launchVelocity.normalized *
            (spinDegreesPerSecond * Mathf.Deg2Rad);

        isLaunched = true;
        return true;
    }

    private void Update()
    {
        if (!isLaunched || isFinished)
            return;

        flightElapsed += Time.deltaTime;
        if (flightElapsed >= lifetime)
            FinishProjectile();
    }

    public void OnProjectileCollision(ProjectileCollisionInfo collisionInfo)
    {
        if (!isLaunched || isFinished || collisionInfo.OtherCollider == null)
            return;

        Collider otherCollider = collisionInfo.OtherCollider;

        // 既存のShieldSurfaceへ接続。Shieldに当たった場合も投擲物は消滅する。
        ShieldSurface shield = otherCollider.GetComponentInParent<ShieldSurface>();
        if (shield != null)
        {
            shield.ReceiveProjectileHit(shieldDamage, collisionInfo.Self);
            FinishProjectile();
            return;
        }

        IScorpionDamageReceiver receiver = FindDamageReceiver(otherCollider);
        MonoBehaviour receiverBehaviour = receiver as MonoBehaviour;
        if (receiverBehaviour != null && receiverBehaviour.isActiveAndEnabled)
        {
            Vector3 velocity = launchVelocity;
            Vector3 direction = velocity.sqrMagnitude > 0.0001f
                ? velocity.normalized
                : transform.forward;

            Vector3 hitPoint = otherCollider.ClosestPoint(transform.position);
            ScorpionDamageInfo info = new ScorpionDamageInfo(
                gameObject,
                playerRoot,
                ownerSide,
                hitPoint,
                direction,
                damage,
                velocity.magnitude,
                true,
                velocity);

            try
            {
                receiver.ReceiveScorpionDamage(info);
            }
            catch (System.Exception exception)
            {
                Debug.LogException(exception, receiverBehaviour);
            }
        }

        // 敵・壁・床など、最初に接触した通常Colliderで投擲物を終了する。
        FinishProjectile();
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

    private void FinishProjectile()
    {
        if (isFinished)
            return;

        isFinished = true;
        isLaunched = false;

        if (hitCollider != null)
            hitCollider.enabled = false;

        if (body != null)
        {
            body.linearVelocity = Vector3.zero;
            body.angularVelocity = Vector3.zero;
            body.isKinematic = true;
        }

        Destroy(gameObject, destroyDelay);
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
            // Renderer boundsを取得できないモデルでも、最低限の物理判定を用意する。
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
