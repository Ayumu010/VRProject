using System.Collections.Generic;
using UnityEngine;
using UnityEngine.Rendering;

[DisallowMultipleComponent]
[RequireComponent(typeof(MeshFilter))]
[RequireComponent(typeof(MeshRenderer))]
public sealed class KogetsuSenkuSlashProjectile : MonoBehaviour
{
    private const int MeshSegments = 28;
    private const int CollisionSamples = 17;
    private const int HitBufferSize = 64;

    private enum HitKind
    {
        None,
        Shield,
        Damageable,
        Environment
    }

    private struct HitCandidate
    {
        public HitKind Kind;
        public float Distance;
        public Vector3 Point;

        public ShieldSurface Shield;
        public IKogetsuDamageReceiver Receiver;
        public MonoBehaviour ReceiverComponent;

        public bool IsValid => Kind != HitKind.None;
    }

    private Mesh generatedMesh;
    private MeshRenderer meshRenderer;

    private Vector3 origin;
    private Vector3 forward;

    private float projectileSpeed;
    private float maximumDistance;
    private float travelledDistance;

    private float baseDamage;
    private float damageMultiplier;
    private float maximumDistanceDamageMultiplier;
    private float swingSpeed;

    private float collisionRadius;
    private float fadeDuration;
    private float fadeRemaining;

    private Transform ownerRoot;
    private KogetsuWeapon weapon;

    private TriggerSide sourceSide;
    private TriggerSide holderSide;

    private Quaternion slashRotation;
    private Material slashMaterial;

    private LayerMask collisionLayers;

    private bool initialized;
    private bool fading;

    private Vector3[] vertices;
    private Color[] baseColors;
    private Color[] runtimeColors;
    private int[] triangles;

    private readonly HashSet<int> hitReceiverIds =
        new HashSet<int>();

    private readonly Collider[] overlapBuffer =
        new Collider[HitBufferSize];

    private readonly RaycastHit[] castBuffer =
        new RaycastHit[HitBufferSize];

    private readonly List<MonoBehaviour> receiverComponents =
        new List<MonoBehaviour>(8);

    public bool Initialize(
        KogetsuWeapon sourceWeapon,
        Transform attackerRoot,
        TriggerSide attackerSide,
        TriggerSide attackingHand,
        Vector3 startPosition,
        Vector3 attackDirection,
        Vector3 slashUp,
        float attackingSwingSpeed,
        float damage,
        float damageScale,
        float maximumRange,
        float speed,
        float crescentWidth,
        float crescentHeight,
        float crescentThickness,
        float hitRadius,
        float maximumDamageScale,
        float fadeTime,
        Material material,
        LayerMask layers)
    {
        if (attackerRoot == null ||
            attackDirection.sqrMagnitude < 0.0001f ||
            material == null)
        {
            Debug.LogError(
                "SenkuProjectile: Invalid initialization parameters.",
                this);

            return false;
        }

        weapon = sourceWeapon;
        ownerRoot = attackerRoot;

        sourceSide = attackerSide;
        holderSide = attackingHand;

        origin = startPosition;
        forward = attackDirection.normalized;

        slashUp = Vector3.ProjectOnPlane(
            slashUp,
            forward);

        if (slashUp.sqrMagnitude < 0.0001f)
            slashUp = Vector3.ProjectOnPlane(
                Vector3.up,
                forward);

        if (slashUp.sqrMagnitude < 0.0001f)
            slashUp = Vector3.Cross(
                forward,
                Vector3.right);

        slashUp.Normalize();

        slashRotation = Quaternion.LookRotation(
            forward,
            slashUp);

        transform.SetPositionAndRotation(
            origin,
            slashRotation);

        projectileSpeed = Mathf.Max(0.1f, speed);
        maximumDistance = Mathf.Max(0.1f, maximumRange);

        baseDamage = Mathf.Max(0f, damage);
        damageMultiplier = Mathf.Max(0.01f, damageScale);

        maximumDistanceDamageMultiplier =
            Mathf.Max(1f, maximumDamageScale);

        swingSpeed = attackingSwingSpeed;

        collisionRadius = Mathf.Max(0.01f, hitRadius);
        fadeDuration = Mathf.Max(0.01f, fadeTime);

        slashMaterial = material;
        collisionLayers = layers;

        if (!BuildMesh(
                crescentWidth,
                crescentHeight,
                crescentThickness))
        {
            return false;
        }

        initialized = true;

        return true;
    }

