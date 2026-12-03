
using UnityEngine;

[DisallowMultipleComponent]
[RequireComponent(typeof(BoxCollider))]
public sealed class GrasshopperPanelSurface : MonoBehaviour
{
    private BoxCollider panelCollider;

    public bool IsCollisionEnabled =>
        panelCollider != null &&
        panelCollider.enabled &&
        isActiveAndEnabled;

    private void Awake()
    {
        ResolveCollider();
    }

    private void ResolveCollider()
    {
        if (panelCollider == null)
        {
            panelCollider = GetComponent<BoxCollider>();
        }
    }

    /// <summary>
    /// パネルの実寸をワールド空間で指定してColliderを準備する。
    /// PrefabのTransform Scaleに左右されないよう補正する。
    /// </summary>
    public void Configure(Vector2 panelSize, float thickness)
    {
        ResolveCollider();

        if (panelCollider == null)
        {
            Debug.LogError(
                "GrasshopperPanelSurface: BoxCollider is missing.",
                this
            );
            return;
        }

        Vector3 scale = transform.lossyScale;

        float scaleX = Mathf.Max(Mathf.Abs(scale.x), 0.0001f);
        float scaleY = Mathf.Max(Mathf.Abs(scale.y), 0.0001f);
        float scaleZ = Mathf.Max(Mathf.Abs(scale.z), 0.0001f);

        panelCollider.center = Vector3.zero;

        panelCollider.size = new Vector3(
            Mathf.Max(0.01f, panelSize.x) / scaleX,
            Mathf.Max(0.01f, panelSize.y) / scaleY,
            Mathf.Max(0.001f, thickness) / scaleZ
        );

        panelCollider.isTrigger = false;

        // プレビュー中は衝突させない。
        panelCollider.enabled = false;
    }

    /// <summary>
    /// パネルの設置確定時に呼び出す。
    /// </summary>
    public void EnableCollision()
    {
        ResolveCollider();

        if (panelCollider == null)
        {
            Debug.LogError(
                "GrasshopperPanelSurface: Cannot enable collision.",
                this
            );
            return;
        }

        panelCollider.enabled = true;

        // ColliderのTransform変更を物理システムへ即時反映する。
        Physics.SyncTransforms();
    }
}
