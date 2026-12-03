
using System.Collections;
using System.Collections.Generic;
using Effekseer;
using UnityEngine;

[DisallowMultipleComponent]
[RequireComponent(typeof(TriggerSlotManager))]
public sealed class GrasshopperPanelSystem : MonoBehaviour
{
    private const float MinimumDirectionSqrMagnitude = 0.0001f;

    [Header("Effect")]
    [Tooltip("Assets/Trigger/Grasshopper/Grasshopper.prefabを指定")]
    [SerializeField]
    private GameObject panelEffectPrefab;

    [Tooltip("エフェクトの再生開始から何フレーム後に固定するか")]
    [SerializeField, Min(1)]
    private int effectFreezeFrames = 3;

    [Header("Placement")]
    [SerializeField, Min(0f)]
    private float placementDistance = 1f;

    [Tooltip("板の大きさ。ローカルXY平面を基準とする")]
    [SerializeField]
    private Vector2 panelSize = new Vector2(0.4f, 0.4f);

    [SerializeField, Min(0.001f)]
    private float panelThickness = 0.02f;

    [Tooltip("設置時に重なってはいけない障害物Layer。初期値はDefaultのみ")]
    [SerializeField]
    private LayerMask placementBlockingLayers = 1;

    [Header("Panel Limit")]
    [SerializeField, Min(1)]
    private int maxPanelCount = 6;

    [SerializeField, Min(0.1f)]
    private float panelLifetime = 8f;

    [SerializeField, Min(0f)]
    private float placementCooldown = 0.2f;

    [Header("Preview Colors")]
    [SerializeField]
    private Color validPreviewColor = Color.green;

    [SerializeField]
    private Color invalidPreviewColor = Color.red;

    [SerializeField]
    private Color placedPanelColor = Color.white;

    private sealed class PreviewSession
    {
        public GameObject Root;
        public Transform HandAttachPoint;
        public EffekseerEmitter Emitter;
        public GrasshopperPanelSurface Surface;

        public bool HasValidity;
        public bool LastCanPlace;
    }

    // MainとSubで別々のプレビューを保持する。
    private readonly Dictionary<TriggerSide, PreviewSession> previews =
        new Dictionary<TriggerSide, PreviewSession>();

    // 生成済みの板。寿命でDestroyされたものは次の更新時に除去する。
    private readonly List<GameObject> placedPanels =
        new List<GameObject>();

    private readonly List<TriggerSide> sessionsToCancel =
        new List<TriggerSide>();

    private readonly Collider[] overlapResults =
        new Collider[32];

    private float nextPlacementTime;

    public int ActivePanelCount
    {
        get
        {
            RemoveDestroyedPanels();
            return placedPanels.Count;
        }
    }

    // =========================================================
    // Preview
    // =========================================================

    /// <summary>
    /// Trigger押下時にプレビューを開始する。
    /// </summary>
    public bool BeginPreview(
        TriggerSide side,
        Transform handAttachPoint)
    {
        if (!isActiveAndEnabled)
            return false;

        if (handAttachPoint == null)
        {
            Debug.LogWarning(
                "GrasshopperPanelSystem: HandAttachPoint is missing.",
                this
            );
            return false;
        }

        if (previews.ContainsKey(side))
            return true;

        if (panelEffectPrefab == null)
        {
            Debug.LogError(
                "GrasshopperPanelSystem: Panel Effect Prefab is not assigned.",
                this
            );
            return false;
        }

        Vector3 position;
        Quaternion rotation;

        if (!TryGetPanelPose(
            handAttachPoint,
            out position,
            out rotation))
        {
            return false;
        }


        GameObject instance = Instantiate(
            panelEffectPrefab,
            position,
            rotation
        );

        // Prefabに設定されているスケールを毎回明示的に適用する。
        instance.transform.localScale =
            panelEffectPrefab.transform.localScale;

        // パネルの物理衝突面を作成する。
        // プレビュー中はColliderが無効になる。
        GrasshopperPanelSurface surface =
            instance.GetComponent<GrasshopperPanelSurface>();

        if (surface == null)
        {
            surface = instance.AddComponent<GrasshopperPanelSurface>();
        }

        surface.Configure(panelSize, panelThickness);

        instance.name = $"GrasshopperPanelPreview_{side}";

        EffekseerEmitter emitter =
            instance.GetComponentInChildren<EffekseerEmitter>(true);

        if (emitter == null || emitter.effectAsset == null)
        {
            Debug.LogError(
                "GrasshopperPanelSystem: " +
                "Panel Effect Prefab needs a valid EffekseerEmitter and Effect Asset.",
                instance
            );

            Destroy(instance);
            return false;
        }

        GrasshopperEffectPlayback playback =
            instance.GetComponent<GrasshopperEffectPlayback>();

        if (playback == null)
        {
            Debug.LogError(
                "GrasshopperPanelSystem: " +
                "GrasshopperEffectPlayback is missing.",
                instance
            );

            Destroy(instance);
            return false;
        }


        // 再生処理はPanelSystem側に統一する。
        // EffectPlaybackのStartによる二重再生を防ぐ。
        playback.UseExternalPlaybackControl();
        playback.PlaybackSpeed = 2f;

        emitter.playOnStart = false;
        emitter.isLooping = false;
        emitter.speed = 2f;
        emitter.paused = false;

        // ここで1回だけ再生する。
        emitter.Play();

        PreviewSession session = new PreviewSession
        {
            Root = instance,
            HandAttachPoint = handAttachPoint,
            Emitter = emitter,
            Surface = surface
        };

        previews.Add(side, session);

        UpdatePreviewPose(session);
        UpdatePreviewValidity(session);

        StartCoroutine(
            FreezeEffectAfterFrames(session)
        );

        return true;
    }