    // ==================================================
    // Mesh
    // ==================================================

    private bool BuildMesh(
        float width,
        float height,
        float thickness)
    {
        MeshFilter filter = GetComponent<MeshFilter>();
        meshRenderer = GetComponent<MeshRenderer>();

        generatedMesh = new Mesh
        {
            name = "Kogetsu_Senku_Crescent_Runtime"
        };

        generatedMesh.MarkDynamic();

        filter.sharedMesh = generatedMesh;

        meshRenderer.sharedMaterial = slashMaterial;
        meshRenderer.shadowCastingMode = ShadowCastingMode.Off;
        meshRenderer.receiveShadows = false;
        meshRenderer.sortingOrder = 10;

        width = Mathf.Max(0.05f, width);
        height = Mathf.Max(0.05f, height);
        thickness = Mathf.Clamp(thickness, 0.01f, height);

        meshBoundsWidth = width;
        meshBoundsHeight = height;
        meshBoundsThickness = thickness;

        int vertexCount = (MeshSegments + 1) * 2;

        vertices = new Vector3[vertexCount];
        baseColors = new Color[vertexCount];
        runtimeColors = new Color[vertexCount];


        triangles = new int[
            MeshSegments * 12
        ];

        for (int i = 0; i <= MeshSegments; i++)
        {
            float t = i / (float)MeshSegments;

            float curve = Mathf.Sin(Mathf.PI * t);

            float outerX =
                (t - 0.5f) * width;

            float outerY =
                curve * height * 0.5f;

            // 内側の曲線を外側より内側にずらす。
            // 両端が尖った三日月形状になる。
            float innerX =
                outerX + width * 0.07f * curve;

            float innerY =
                outerY - thickness * curve;

            int index = i * 2;

            vertices[index] = new Vector3(
                innerX,
                innerY,
                0f);

            vertices[index + 1] = new Vector3(
                outerX,
                outerY,
                0f);

            // 両端を透明に、中央を明るくする。
            baseColors[index] = new Color(
                1f, 1f, 1f, curve * 0.65f);

            baseColors[index + 1] = new Color(
                1f, 1f, 1f, curve);
        }

        int triangleIndex = 0;

        for (int i = 0; i < MeshSegments; i++)
        {
            int a = i * 2;
            int b = a + 1;
            int c = a + 2;
            int d = a + 3;

            // 表面
            triangles[triangleIndex++] = a;
            triangles[triangleIndex++] = b;
            triangles[triangleIndex++] = c;

            triangles[triangleIndex++] = b;
            triangles[triangleIndex++] = d;
            triangles[triangleIndex++] = c;

            // 裏面
            triangles[triangleIndex++] = c;
            triangles[triangleIndex++] = b;
            triangles[triangleIndex++] = a;

            triangles[triangleIndex++] = c;
            triangles[triangleIndex++] = d;
            triangles[triangleIndex++] = b;
        }

        generatedMesh.vertices = vertices;
        generatedMesh.triangles = triangles;
        generatedMesh.colors = baseColors;

        generatedMesh.RecalculateNormals();
        generatedMesh.RecalculateBounds();

        return meshRenderer.sharedMaterial != null;
    }

    private Vector3 GetLocalCollisionPoint(float t)
    {
        float curve = Mathf.Sin(Mathf.PI * t);

        float outerX = (t - 0.5f) *
            GetWidth();

        float outerY = curve * GetHeight() * 0.5f;

        float innerX =
            outerX + GetWidth() * 0.07f * curve;

        float innerY =
            outerY - GetThickness() * curve;

        return new Vector3(
            (innerX + outerX) * 0.5f,
            (innerY + outerY) * 0.5f,
            0f);
    }

    private float GetWidth()
    {
        return meshBoundsWidth;
    }

    private float GetHeight()
    {
        return meshBoundsHeight;
    }

    private float GetThickness()
    {
        return meshBoundsThickness;
    }

    private float meshBoundsWidth;
    private float meshBoundsHeight;
    private float meshBoundsThickness;

