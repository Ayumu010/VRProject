using System.Collections.Generic;
using Effekseer;
using UnityEngine;

/// <summary>
/// 命中地点を中心に範囲ダメージを発生させるImpact Module。
/// ShieldSurfaceは一度だけ削り、Shieldや遮蔽物に隠れた対象にはダメージを通さない。
/// ScriptableObjectには実行中状態を持たせず、ProjectileごとにRuntimeを生成する。
/// </summary>
[CreateAssetMenu(
    fileName = "ExplosionImpact",
    menuName = "Game/Projectiles/Impact/Explosion"
)]
public sealed class ExplosionImpactModule : ProjectileImpactModule
{
    [Header("Explosion")]
    [SerializeField, Min(0.05f)]
    private float radius = 2.5f;

    [SerializeField]
    [Tooltip("範囲検索に使用するLayer。PlayerDamageHitboxのTrigger Colliderを含めること。")]
    private LayerMask affectedLayers = ~0;

    [SerializeField]
    [Tooltip("遮蔽物判定に使用するLayer。Trigger ColliderはQueryTriggerInteraction.Ignoreで除外する。")]
    private LayerMask occlusionLayers = ~0;

    [SerializeField, Min(0f)]
    [Tooltip("衝突面の内側に爆心地が入り込まないよう、接触法線方向へ少しずらす。")]
    private float surfaceOffset = 0.015f;

    [SerializeField]
    private bool useLinearDamageFalloff = true;

    [SerializeField, Range(0f, 1f)]
    [Tooltip("範囲端で適用する最低ダメージ倍率。0なら半径の端でダメージ0。")]
    private float minimumDamageRatio = 0.15f;

    [Header("Effekseer Effect")]
    [SerializeField]
    [Tooltip("未設定の場合、範囲ダメージだけを実行する。")]
    private EffekseerEffectAsset explosionEffect;

    [SerializeField, Min(0.01f)]
    private float effectScale = 1f;

    [SerializeField, Min(0.25f)]
    [Tooltip("Effekseer側で終了を検知できない場合のGameObject破棄上限時間。")]
    private float maximumEffectLifetime = 8f;

    private void OnValidate()
    {
        radius = Mathf.Max(0.05f, radius);
        surfaceOffset = Mathf.Max(0f, surfaceOffset);
        minimumDamageRatio = Mathf.Clamp01(minimumDamageRatio);
        effectScale = Mathf.Max(0.01f, effectScale);
        maximumEffectLifetime = Mathf.Max(0.25f, maximumEffectLifetime);
    }

    public override IProjectileImpactRuntime CreateRuntime()
    {
        return new Runtime(this);
    }

    private sealed class Runtime : IProjectileImpactRuntime
    {
        // 爆発はProjectileの衝突時にのみ発生するため、Projectile単位で一度確保する。
        // NonAlloc APIを利用し、Quest実機での衝突時GCを抑える。
        private readonly Collider[] overlapResults = new Collider[128];
        private readonly RaycastHit[] raycastResults = new RaycastHit[64];

        private readonly ExplosionImpactModule settings;

        private sealed class ShieldCandidate
        {
            public ShieldSurface Shield;
            public float DistanceSqr;
        }

        private sealed class DamageCandidate
        {
            public IProjectileDamageReceiver Receiver;
            public Vector3 HitPoint;
            public float DistanceSqr;
        }

        public Runtime(ExplosionImpactModule settings)
        {
            this.settings = settings;
        }

