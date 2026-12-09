using System.Collections;
using UnityEngine;

[RequireComponent(typeof(Rigidbody))]
[RequireComponent(typeof(Collider))]
[RequireComponent(typeof(TrailRenderer))]
[RequireComponent(typeof(ProjectileCollisionSystem))]
public class ProjectileController : MonoBehaviour, IProjectileTriggerCollisionReceiver
{
    [Header("References")]
    [SerializeField] private Rigidbody rb;
    [SerializeField] private Collider hitCollider;
    [SerializeField] private TrailRenderer trailRenderer;
    [SerializeField] private GameObject projectileVisual;
    [SerializeField] private ProjectileCollisionSystem collisionSystem;

    [Header("Legacy Flight Settings")]
    [SerializeField] private float speed = 20f;
    [SerializeField] private float maxFlightTime = 5f;

    [Header("Legacy Shield Interaction")]
    [SerializeField, Min(0f)]
    private float shieldDamage = 10f;

    [Header("Trail Scale")]
    [SerializeField] private Transform trailScaleSource;

    private float initialTrailWidth;
    private float initialTrailTime;
    private float initialObjectScale;
    private Renderer[] projectileRenderers;

    private ProjectileProfile profile;
    private IProjectileFlightRuntime flightRuntime;
    private IProjectileImpactRuntime impactRuntime;

    private bool isFlying;
    private bool hasLaunched;
    private float flightTimer;
    private Vector3 currentFlightDirection;

    private float runtimeDamageMultiplier = 1f;
    private float baseShieldDamage;

    private void Awake()
    {
        if (rb == null)
            rb = GetComponent<Rigidbody>();

        if (hitCollider == null)
            hitCollider = GetComponent<Collider>();

        if (trailRenderer == null)
            trailRenderer = GetComponent<TrailRenderer>();

        if (collisionSystem == null)
            collisionSystem = GetComponent<ProjectileCollisionSystem>();

        if (rb == null || hitCollider == null || trailRenderer == null || collisionSystem == null)
        {
            Debug.LogError(
                "ProjectileController: Rigidbody / Collider / TrailRenderer / ProjectileCollisionSystemの参照を解決できません。",
                this);
            enabled = false;
            return;
        }

        baseShieldDamage = shieldDamage;

        trailRenderer.emitting = false;
        rb.isKinematic = true;
        hitCollider.enabled = false;

        if (trailScaleSource == null)
            trailScaleSource = transform;

        initialTrailWidth = trailRenderer.widthMultiplier;
        initialTrailTime = trailRenderer.time;

        initialObjectScale = Mathf.Max(
            GetScaleMagnitude(trailScaleSource.lossyScale),
            0.0001f);

        if (projectileVisual != null)
        {
            projectileRenderers =
                projectileVisual.GetComponentsInChildren<Renderer>(true);

            if (projectileRenderers.Length == 0)
            {
                Debug.LogWarning(
                    "ProjectileVisualにRendererが見つかりません。",
                    this);
            }
        }

        float headCurveValue = trailRenderer.widthCurve.Evaluate(0f);
        if (headCurveValue <= 0.0001f)
        {
            Debug.LogWarning(
                "Trail RendererのWidth CurveのTime 0側が0です。弾側の先端幅を合わせるには、開始値を0より大きくしてください。",
                this);
        }
    }

    public Vector3 ImpactDirection
    {
        get
        {
            if (rb != null && rb.linearVelocity.sqrMagnitude > 0.000001f)
                return rb.linearVelocity.normalized;

            if (currentFlightDirection.sqrMagnitude > 0.000001f)
                return currentFlightDirection.normalized;

            return transform.forward;
        }
    }


    /// <summary>
    /// 発射前にProjectileProfileを適用する。
    /// 1発のProjectileに対して一度だけ呼び出す。
    /// </summary>
    public bool ConfigureProfile(ProjectileProfile newProfile)
    {
        if (hasLaunched)
        {
            Debug.LogError(
                "ProjectileController: 発射後にProfileを変更することはできません。",
                this);
            return false;
        }

        if (newProfile == null)
        {
            Debug.LogError(
                "ProjectileController: ProjectileProfileがnullです。",
                this);
            return false;
        }

        profile = newProfile;
        speed = profile.Speed;
        maxFlightTime = profile.Lifetime;
        baseShieldDamage = profile.ShieldDamage;

        shieldDamage =
            baseShieldDamage * runtimeDamageMultiplier;

        flightRuntime = profile.FlightModule != null
            ? profile.FlightModule.CreateRuntime()
            : null;

        impactRuntime = profile.ImpactModule != null
            ? profile.ImpactModule.CreateRuntime()
            : null;

        if (profile.FlightModule != null && flightRuntime == null)
        {
            Debug.LogError(
                $"ProjectileController: Flight Module '{profile.FlightModule.name}' がRuntimeを生成できませんでした。",
                this);
            profile = null;
            flightRuntime = null;
            impactRuntime = null;
            return false;
        }

        if (profile.ImpactModule != null && impactRuntime == null)
        {
            Debug.LogError(
                $"ProjectileController: Impact Module '{profile.ImpactModule.name}' がRuntimeを生成できませんでした。",
                this);
            profile = null;
            flightRuntime = null;
            impactRuntime = null;
            return false;
        }

        return true;
    }