    private void BeginFadeAtDistance(float distance)
    {
        travelledDistance = Mathf.Clamp(
            distance,
            0f,
            maximumDistance);

        transform.position =
            origin + forward * travelledDistance;

        BeginFade();
    }

    // ==================================================
    // Movement
    // ==================================================

    private void Update()
    {
        if (!initialized)
            return;

        if (fading)
        {
            UpdateFade();
            return;
        }

        PlayerDamageHitboxRig.SyncAllForCombat();

        float previousDistance = travelledDistance;

        float nextDistance = Mathf.Min(
            maximumDistance,
            travelledDistance +
            projectileSpeed * Time.deltaTime);

        ProcessCollisions(
            previousDistance,
            nextDistance);

        if (fading)
            return;

        travelledDistance = nextDistance;

        transform.position =
            origin + forward * travelledDistance;

        if (travelledDistance >= maximumDistance)
            BeginFade();
    }

    // ==================================================
    // Collision
    // ==================================================


    private void ProcessCollisions(
        float previousDistance,
        float currentDistance)
    {
        float searchStartDistance = previousDistance;

        // ダメージ対象や破壊されたShieldを処理した後、
        // 同じフレーム内の残り区間を再検索する。
        while (searchStartDistance <= currentDistance + 0.0001f)
        {
            float stepDistance = Mathf.Max(
                0f,
                currentDistance - searchStartDistance);

            HitCandidate bestHit = default;

            float bestDefenseDistance =
                float.PositiveInfinity;

            SenkuSlashDefense bestDefense = null;
            Vector3 bestDefensePoint = Vector3.zero;

            IReadOnlyList<SenkuSlashDefense> defenses =
                SenkuSlashDefense.ActiveDefenses;

            for (int i = 0; i < CollisionSamples; i++)
            {
                float t = i /
                    (float)(CollisionSamples - 1);

                Vector3 localPoint =
                    GetLocalCollisionPoint(t);

                Vector3 rotatedPoint =
                    slashRotation * localPoint;

                Vector3 from =
                    origin +
                    forward * searchStartDistance +
                    rotatedPoint;

                Vector3 to =
                    origin +
                    forward * currentDistance +
                    rotatedPoint;

                // ------------------------------------------
                // 弧月・スコーピオンによる防御判定
                // ------------------------------------------

                for (int j = 0; j < defenses.Count; j++)
                {
                    SenkuSlashDefense defense = defenses[j];

                    if (defense == null ||
                        defense.OwnerRoot == ownerRoot)
                    {
                        continue;
                    }

                    if (!defense.TryGetBlockContact(
                            from,
                            to,
                            collisionRadius,
                            forward,
                            ownerRoot,
                            out float fraction,
                            out Vector3 point))
                    {
                        continue;
                    }

                    float distance =
                        fraction * stepDistance;

                    if (distance < bestDefenseDistance)
                    {
                        bestDefenseDistance = distance;
                        bestDefense = defense;
                        bestDefensePoint = point;
                    }
                }

                // ------------------------------------------
                // 物理衝突：移動経路
                // ------------------------------------------

                if (stepDistance > 0.0001f)
                {
                    int hitCount = Physics.SphereCastNonAlloc(
                        from,
                        collisionRadius,
                        forward,
                        castBuffer,
                        stepDistance,
                        collisionLayers,
                        QueryTriggerInteraction.Collide);

                    for (int h = 0; h < hitCount; h++)
                    {
                        RaycastHit hit = castBuffer[h];

                        if (hit.collider == null)
                            continue;

                        ConsiderCollider(
                            hit.collider,
                            hit.point,
                            hit.distance,
                            ref bestHit);
                    }
                }

                // ------------------------------------------
                // 開始位置の重なり判定
                // ------------------------------------------

                int startOverlapCount =
                    Physics.OverlapSphereNonAlloc(
                        from,
                        collisionRadius,
                        overlapBuffer,
                        collisionLayers,
                        QueryTriggerInteraction.Collide);

                for (int h = 0; h < startOverlapCount; h++)
                {
                    Collider collider = overlapBuffer[h];

                    if (collider == null)
                        continue;

                    ConsiderCollider(
                        collider,
                        collider.ClosestPoint(from),
                        0f,
                        ref bestHit);
                }

                // ------------------------------------------
                // 終点の重なり判定
                // ------------------------------------------

                if (stepDistance > 0.0001f)
                {
                    int endOverlapCount =
                        Physics.OverlapSphereNonAlloc(
                            to,
                            collisionRadius,
                            overlapBuffer,
                            collisionLayers,
                            QueryTriggerInteraction.Collide);

                    for (int h = 0; h < endOverlapCount; h++)
                    {
                        Collider collider = overlapBuffer[h];

                        if (collider == null)
                            continue;

                        ConsiderCollider(
                            collider,
                            collider.ClosestPoint(to),
                            stepDistance,
                            ref bestHit);
                    }
                }
            }

            // ----------------------------------------------
            // 防御が物理衝突より手前にある場合
            // ----------------------------------------------

            if (bestDefense != null &&
                (!bestHit.IsValid ||
                 bestDefenseDistance <= bestHit.Distance))
            {
                bestDefense.NotifyBlocked(
                    forward,
                    bestDefensePoint);

                BeginFadeAtDistance(
                    searchStartDistance +
                    bestDefenseDistance);

                return;
            }

            if (!bestHit.IsValid)
                return;

            float impactDistance = Mathf.Clamp(
                searchStartDistance + bestHit.Distance,
                searchStartDistance,
                currentDistance);

            float distanceMultiplier = Mathf.Lerp(
                1f,
                maximumDistanceDamageMultiplier,
                Mathf.Clamp01(
                    impactDistance / maximumDistance));

            float impactDamage =
                baseDamage *
                damageMultiplier *
                distanceMultiplier;

            // ----------------------------------------------
            // 命中結果
            // ----------------------------------------------

            switch (bestHit.Kind)
            {
                case HitKind.Shield:
                    {
                        ShieldSurface shield =
                            bestHit.Shield;

                        if (shield == null)
                            return;

                        shield.ReceiveProjectileHit(
                            impactDamage);

                        // 壊れなければ、衝突位置で停止する。
                        if (!shield.IsBroken)
                        {
                            BeginFadeAtDistance(impactDistance);
                            return;
                        }

                        // 壊れたShieldは通過し、残り区間を再判定する。
                        searchStartDistance = Mathf.Min(
                            currentDistance,
                            impactDistance + 0.001f);

                        continue;
                    }

                case HitKind.Damageable:
                    {
                        ApplyDamage(
                            bestHit,
                            impactDamage);

                        // ダメージ対象を処理した後も貫通する。
                        // すでに命中した対象はHitGroupで除外される。
                        searchStartDistance = Mathf.Min(
                            currentDistance,
                            impactDistance + 0.001f);

                        continue;
                    }

                case HitKind.Environment:
                    {
                        BeginFadeAtDistance(impactDistance);
                        return;
                    }

                default:
                    return;
            }
        }
    }

