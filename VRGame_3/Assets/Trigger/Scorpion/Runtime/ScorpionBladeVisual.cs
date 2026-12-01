using UnityEngine;

/// <summary>
/// Scorpion.prefab内のメッシュを検出し、Trigger Floatに応じて長さを変える。
/// メッシュは共有Meshを変更せず、実行時インスタンスのTransformだけを操作する。
/// </summary>
[DisallowMultipleComponent]
public sealed class ScorpionBladeVisual : MonoBehaviour
{
    public enum LocalAxis
    {
        Auto = 0,
        X = 1,
        Y = 2,
        Z = 3
    }

    public enum BaseEnd
    {
        NearestToPivot = 0,
        Minimum = 1,
        Maximum = 2
    }

    [Header("Runtime References")]
    [SerializeField]
    private Transform meshTransform;

    [SerializeField]
    private Transform bladeBase;

    [SerializeField]
    private Transform bladeTip;

    private Vector3 initialLocalPosition;
    private Vector3 initialLocalScale;
    private int axisIndex;
    private float baseCoordinate;
    private float minimumLengthMultiplier = 0.65f;
    private float maximumLengthMultiplier = 1.5f;
    private float smoothTime = 0.05f;
    private float currentMultiplier = 1f;
    private float targetMultiplier = 1f;
    private float smoothVelocity;
    private bool initialized;
    private int lengthChangeVersion;

    public Transform BladeBase => bladeBase;
    public Transform BladeTip => bladeTip;
    public bool IsInitialized => initialized;
    public int LengthChangeVersion => lengthChangeVersion;
    public Transform MeshTransform => meshTransform;

    /// <summary>
    /// モデル階層から最も長いメッシュを探して、刃の基準点を実行時に作成する。
    /// AutoはメッシュのローカルBoundsで最も長い軸を選ぶ。
    /// </summary>
    public bool InitializeAuto(
        Transform modelRoot,
        LocalAxis axisOverride,
        BaseEnd baseEnd,
        float minMultiplier,
        float maxMultiplier,
        float smoothingTime)
    {
        if (initialized)
            return true;

        if (modelRoot == null)
        {
            Debug.LogError("ScorpionBladeVisual: Model root is missing.", this);
            return false;
        }

        if (!TryFindLargestMesh(modelRoot, out meshTransform, out Bounds meshBounds))
        {
            Debug.LogError(
                "ScorpionBladeVisual: No readable MeshFilter/SkinnedMeshRenderer bounds were found under the Scorpion model.",
                modelRoot);
            return false;
        }

        axisIndex = ResolveAxis(meshBounds, axisOverride);
        float min = GetAxis(meshBounds.min, axisIndex);
        float max = GetAxis(meshBounds.max, axisIndex);

        if (max - min <= 0.0001f)
        {
            Debug.LogError("ScorpionBladeVisual: Detected blade length is zero.", meshTransform);
            return false;
        }

        bool baseAtMinimum;
        switch (baseEnd)
        {
            case BaseEnd.Minimum:
                baseAtMinimum = true;
                break;
            case BaseEnd.Maximum:
                baseAtMinimum = false;
                break;
            default:
                // FBXのPivotが柄側の端に置かれている場合、原点に近い端を刃の根元とする。
                baseAtMinimum = Mathf.Abs(min) <= Mathf.Abs(max);
                break;
        }

        baseCoordinate = baseAtMinimum ? min : max;
        float tipCoordinate = baseAtMinimum ? max : min;

        initialLocalPosition = meshTransform.localPosition;
        initialLocalScale = meshTransform.localScale;

        if (Mathf.Abs(GetAxis(initialLocalScale, axisIndex)) <= 0.000001f)
        {
            Debug.LogError("ScorpionBladeVisual: Mesh transform scale on the blade axis is zero.", meshTransform);
            return false;
        }

        Vector3 baseLocal = meshBounds.center;
        Vector3 tipLocal = meshBounds.center;
        baseLocal = SetAxis(baseLocal, axisIndex, baseCoordinate);
        tipLocal = SetAxis(tipLocal, axisIndex, tipCoordinate);

        bladeBase = CreateAnchor(meshTransform, "ScorpionBladeBase_Auto", baseLocal);
        bladeTip = CreateAnchor(meshTransform, "ScorpionBladeTip_Auto", tipLocal);

        minimumLengthMultiplier = Mathf.Max(0.05f, minMultiplier);
        maximumLengthMultiplier = Mathf.Max(minimumLengthMultiplier, maxMultiplier);
        smoothTime = Mathf.Max(0f, smoothingTime);

        currentMultiplier = 1f;
        targetMultiplier = 1f;
        smoothVelocity = 0f;
        lengthChangeVersion = 0;
        initialized = true;

        Debug.Log(
            $"Scorpion blade model detected: {meshTransform.name}, axis={AxisName(axisIndex)}, " +
            $"base={(baseAtMinimum ? "Minimum" : "Maximum")}, " +
            $"localLength={(max - min):F3}",
            this);

        return true;
    }

