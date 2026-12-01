using UnityEngine;
using UnityEngine.Rendering;

/// <summary>
/// 左右の通常ScorpionのBladeTip間に、曲線変形する連結刀身を生成する。
/// 両手の刃先位置と刀身方向を毎フレーム取得し、Bezier曲線を更新する。
/// 通常刃のモデル自体は維持し、その間を連続した刀身メッシュでつなぐ。
/// </summary>
[DisallowMultipleComponent]
[DefaultExecutionOrder(1000)]
public sealed class ScorpionMantisBladeVisual : MonoBehaviour
{
    private const int CrossSectionVertexCount = 4;

    private ScorpionBladeVisual mainBlade;
    private ScorpionBladeVisual subBlade;
    private Transform referenceRoot;

    private Mesh generatedMesh;
    private MeshFilter meshFilter;
    private MeshRenderer meshRenderer;
    private Material fallbackMaterial;

    private Vector3[] curvePoints;
    private Vector3[] vertices;
    private Vector3[] pointVelocities;
    private int[] triangles;
    private bool hasCurveHistory;

    private float tangentLength;
    private float flexResponseTime;
    private float bladeWidth;
    private float bladeThickness;

    public int CurvePointCount => curvePoints != null ? curvePoints.Length : 0;

    /// <summary>
    /// 攻撃判定用の全経路点数。
    /// MainのBladeBase → 連結曲線 → SubのBladeBaseの順。
    /// </summary>
    public int AttackPathPointCount => CurvePointCount + 2;

    /// <summary>中央の柔軟な連結部分だけの点列。</summary>
    public Vector3[] CurvePoints => curvePoints;

    public bool Initialize(
        Transform parent,
        ScorpionBladeVisual main,
        ScorpionBladeVisual sub,
        float controlTangentLength,
        float responseTime,
        int resolution,
        float width,
        float thickness)
    {
        if (parent == null || main == null || sub == null ||
            !main.IsInitialized || !sub.IsInitialized ||
            main.BladeBase == null || main.BladeTip == null ||
            sub.BladeBase == null || sub.BladeTip == null)
        {
            Debug.LogError(
                "ScorpionMantisBladeVisual: parent or normal blade anchors are missing.",
                this);
            return false;
        }

        referenceRoot = parent;
        mainBlade = main;
        subBlade = sub;
        tangentLength = Mathf.Max(0.05f, controlTangentLength);
        flexResponseTime = Mathf.Max(0f, responseTime);
        bladeWidth = Mathf.Max(0.005f, width);
        bladeThickness = Mathf.Max(0.001f, thickness);
        resolution = Mathf.Clamp(resolution, 8, 96);

        transform.SetParent(parent, false);
        transform.localPosition = Vector3.zero;
        transform.localRotation = Quaternion.identity;
        transform.localScale = Vector3.one;

        meshFilter = gameObject.AddComponent<MeshFilter>();
        meshRenderer = gameObject.AddComponent<MeshRenderer>();
        generatedMesh = new Mesh
        {
            name = "ScorpionMantis_ConnectingBlade_Runtime"
        };
        generatedMesh.MarkDynamic();
        meshFilter.sharedMesh = generatedMesh;

        Material sourceMaterial = FindBladeMaterial(main);
        if (sourceMaterial != null)
        {
            meshRenderer.sharedMaterial = sourceMaterial;
        }
        else
        {
            Shader shader = Shader.Find("Universal Render Pipeline/Lit");
            if (shader == null)
                shader = Shader.Find("Standard");

            if (shader == null)
            {
                Debug.LogError(
                    "ScorpionMantisBladeVisual: no usable shader was found for the Mantis blade.",
                    this);
                return false;
            }

            fallbackMaterial = new Material(shader)
            {
                name = "ScorpionMantis_Fallback_Runtime"
            };
            meshRenderer.sharedMaterial = fallbackMaterial;
        }

        meshRenderer.shadowCastingMode = ShadowCastingMode.Off;
        meshRenderer.receiveShadows = false;

        curvePoints = new Vector3[resolution + 1];
        vertices = new Vector3[curvePoints.Length * CrossSectionVertexCount];
        pointVelocities = new Vector3[curvePoints.Length];
        triangles = BuildTriangles(resolution);

        generatedMesh.vertices = vertices;
        generatedMesh.triangles = triangles;
        generatedMesh.RecalculateBounds();

        UpdateCurveAndMesh();
        return true;
    }

    private void LateUpdate()
    {
        if (mainBlade == null || subBlade == null || generatedMesh == null)
            return;

        UpdateCurveAndMesh();
    }

    /// <summary>
    /// 攻撃判定用の経路点を返す。
    /// index 0はMainの柄側、最後はSubの柄側。その間にBladeTip間のSpline点列が入る。
    /// </summary>
    public Vector3 GetAttackPathPoint(int index)
    {
        if (mainBlade == null || subBlade == null || curvePoints == null)
            return transform.position;

        if (index <= 0)
            return mainBlade.BladeBase.position;

        if (index >= curvePoints.Length + 1)
            return subBlade.BladeBase.position;

        return curvePoints[index - 1];
    }

