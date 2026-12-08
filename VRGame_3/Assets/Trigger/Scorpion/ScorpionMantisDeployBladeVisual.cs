using UnityEngine;
using UnityEngine.Rendering;

/// <summary>
/// 片手から展開するマンティス刃の形状とメッシュを生成する。
/// 展開方向は開始時に固定し、根元は手に接続したまま位置ノイズを安定化する。
/// 刃は一定長の区間で構成し、区間ごとの最大曲げ角度を制限して
/// 硬質な連続ブレードとして大きく蛇行させる。
/// </summary>
[DisallowMultipleComponent]
[DefaultExecutionOrder(1000)]
public sealed class ScorpionMantisDeployBladeVisual : MonoBehaviour
{
    private const int CrossSectionVertexCount = 4;
    private const float FixedSimulationStep = 1f / 90f;
    private const int MaximumSubSteps = 4;

    // 手の細かな位置ブレを抑えるOne Euro Filterの設定。
    // cutoffはHz。移動速度が大きいときは追従性を上げる。
    private const float RootPositionMinCutoff = 4f;
    private const float RootPositionBeta = 1.5f;
    private const float RootVelocityCutoff = 2f;

    // 手元からこの距離までの区間で、実際の手位置から安定化位置へ滑らかに移行する。
    // 根元の点自体は常にHandAttachPointに一致する。
    private const float RootStabilizationDistance = 1.0f;

    private Transform handAnchor;
    private Transform playerRoot;

    private Mesh generatedMesh;
    private MeshFilter meshFilter;
    private MeshRenderer meshRenderer;
    private Material fallbackMaterial;

    private Vector3[] currentPositions;
    private Vector3[] desiredPositions;

    // 表示用の中心線。実際の中心線とは分離する。
    private Vector3[] renderPositions;

    private Vector3[] vertices;
    private int[] triangles;

    // 現在メッシュに設定している表示区間数
    private int lastVisibleSegmentCount = -1;

    private Vector3 localOriginOffset;
    private Vector3 localDirection;

    // 発動時の手首ローカルオフセットをワールド方向で固定する。
    // 手首の回転だけで刃の根元が円運動しないようにする。
    private Vector3 fixedOriginOffset;

    // 展開開始時に確定し、収納完了まで変更しないワールド方向。
    // 根元位置だけはHandAttachPointの現在位置へ接続し続ける。
    private Vector3 fixedRootPosition;
    private Vector3 filteredRootPosition;
    private Vector3 previousRawRootPosition;
    private Vector3 filteredRootVelocity;
    private Vector3 rootStabilizationOffset;
    private Vector3 fixedForward;
    private Vector3 fixedSide;
    private Vector3 fixedUp;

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
    private float currentWaveSpeed;

    private bool initialized;
    private bool handFrameCaptured;
    private bool rootFilterInitialized;
    private bool chainInitialized;
    private bool waveMotionStarted;

    public int AttackPathPointCount =>
        currentPositions != null ? currentPositions.Length : 0;

    public float Extension => extension;