    /// <summary>
    /// プレビューを手の向きに追従させる。
    /// </summary>
    private void Update()
    {
        sessionsToCancel.Clear();

        foreach (KeyValuePair<TriggerSide, PreviewSession> pair in previews)
        {
            PreviewSession session = pair.Value;

            if (session == null ||
                session.Root == null ||
                session.HandAttachPoint == null)
            {
                sessionsToCancel.Add(pair.Key);
                continue;
            }

            UpdatePreviewPose(session);
            UpdatePreviewValidity(session);
        }

        // Dictionaryを列挙中に変更しないよう、後からキャンセルする。
        foreach (TriggerSide side in sessionsToCancel)
        {
            CancelPreview(side);
        }

        RemoveDestroyedPanels();
    }

    private bool UpdatePreviewPose(PreviewSession session)
    {
        if (session == null ||
            session.Root == null ||
            session.HandAttachPoint == null)
        {
            return false;
        }

        if (!TryGetPanelPose(
            session.HandAttachPoint,
            out Vector3 position,
            out Quaternion rotation))
        {
            return false;
        }

        session.Root.transform.SetPositionAndRotation(
            position,
            rotation
        );

        return true;
    }

    private bool TryGetPanelPose(
        Transform handAttachPoint,
        out Vector3 position,
        out Quaternion rotation)
    {
        position = Vector3.zero;
        rotation = Quaternion.identity;

        if (handAttachPoint == null)
            return false;

        Vector3 forward = handAttachPoint.forward;

        if (forward.sqrMagnitude <= MinimumDirectionSqrMagnitude)
            return false;

        forward.Normalize();

        // 板の法線はTransform.forwardと一致させる。
        rotation = handAttachPoint.rotation;

        // HandAttachPointからForward方向へ配置する。
        position =
            handAttachPoint.position +
            forward * placementDistance;

        return true;
    }

    // =========================================================
    // Placement validation
    // =========================================================

    private void UpdatePreviewValidity(PreviewSession session)
    {
        if (session == null || session.Root == null)
            return;

        bool canPlace = CanPlaceAt(
            session.Root.transform
        );

        if (session.HasValidity &&
            session.LastCanPlace == canPlace)
        {
            return;
        }

        session.HasValidity = true;
        session.LastCanPlace = canPlace;

        if (session.Emitter != null)
        {
            session.Emitter.SetAllColor(
                canPlace
                    ? validPreviewColor
                    : invalidPreviewColor
            );
        }
    }

    private bool CanPlaceAt(Transform panelTransform)
    {
        RemoveDestroyedPanels();

        if (placedPanels.Count >= maxPanelCount)
            return false;

        if (Time.time < nextPlacementTime)
            return false;

        // LayerMaskがNothingなら空間チェックを無効にする。
        if (placementBlockingLayers.value == 0)
            return true;

        Vector3 halfExtents = new Vector3(
            panelSize.x * 0.5f,
            panelSize.y * 0.5f,
            panelThickness * 0.5f
        );

        int hitCount = Physics.OverlapBoxNonAlloc(
            panelTransform.position,
            halfExtents,
            overlapResults,
            panelTransform.rotation,
            placementBlockingLayers.value,
            QueryTriggerInteraction.Ignore
        );

        return hitCount == 0;
    }