        public ProjectileImpactResponse OnImpact(ProjectileImpactContext context)
        {
            Collider otherCollider = context.CollisionInfo.OtherCollider;
            if (otherCollider == null)
                return ProjectileImpactResponse.Stop;

            // PlayerDamageHitboxなどのダメージ受信Trigger、Shield、通常Colliderで起爆する。
            // 用途不明のTriggerは通過させ、Trigger範囲への接触だけで誤爆しないようにする。
            ShieldSurface directShield = FindShield(otherCollider);
            IProjectileDamageReceiver directReceiver = FindDamageReceiver(otherCollider);

            if (otherCollider.isTrigger &&
                directShield == null &&
                directReceiver == null)
            {
                return ProjectileImpactResponse.Continue;
            }

            Vector3 normal = context.HitNormal;
            Vector3 incomingDirection = context.Projectile != null
                ? context.Projectile.ImpactDirection
                : Vector3.zero;

            if (normal.sqrMagnitude < 0.000001f &&
                incomingDirection.sqrMagnitude > 0.000001f)
            {
                normal = -incomingDirection;
            }

            if (normal.sqrMagnitude > 0.000001f)
            {
                normal.Normalize();

                // ContactPoint.normalの向きがCollider順により反転していても、
                // 爆心地が衝突面の奥へ入らないよう入射方向と整合させる。
                if (incomingDirection.sqrMagnitude > 0.000001f &&
                    Vector3.Dot(normal, incomingDirection) > 0f)
                {
                    normal = -normal;
                }
            }
            else
            {
                normal = Vector3.up;
            }

            Vector3 explosionCenter =
                context.HitPoint + normal * settings.surfaceOffset;

            SpawnExplosionEffect(explosionCenter, normal);
            ApplyExplosionDamage(context, explosionCenter);

            return ProjectileImpactResponse.Stop;
        }

        private void SpawnExplosionEffect(Vector3 position, Vector3 normal)
        {
            if (settings.explosionEffect == null)
                return;

            GameObject effectObject = new GameObject("ProjectileExplosionEffect");
            effectObject.transform.SetPositionAndRotation(
                position,
                Quaternion.FromToRotation(Vector3.up, normal));
            effectObject.transform.localScale =
                Vector3.one * settings.effectScale;

            EffekseerEmitter emitter =
                effectObject.AddComponent<EffekseerEmitter>();

            emitter.EmitterScale = EffekseerEmitterScale.Global;
            emitter.effectAsset = settings.explosionEffect;

            EffekseerOneShotLifetime lifetime =
                effectObject.AddComponent<EffekseerOneShotLifetime>();

            lifetime.Initialize(
                emitter,
                settings.maximumEffectLifetime);

            try
            {
                emitter.Play();
            }
            catch (System.Exception exception)
            {
                Debug.LogException(exception, effectObject);
                Object.Destroy(effectObject);
            }
        }