    /// <summary>
    /// 刃の形状制御とメッシュを初期化する。
    /// 引数と順序は既存のScorpionTriggerBehaviourからの呼び出しと互換性を維持する。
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
            Debug.LogError(
                "ScorpionMantisDeployBladeVisual: Hand anchor is missing.",
                this);
            return false;
        }

        if (direction.sqrMagnitude <= 0.000001f)
        {
            Debug.LogError(
                "ScorpionMantisDeployBladeVisual: Local blade direction is zero.",
                this);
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
        waveStiffness = Mathf.Max(0.01f, restoringStiffness);
        maximumBendAngleRadians =
            Mathf.Deg2Rad * Mathf.Clamp(maxBendAngleDegrees, 2f, 60f);
        bendConstraintStrength = Mathf.Clamp01(bendStrength);
        damping = Mathf.Clamp(velocityDamping, 0.8f, 1f);
        resolution = Mathf.Clamp(resolution, 12, 64);

        // 初期化中だけ手に親子付けする。
        // 実際の展開開始時にワールド座標を保存して親子関係を解除する。
        transform.SetParent(handAnchor, false);
        transform.localPosition = Vector3.zero;
        transform.localRotation = Quaternion.identity;
        transform.localScale = Vector3.one;

        meshFilter = gameObject.AddComponent<MeshFilter>();
        meshRenderer = gameObject.AddComponent<MeshRenderer>();

        generatedMesh = new Mesh
        {
            name = "ScorpionMantis_RigidSnakeBlade_Runtime"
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
        desiredPositions = new Vector3[resolution + 1];
        renderPositions = new Vector3[resolution + 1];

        vertices = new Vector3[currentPositions.Length * CrossSectionVertexCount];
        triangles = BuildTriangles(resolution);

        lastVisibleSegmentCount = -1;

        generatedMesh.vertices = vertices;
        generatedMesh.triangles = triangles;
        generatedMesh.RecalculateBounds();
        
        extension = 0f;
        simulationTime = 0f;
        currentWaveSpeed = 0f;
        initialized = true;
        handFrameCaptured = false;
        chainInitialized = false;
        waveMotionStarted = false;
        return true;
    }

    /// <summary>
    /// Controllerから展開率(0～1)を受け取る。
    /// 最初に0より大きくなった瞬間の手の姿勢を固定する。
    /// </summary>
    public void SetExtension(float normalizedExtension)
    {
        if (!initialized)
            return;

        float nextExtension = Mathf.Clamp01(normalizedExtension);

        if (nextExtension > 0.001f && !chainInitialized)
        {
            extension = nextExtension;

            if (!handFrameCaptured)
                CaptureHandFrame();

            InitializeChainFromHand();
        }
        else
        {
            extension = nextExtension;
        }

        if (meshRenderer != null)
            meshRenderer.enabled = extension > 0.001f;

        if (extension <= 0.001f)
        {
            chainInitialized = false;

            if (currentPositions != null)
            {
                for (int i = 0; i < currentPositions.Length; i++)
                {
                    currentPositions[i] = fixedRootPosition;
                    desiredPositions[i] = fixedRootPosition;
                }
            }
        }
    }

    /// <summary>
    /// 攻撃判定用に、根元から先端までの中心線点をワールド座標で返す。
    /// </summary>
    public Vector3 GetAttackPathPoint(int index)
    {
        if (currentPositions == null || currentPositions.Length == 0)
            return transform.position;

        index = Mathf.Clamp(index, 0, currentPositions.Length - 1);
        return currentPositions[index];
    }

    private void CaptureHandFrame()
    {
        if (handAnchor == null)
            return;

        // オフセット方向は発動時に固定する。
        // 以降はhandAnchor.positionの移動だけを根元に反映し、
        // 手首の回転によるオフセットの振り回しは伝えない。
        fixedOriginOffset = handAnchor.TransformVector(localOriginOffset);
        fixedRootPosition = handAnchor.position + fixedOriginOffset;
        filteredRootPosition = fixedRootPosition;
        previousRawRootPosition = fixedRootPosition;
        filteredRootVelocity = Vector3.zero;
        rootStabilizationOffset = Vector3.zero;
        rootFilterInitialized = true;

        fixedForward = handAnchor.TransformDirection(localDirection);
        if (fixedForward.sqrMagnitude <= 0.000001f)
            fixedForward = handAnchor.forward;
        fixedForward.Normalize();

        Vector3 referenceUp = playerRoot != null
            ? playerRoot.up
            : handAnchor.up;
        fixedSide = Vector3.Cross(fixedForward, referenceUp);

        if (fixedSide.sqrMagnitude <= 0.000001f)
            fixedSide = Vector3.Cross(fixedForward, handAnchor.right);

        if (fixedSide.sqrMagnitude <= 0.000001f)
            fixedSide = Vector3.right;

        fixedSide.Normalize();

        fixedUp = Vector3.Cross(fixedSide, fixedForward);
        if (fixedUp.sqrMagnitude <= 0.000001f)
            fixedUp = referenceUp;
        fixedUp.Normalize();

        // transformはHandAttachPointの子のまま維持する。
        // 刃の方向は固定し、根元位置だけを後続フレームで追従・安定化する。
        handFrameCaptured = true;
    }

    private void InitializeChainFromHand()
    {
        if (currentPositions == null ||
            currentPositions.Length < 3 ||
            !handFrameCaptured)
        {
            return;
        }

        int segmentCount = currentPositions.Length - 1;

        // 中心線は最初から最大長で生成する。
        for (int i = 0; i <= segmentCount; i++)
        {
            float t = i / (float)segmentCount;

            Vector3 point =
                fixedRootPosition +
                fixedForward * (maximumLength * t);

            currentPositions[i] = point;
            desiredPositions[i] = point;
            renderPositions[i] = point;
        }

        currentPositions[0] = fixedRootPosition;
        desiredPositions[0] = fixedRootPosition;
        renderPositions[0] = fixedRootPosition;

        simulationTime = 0f;
        currentWaveSpeed = 0f;
        waveMotionStarted = false;

        chainInitialized = true;
    }

    private void LateUpdate()
    {
        if (!initialized ||
            generatedMesh == null ||
            extension <= 0.001f ||
            !handFrameCaptured)
        {
            return;
        }

        UpdateRootPosition(Time.deltaTime);

        if (!chainInitialized)
            InitializeChainFromHand();

        SimulateChain(Time.deltaTime);
        UpdateMesh();
    }

    /// <summary>
    /// 根元は手の位置に接続したまま、刃本体へ伝わる高周波の位置振動だけを抑える。
    /// One Euro Filterを使い、小さな揺れは平滑化し、大きな手の移動には追従性を上げる。
    /// </summary>
    private void UpdateRootPosition(float frameDeltaTime)
    {
        if (handAnchor == null || !rootFilterInitialized)
            return;

        Vector3 rawRootPosition = handAnchor.position + fixedOriginOffset;

        // 根元そのものは必ず現在の手位置に一致させる。
        fixedRootPosition = rawRootPosition;

        float deltaTime = Mathf.Max(frameDeltaTime, 0.0001f);
        Vector3 rawVelocity =
            (rawRootPosition - previousRawRootPosition) / deltaTime;

        float derivativeAlpha = CalculateFilterAlpha(
            RootVelocityCutoff,
            deltaTime);

        filteredRootVelocity = Vector3.Lerp(
            filteredRootVelocity,
            rawVelocity,
            derivativeAlpha);

        float adaptiveCutoff =
            RootPositionMinCutoff +
            RootPositionBeta * filteredRootVelocity.magnitude;

        float positionAlpha = CalculateFilterAlpha(
            adaptiveCutoff,
            deltaTime);

        filteredRootPosition = Vector3.Lerp(
            filteredRootPosition,
            rawRootPosition,
            positionAlpha);

        previousRawRootPosition = rawRootPosition;
        rootStabilizationOffset = filteredRootPosition - rawRootPosition;
    }

    private static float CalculateFilterAlpha(float cutoff, float deltaTime)
    {
        float safeCutoff = Mathf.Max(0.01f, cutoff);
        float tau = 1f / (2f * Mathf.PI * safeCutoff);
        return 1f / (1f + tau / Mathf.Max(deltaTime, 0.0001f));
    }

    /// <summary>
    /// 根元の先頭部分は実際の手位置、それより先は平滑化された位置へ徐々に移行する。
    /// これにより根元を手から離さず、刃全体が手の細かな振動を拾うことを防ぐ。
    /// </summary>
    private Vector3 GetStabilizedRoot(float distanceFromRoot)
    {
        float blend = Mathf.SmoothStep(
            0f,
            1f,
            Mathf.Clamp01(distanceFromRoot / RootStabilizationDistance));

        return fixedRootPosition + rootStabilizationOffset * blend;
    }

    private void SimulateChain(float frameDeltaTime)
    {
        if (frameDeltaTime <= 0f ||
            currentPositions == null ||
            currentPositions.Length < 3)
        {
            return;
        }

        float clampedDelta = Mathf.Min(
            frameDeltaTime,
            FixedSimulationStep * MaximumSubSteps);

        int subSteps = Mathf.Clamp(
            Mathf.CeilToInt(clampedDelta / FixedSimulationStep),
            1,
            MaximumSubSteps);

        float stepDelta = clampedDelta / subSteps;

        for (int step = 0; step < subSteps; step++)
            SimulateSubStep(stepDelta);
    }

    /// <summary>
    /// 目標となる蛇行曲線を作り、一定長の区間と最大曲げ角度を適用する。
    /// 自由なVerlet物理ではなく、形状を制御した硬質ブレードとして動かす。
    /// </summary>
    private void SimulateSubStep(float deltaTime)
    {
        int segmentCount = currentPositions.Length - 1;

        // 展開率に関係なく全長を固定する。
        float currentLength = maximumLength;

        if (segmentCount <= 0 || currentLength <= 0.0001f)
            return;

        float segmentLength = currentLength / segmentCount;

        // 完全展開した時点から蛇行波を進める。
        if (extension >= 0.98f)
        {
            waveMotionStarted = true;

            float waveAccelerationRate =
                waveStiffness * Mathf.Lerp(1f, 0.5f, damping);

            currentWaveSpeed = Mathf.MoveTowards(
                currentWaveSpeed,
                waveSpeed,
                waveAccelerationRate * deltaTime);

            float maximumWavePhase = waveCycles * Mathf.PI * 2f;

            simulationTime = Mathf.Min(
                simulationTime + currentWaveSpeed * deltaTime,
                maximumWavePhase);
        }
        else if (!waveMotionStarted)
        {
            currentWaveSpeed = 0f;
            simulationTime = 0f;
        }

        // 目標となるS字曲線を作る。
        for (int i = 0; i <= segmentCount; i++)
        {
            float t = i / (float)segmentCount;

            float phase =
                t * waveCycles * Mathf.PI * 2f - simulationTime;

            // 展開率で蛇行幅を縮小しない。
            float amplitude = waveAmplitude * t;

            Vector3 waveOffset =
                fixedSide * (Mathf.Sin(phase) * amplitude) +
                fixedUp * (Mathf.Sin(phase * 0.5f) * amplitude * 0.22f);

            float gravityOffset =
                gravity * currentLength * t * t * 0.04f;

            Vector3 stabilizedRoot =
                GetStabilizedRoot(currentLength * t);

            desiredPositions[i] =
                stabilizedRoot +
                fixedForward * (currentLength * t) +
                waveOffset -
                fixedUp * gravityOffset;
        }

        desiredPositions[0] = fixedRootPosition;

        // 区間長と最大曲げ角度を制約する。
        currentPositions[0] = fixedRootPosition;

        Vector3 previousDirection = fixedForward;

        for (int i = 1; i <= segmentCount; i++)
        {
            Vector3 desiredSegment =
                desiredPositions[i] - desiredPositions[i - 1];

            Vector3 desiredDirection =
                desiredSegment.sqrMagnitude > 0.000001f
                    ? desiredSegment.normalized
                    : previousDirection;

            Vector3 guidedDirection = Vector3.Slerp(
                previousDirection,
                desiredDirection,
                bendConstraintStrength);

            if (guidedDirection.sqrMagnitude <= 0.000001f)
                guidedDirection = previousDirection;

            guidedDirection.Normalize();

            Vector3 segmentDirection = Vector3.RotateTowards(
                previousDirection,
                guidedDirection,
                maximumBendAngleRadians,
                0f);

            if (segmentDirection.sqrMagnitude <= 0.000001f)
                segmentDirection = previousDirection;

            segmentDirection.Normalize();

            currentPositions[i] =
                currentPositions[i - 1] +
                segmentDirection * segmentLength;

            previousDirection = segmentDirection;
        }
    }

    private void UpdateMesh()
    {
        if (generatedMesh == null ||
            currentPositions == null ||
            currentPositions.Length < 2)
        {
            return;
        }

        int pointCount = currentPositions.Length;
        int segmentCount = pointCount - 1;

        // 現在どこまで表示するかを計算する。
        float visibleSegmentPosition =
            Mathf.Clamp01(extension) * segmentCount;

        int visibleSegmentCount = Mathf.Clamp(
            Mathf.CeilToInt(visibleSegmentPosition),
            1,
            segmentCount);

        int completeSegmentCount =
            Mathf.FloorToInt(visibleSegmentPosition);

        float partialSegmentRatio =
            visibleSegmentPosition - completeSegmentCount;

        // 中心線そのものは変更せず、表示用の配列へコピーする。
        for (int i = 0; i < pointCount; i++)
        {
            renderPositions[i] = currentPositions[i];
        }

        // 表示先端を区間内で補間する。
        if (visibleSegmentCount > completeSegmentCount)
        {
            renderPositions[visibleSegmentCount] = Vector3.Lerp(
                currentPositions[completeSegmentCount],
                currentPositions[completeSegmentCount + 1],
                partialSegmentRatio);
        }

        // 表示区間数が変わった場合だけメッシュのIndexを更新する。
        if (lastVisibleSegmentCount != visibleSegmentCount)
        {
            int activeIndexCount =
                visibleSegmentCount * CrossSectionVertexCount * 6;

            generatedMesh.SetIndices(
                triangles,
                0,
                activeIndexCount,
                MeshTopology.Triangles,
                0,
                false);

            lastVisibleSegmentCount = visibleSegmentCount;
        }

        Vector3 referenceUp =
            fixedUp.sqrMagnitude > 0.000001f
                ? fixedUp
                : transform.up;

        Vector3 previousSide = Vector3.zero;

        for (int i = 0; i < pointCount; i++)
        {
            Vector3 tangent;

            if (i == 0)
            {
                tangent = renderPositions[1] - renderPositions[0];
            }
            else if (i < visibleSegmentCount)
            {
                tangent =
                    renderPositions[i + 1] -
                    renderPositions[i - 1];
            }
            else if (i == visibleSegmentCount)
            {
                tangent =
                    renderPositions[i] -
                    renderPositions[i - 1];
            }
            else if (i == pointCount - 1)
            {
                tangent =
                    currentPositions[i] -
                    currentPositions[i - 1];
            }
            else
            {
                tangent =
                    currentPositions[i + 1] -
                    currentPositions[i - 1];
            }

            if (tangent.sqrMagnitude <= 0.000001f)
                tangent = fixedForward;

            tangent.Normalize();

            Vector3 widthDirection;

            if (i > 0 && previousSide.sqrMagnitude > 0.000001f)
            {
                widthDirection =
                    Vector3.ProjectOnPlane(previousSide, tangent);
            }
            else
            {
                widthDirection =
                    Vector3.Cross(tangent, referenceUp);

                if (widthDirection.sqrMagnitude <= 0.000001f)
                {
                    widthDirection =
                        Vector3.Cross(tangent, fixedSide);
                }
            }

            if (widthDirection.sqrMagnitude <= 0.000001f)
                widthDirection = Vector3.right;

            widthDirection.Normalize();

            if (previousSide.sqrMagnitude > 0.000001f &&
                Vector3.Dot(widthDirection, previousSide) < 0f)
            {
                widthDirection = -widthDirection;
            }

            Vector3 normal =
                Vector3.Cross(tangent, widthDirection);

            if (normal.sqrMagnitude <= 0.000001f)
                normal = referenceUp;

            normal.Normalize();

            previousSide = widthDirection;

            // 基本的には全長に対する位置で太さを決める。
            float t = i / (float)segmentCount;

            // 展開中の先端は実際の表示位置に合わせる。
            if (i == visibleSegmentCount &&
                visibleSegmentCount > completeSegmentCount)
            {
                t = visibleSegmentPosition / segmentCount;
            }

            float taper = Mathf.Lerp(1f, 0.35f, t);

            float halfWidth =
                bladeWidth * taper * 0.5f;

            float halfThickness =
                bladeThickness * taper * 0.5f;

            Vector3 widthOffset =
                widthDirection * halfWidth;

            Vector3 thicknessOffset =
                normal * halfThickness;

            Vector3 center = renderPositions[i];

            int vertexIndex =
                i * CrossSectionVertexCount;

            vertices[vertexIndex] =
                transform.InverseTransformPoint(
                    center + widthOffset + thicknessOffset);

            vertices[vertexIndex + 1] =
                transform.InverseTransformPoint(
                    center - widthOffset + thicknessOffset);

            vertices[vertexIndex + 2] =
                transform.InverseTransformPoint(
                    center - widthOffset - thicknessOffset);

            vertices[vertexIndex + 3] =
                transform.InverseTransformPoint(
                    center + widthOffset - thicknessOffset);
        }

        generatedMesh.vertices = vertices;
        generatedMesh.RecalculateNormals();

        // 表示中の頂点だけでBoundsを計算する。
        // 非表示の先端側までBoundsに含めないことでカリング効率を維持する。
        int activeVertexCount =
            (visibleSegmentCount + 1) * CrossSectionVertexCount;

        Bounds visibleBounds =
            new Bounds(vertices[0], Vector3.zero);

        for (int i = 1; i < activeVertexCount; i++)
        {
            visibleBounds.Encapsulate(vertices[i]);
        }

        generatedMesh.bounds = visibleBounds;
    }

    private bool CreateFallbackMaterial()
    {
        Shader shader = Shader.Find("Universal Render Pipeline/Lit");
        if (shader == null)
            shader = Shader.Find("Standard");

        if (shader == null)
        {
            Debug.LogError(
                "ScorpionMantisDeployBladeVisual: No compatible shader was found.",
                this);
            return false;
        }

        fallbackMaterial = new Material(shader)
        {
            name = "ScorpionMantisRigidSnakeBlade_Fallback_Runtime"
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
        int[] result = new int[
            segmentCount * CrossSectionVertexCount * 6];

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