    // =========================================================
    // Commit
    // =========================================================

    /// <summary>
    /// Trigger解放時にプレビューを確定する。
    /// </summary>
    public bool CommitPreview(
        TriggerSide side,
        Transform handAttachPoint)
    {
        if (!previews.TryGetValue(
            side,
            out PreviewSession session))
        {
            return false;
        }

        if (session.Root == null ||
            handAttachPoint == null)
        {
            CancelPreview(side);
            return false;
        }

        session.HandAttachPoint = handAttachPoint;

        UpdatePreviewPose(session);
        UpdatePreviewValidity(session);

        // 解放時点でもう一度設置可能か確認する。
        if (!CanPlaceAt(session.Root.transform))
        {
            CancelPreview(side);
            return false;
        }

        // Previewではなく設置済み板として固定する。
        previews.Remove(side);

        session.Root.name =
            $"GrasshopperPanel_{side}";

        if (session.Emitter != null)
        {
            session.Emitter.SetAllColor(
                placedPanelColor
            );
        }

        if (session.Surface == null)
        {
            Debug.LogError(
                "GrasshopperPanelSystem: " +
                "Panel collision surface is missing.",
                this
            );

            CancelPreview(side);
            return false;
        }

        session.Surface.EnableCollision();

        placedPanels.Add(session.Root);

        if (session.Surface == null)
        {
            Debug.LogError(
                "GrasshopperPanelSystem: " +
                "Panel collision surface is missing.",
                this
            );

            CancelPreview(side);
            return false;
        }

        session.Surface.EnableCollision();

        Destroy(
            session.Root,
            panelLifetime
        );

        // クールダウンはプレイヤー全体で共有する。
        nextPlacementTime =
            Time.time + placementCooldown;

        Debug.Log(
            $"GrasshopperPanelSystem: Panel placed. " +
            $"Count={ActivePanelCount}/{maxPanelCount}",
            this
        );

        return true;
    }

    // =========================================================
    // Cancel
    // =========================================================

    /// <summary>
    /// プレビューを破棄する。設置済み板には影響しない。
    /// </summary>
    public void CancelPreview(TriggerSide side)
    {
        if (!previews.TryGetValue(
            side,
            out PreviewSession session))
        {
            return;
        }

        previews.Remove(side);

        if (session != null && session.Root != null)
        {
            if (session.Emitter != null)
            {
                session.Emitter.Stop();
            }

            Destroy(session.Root);
        }
    }

    private void CancelAllPreviews()
    {
        sessionsToCancel.Clear();

        foreach (TriggerSide side in previews.Keys)
        {
            sessionsToCancel.Add(side);
        }

        foreach (TriggerSide side in sessionsToCancel)
        {
            CancelPreview(side);
        }
    }

    // =========================================================
    // Effect
    // =========================================================

    private IEnumerator FreezeEffectAfterFrames(
        PreviewSession session)
    {
        int frames = Mathf.Max(1, effectFreezeFrames);

        for (int i = 0; i < frames; i++)
        {
            yield return null;
        }

        if (session == null ||
            session.Root == null ||
            session.Emitter == null)
        {
            yield break;
        }

        // 再生中のエフェクトを停止状態で固定する。
        session.Emitter.paused = true;
    }

    // =========================================================
    // Cleanup
    // =========================================================

    private void RemoveDestroyedPanels()
    {
        for (int i = placedPanels.Count - 1; i >= 0; i--)
        {
            if (placedPanels[i] == null)
            {
                placedPanels.RemoveAt(i);
            }
        }
    }

    private void OnDisable()
    {
        CancelAllPreviews();
    }

    private void OnDestroy()
    {
        CancelAllPreviews();

        foreach (GameObject panel in placedPanels)
        {
            if (panel != null)
            {
                Destroy(panel);
            }
        }

        placedPanels.Clear();
    }

    private void OnValidate()
    {
        placementDistance = Mathf.Max(0f, placementDistance);
        panelSize.x = Mathf.Max(0.05f, panelSize.x);
        panelSize.y = Mathf.Max(0.05f, panelSize.y);
        panelThickness = Mathf.Max(0.001f, panelThickness);

        maxPanelCount = Mathf.Max(1, maxPanelCount);
        panelLifetime = Mathf.Max(0.1f, panelLifetime);
        placementCooldown = Mathf.Max(0f, placementCooldown);

        effectFreezeFrames = Mathf.Max(1, effectFreezeFrames);
    }
}