    /// <summary>
    /// Projectile単位の威力倍率を設定する。
    /// Profileの設定値自体は変更しない。
    /// </summary>
    public bool SetRuntimeDamageMultiplier(float multiplier)
    {
        if (hasLaunched ||
            float.IsNaN(multiplier) ||
            float.IsInfinity(multiplier) ||
            multiplier < 0f)
        {
            return false;
        }

        runtimeDamageMultiplier = multiplier;

        shieldDamage =
            baseShieldDamage * runtimeDamageMultiplier;

        return true;
    }

    /// <summary>
    /// 弾を発射する。
    /// ignoredCollidersには発射元Cubeなど、個別に無視したいColliderを渡す。
    /// ProjectileCollisionSystem.Initializeは、この関数を呼ぶ前に済ませること。
    /// </summary>
    public void Launch(
        Vector3 direction,
        Collider[] ignoredColliders = null)
    {
        if (hasLaunched)
        {
            Debug.LogWarning("この弾は既に発射されています。", this);
            return;
        }

        if (direction.sqrMagnitude < 0.000001f)
        {
            Debug.LogError("発射方向がゼロです。", this);
            return;
        }

        if (collisionSystem == null || !collisionSystem.IsInitialized)
        {
            Debug.LogError(
                "ProjectileCollisionSystemが初期化されていません。Launchより前にInitialize(ownerId, ownerRoot)を呼び出してください。",
                this);
            return;
        }

        direction.Normalize();
        currentFlightDirection = direction;

        hasLaunched = true;
        isFlying = true;
        flightTimer = 0f;

        if (projectileVisual != null)
            projectileVisual.SetActive(true);

        rb.isKinematic = false;
        rb.collisionDetectionMode =
            hitCollider is BoxCollider ||
            hitCollider is SphereCollider ||
            hitCollider is CapsuleCollider
                ? CollisionDetectionMode.ContinuousDynamic
                : CollisionDetectionMode.ContinuousSpeculative;

        rb.angularVelocity = Vector3.zero;
        hitCollider.enabled = true;

        // Collider有効化後にOwnerと同じ弾・発射者自身との衝突除外を更新する。
        collisionSystem.RefreshOwnerCollisionIgnores();

        if (ignoredColliders != null)
        {
            foreach (Collider other in ignoredColliders)
            {
                if (other == null ||
                    !other.enabled ||
                    !other.gameObject.activeInHierarchy ||
                    other == hitCollider)
                {
                    continue;
                }

                Physics.IgnoreCollision(hitCollider, other, true);
            }
        }

        trailRenderer.emitting = false;
        trailRenderer.Clear();
        trailRenderer.emitting = true;

        if (flightRuntime != null)
        {
            try
            {
                flightRuntime.Initialize(CreateRuntimeContext(), direction);
            }
            catch (System.Exception exception)
            {
                Debug.LogException(exception, this);
                Debug.LogError(
                    "ProjectileController: Flight Moduleの初期化に失敗したため、直進飛翔へFallbackします。",
                    this);
                flightRuntime = null;
                rb.linearVelocity = direction * speed;
            }
        }
        else
        {
            // Profile未設定の既存Prefab、およびFlightModule未設定Profileとの互換動作。
            rb.linearVelocity = direction * speed;
        }
    }

    private void FixedUpdate()
    {
        if (!isFlying || flightRuntime == null)
            return;

        try
        {
            flightRuntime.FixedTick(
                CreateRuntimeContext(),
                Time.fixedDeltaTime);
        }
        catch (System.Exception exception)
        {
            Debug.LogException(exception, this);
            Debug.LogError(
                "ProjectileController: Flight Moduleの更新に失敗したため、現在方向への直進へFallbackします。",
                this);
            flightRuntime = null;
            rb.linearVelocity = currentFlightDirection * speed;
        }
    }