        private void ApplyExplosionDamage(
            ProjectileImpactContext context,
            Vector3 explosionCenter)
        {
            float radiusSqr = settings.radius * settings.radius;

            int overlapCount = Physics.OverlapSphereNonAlloc(
                explosionCenter,
                settings.radius,
                overlapResults,
                settings.affectedLayers,
                QueryTriggerInteraction.Collide);

            Collider[] candidates = overlapResults;
            if (overlapCount == overlapResults.Length)
            {
                // NonAllocバッファが満杯の場合だけ、取りこぼし防止のために全件取得へFallback。
                candidates = Physics.OverlapSphere(
                    explosionCenter,
                    settings.radius,
                    settings.affectedLayers,
                    QueryTriggerInteraction.Collide);
                overlapCount = candidates.Length;
            }

            // 同じShieldに複数Colliderがあっても、1回の爆発につき1回だけ耐久を削る。
            Dictionary<ShieldSurface, ShieldCandidate> shields =
                new Dictionary<ShieldSurface, ShieldCandidate>();

            // PlayerDamageHitboxは身体部位ごとに存在するため、DamageTargetRoot単位でまとめる。
            // 同じプレイヤーの複数部位が範囲に入っても、最も爆心地に近い部位へ1回だけ適用する。
            Dictionary<Object, DamageCandidate> damageTargets =
                new Dictionary<Object, DamageCandidate>();

            for (int i = 0; i < overlapCount; i++)
            {
                Collider candidateCollider = candidates[i];
                if (candidateCollider == null ||
                    !candidateCollider.enabled ||
                    !candidateCollider.gameObject.activeInHierarchy)
                {
                    continue;
                }

                ProjectileCollisionSystem candidateProjectile =
                    candidateCollider.GetComponentInParent<ProjectileCollisionSystem>();

                // 爆発元自身や、別のProjectileを範囲ダメージ対象にしない。
                if (candidateProjectile != null)
                    continue;

                ShieldSurface shield = FindShield(candidateCollider);
                if (shield != null)
                {
                    Collider shieldCollider = shield.ShieldCollider != null
                        ? shield.ShieldCollider
                        : candidateCollider;

                    if (shield.IsBroken ||
                        !shield.isActiveAndEnabled ||
                        shieldCollider == null ||
                        !shieldCollider.enabled)
                    {
                        continue;
                    }

                    Vector3 shieldPoint =
                        shieldCollider.ClosestPoint(explosionCenter);
                    float distanceSqr =
                        (shieldPoint - explosionCenter).sqrMagnitude;

                    if (distanceSqr > radiusSqr ||
                        !HasLineOfSight(
                            explosionCenter,
                            shieldPoint,
                            shield.transform.root,
                            shieldCollider,
                            shield,
                            context))
                    {
                        continue;
                    }

                    if (!shields.TryGetValue(shield, out ShieldCandidate existingShield) ||
                        distanceSqr < existingShield.DistanceSqr)
                    {
                        shields[shield] = new ShieldCandidate
                        {
                            Shield = shield,
                            DistanceSqr = distanceSqr
                        };
                    }

                    continue;
                }

                IProjectileDamageReceiver receiver =
                    FindDamageReceiver(candidateCollider);

                if (receiver == null)
                    continue;

                Component receiverComponent = receiver as Component;
                if (receiverComponent == null ||
                    !receiverComponent.gameObject.activeInHierarchy ||
                    (receiverComponent is Behaviour behaviour &&
                     !behaviour.isActiveAndEnabled))
                {
                    continue;
                }

                IProjectileDamageReceiverTarget groupedReceiver =
                    receiver as IProjectileDamageReceiverTarget;

                Object groupKey = groupedReceiver != null
                    ? groupedReceiver.ProjectileDamageGroupKey
                    : receiverComponent;

                Transform targetRoot = groupedReceiver != null
                    ? groupedReceiver.ProjectileDamageOcclusionRoot
                    : receiverComponent.transform.root;

                if (groupKey == null)
                    groupKey = receiverComponent;

                if (targetRoot == null)
                    targetRoot = receiverComponent.transform.root;

                // 発射者自身は範囲ダメージから除外する。
                if (IsSameHierarchy(targetRoot, context.OwnerRoot))
                    continue;

                Vector3 hitPoint =
                    candidateCollider.ClosestPoint(explosionCenter);
                float targetDistanceSqr =
                    (hitPoint - explosionCenter).sqrMagnitude;

                if (targetDistanceSqr > radiusSqr ||
                    !HasLineOfSight(
                        explosionCenter,
                        hitPoint,
                        targetRoot,
                        candidateCollider,
                        null,
                        context))
                {
                    continue;
                }

                if (!damageTargets.TryGetValue(groupKey, out DamageCandidate existingTarget) ||
                    targetDistanceSqr < existingTarget.DistanceSqr)
                {
                    damageTargets[groupKey] = new DamageCandidate
                    {
                        Receiver = receiver,
                        HitPoint = hitPoint,
                        DistanceSqr = targetDistanceSqr
                    };
                }
            }

            // 先に遮蔽判定を全て完了してからShield耐久を削る。
            // この爆発でShieldが壊れても、同じ爆発が背後のPlayerへ抜けないようにする。
            foreach (ShieldCandidate shieldCandidate in shields.Values)
            {
                float damageRatio = EvaluateDamageRatio(
                    shieldCandidate.DistanceSqr,
                    radiusSqr);

                float shieldDamage = context.ShieldDamage * damageRatio;
                if (shieldDamage > 0f && shieldCandidate.Shield != null)
                {
                    shieldCandidate.Shield.ReceiveProjectileHit(
                        shieldDamage,
                        context.CollisionInfo.Self);
                }
            }

            foreach (DamageCandidate damageCandidate in damageTargets.Values)
            {
                float damageRatio = EvaluateDamageRatio(
                    damageCandidate.DistanceSqr,
                    radiusSqr);

                float damage = context.Damage * damageRatio;
                if (damage <= 0f || damageCandidate.Receiver == null)
                    continue;

                // PlayerDamageHitbox側では -HitDirection を出血Effectの外向き方向に使う。
                // そのためHitDirectionには「被弾位置から爆心地へ向かう方向」を渡す。
                Vector3 hitDirection =
                    explosionCenter - damageCandidate.HitPoint;

                if (hitDirection.sqrMagnitude < 0.000001f)
                {
                    hitDirection = context.Projectile != null
                        ? -context.Projectile.ImpactDirection
                        : Vector3.zero;
                }

                damageCandidate.Receiver.ReceiveProjectileDamage(
                    new ProjectileDamageInfo(
                        damage,
                        context.OwnerRoot,
                        damageCandidate.HitPoint,
                        hitDirection));
            }

        }

