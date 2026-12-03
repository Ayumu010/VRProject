using UnityEngine;
using UnityEngine.Rendering;

/// <summary>
/// マンティス用の片手展開刃を、連続した動的メッシュとして描画する。
/// 刃の根元は手のアタッチポイントに固定し、中間点だけを遅れて追従させて
/// 手の移動・回転に対するしなりを表現する。
/// このPhaseでは描画のみを担当し、攻撃判定・刺突判定・グラップリングは行わない。
/// </summary>
[DisallowMultipleComponent]
[DefaultExecutionOrder(1000)]
public sealed class ScorpionMantisDeployBladeVisual : MonoBehaviour
{
    private const int CrossSectionVertexCount = 4;

    private Transform handAnchor;
    private Transform playerRoot;

    private Mesh generatedMesh;
    private MeshFilter meshFilter;
    private MeshRenderer meshRenderer;
    private Material fallbackMaterial;

    private Vector3[] centerlinePoints;
    private Vector3[] pointVelocities;
    private Vector3[] vertices;
    private int[] triangles;

    private Vector3 localOriginOffset;
    private Vector3 localDirection;

    private float maximumLength;
    private float bladeWidth;
    private float bladeThickness;
    private float flexResponseTime;
    private float sagAmount;
    private float extension;

    private bool hasCurveHistory;
    private bool initialized;

    /// <summary>刃の中心線のサンプル数。後続Phaseの攻撃判定からも利用できる。</summary>
    public int AttackPathPointCount => centerlinePoints != null ? centerlinePoints.Length : 0;

    public float Extension => extension;

    /// <summary>
    /// 手アタッチポイントに追従する動的刃を初期化する。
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
        float flexTime,
        float sag,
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

        maximumLength = Mathf.Max(0.05f, length);
        bladeWidth = Mathf.Max(0.002f, width);
        bladeThickness = Mathf.Max(0.001f, thickness);
        flexResponseTime = Mathf.Max(0f, flexTime);
        sagAmount = Mathf.Max(0f, sag);
        resolution = Mathf.Clamp(resolution, 8, 64);

        transform.SetParent(handAnchor, false);
        transform.localPosition = Vector3.zero;
        transform.localRotation = Quaternion.identity;
        transform.localScale = Vector3.one;

        meshFilter = gameObject.AddComponent<MeshFilter>();
        meshRenderer = gameObject.AddComponent<MeshRenderer>();

        generatedMesh = new Mesh
        {
            name = "ScorpionMantisDeployBlade_Runtime"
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

        centerlinePoints = new Vector3[resolution + 1];
        pointVelocities = new Vector3[centerlinePoints.Length];
        vertices = new Vector3[centerlinePoints.Length * CrossSectionVertexCount];
        triangles = BuildTriangles(resolution);

        generatedMesh.vertices = vertices;
        generatedMesh.triangles = triangles;
        generatedMesh.RecalculateBounds();

        extension = 0f;
        hasCurveHistory = false;
        initialized = true;
        return true;
    }

    /// <summary>
    /// Controllerから展開率(0～1)を受け取る。
    /// 0から再展開するときは曲線履歴をリセットし、前回の形状が残らないようにする。
    /// </summary>
    public void SetExtension(float normalizedExtension)
    {
        if (!initialized)
            return;

        float nextExtension = Mathf.Clamp01(normalizedExtension);
        if (extension <= 0.001f && nextExtension > 0.001f)
            hasCurveHistory = false;

        extension = nextExtension;

        if (meshRenderer != null)
            meshRenderer.enabled = extension > 0.001f;

        if (extension <= 0.001f)
        {
            hasCurveHistory = false;
            if (pointVelocities != null)
            {
                for (int i = 0; i < pointVelocities.Length; i++)
                    pointVelocities[i] = Vector3.zero;
            }
        }
    }

    /// <summary>後続Phaseで連続刃全体の攻撃経路を取得するためのサンプル点。</summary>
    public Vector3 GetAttackPathPoint(int index)
    {
        if (centerlinePoints == null || centerlinePoints.Length == 0)
            return transform.position;

        index = Mathf.Clamp(index, 0, centerlinePoints.Length - 1);
        return centerlinePoints[index];
    }

    private void LateUpdate()
    {
        if (!initialized || handAnchor == null || generatedMesh == null || extension <= 0.001f)
            return;

        UpdateMesh(false);
    }

