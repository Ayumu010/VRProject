using UnityEngine;
using UnityEngine.Rendering;

/// <summary>
/// 片手から伸びるマンティス刃の物理的な中心線とメッシュを生成する。
/// 根元と最初の節だけを手に固定し、それより先はVerlet積分と距離制約で動かす。
/// 手の移動・回転は根元から先端へ遅れて伝わり、先端は手の向きへ直接固定されない。
/// </summary>
[DisallowMultipleComponent]
[DefaultExecutionOrder(1000)]
public sealed class ScorpionMantisDeployBladeVisual : MonoBehaviour
{
    private const int CrossSectionVertexCount = 4;
    private const float FixedSimulationStep = 1f / 90f;
    private const int MaximumSubSteps = 4;

    private Transform handAnchor;
    private Transform playerRoot;

    private Mesh generatedMesh;
    private MeshFilter meshFilter;
    private MeshRenderer meshRenderer;
    private Material fallbackMaterial;

    private Vector3[] currentPositions;
    private Vector3[] previousPositions;
    private Vector3[] vertices;
    private int[] triangles;

    private Vector3 localOriginOffset;
    private Vector3 localDirection;

    private float maximumLength;
    private float bladeWidth;
    private float bladeThickness;
    private float waveAmplitude;
    private float waveCycles;
    private float waveSpeed;
    private float gravity;
    private float waveStiffness;
    private float maximumBendAngleRadians;
    private float bendConstraintStrength;
    private float damping;
    private float extension;
    private float simulationTime;

    // 曲げ制約用の目標距離
    private float[] targetBendDistances;

    // 制約反復回数を増やす
    private int constraintIterations = 10;

    private bool initialized;
    private bool chainInitialized;

    public int AttackPathPointCount => currentPositions != null ? currentPositions.Length : 0;
    public float Extension => extension;

    /// <summary>
    /// 物理チェーンと描画メッシュを初期化する。
    /// localDirectionはhandAnchorローカル座標で指定する。
    /// </summary>
    public bool Initialize(
        Transform anchor,
        Transform ownerRoot,
        Vector3 originOffset,
        Vector3 direction,
        float length,
        float width,
        float thickness,
        float snakeAmplitude,
        float snakeCycles,
        float snakeSpeed,
        float gravityScale,
        float restoringStiffness,
        float maxBendAngleDegrees,
        float bendStrength,
        float velocityDamping,
        int resolution,
        Material bladeMaterial)
    {
        if (initialized)
            return true;

        if (anchor == null)
        {
            Debug.LogError("ScorpionMantisDeployBladeVisual: Hand anchor is missing.", this);
            return false;
        }

        if (direction.sqrMagnitude <= 0.000001f)
        {
            Debug.LogError("ScorpionMantisDeployBladeVisual: Local blade direction is zero.", this);
            return false;
        }

        handAnchor = anchor;
        playerRoot = ownerRoot;
        localOriginOffset = originOffset;
        localDirection = direction.normalized;

        maximumLength = Mathf.Max(0.1f, length);
        bladeWidth = Mathf.Max(0.002f, width);
        bladeThickness = Mathf.Max(0.001f, thickness);
        waveAmplitude = Mathf.Max(0f, snakeAmplitude);
        waveCycles = Mathf.Max(0f, snakeCycles);
        waveSpeed = Mathf.Max(0f, snakeSpeed);
        gravity = Mathf.Max(0f, gravityScale);
        waveStiffness = Mathf.Max(0f, restoringStiffness);
        damping = Mathf.Clamp(velocityDamping, 0.8f, 1f);
        resolution = Mathf.Clamp(resolution, 12, 64);
        waveStiffness = Mathf.Max(0f, restoringStiffness);
        maximumBendAngleRadians =
            Mathf.Deg2Rad * Mathf.Clamp(maxBendAngleDegrees, 2f, 60f);
        bendConstraintStrength = Mathf.Clamp01(bendStrength);
        damping = Mathf.Clamp(velocityDamping, 0.8f, 1f);

        transform.SetParent(handAnchor, false);
        transform.localPosition = Vector3.zero;
        transform.localRotation = Quaternion.identity;
        transform.localScale = Vector3.one;

        meshFilter = gameObject.AddComponent<MeshFilter>();
        meshRenderer = gameObject.AddComponent<MeshRenderer>();

        generatedMesh = new Mesh
        {
            name = "ScorpionMantis_SnakeBlade_Runtime"
        };
        generatedMesh.MarkDynamic();
        meshFilter.sharedMesh = generatedMesh;

        if (bladeMaterial != null)
        {
            meshRenderer.sharedMaterial = bladeMaterial;
        }
        else
        {
            if (!CreateFallbackMaterial())
                return false;

            meshRenderer.sharedMaterial = fallbackMaterial;
        }

        meshRenderer.shadowCastingMode = ShadowCastingMode.Off;
        meshRenderer.receiveShadows = false;
        meshRenderer.enabled = false;

        currentPositions = new Vector3[resolution + 1];
        previousPositions = new Vector3[resolution + 1];
        targetBendDistances = new float[resolution + 1];
        vertices = new Vector3[currentPositions.Length * CrossSectionVertexCount];
        triangles = BuildTriangles(resolution);

        generatedMesh.vertices = vertices;
        generatedMesh.triangles = triangles;
        generatedMesh.RecalculateBounds();

        extension = 0f;
        simulationTime = 0f;
        initialized = true;
        chainInitialized = false;
        return true;
    }