    private void ConsiderCollider(
        Collider target,
        Vector3 hitPoint,
        float distance,
        ref HitCandidate best)
    {
        if (target == null ||
            IsOwnObject(target.transform))
        {
            return;
        }

        // シールドを最優先で判定する。
        ShieldSurface shield =
            target.GetComponentInParent<ShieldSurface>();

        if (shield != null && !shield.IsBroken)
        {
            SetCandidate(
                HitKind.Shield,
                distance,
                hitPoint,
                shield,
                null,
                null,
                ref best);

            return;
        }

        // 武器の実Colliderは防御Registryで処理する。
        if (target.GetComponentInParent<SenkuSlashDefense>() != null ||
            target.GetComponentInParent<KogetsuWeapon>() != null ||
            target.GetComponentInParent<ScorpionBladeVisual>() != null)
        {
            return;
        }

        if (TryFindDamageReceiver(
                target,
                out IKogetsuDamageReceiver receiver,
                out MonoBehaviour component))
        {

            int receiverId =
                GetReceiverHitGroupId(component);

            if (hitReceiverIds.Contains(receiverId))
                return;

            SetCandidate(
                HitKind.Damageable,
                distance,
                hitPoint,
                null,
                receiver,
                component,
                ref best);

            return;
        }

        // DamageReceiverを持たないTriggerは無視。
        if (target.isTrigger)
            return;

        // 通常の壁などは斬撃を遮る。
        SetCandidate(
            HitKind.Environment,
            distance,
            hitPoint,
            null,
            null,
            null,
            ref best);
    }