    private void UpdateMesh(bool snapToTarget)
    {
        float currentLength = maximumLength * extension;
        Vector3 start = handAnchor.TransformPoint(localOriginOffset);
        Vector3 direction = handAnchor.TransformDirection(localDirection);

        if (direction.sqrMagnitude <= 0.000001f)
            direction = handAnchor.forward;

        direction.Normalize();

        Vector3 gravityDirection = playerRoot != null
            ? -playerRoot.up
            : Vector3.down;

        Vector3 end = start + direction * currentLength;
        Vector3 control1 = start + direction * (currentLength * 0.32f)
                         + gravityDirection * (sagAmount * extension * 0.18f);
        Vector3 control2 = start + direction * (currentLength * 0.72f)
                         + gravityDirection * (sagAmount * extension);

        int segmentCount = centerlinePoints.Length - 1;
        Vector3 previousSide = Vector3.zero;
        float deltaTime = Mathf.Max(Time.deltaTime, 0.0001f);
        Vector3 referenceUp = playerRoot != null ? playerRoot.up : handAnchor.up;

        for (int i = 0; i <= segmentCount; i++)
        {
            float t = i / (float)segmentCount;
            Vector3 targetPoint = EvaluateBezier(start, control1, control2, end, t);
            Vector3 worldPoint;

            // 刃の根元と先端は手・展開率に固定し、中間部分だけ慣性で遅らせる。
            if (snapToTarget || !hasCurveHistory || i == 0 || i == segmentCount || flexResponseTime <= 0f)
            {
                worldPoint = targetPoint;
                pointVelocities[i] = Vector3.zero;
            }
            else
            {
                worldPoint = Vector3.SmoothDamp(
                    centerlinePoints[i],
                    targetPoint,
                    ref pointVelocities[i],
                    flexResponseTime,
                    Mathf.Infinity,
                    deltaTime);
            }

            Vector3 tangent = EvaluateBezierTangent(start, control1, control2, end, t);
            if (tangent.sqrMagnitude <= 0.000001f)
                tangent = direction;
            tangent.Normalize();

            Vector3 side;
            if (i > 0 && previousSide.sqrMagnitude > 0.000001f)
            {
                side = Vector3.ProjectOnPlane(previousSide, tangent);
            }
            else
            {
                side = Vector3.Cross(tangent, referenceUp);
                if (side.sqrMagnitude <= 0.000001f)
                    side = Vector3.Cross(tangent, handAnchor.right);
            }

            if (side.sqrMagnitude <= 0.000001f)
                side = Vector3.Cross(tangent, Vector3.forward);
            if (side.sqrMagnitude <= 0.000001f)
                side = Vector3.right;

            side.Normalize();
            if (previousSide.sqrMagnitude > 0.000001f && Vector3.Dot(side, previousSide) < 0f)
                side = -side;

            Vector3 normal = Vector3.Cross(tangent, side);
            if (normal.sqrMagnitude <= 0.000001f)
                normal = referenceUp;
            normal.Normalize();

            previousSide = side;
            centerlinePoints[i] = worldPoint;

            // 先端に向けて少し細くする。極端な尖りは避けて薄い連続刃にする。
            float widthScale = Mathf.Lerp(1f, 0.42f, t);
            float halfWidth = bladeWidth * widthScale * 0.5f;
            float halfThickness = bladeThickness * widthScale * 0.5f;
            Vector3 widthOffset = side * halfWidth;
            Vector3 thicknessOffset = normal * halfThickness;

            int vertexIndex = i * CrossSectionVertexCount;
            vertices[vertexIndex] = transform.InverseTransformPoint(worldPoint + widthOffset + thicknessOffset);
            vertices[vertexIndex + 1] = transform.InverseTransformPoint(worldPoint - widthOffset + thicknessOffset);
            vertices[vertexIndex + 2] = transform.InverseTransformPoint(worldPoint - widthOffset - thicknessOffset);
            vertices[vertexIndex + 3] = transform.InverseTransformPoint(worldPoint + widthOffset - thicknessOffset);
        }

        hasCurveHistory = true;
        generatedMesh.vertices = vertices;
        generatedMesh.RecalculateNormals();
        generatedMesh.RecalculateBounds();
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
            name = "ScorpionMantisDeployBlade_Fallback_Runtime"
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

    private static Vector3 EvaluateBezier(
        Vector3 p0,
        Vector3 p1,
        Vector3 p2,
        Vector3 p3,
        float t)
    {
        float oneMinusT = 1f - t;
        float oneMinusTSquared = oneMinusT * oneMinusT;
        float tSquared = t * t;

        return oneMinusTSquared * oneMinusT * p0
             + 3f * oneMinusTSquared * t * p1
             + 3f * oneMinusT * tSquared * p2
             + tSquared * t * p3;
    }

    private static Vector3 EvaluateBezierTangent(
        Vector3 p0,
        Vector3 p1,
        Vector3 p2,
        Vector3 p3,
        float t)
    {
        float oneMinusT = 1f - t;
        return 3f * oneMinusT * oneMinusT * (p1 - p0)
             + 6f * oneMinusT * t * (p2 - p1)
             + 3f * t * t * (p3 - p2);
    }

    private static int[] BuildTriangles(int segmentCount)
    {
        // 四角形断面を連結し、薄い立体リボン状の刀身を作る。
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