    /// <summary>
    /// Controllerから展開率(0～1)を受け取る。
    /// 収納時は根元を基準にチェーン全体を縮め、自然に手元へ戻す。
    /// </summary>
    public void SetExtension(float normalizedExtension)
    {
        if (!initialized)
            return;

        float nextExtension = Mathf.Clamp01(normalizedExtension);
        float previousExtension = extension;

        if (previousExtension <= 0.001f && nextExtension > 0.001f)
        {
            extension = nextExtension;
            InitializeChainFromHand();
        }
        else if (previousExtension > 0.001f && !Mathf.Approximately(previousExtension, nextExtension))
        {
            // Deploy/Retractの長さ変化は根元を中心に比例させる。
            // 前フレーム位置も同じ比率で変えることで、長さ変更自体の速度が慣性に混ざらない。
            float ratio = nextExtension / previousExtension;
            Vector3 root = GetRootPosition();
            for (int i = 1; i < currentPositions.Length; i++)
            {
                currentPositions[i] = root + (currentPositions[i] - root) * ratio;
                previousPositions[i] = root + (previousPositions[i] - root) * ratio;
            }
        }

        extension = nextExtension;

        if (meshRenderer != null)
            meshRenderer.enabled = extension > 0.001f;

        if (extension <= 0.001f)
        {
            chainInitialized = false;
            if (currentPositions != null)
            {
                for (int i = 0; i < currentPositions.Length; i++)
                {
                    currentPositions[i] = Vector3.zero;
                    previousPositions[i] = Vector3.zero;
                }
            }
        }
    }

    /// <summary>攻撃判定用に、根元から先端までの中心線点をワールド座標で返す。</summary>
    public Vector3 GetAttackPathPoint(int index)
    {
        if (currentPositions == null || currentPositions.Length == 0)
            return transform.position;

        index = Mathf.Clamp(index, 0, currentPositions.Length - 1);
        return currentPositions[index];
    }

    private void LateUpdate()
    {
        if (!initialized || handAnchor == null || generatedMesh == null || extension <= 0.001f)
            return;

        if (!chainInitialized)
            InitializeChainFromHand();

        SimulateChain(Time.deltaTime);
        UpdateMesh();
    }

    private void InitializeChainFromHand()
    {
        if (currentPositions == null || currentPositions.Length < 3 || handAnchor == null)
            return;

        GetHandFrame(out Vector3 root, out Vector3 forward, out Vector3 side, out Vector3 up);

        int segmentCount = currentPositions.Length - 1;
        float currentLength = maximumLength * Mathf.Max(extension, 0.001f);

        for (int i = 0; i <= segmentCount; i++)
        {
            float t = i / (float)segmentCount;
            float phase = t * waveCycles * Mathf.PI * 2f;
            float amplitude = waveAmplitude * extension * t;
            Vector3 snakeOffset = side * (Mathf.Sin(phase) * amplitude)
                                + up * (Mathf.Sin(phase * 0.5f) * amplitude * 0.22f);

            Vector3 point = root + forward * (currentLength * t) + snakeOffset;
            currentPositions[i] = point;
            previousPositions[i] = point;
        }

        // 刃の付け根と最初の節だけを手の向きに固定する。
        currentPositions[0] = root;
        previousPositions[0] = root;
        float restLength = currentLength / segmentCount;
        currentPositions[1] = root + forward * restLength;
        previousPositions[1] = currentPositions[1];

        simulationTime = 0f;
        chainInitialized = true;
    }