    public void SetNormalizedLength(float normalizedValue)
    {
        if (!initialized)
            return;

        normalizedValue = Mathf.Clamp01(normalizedValue);
        targetMultiplier = Mathf.Lerp(
            minimumLengthMultiplier,
            maximumLengthMultiplier,
            normalizedValue);
    }

    private void LateUpdate()
    {
        if (!initialized || meshTransform == null)
            return;

        float nextMultiplier;
        if (smoothTime <= 0f)
        {
            nextMultiplier = targetMultiplier;
        }
        else
        {
            nextMultiplier = Mathf.SmoothDamp(
                currentMultiplier,
                targetMultiplier,
                ref smoothVelocity,
                smoothTime,
                Mathf.Infinity,
                Time.deltaTime);
        }

        if (Mathf.Abs(nextMultiplier - currentMultiplier) <= 0.000001f)
            return;

        currentMultiplier = nextMultiplier;
        ApplyMultiplier(currentMultiplier);
        lengthChangeVersion++;
    }

    private void ApplyMultiplier(float multiplier)
    {
        Vector3 nextScale = initialLocalScale;
        nextScale = SetAxis(
            nextScale,
            axisIndex,
            GetAxis(initialLocalScale, axisIndex) * multiplier);

        // メッシュのPivotが刃の根元からずれていても、根元のワールド位置を固定する。
        Vector3 basePoint = Vector3.zero;
        basePoint = SetAxis(basePoint, axisIndex, baseCoordinate);
        Vector3 initialScaledBase = Vector3.Scale(basePoint, initialLocalScale);
        Vector3 localOffset = meshTransform.localRotation * (initialScaledBase * (1f - multiplier));

        meshTransform.localPosition = initialLocalPosition + localOffset;
        meshTransform.localScale = nextScale;
    }

    private static bool TryFindLargestMesh(
        Transform root,
        out Transform resultTransform,
        out Bounds resultBounds)
    {
        resultTransform = null;
        resultBounds = default;
        float bestLength = 0f;

        MeshFilter[] filters = root.GetComponentsInChildren<MeshFilter>(true);
        for (int i = 0; i < filters.Length; i++)
        {
            MeshFilter filter = filters[i];
            if (filter == null || filter.sharedMesh == null)
                continue;

            Bounds bounds = filter.sharedMesh.bounds;
            float length = MaxDimension(bounds.size);
            if (length > bestLength)
            {
                bestLength = length;
                resultTransform = filter.transform;
                resultBounds = bounds;
            }
        }

        SkinnedMeshRenderer[] skinned = root.GetComponentsInChildren<SkinnedMeshRenderer>(true);
        for (int i = 0; i < skinned.Length; i++)
        {
            SkinnedMeshRenderer renderer = skinned[i];
            if (renderer == null || renderer.sharedMesh == null)
                continue;

            Bounds bounds = renderer.sharedMesh.bounds;
            float length = MaxDimension(bounds.size);
            if (length > bestLength)
            {
                bestLength = length;
                resultTransform = renderer.transform;
                resultBounds = bounds;
            }
        }

        return resultTransform != null && bestLength > 0.0001f;
    }

    private static Transform CreateAnchor(Transform parent, string anchorName, Vector3 localPosition)
    {
        Transform anchor = parent.Find(anchorName);
        if (anchor == null)
        {
            GameObject anchorObject = new GameObject(anchorName);
            anchor = anchorObject.transform;
            anchor.SetParent(parent, false);
        }

        anchor.localPosition = localPosition;
        anchor.localRotation = Quaternion.identity;
        anchor.localScale = Vector3.one;
        return anchor;
    }

    private static int ResolveAxis(Bounds bounds, LocalAxis axisOverride)
    {
        if (axisOverride == LocalAxis.X) return 0;
        if (axisOverride == LocalAxis.Y) return 1;
        if (axisOverride == LocalAxis.Z) return 2;

        Vector3 size = bounds.size;
        if (size.x >= size.y && size.x >= size.z) return 0;
        if (size.y >= size.x && size.y >= size.z) return 1;
        return 2;
    }

    private static float MaxDimension(Vector3 value)
    {
        return Mathf.Max(value.x, Mathf.Max(value.y, value.z));
    }

    private static float GetAxis(Vector3 value, int axis)
    {
        if (axis == 0) return value.x;
        if (axis == 1) return value.y;
        return value.z;
    }

    private static Vector3 SetAxis(Vector3 value, int axis, float axisValue)
    {
        if (axis == 0) value.x = axisValue;
        else if (axis == 1) value.y = axisValue;
        else value.z = axisValue;
        return value;
    }

    private static string AxisName(int axis)
    {
        if (axis == 0) return "X";
        if (axis == 1) return "Y";
        return "Z";
    }
}