        private bool HasLineOfSight(
            Vector3 origin,
            Vector3 targetPoint,
            Transform targetRoot,
            Collider targetCollider,
            ShieldSurface targetShield,
            ProjectileImpactContext context)
        {
            Vector3 toTarget = targetPoint - origin;
            float distance = toTarget.magnitude;

            // 爆心地が対象Collider内部なら、対象自身との間に遮蔽物はない。
            if (distance <= 0.005f)
                return true;

            Vector3 direction = toTarget / distance;
            int hitCount = Physics.RaycastNonAlloc(
                origin,
                direction,
                raycastResults,
                distance,
                settings.occlusionLayers,
                QueryTriggerInteraction.Ignore);

            RaycastHit[] hits = raycastResults;
            if (hitCount == raycastResults.Length)
            {
                // 遮蔽物をRaycastバッファから取りこぼさないよう、満杯時だけ全件取得する。
                hits = Physics.RaycastAll(
                    origin,
                    direction,
                    distance,
                    settings.occlusionLayers,
                    QueryTriggerInteraction.Ignore);
                hitCount = hits.Length;
            }

            for (int i = 0; i < hitCount; i++)
            {
                Collider hitCollider = hits[i].collider;
                if (hitCollider == null)
                    continue;

                if (hitCollider == targetCollider)
                    continue;

                ProjectileCollisionSystem projectile =
                    hitCollider.GetComponentInParent<ProjectileCollisionSystem>();
                if (projectile == context.CollisionInfo.Self)
                    continue;

                ShieldSurface hitShield = FindShield(hitCollider);
                if (hitShield != null)
                {
                    // 判定対象のShield自身は遮蔽物に数えない。
                    if (targetShield != null && hitShield == targetShield)
                        continue;

                    return false;
                }

                // 対象PlayerのCharacterController等、同じPlayer階層内のColliderは遮蔽物にしない。
                if (targetRoot != null && IsSameHierarchy(hitCollider.transform, targetRoot))
                    continue;

                // Wall、Floor、別PlayerのBody Colliderなどは遮蔽物として扱う。
                return false;
            }

            return true;
        }

        private float EvaluateDamageRatio(
            float distanceSqr,
            float radiusSqr)
        {
            if (!settings.useLinearDamageFalloff)
                return 1f;

            float normalizedDistance =
                Mathf.Clamp01(Mathf.Sqrt(distanceSqr / radiusSqr));

            return Mathf.Lerp(
                1f,
                settings.minimumDamageRatio,
                normalizedDistance);
        }

        private static ShieldSurface FindShield(Collider targetCollider)
        {
            return targetCollider != null
                ? targetCollider.GetComponentInParent<ShieldSurface>()
                : null;
        }

        private static IProjectileDamageReceiver FindDamageReceiver(
            Collider targetCollider)
        {
            if (targetCollider == null)
                return null;

            MonoBehaviour[] components =
                targetCollider.GetComponentsInParent<MonoBehaviour>(true);

            for (int i = 0; i < components.Length; i++)
            {
                MonoBehaviour component = components[i];
                if (component == null || !component.isActiveAndEnabled)
                    continue;

                if (component is IProjectileDamageReceiver receiver)
                    return receiver;
            }

            return null;
        }

        private static bool IsSameHierarchy(
            Transform first,
            Transform second)
        {
            if (first == null || second == null)
                return false;

            return first == second ||
                   first.IsChildOf(second) ||
                   second.IsChildOf(first);
        }
    }
}