    private void SimulateChain(float frameDeltaTime)
    {
        if (frameDeltaTime <= 0f || currentPositions.Length < 3)
            return;

        float clampedDelta = Mathf.Min(frameDeltaTime, FixedSimulationStep * MaximumSubSteps);
        int subSteps = Mathf.Clamp(
            Mathf.CeilToInt(clampedDelta / FixedSimulationStep),
            1,
            MaximumSubSteps);
        float stepDelta = clampedDelta / subSteps;

        for (int step = 0; step < subSteps; step++)
            SimulateSubStep(stepDelta);
    }

    private void SimulateSubStep(float deltaTime)
    {
        GetHandFrame(
            out Vector3 root,
            out Vector3 forward,
            out Vector3 side,
            out Vector3 up);

        int segmentCount = currentPositions.Length - 1;

        float currentLength = maximumLength * extension;
        float segmentLength = currentLength / segmentCount;

        Vector3 drivenFirstPoint = root + forward * segmentLength;

        // 根元と最初の節は手の動きに完全固定する。
        currentPositions[0] = root;
        previousPositions[0] = root;

        currentPositions[1] = drivenFirstPoint;
        previousPositions[1] = drivenFirstPoint;

        Vector3 gravityAcceleration = -up * gravity;

        float deltaTimeSquared = deltaTime * deltaTime;
        float inverseSegmentCount = 1f / segmentCount;

        // ---------------------------------------------
        // 1. Verlet積分
        // ---------------------------------------------

        for (int i = 2; i <= segmentCount; i++)
        {
            Vector3 current = currentPositions[i];
            Vector3 previous = previousPositions[i];

            Vector3 velocity = (current - previous) * damping;

            previousPositions[i] = current;

            float t = i * inverseSegmentCount;

            Vector3 desiredPoint = GetDesiredPoint(
                t,
                root,
                forward,
                side,
                up,
                currentLength,
                simulationTime);

            // 手の動きと蛇行形状に追従する。
            Vector3 waveAcceleration =
                (desiredPoint - current) * waveStiffness;

            Vector3 acceleration =
                gravityAcceleration + waveAcceleration;

            currentPositions[i] =
                current + velocity + acceleration * deltaTimeSquared;
        }

        // ---------------------------------------------
        // 2. 目標曲げ角を計算
        // ---------------------------------------------

        float minimumBendChord =
            2f * segmentLength *
            Mathf.Cos(maximumBendAngleRadians * 0.5f);

        for (int i = 1; i < segmentCount; i++)
        {
            float beforeT = (i - 1) * inverseSegmentCount;
            float afterT = (i + 1) * inverseSegmentCount;

            Vector3 desiredBefore = GetDesiredPoint(
                beforeT,
                root,
                forward,
                side,
                up,
                currentLength,
                simulationTime);

            Vector3 desiredAfter = GetDesiredPoint(
                afterT,
                root,
                forward,
                side,
                up,
                currentLength,
                simulationTime);

            float targetChord =
                Vector3.Distance(desiredBefore, desiredAfter);

            // 指定した最大角度より鋭く曲がらないようにする。
            targetBendDistances[i] =
                Mathf.Max(targetChord, minimumBendChord);
        }

        // ---------------------------------------------
        // 3. 距離制約 + 曲げ制約
        // ---------------------------------------------

        for (int iteration = 0;
             iteration < constraintIterations;
             iteration++)
        {
            currentPositions[0] = root;
            currentPositions[1] = drivenFirstPoint;

            // 各節の長さを維持する。
            for (int i = 1; i < segmentCount; i++)
            {
                Vector3 delta =
                    currentPositions[i + 1] - currentPositions[i];

                float distance = delta.magnitude;

                if (distance <= 0.000001f)
                    continue;

                Vector3 correction =
                    delta * ((distance - segmentLength) / distance);

                if (i == 1)
                {
                    MoveChainPoint(i + 1, -correction);
                }
                else
                {
                    Vector3 halfCorrection = correction * 0.5f;

                    MoveChainPoint(i, halfCorrection);
                    MoveChainPoint(i + 1, -halfCorrection);
                }
            }

            // 節同士の曲がり具合を制御する。
            for (int centerIndex = 1;
                 centerIndex < segmentCount;
                 centerIndex++)
            {
                SolveBendDistanceConstraint(
                    centerIndex,
                    targetBendDistances[centerIndex]);
            }
        }

        currentPositions[0] = root;
        currentPositions[1] = drivenFirstPoint;

        previousPositions[0] = root;
        previousPositions[1] = drivenFirstPoint;

        simulationTime += deltaTime;
    }