    private void UpdateCurveAndMesh()
    {
        if (mainBlade.BladeBase == null || mainBlade.BladeTip == null ||
            subBlade.BladeBase == null || subBlade.BladeTip == null)
        {
            return;
        }

        Vector3 start = mainBlade.BladeTip.position;
        Vector3 end = subBlade.BladeTip.position;

        Vector3 mainDirection = start - mainBlade.BladeBase.position;
        Vector3 subDirection = end - subBlade.BladeBase.position;

        if (mainDirection.sqrMagnitude < 0.000001f)
            mainDirection = mainBlade.transform.forward;
        if (subDirection.sqrMagnitude < 0.000001f)
            subDirection = subBlade.transform.forward;

        mainDirection.Normalize();
        subDirection.Normalize();

        // 2本の通常刃の先端から、各刃の長手方向へ接続部の接線を伸ばす。
        // これにより刃元の向きが両手の回転に追従し、中央部が曲線として変化する。
        Vector3 control1 = start + mainDirection * tangentLength;
        Vector3 control2 = end + subDirection * tangentLength;

        int segmentCount = curvePoints.Length - 1;
        Vector3 previousSide = Vector3.zero;
        float deltaTime = Mathf.Max(Time.deltaTime, 0.0001f);

        for (int i = 0; i <= segmentCount; i++)
        {
            float t = i / (float)segmentCount;
            Vector3 targetPoint = EvaluateBezier(start, control1, control2, end, t);
            Vector3 worldPoint;

            // 連結部の両端はBladeTipへ固定し、中間点だけ遅れて追従させる。
            // これにより両手の動きに対する鞭状のしなりを表現する。
            if (!hasCurveHistory || i == 0 || i == segmentCount || flexResponseTime <= 0f)
            {
                worldPoint = targetPoint;
                pointVelocities[i] = Vector3.zero;
            }
            else
            {
                worldPoint = Vector3.SmoothDamp(
                    curvePoints[i],
                    targetPoint,
                    ref pointVelocities[i],
                    flexResponseTime,
                    Mathf.Infinity,
                    deltaTime);
            }

            Vector3 tangent = EvaluateBezierTangent(start, control1, control2, end, t);

            if (tangent.sqrMagnitude < 0.000001f)
                tangent = mainDirection;
            tangent.Normalize();

            Vector3 side;
            if (i > 0 && previousSide.sqrMagnitude > 0.000001f)
            {
                side = Vector3.ProjectOnPlane(previousSide, tangent);
            }
            else
            {
                Vector3 up = referenceRoot != null ? referenceRoot.up : Vector3.up;
                side = Vector3.Cross(tangent, up);
                if (side.sqrMagnitude < 0.000001f)
                {
                    Vector3 right = referenceRoot != null ? referenceRoot.right : Vector3.right;
                    side = Vector3.Cross(tangent, right);
                }
            }

            if (side.sqrMagnitude < 0.000001f)
                side = Vector3.Cross(tangent, Vector3.forward);
            if (side.sqrMagnitude < 0.000001f)
                side = Vector3.right;

            side.Normalize();
            if (previousSide.sqrMagnitude > 0.000001f && Vector3.Dot(side, previousSide) < 0f)
                side = -side;

            Vector3 normal = Vector3.Cross(tangent, side);
            if (normal.sqrMagnitude < 0.000001f)
                normal = Vector3.up;
            normal.Normalize();

            previousSide = side;
            curvePoints[i] = worldPoint;

            float halfWidth = bladeWidth * 0.5f;
            float halfThickness = bladeThickness * 0.5f;
            Vector3 widthOffset = side * halfWidth;
            Vector3 thicknessOffset = normal * halfThickness;

            int vertexIndex = i * CrossSectionVertexCount;
            vertices[vertexIndex] = transform.InverseTransformPoint(
                worldPoint + widthOffset + thicknessOffset);
            vertices[vertexIndex + 1] = transform.InverseTransformPoint(
                worldPoint - widthOffset + thicknessOffset);
            vertices[vertexIndex + 2] = transform.InverseTransformPoint(
                worldPoint - widthOffset - thicknessOffset);
            vertices[vertexIndex + 3] = transform.InverseTransformPoint(
                worldPoint + widthOffset - thicknessOffset);
        }

        hasCurveHistory = true;
        generatedMesh.vertices = vertices;
        generatedMesh.RecalculateNormals();
        generatedMesh.RecalculateBounds();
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

        return oneMinusTSquared * oneMinusT * p0 +
               3f * oneMinusTSquared * t * p1 +
               3f * oneMinusT * tSquared * p2 +
               tSquared * t * p3;
    }

    private static Vector3 EvaluateBezierTangent(
        Vector3 p0,
        Vector3 p1,
        Vector3 p2,
        Vector3 p3,
        float t)
    {
        float oneMinusT = 1f - t;
        return 3f * oneMinusT * oneMinusT * (p1 - p0) +
               6f * oneMinusT * t * (p2 - p1) +
               3f * t * t * (p3 - p2);
    }

    private static int[] BuildTriangles(int segmentCount)
    {
        // 4つの側面を持つ細いリボン状の刀身を生成する。
        // 各区間は4つの四角形（各2三角形）で構成する。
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

    private static Material FindBladeMaterial(ScorpionBladeVisual blade)
    {
        if (blade == null)
            return null;

        Transform meshRoot = blade.MeshTransform;
        if (meshRoot != null)
        {
            Renderer directRenderer = meshRoot.GetComponent<Renderer>();
            if (directRenderer != null && directRenderer.sharedMaterial != null)
                return directRenderer.sharedMaterial;

            Renderer childRenderer = meshRoot.GetComponentInChildren<Renderer>(true);
            if (childRenderer != null && childRenderer.sharedMaterial != null)
                return childRenderer.sharedMaterial;
        }

        Renderer[] renderers = blade.GetComponentsInChildren<Renderer>(true);
        for (int i = 0; i < renderers.Length; i++)
        {
            if (renderers[i] != null && renderers[i].sharedMaterial != null)
                return renderers[i].sharedMaterial;
        }

        return null;
    }

    private void OnDestroy()
    {
        if (generatedMesh != null)
            Destroy(generatedMesh);

        if (fallbackMaterial != null)
            Destroy(fallbackMaterial);
    }
}
