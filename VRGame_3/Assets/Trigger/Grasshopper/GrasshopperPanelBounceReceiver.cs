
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

    private CharacterController characterController;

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
        characterController = GetComponent<CharacterController>();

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
        if (hit.collider == null)
            return;

        // ----------------------------------------------
        // Trion Cube Contact
        // ----------------------------------------------

        AsteroidCubePiece cubePiece =
            hit.collider.GetComponentInParent<AsteroidCubePiece>();

        if (cubePiece != null)
        {
            if (jumpController != null &&
                jumpController.IsGrasshopperActive)
            {
                if (characterController == null)
                    characterController = GetComponent<CharacterController>();

                cubePiece.ResolveCharacterControllerContact(
                    characterController,
                    hit.collider,
                    hit.normal);
            }

            return;
        }

        // ----------------------------------------------
        // Grasshopper Panel Contact
        // ----------------------------------------------

        if (jumpController == null)
            return;

        GrasshopperPanelSurface panel =
            hit.collider.GetComponent<GrasshopperPanelSurface>();

        if (panel == null || !panel.IsCollisionEnabled)
            return;

        int panelId = hit.collider.GetInstanceID();

        lastContactTimes[panelId] = Time.time;

        if (bouncedPanelIds.Contains(panelId))
            return;

        Vector3 moveDirection = hit.moveDirection;

        if (moveDirection.sqrMagnitude < 0.0001f)
            return;

        float approachDot = Vector3.Dot(
            moveDirection.normalized,
            hit.normal);

        if (approachDot > approachDotThreshold)
            return;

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