    private void Update()
    {
        if (!isFlying)
            return;

        flightTimer += Time.deltaTime;
        if (flightTimer >= maxFlightTime)
            StopFlight();
    }

    private void LateUpdate()
    {
        if (trailRenderer == null || trailScaleSource == null)
            return;

        float currentScale = GetScaleMagnitude(trailScaleSource.lossyScale);
        float scaleRatio = currentScale / initialObjectScale;

        trailRenderer.time = Mathf.Max(
            0.01f,
            initialTrailTime * scaleRatio);

        if (projectileVisual == null || !projectileVisual.activeInHierarchy)
            return;

        float currentVisualWidth = GetProjectileVisualWidth();
        if (currentVisualWidth <= 0.0001f)
            return;

        float headCurveValue = trailRenderer.widthCurve.Evaluate(0f);
        if (headCurveValue <= 0.0001f)
            return;

        trailRenderer.widthMultiplier = currentVisualWidth / headCurveValue;
    }

    private ProjectileRuntimeContext CreateRuntimeContext()
    {
        return new ProjectileRuntimeContext(
            this,
            rb,
            transform,
            profile,
            collisionSystem);
    }

    private float GetScaleMagnitude(Vector3 scale)
    {
        return Mathf.Max(
            Mathf.Abs(scale.x),
            Mathf.Abs(scale.y),
            Mathf.Abs(scale.z));
    }

    private float GetProjectileVisualWidth()
    {
        if (projectileRenderers == null || projectileRenderers.Length == 0)
            return 0f;

        bool hasBounds = false;
        Bounds combinedBounds = new Bounds();

        foreach (Renderer renderer in projectileRenderers)
        {
            if (renderer == null)
                continue;

            if (!hasBounds)
            {
                combinedBounds = renderer.bounds;
                hasBounds = true;
            }
            else
            {
                combinedBounds.Encapsulate(renderer.bounds);
            }
        }

        if (!hasBounds)
            return 0f;

        return Mathf.Max(
            combinedBounds.size.x,
            combinedBounds.size.y,
            combinedBounds.size.z);
    }

    /// <summary>
    /// ProjectileCollisionSystemから衝突通知を受け取り、Impact Moduleへ委譲する。
    /// </summary>
    public void OnProjectileCollision(ProjectileCollisionInfo collisionInfo)
    {
        if (!isFlying)
            return;

        string otherName = collisionInfo.OtherObject != null
            ? collisionInfo.OtherObject.name
            : "Unknown";

        Debug.Log($"Projectile Collision : {otherName}", this);

        ProjectileImpactResponse response =
            ProjectileImpactResponse.Stop;

        if (impactRuntime != null)
        {
            ProjectileImpactContext context = new ProjectileImpactContext(
                this,
                profile,
                collisionInfo,
                collisionSystem.OwnerId,
                collisionSystem.OwnerRoot,
                profile != null
                    ? profile.Damage * runtimeDamageMultiplier
                    : 0f,
                shieldDamage);

            try
            {
                response = impactRuntime.OnImpact(context);
            }
            catch (System.Exception exception)
            {
                Debug.LogException(exception, this);
                // 命中Moduleの例外で弾が飛び続けないよう、安全側に停止する。
                response = ProjectileImpactResponse.Stop;
            }
        }
        else
        {
            // Profile未設定の既存Prefabとの互換処理。
            ApplyLegacyShieldHit(collisionInfo);
        }

        if (response == ProjectileImpactResponse.Stop)
            StopFlight();
    }

    private void ApplyLegacyShieldHit(ProjectileCollisionInfo collisionInfo)
    {
        ShieldSurface shield = collisionInfo.OtherCollider != null
            ? collisionInfo.OtherCollider.GetComponentInParent<ShieldSurface>()
            : null;

        if (shield != null)
        {
            shield.ReceiveProjectileHit(
                shieldDamage,
                collisionInfo.Self);
        }
    }

    /// <summary>
    /// 弾の移動を停止し、軌跡が消えてから破棄する。
    /// </summary>
    private void StopFlight()
    {
        if (!isFlying)
            return;

        isFlying = false;
        flightRuntime = null;

        rb.linearVelocity = Vector3.zero;
        rb.angularVelocity = Vector3.zero;
        rb.isKinematic = true;

        hitCollider.enabled = false;
        trailRenderer.emitting = false;

        if (projectileVisual != null)
            projectileVisual.SetActive(false);

        StartCoroutine(DestroyAfterTrailFade());
    }

    private IEnumerator DestroyAfterTrailFade()
    {
        while (trailRenderer != null && trailRenderer.positionCount > 0)
            yield return null;

        Destroy(gameObject);
    }
}
