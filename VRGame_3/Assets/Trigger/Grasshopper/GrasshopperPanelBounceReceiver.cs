
using System.Collections.Generic;
using UnityEngine;

[DisallowMultipleComponent]
[RequireComponent(typeof(CharacterController))]
public sealed class GrasshopperPanelBounceReceiver : MonoBehaviour
{
    [Header("Contact")]
    [Tooltip("接触が途切れたと判断するまでの時間")]
    [SerializeField, Min(0.01f)]
    private float contactReleaseDelay = 0.15f;

    [Tooltip("移動方向と接触法線の内積がこの値以下なら接近中と判定する")]
    [SerializeField, Range(-1f, 0f)]
    private float approachDotThreshold = -0.01f;

    private GrasshopperJumpController jumpController;

    // パネルごとの最終接触時刻。
    private readonly Dictionary<int, float> lastContactTimes =
        new Dictionary<int, float>();

    // 現在接触中で、既に反発を発生させたパネル。
    private readonly HashSet<int> bouncedPanelIds =
        new HashSet<int>();

    private readonly List<int> expiredPanelIds =
        new List<int>();

    public void Initialize(GrasshopperJumpController controller)
    {
        jumpController = controller;

        if (jumpController == null)
        {
            ClearContactHistory();
        }
    }

    /// <summary>
    /// CharacterControllerがColliderに接触したときに呼ばれる。
    /// </summary>
    private void OnControllerColliderHit(ControllerColliderHit hit)
    {
        if (jumpController == null || hit.collider == null)
        {
            return;
        }

        GrasshopperPanelSurface panel =
            hit.collider.GetComponent<GrasshopperPanelSurface>();

        if (panel == null || !panel.IsCollisionEnabled)
        {
            return;
        }

        int panelId = hit.collider.GetInstanceID();

        // 接触が続いている間は最終接触時刻だけ更新する。
        lastContactTimes[panelId] = Time.time;

        if (bouncedPanelIds.Contains(panelId))
        {
            return;
        }

        Vector3 moveDirection = hit.moveDirection;

        if (moveDirection.sqrMagnitude < 0.0001f)
        {
            return;
        }

        // パネルへ向かって移動している場合だけ反発させる。
        // 面から離れる方向へ動いている場合は反発させない。
        float approachDot = Vector3.Dot(
            moveDirection.normalized,
            hit.normal
        );

        if (approachDot > approachDotThreshold)
        {
            return;
        }

        if (jumpController.TryBounceFromPanel(hit.normal))
        {
            bouncedPanelIds.Add(panelId);
        }
    }

    private void Update()
    {
        expiredPanelIds.Clear();

        float now = Time.time;

        foreach (KeyValuePair<int, float> pair in lastContactTimes)
        {
            if (now - pair.Value > contactReleaseDelay)
            {
                expiredPanelIds.Add(pair.Key);
            }
        }

        for (int i = 0; i < expiredPanelIds.Count; i++)
        {
            int panelId = expiredPanelIds[i];

            lastContactTimes.Remove(panelId);
            bouncedPanelIds.Remove(panelId);
        }
    }

    private void ClearContactHistory()
    {
        lastContactTimes.Clear();
        bouncedPanelIds.Clear();
        expiredPanelIds.Clear();
    }

    private void OnDisable()
    {
        ClearContactHistory();
    }

    private void OnValidate()
    {
        contactReleaseDelay = Mathf.Max(0.01f, contactReleaseDelay);
    }
}