    /// <summary>
    /// 手の位置・向きと時間から目標となる蛇行形状を取得する。
    /// </summary>
    private Vector3 GetDesiredPoint(
        float t,
        Vector3 root,
        Vector3 forward,
        Vector3 side,
        Vector3 up,
        float currentLength,
        float time)
    {
        float phase =
            t * waveCycles * Mathf.PI * 2f -
            time * waveSpeed;

        float amplitude =
            waveAmplitude * extension * t;

        Vector3 waveOffset =
            side * (Mathf.Sin(phase) * amplitude) +
            up * (Mathf.Sin(phase * 0.5f) * amplitude * 0.22f);

        return root +
               forward * (currentLength * t) +
               waveOffset;
    }

    /// <summary>
    /// 隣接する2節の角度を維持する曲げ制約。
    /// 目標形状に応じた節間距離を保つ。
    /// </summary>
    private void SolveBendDistanceConstraint(
        int centerIndex,
        float targetDistance)
    {
        if (bendConstraintStrength <= 0.0001f)
            return;

        int leftIndex = centerIndex - 1;
        int rightIndex = centerIndex + 1;

        Vector3 delta =
            currentPositions[rightIndex] -
            currentPositions[leftIndex];

        float distance = delta.magnitude;

        if (distance <= 0.000001f)
            return;

        float difference = distance - targetDistance;

        if (Mathf.Abs(difference) <= 0.00001f)
            return;

        Vector3 correction =
            delta *
            (difference / distance * bendConstraintStrength);

        // 根元と最初の節は固定。
        bool leftFixed = leftIndex <= 1;
        bool rightFixed = rightIndex <= 1;

        if (leftFixed && rightFixed)
            return;

        if (leftFixed)
        {
            MoveChainPoint(rightIndex, -correction);
        }
        else if (rightFixed)
        {
            MoveChainPoint(leftIndex, correction);
        }
        else
        {
            Vector3 halfCorrection = correction * 0.5f;

            MoveChainPoint(leftIndex, halfCorrection);
            MoveChainPoint(rightIndex, -halfCorrection);
        }
    }

    /// <summary>
    /// Verletの速度を不必要に変化させないよう、
    /// 現在位置と前回位置を同じ量だけ補正する。
    /// </summary>
    private void MoveChainPoint(int index, Vector3 offset)
    {
        currentPositions[index] += offset;
        previousPositions[index] += offset;
    }

    private void UpdateMesh()
    {
        int pointCount = currentPositions.Length;
        Vector3 referenceUp = playerRoot != null ? playerRoot.up : handAnchor.up;
        Vector3 previousSide = Vector3.zero;

        for (int i = 0; i < pointCount; i++)
        {
            Vector3 tangent;
            if (i == 0)
                tangent = currentPositions[1] - currentPositions[0];
            else if (i == pointCount - 1)
                tangent = currentPositions[i] - currentPositions[i - 1];
            else
                tangent = currentPositions[i + 1] - currentPositions[i - 1];

            if (tangent.sqrMagnitude <= 0.000001f)
                tangent = handAnchor.TransformDirection(localDirection);
            tangent.Normalize();

            Vector3 widthDirection;
            if (i > 0 && previousSide.sqrMagnitude > 0.000001f)
            {
                widthDirection = Vector3.ProjectOnPlane(previousSide, tangent);
            }
            else
            {
                widthDirection = Vector3.Cross(tangent, referenceUp);
                if (widthDirection.sqrMagnitude <= 0.000001f)
                    widthDirection = Vector3.Cross(tangent, handAnchor.right);
            }

            if (widthDirection.sqrMagnitude <= 0.000001f)
                widthDirection = Vector3.Cross(tangent, Vector3.forward);
            if (widthDirection.sqrMagnitude <= 0.000001f)
                widthDirection = Vector3.right;

            widthDirection.Normalize();
            if (previousSide.sqrMagnitude > 0.000001f && Vector3.Dot(widthDirection, previousSide) < 0f)
                widthDirection = -widthDirection;

            Vector3 normal = Vector3.Cross(tangent, widthDirection);
            if (normal.sqrMagnitude <= 0.000001f)
                normal = referenceUp;
            normal.Normalize();
            previousSide = widthDirection;

            float t = i / (float)(pointCount - 1);
            float taper = Mathf.Lerp(1f, 0.35f, t);
            float halfWidth = bladeWidth * taper * 0.5f;
            float halfThickness = bladeThickness * taper * 0.5f;
            Vector3 widthOffset = widthDirection * halfWidth;
            Vector3 thicknessOffset = normal * halfThickness;
            Vector3 center = currentPositions[i];

            int vertexIndex = i * CrossSectionVertexCount;
            vertices[vertexIndex] = transform.InverseTransformPoint(center + widthOffset + thicknessOffset);
            vertices[vertexIndex + 1] = transform.InverseTransformPoint(center - widthOffset + thicknessOffset);
            vertices[vertexIndex + 2] = transform.InverseTransformPoint(center - widthOffset - thicknessOffset);
            vertices[vertexIndex + 3] = transform.InverseTransformPoint(center + widthOffset - thicknessOffset);
        }

        generatedMesh.vertices = vertices;
        generatedMesh.RecalculateNormals();
        generatedMesh.RecalculateBounds();
    }