    private static void SetCandidate(
        HitKind kind,
        float distance,
        Vector3 point,
        ShieldSurface shield,
        IKogetsuDamageReceiver receiver,
        MonoBehaviour component,
        ref HitCandidate best)
    {
        if (best.IsValid && distance >= best.Distance)
            return;

        best = new HitCandidate
        {
            Kind = kind,
            Distance = distance,
            Point = point,
            Shield = shield,
            Receiver = receiver,
            ReceiverComponent = component
        };
    }

    private bool TryFindDamageReceiver(
        Collider target,
        out IKogetsuDamageReceiver receiver,
        out MonoBehaviour receiverComponent)
    {
        receiver = null;
        receiverComponent = null;

        receiverComponents.Clear();

        target.GetComponentsInParent<MonoBehaviour>(
            true,
            receiverComponents);

        for (int i = 0; i < receiverComponents.Count; i++)
        {
            MonoBehaviour component =
                receiverComponents[i];

            if (component == null ||
                !component.isActiveAndEnabled)
            {
                continue;
            }

            if (component is IKogetsuDamageReceiver found)
            {
                receiver = found;
                receiverComponent = component;
                return true;
            }
        }

        return false;
    }


    private static int GetReceiverHitGroupId(
        MonoBehaviour receiverComponent)
    {
        if (receiverComponent == null)
            return 0;

        IProjectileDamageReceiverTarget groupedReceiver =
            receiverComponent as IProjectileDamageReceiverTarget;

        UnityEngine.Object groupKey =
            groupedReceiver != null
                ? groupedReceiver.ProjectileDamageGroupKey
                : null;

        // PlayerDamageHitboxならPlayerHealth単位でまとめる。
        // それ以外の受信側は従来どおりコンポーネント単位。
        return groupKey != null
            ? groupKey.GetInstanceID()
            : receiverComponent.GetInstanceID();
    }


    private void ApplyDamage(
        HitCandidate hit,
        float damage)
    {
        if (hit.Receiver == null ||
            hit.ReceiverComponent == null)
        {
            return;
        }

        int receiverId =
            GetReceiverHitGroupId(hit.ReceiverComponent);

        if (!hitReceiverIds.Add(receiverId))
            return;

        KogetsuDamageInfo info =
            new KogetsuDamageInfo(
                weapon,
                ownerRoot,
                sourceSide,
                holderSide,
                hit.Point,
                forward,
                damage,
                swingSpeed,
                true);

        try
        {
            hit.Receiver.ReceiveKogetsuDamage(info);
        }
        catch (System.Exception exception)
        {
            Debug.LogException(
                exception,
                hit.ReceiverComponent);
        }
    }

    private bool IsOwnObject(Transform target)
    {
        return target == ownerRoot ||
               (ownerRoot != null &&
                target != null &&
                target.IsChildOf(ownerRoot));
    }

    // ==================================================
    // Fade
    // ==================================================

    private void BeginFade()
    {
        if (fading)
            return;

        fading = true;
        fadeRemaining = fadeDuration;

        SetAlpha(1f);
    }

    private void UpdateFade()
    {
        fadeRemaining -= Time.deltaTime;

        float alpha = Mathf.Clamp01(
            fadeRemaining / fadeDuration);

        SetAlpha(alpha);

        if (fadeRemaining <= 0f)
            Destroy(gameObject);
    }

    private void SetAlpha(float alpha)
    {
        if (generatedMesh == null ||
            baseColors == null)
        {
            return;
        }

        for (int i = 0; i < baseColors.Length; i++)
        {
            Color color = baseColors[i];
            color.a *= alpha;

            runtimeColors[i] = color;
        }

        generatedMesh.colors = runtimeColors;
    }

    // ==================================================
    // Cleanup
    // ==================================================

    private void OnDestroy()
    {
        if (generatedMesh != null)
        {
            if (Application.isPlaying)
                Destroy(generatedMesh);
            else
                DestroyImmediate(generatedMesh);
        }
    }
}