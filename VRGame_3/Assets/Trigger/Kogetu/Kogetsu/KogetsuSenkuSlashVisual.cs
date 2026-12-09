
using System.Collections.Generic;
using UnityEngine;

[DisallowMultipleComponent]
public sealed class KogetsuSenkuSlashVisual : MonoBehaviour
{
    [Header("Visual Settings")]
    [SerializeField, Min(0.001f)]
    private float slashWidth = 0.07f;

    [SerializeField, Min(0.01f)]
    private float fadeDuration = 0.14f;

    [SerializeField, Range(8, 512)]
    private int maximumPointCount = 256;

    private readonly List<Vector3> points =
        new List<Vector3>(256);

    private LineRenderer lineRenderer;
    private TrailRenderer sourceTrail;

    public Material SlashMaterial =>
    sourceTrail != null &&
    sourceTrail.sharedMaterial != null
        ? sourceTrail.sharedMaterial
        : lineRenderer != null
            ? lineRenderer.sharedMaterial
            : null;

    private Gradient runtimeGradient;
    private GradientColorKey[] colorKeys;
    private GradientAlphaKey[] baseAlphaKeys;
    private GradientAlphaKey[] runtimeAlphaKeys;

    private bool initialized;
    private bool isFading;
    private float fadeRemaining;

    private void Awake()
    {
        Initialize(null);
    }

    public void Initialize(TrailRenderer trail)
    {
        if (trail != null)
            sourceTrail = trail;

        if (lineRenderer == null)
        {
            Transform existing = transform.Find("SenkuSlashLine");

            if (existing != null)
            {
                lineRenderer = existing.GetComponent<LineRenderer>();
            }
            else
            {
                GameObject lineObject =
                    new GameObject("SenkuSlashLine");

                lineObject.transform.SetParent(transform, false);

                lineRenderer =
                    lineObject.AddComponent<LineRenderer>();
            }
        }

        if (lineRenderer == null)
            return;

        lineRenderer.useWorldSpace = true;
        lineRenderer.alignment = LineAlignment.View;
        lineRenderer.textureMode = LineTextureMode.Stretch;
        lineRenderer.numCornerVertices = 4;
        lineRenderer.numCapVertices = 4;

        lineRenderer.widthMultiplier = slashWidth;
        lineRenderer.positionCount = 0;

        if (sourceTrail != null)
        {
            if (sourceTrail.sharedMaterial != null)
            {
                lineRenderer.sharedMaterial =
                    sourceTrail.sharedMaterial;
            }

            Gradient sourceGradient =
                sourceTrail.colorGradient;

            colorKeys = sourceGradient.colorKeys;
            baseAlphaKeys = sourceGradient.alphaKeys;
        }
        else
        {
            colorKeys = new[]
            {
                new GradientColorKey(Color.white, 0f),
                new GradientColorKey(Color.white, 1f)
            };

            baseAlphaKeys = new[]
            {
                new GradientAlphaKey(1f, 0f),
                new GradientAlphaKey(0f, 1f)
            };
        }

        runtimeAlphaKeys =
            new GradientAlphaKey[baseAlphaKeys.Length];

        runtimeGradient = new Gradient();

        ApplyAlpha(1f);

        lineRenderer.enabled = false;
        initialized = true;
    }

    /// <summary>
    /// 新しい斬撃を開始する。
    /// </summary>
    public void BeginStroke()
    {
        if (!initialized)
            Initialize(sourceTrail);

        points.Clear();

        isFading = false;
        fadeRemaining = 0f;

        if (lineRenderer == null)
            return;

        lineRenderer.positionCount = 0;
        lineRenderer.widthMultiplier = slashWidth;
        lineRenderer.enabled = true;

        ApplyAlpha(1f);
    }

    /// <summary>
    /// 曲線上の点を追加する。
    /// </summary>
    public void AppendPoint(Vector3 point)
    {
        if (lineRenderer == null)
            return;

        if (points.Count > 0)
        {
            Vector3 previous = points[points.Count - 1];

            if ((point - previous).sqrMagnitude < 0.000001f)
                return;
        }

        points.Add(point);

        if (points.Count > maximumPointCount)
        {
            points.RemoveRange(
                0,
                points.Count - maximumPointCount);
        }

        lineRenderer.positionCount = points.Count;

        for (int i = 0; i < points.Count; i++)
        {
            lineRenderer.SetPosition(i, points[i]);
        }
    }

    /// <summary>
    /// 斬撃を終了し、残像をフェードアウトさせる。
    /// </summary>
    public void EndStroke()
    {
        if (lineRenderer == null || points.Count < 2)
        {
            ClearImmediately();
            return;
        }

        isFading = true;
        fadeRemaining = fadeDuration;

        lineRenderer.widthMultiplier = slashWidth;
        ApplyAlpha(1f);
    }

    public void ClearImmediately()
    {
        points.Clear();

        isFading = false;
        fadeRemaining = 0f;

        if (lineRenderer != null)
        {
            lineRenderer.positionCount = 0;
            lineRenderer.enabled = false;
            lineRenderer.widthMultiplier = slashWidth;

            ApplyAlpha(1f);
        }
    }

    private void Update()
    {
        if (!isFading)
            return;

        fadeRemaining -= Time.deltaTime;

        float alpha = fadeDuration <= 0f
            ? 0f
            : Mathf.Clamp01(fadeRemaining / fadeDuration);

        if (lineRenderer != null)
        {
            lineRenderer.widthMultiplier =
                slashWidth * alpha;

            ApplyAlpha(alpha);
        }

        if (fadeRemaining <= 0f)
            ClearImmediately();
    }

    private void ApplyAlpha(float multiplier)
    {
        if (runtimeGradient == null ||
            runtimeAlphaKeys == null)
        {
            return;
        }

        for (int i = 0; i < baseAlphaKeys.Length; i++)
        {
            runtimeAlphaKeys[i] =
                new GradientAlphaKey(
                    baseAlphaKeys[i].alpha * multiplier,
                    baseAlphaKeys[i].time);
        }

        runtimeGradient.SetKeys(
            colorKeys,
            runtimeAlphaKeys);

        if (lineRenderer != null)
            lineRenderer.colorGradient = runtimeGradient;
    }

    private void OnDisable()
    {
        ClearImmediately();
    }

    private void OnValidate()
    {
        slashWidth = Mathf.Max(0.001f, slashWidth);
        fadeDuration = Mathf.Max(0.01f, fadeDuration);
        maximumPointCount = Mathf.Clamp(
            maximumPointCount, 8, 512);
    }
}