    private void GetHandFrame(
        out Vector3 root,
        out Vector3 forward,
        out Vector3 side,
        out Vector3 up)
    {
        root = handAnchor.TransformPoint(localOriginOffset);
        forward = handAnchor.TransformDirection(localDirection);
        if (forward.sqrMagnitude <= 0.000001f)
            forward = handAnchor.forward;
        forward.Normalize();

        up = playerRoot != null ? playerRoot.up : handAnchor.up;
        side = Vector3.Cross(forward, up);
        if (side.sqrMagnitude <= 0.000001f)
            side = Vector3.Cross(forward, handAnchor.right);
        if (side.sqrMagnitude <= 0.000001f)
            side = Vector3.right;
        side.Normalize();
        up = Vector3.Cross(side, forward);
        if (up.sqrMagnitude <= 0.000001f)
            up = playerRoot != null ? playerRoot.up : Vector3.up;
        up.Normalize();
    }

    private Vector3 GetRootPosition()
    {
        return handAnchor != null
            ? handAnchor.TransformPoint(localOriginOffset)
            : transform.position;
    }

    private bool CreateFallbackMaterial()
    {
        Shader shader = Shader.Find("Universal Render Pipeline/Lit");
        if (shader == null)
            shader = Shader.Find("Standard");

        if (shader == null)
        {
            Debug.LogError("ScorpionMantisDeployBladeVisual: No compatible shader was found.", this);
            return false;
        }

        fallbackMaterial = new Material(shader)
        {
            name = "ScorpionMantisSnakeBlade_Fallback_Runtime"
        };

        Color bladeColor = new Color(1f, 0.9137f, 0.8627f, 1f);
        if (fallbackMaterial.HasProperty("_BaseColor"))
            fallbackMaterial.SetColor("_BaseColor", bladeColor);
        if (fallbackMaterial.HasProperty("_Color"))
            fallbackMaterial.SetColor("_Color", bladeColor);
        if (fallbackMaterial.HasProperty("_Metallic"))
            fallbackMaterial.SetFloat("_Metallic", 0.15f);
        if (fallbackMaterial.HasProperty("_Smoothness"))
            fallbackMaterial.SetFloat("_Smoothness", 0.85f);

        return true;
    }

    private static int[] BuildTriangles(int segmentCount)
    {
        int[] result = new int[segmentCount * CrossSectionVertexCount * 6];
        int writeIndex = 0;

        for (int segment = 0; segment < segmentCount; segment++)
        {
            int current = segment * CrossSectionVertexCount;
            int next = (segment + 1) * CrossSectionVertexCount;

            for (int edge = 0; edge < CrossSectionVertexCount; edge++)
            {
                int nextEdge = (edge + 1) % CrossSectionVertexCount;
                int a = current + edge;
                int b = current + nextEdge;
                int c = next + nextEdge;
                int d = next + edge;

                result[writeIndex++] = a;
                result[writeIndex++] = b;
                result[writeIndex++] = c;
                result[writeIndex++] = a;
                result[writeIndex++] = c;
                result[writeIndex++] = d;
            }
        }

        return result;
    }

    private void OnDestroy()
    {
        if (generatedMesh != null)
            Destroy(generatedMesh);

        if (fallbackMaterial != null)
            Destroy(fallbackMaterial);
    }
}
