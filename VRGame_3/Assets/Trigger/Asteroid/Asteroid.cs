using System;
using System.Collections.Generic;
using UnityEngine;
using Random = UnityEngine.Random;


[CreateAssetMenu(
    fileName = "Asteroid",
    menuName = "Game/Triggers/Behaviours/Asteroid"
)]
public class Asteroid : TriggerBehaviour
{
    // ==================================================
    // Inspector Settings
    // ==================================================

    [Header("Cube")]
    [SerializeField]
    private GameObject asteroidCubePrefab;

    [Header("Cube Spawn Position")]
    [SerializeField, Min(0f)]
    private float spawnClearance = 0.05f;

    [SerializeField]
    private float spawnForwardOffset = 0f;

    [Header("Follow")]
    [SerializeField, Min(0f)]
    private float followSmoothTime = 0.12f;

    [SerializeField, Min(0f)]
    private float followRotationSpeed = 12f;

    [Header("Split Menu")]
    [SerializeField]
    private AsteroidSplitMenu splitMenuPrefab;

    [SerializeField, Min(0f)]
    private float menuHoldSeconds = 0.35f;

    [Header("Menu Position")]
    [SerializeField]
    private Vector3 menuLocalPosition =
        new Vector3(0f, 0.05f, 0.15f);

    [SerializeField]
    private Vector3 menuLocalEulerAngles =
        Vector3.zero;

    [Header("Split Animation")]
    [SerializeField, Min(0f)]
    private float splitSpreadDuration = 0.3f;

    [SerializeField, Min(0f)]
    private float splitStaggerMax = 0.05f;

    [SerializeField, Range(0f, 0.25f)]
    private float splitGapRatio = 0.06f;

    [SerializeField, Range(0f, 0.5f)]
    private float splitRandomOffsetRatio = 0.025f;

    [Header("Split Launch")]

    [Tooltip("分割済みキューブへのTrigger長押し判定時間")]
    [SerializeField, Min(0.05f)]
    private float splitSequentialLaunchHoldSeconds = 0.35f;

    [Tooltip("分割済みキューブを順番に発射する間隔")]
    [SerializeField, Min(0.01f)]
    private float splitSequentialLaunchInterval = 0.12f;

    [Header("Grip")]

    [Tooltip("Gripの押し込み量がこの値以上になると散開操作が有効になる")]
    [SerializeField, Range(0f, 1f)]
    private float scatterGripThreshold = 0.8f;

    [Tooltip("この時間以上Gripを保持すると、キューブを順番に散開させる")]
    [SerializeField, Min(0.05f)]
    private float gripLongPressSeconds = 0.35f;

    [Tooltip("長押し成立後、全キューブを切り離し終えるまでの時間")]
    [SerializeField, Min(0.1f)]
    private float gripStaggerTotalDuration = 5f;

    [Header("Projectile")]
    [SerializeField]
    private ProjectileProfile projectileProfile;


    /// <summary>
    /// Asteroid派生Triggerが発射Profileを差し替えるための拡張点。
    /// </summary>
    protected virtual ProjectileProfile ProjectileProfileForSpawn => projectileProfile;

    [Tooltip("Cubeの散開距離")]
    [SerializeField, Min(0f)]
    private float scatterRadius = 0.5f;

    [Tooltip("Cubeの散開にかかる時間")]
    [SerializeField, Min(0f)]
    private float scatterDuration = 0.3f;

    // ==================================================
    // Runtime State
    // ==================================================

    [NonSerialized]
    private List<AsteroidCubePiece> activePieces;

    [NonSerialized]
    private AsteroidCubePiece previewPiece;

    [NonSerialized]
    private AsteroidSplitMenu activeMenu;

    [NonSerialized]
    private bool isSplit;

    [NonSerialized] private CompositeAssemblyCoordinator compositeCoordinator;
    [NonSerialized] private Asteroid compositeDelegate;
    [NonSerialized] private Asteroid compositePartner;
    [NonSerialized] private Asteroid activeInputSource;
    [NonSerialized] private CompositeProjectileProfile compositeProfileOverride;
    [NonSerialized] private bool createdPreviewThisPress;
    [NonSerialized] private bool launchExistingOnRelease;
    [NonSerialized] private bool compositeReady;

    private ProjectileProfile RuntimeProjectileProfileForSpawn =>
        compositeProfileOverride != null
            ? compositeProfileOverride
            : ProjectileProfileForSpawn;


    // Owner
    [NonSerialized]
    private ulong runtimeOwnerId;

    [NonSerialized]
    private Transform runtimeOwnerRoot;

    [NonSerialized]
    private bool runtimeOwnerInitialized;

    // Trigger
    [NonSerialized]
    private bool triggerHeld;

    [NonSerialized]
    private bool menuOpenAttempted;

    [NonSerialized]
    private float triggerHoldTime;

    // 分割済みキューブの連続発射
    [NonSerialized]
    private bool splitSequentialLaunchTriggered;

    [NonSerialized]
    private bool splitSequentialLaunchActive;

    [NonSerialized]
    private float splitSequentialLaunchTimer;

    [NonSerialized]
    private Vector3 splitSequentialLaunchDirection;

    [NonSerialized]
    private List<AsteroidCubePiece> splitSequentialLaunchQueue;

    // Grip
    [NonSerialized]
    private bool gripPressing;

    // 現在のGrip操作ですでに散開したか
    [NonSerialized]
    private bool scatterTriggered;

    // 現在のGripのアナログ入力値
    [NonSerialized]
    private float latestGripValue;

    // 散開条件を満たしたか
    [NonSerialized]
    private bool gripScatterRequested;

    // 長押しによる段階散開中か
    [NonSerialized]
    private bool gripStaggerScatterActive;

    // Gripを押してからの時間
    [NonSerialized]
    private float gripHoldTime;

    // 次のキューブを散開するまでの時間
    [NonSerialized]
    private float gripStaggerTimer;

    // 分割数から計算した実際の切り離し間隔
    [NonSerialized]
    private float gripStaggerInterval;

    // 次に散開するキューブのインデックス
    [NonSerialized]
    private int gripScatterIndex;

    // 今回の段階散開対象
    [NonSerialized]
    private List<AsteroidCubePiece> gripScatterQueue;

    private List<AsteroidCubePiece> Pieces
    {
        get
        {
            if (activePieces == null)
            {
                activePieces =
                    new List<AsteroidCubePiece>();
            }

            return activePieces;
        }
    }

    // ==================================================
    // Registration
    // ==================================================

    protected override void OnRegistered()
    {
        ResetInputState();
    }

    // ==================================================
    // Selected
    // ==================================================

    protected override void OnSelected()
    {
        Debug.Log($"Asteroid Selected : {Side}");
    }

    // ==================================================
    // Deselected
    // ==================================================

    protected override void OnDeselected()
    {
        CloseMenu();

        ResetInputState();

        CleanupRuntimeObjects();

        Debug.Log($"Asteroid Deselected : {Side}");
    }

    // ==================================================
    // Input
    // ==================================================

    protected override void OnInput(
        TriggerControl control,
        bool pressed)
    {
        if (compositeDelegate != null)
        {
            compositeDelegate.ReceiveCompositeInput(this, control, pressed);
            return;
        }


        switch (control)
        {
            case TriggerControl.Trigger:

                if (pressed)
                    HandleTriggerPressed();
                else
                    HandleTriggerReleased();

                break;

            case TriggerControl.Grip:

                if (pressed)
                    HandleGripPressed();
                else
                    HandleGripReleased();

                break;

            case TriggerControl.Primary:

                if (pressed)
                    Debug.Log($"Asteroid Primary : {Side}");

                break;

            case TriggerControl.Secondary:

                if (pressed)
                    Debug.Log($"Asteroid Secondary : {Side}");

                break;
        }
    }

    // ==================================================
    // Value Input
    // ==================================================

    protected override void OnValueInput(
        TriggerValueControl control,
        float value)
    {
        if (compositeDelegate != null)
        {
            compositeDelegate.activeInputSource = this;
            compositeDelegate.OnValueInput(control, value);
            return;
        }


        // 現在のGrip値を保存する
        if (control == TriggerValueControl.Grip)
            latestGripValue = Mathf.Clamp01(value);

        if (compositeDelegate != null)
        {
            compositeDelegate.activeInputSource = this;
            compositeDelegate.OnValueInput(control, value);
            return;
        }

        if (control != TriggerValueControl.Grip)
            return;

        // 強制解除中は散開させない
        if (IsForceReleasingInput ||
            (activeInputSource != null &&
             activeInputSource.IsForceReleasingInput))
        {
            return;
        }

        if (!gripPressing ||
            !isSplit ||
            scatterTriggered ||
            gripStaggerScatterActive)
        {
            return;
        }

        RemoveDestroyedPieces();

        if (Pieces.Count == 0)
            return;

        // 散開条件を満たしたら記録する。
        // 実際の散開方法はGripの保持時間で決定する。
        if (latestGripValue >= scatterGripThreshold)
        {
            gripScatterRequested = true;
        }
    }

    // ==================================================
    // Owner Information
    // ==================================================

    private bool ResolveOwnerInformation()
    {
        if (PlayerRoot == null)
        {
            Debug.LogError(
                $"Asteroid [{Side}] : PlayerRoot is missing."
            );

            return false;
        }

        runtimeOwnerRoot = PlayerRoot;

        // 現在のUnity実行中におけるローカルOwner ID。
        // 同じPlayerRootから生成したキューブには同じIDを渡す。
        runtimeOwnerId = unchecked(
            (ulong)(uint)runtimeOwnerRoot.GetInstanceID()
        );

        runtimeOwnerInitialized = true;

        return true;
    }

    // ==================================================
    // Create Cube Object
    // ==================================================

    private AsteroidCubePiece CreateCubePieceObject(
        bool attachUsingHandSpawner,
        Vector3? initialWorldPosition = null,
        Quaternion? initialWorldRotation = null)
    {
        if (asteroidCubePrefab == null)
        {
            Debug.LogError(
                "Asteroid : Cube Prefab is missing."
            );

            return null;
        }

        if (HandAttachPoint == null)
        {
            Debug.LogError(
                $"Asteroid [{Side}] : HandAttachPoint is missing."
            );

            return null;
        }

        if (!runtimeOwnerInitialized &&
            !ResolveOwnerInformation())
        {
            return null;
        }

        GameObject instance;

        if (attachUsingHandSpawner)
        {
            // 既存のSpawn管理を利用
            instance = SpawnOnHand(asteroidCubePrefab);
        }
        else
        {
            // 分割用の追加キューブ
            instance = Instantiate(asteroidCubePrefab);
        }

        if (instance == null)
            return null;

        Transform instanceTransform =
            instance.transform;

        // 以降は親子関係を使わずワールド空間で管理
        instanceTransform.SetParent(null, true);

        instanceTransform.rotation =
            initialWorldRotation ?? HandAttachPoint.rotation;

        if (initialWorldPosition.HasValue)
        {
            instanceTransform.position =
                initialWorldPosition.Value;
        }
        else
        {
            PositionCubeBelowHand(instanceTransform);
        }

        AsteroidCubePiece piece =
            instance.GetComponent<AsteroidCubePiece>();

        if (piece == null)
        {
            Debug.LogError(
                "Asteroid : AsteroidCubePiece is missing.",
                instance
            );

            DestroySpawned(instance);

            return null;
        }

        // 発射者情報をBulletControllerへ渡す
        if (!piece.InitializeOwner(
                runtimeOwnerId,
                runtimeOwnerRoot,
                RuntimeProjectileProfileForSpawn))
        {
            DestroySpawned(instance);

            return null;
        }

        return piece;
    }

    /// <summary>
    /// PlayerRootからプレイヤーのトリオン管理システムを取得する。
    /// </summary>
    private IPlayerDamageSystem FindPlayerDamageSystem()
    {
        if (runtimeOwnerRoot == null)
            return null;

        // PlayerRoot自身と親階層を検索
        MonoBehaviour[] components =
            runtimeOwnerRoot.GetComponentsInParent<MonoBehaviour>(true);

        for (int i = 0; i < components.Length; i++)
        {
            MonoBehaviour component = components[i];

            if (component == null ||
                !component.isActiveAndEnabled)
            {
                continue;
            }

            if (component is IPlayerDamageSystem parentDamageSystem)
                return parentDamageSystem;
        }

        // 見つからない場合は子階層を検索
        components =
            runtimeOwnerRoot.GetComponentsInChildren<MonoBehaviour>(true);

        for (int i = 0; i < components.Length; i++)
        {
            MonoBehaviour component = components[i];

            if (component == null ||
                !component.isActiveAndEnabled)
            {
                continue;
            }

            if (component is IPlayerDamageSystem childDamageSystem)
                return childDamageSystem;
        }

        return null;
    }

    /// <summary>
    /// 新しいキューブを生成するときだけトリオンを消費する。
    /// </summary>
    private bool TryConsumeTrionForCubeGeneration()
    {
        ProjectileProfile profile =
            RuntimeProjectileProfileForSpawn;

        // Profile未設定の場合は従来仕様に合わせて消費なし
        float cost = profile != null
            ? profile.TrionCost
            : 0f;

        if (float.IsNaN(cost) ||
            float.IsInfinity(cost) ||
            cost < 0f)
        {
            Debug.LogError(
                "Asteroid: TrionCostが不正です。",
                this
            );

            return false;
        }

        IPlayerDamageSystem damageSystem =
            FindPlayerDamageSystem();

        // コストが設定されているのに管理システムがない場合は
        // 無料で生成できてしまわないように中止する
        if (damageSystem == null)
        {
            if (cost <= 0f)
                return true;

            Debug.LogError(
                "Asteroid: IPlayerDamageSystemが見つかりません。",
                this
            );

            return false;
        }

        if (!damageSystem.TryConsumeTrion(cost))
        {
            Debug.LogWarning(
                $"Asteroid: トリオン不足でキューブを生成できません。" +
                $" 必要量:{cost:F2} / 残量:{damageSystem.CurrentTrion:F2}",
                this
            );

            return false;
        }

        return true;
    }

    // ==================================================
    // Spawn Position
    // ==================================================

    /// <summary>
    /// キューブのBoundsを使い、手の下に生成する。
    /// </summary>
    private void PositionCubeBelowHand(Transform cube)
    {
        if (cube == null || HandAttachPoint == null)
            return;

        if (!TryCalculateRootLocalBounds(
                cube,
                out Bounds localBounds))
        {
            // Boundsを取得できない場合のFallback
            cube.position =
                HandAttachPoint.position +
                Vector3.down * 0.15f +
                HandAttachPoint.forward * spawnForwardOffset;

            return;
        }

        // キューブのローカルBoundsをワールド空間へ変換
        Vector3 axisX =
            cube.TransformVector(
                Vector3.right * localBounds.extents.x
            );

        Vector3 axisY =
            cube.TransformVector(
                Vector3.up * localBounds.extents.y
            );

        Vector3 axisZ =
            cube.TransformVector(
                Vector3.forward * localBounds.extents.z
            );

        // ワールドY方向に対する投影半径
        float halfHeight =
            Mathf.Abs(Vector3.Dot(axisX, Vector3.up)) +
            Mathf.Abs(Vector3.Dot(axisY, Vector3.up)) +
            Mathf.Abs(Vector3.Dot(axisZ, Vector3.up));

        // キューブのBounds中心を手の下へ配置
        Vector3 desiredBoundsCenter =
            HandAttachPoint.position +
            Vector3.down * (halfHeight + spawnClearance) +
            HandAttachPoint.forward * spawnForwardOffset;

        // Pivotが中心でないモデルにも対応
        cube.position =
            desiredBoundsCenter -
            cube.TransformVector(localBounds.center);
    }

    // ==================================================
    // Trigger Press
    // ==================================================

    private void HandleTriggerPressed()
    {
        if (compositeDelegate != null)
        {
            compositeDelegate.HandleTriggerPressedFrom(this);
            return;
        }

        HandleTriggerPressedFrom(this);
    }

    // ==================================================
    // Create Preview Cube
    // ==================================================

    private bool CreatePreviewCube()
    {
        if (!ResolveOwnerInformation())
            return false;

        AsteroidCubePiece piece =
            CreateCubePieceObject(true);

        if (piece == null)
            return false;

        if (!piece.BeginFollowing(
                HandAttachPoint,
                followSmoothTime,
                followRotationSpeed))
        {
            DestroySpawned(piece.gameObject);
            return false;
        }

        // キューブの生成が正常に行える状態になってから消費する。
        // 不足していれば生成したキューブを破棄する。
        if (!TryConsumeTrionForCubeGeneration())
        {
            DestroySpawned(piece.gameObject);
            return false;
        }

        Pieces.Add(piece);

        previewPiece = piece;

        isSplit = false;

        Debug.Log(
            $"Asteroid : Preview Cube Created [{Side}]"
        );

        return true;
    }

    private void HandleTriggerPressedFrom(Asteroid inputSource)
    {
        // 連続発射中の再入力を防ぐ
        if (triggerHeld ||
            inputSource == null ||
            splitSequentialLaunchActive)
        {
            return;
        }

        RemoveDestroyedPieces();

        bool createdNewCube = false;

        if (Pieces.Count == 0)
        {
            if (!CreatePreviewCube())
                return;

            createdNewCube = true;
        }

        activeInputSource = inputSource;

        createdPreviewThisPress = createdNewCube;
        launchExistingOnRelease = !createdNewCube;

        triggerHeld = true;
        triggerHoldTime = 0f;
        menuOpenAttempted = false;

        // 今回の押下に対する長押し判定を初期化
        splitSequentialLaunchTriggered = false;
    }
    private void HandleTriggerReleased()
    {
        if (compositeDelegate != null)
        {
            compositeDelegate.HandleTriggerReleasedFrom(this);
            return;
        }

        HandleTriggerReleasedFrom(this);
    }

    private void HandleTriggerReleasedFrom(Asteroid inputSource)
    {
        if (!triggerHeld)
            return;

        // ----------------------------------------------
        // 強制入力解除
        // ----------------------------------------------

        if (IsForceReleasingInput ||
            (inputSource != null && inputSource.IsForceReleasingInput))
        {
            CancelTrigger();

            activeInputSource = null;
            createdPreviewThisPress = false;
            launchExistingOnRelease = false;

            return;
        }

        triggerHeld = false;

        // ----------------------------------------------
        // 分割メニューの確定
        // ----------------------------------------------

        if (activeMenu != null)
        {
            int division = activeMenu.SelectedDivisionPerAxis;

            if (division > 1)
                SplitPreviewCube(division);

            CloseMenu();
        }
        // ----------------------------------------------
        // 通常発射
        // ----------------------------------------------
        else if (launchExistingOnRelease &&
                 !splitSequentialLaunchTriggered)
        {
            // 短押しなら、保持しているキューブを全て発射する。
            //
            // 分割されている場合も、長押し判定前に離せば
            // 全弾一斉発射になる。
            LaunchExistingPieces();
        }

        // ----------------------------------------------
        // 合成候補登録
        // ----------------------------------------------

        if (createdPreviewThisPress &&
            !isSplit &&
            Pieces.Count == 1 &&
            previewPiece != null)
        {
            compositeCoordinator =
                CompositeAssemblyCoordinator.GetOrCreate(Manager);

            if (compositeCoordinator != null)
            {
                compositeCoordinator.RegisterCandidate(
                    this,
                    previewPiece,
                    Side,
                    RuntimeProjectileProfileForSpawn);
            }
        }

        // ----------------------------------------------
        // 入力状態をリセット
        // ----------------------------------------------

        triggerHoldTime = 0f;
        menuOpenAttempted = false;
        createdPreviewThisPress = false;
        launchExistingOnRelease = false;
        activeInputSource = null;

        splitSequentialLaunchTriggered = false;
    }

    private void ReceiveCompositeInput(
        Asteroid inputSource,
        TriggerControl control,
        bool pressed)
    {
        switch (control)
        {
            case TriggerControl.Trigger:
                if (pressed)
                    HandleTriggerPressedFrom(inputSource);
                else
                    HandleTriggerReleasedFrom(inputSource);
                break;

            case TriggerControl.Grip:
                activeInputSource = inputSource;
                if (pressed)
                    HandleGripPressed();
                else
                {
                    HandleGripReleased();
                    if (!triggerHeld)
                        activeInputSource = null;
                }
                break;

            default:
                OnInput(control, pressed);
                break;
        }
    }

    // ==================================================
    // Open Menu
    // ==================================================

    private void OpenMenu()
    {
        Transform menuHand = activeInputSource != null
            ? activeInputSource.HandAttachPoint
            : HandAttachPoint;

        Transform menuView = activeInputSource != null
            ? activeInputSource.MenuAnchor
            : MenuAnchor;
        
        if (splitMenuPrefab == null)
        {
            Debug.LogError(
                $"Asteroid [{Side}] : Split Menu Prefab is missing."
            );

            return;
        }

        if (menuHand == null || menuView == null)
        {
            Debug.LogError(
                $"Asteroid [{Side}] : menuHand or menuView is missing."
            );

            return;
        }

        // カメラ基準の左右方向
        Vector3 viewRight =
            Vector3.ProjectOnPlane(
                menuView.right,
                Vector3.up
            );

        if (viewRight.sqrMagnitude < 0.0001f)
        {
            Debug.LogError(
                "Asteroid : Invalid view direction."
            );

            return;
        }

        viewRight.Normalize();

        // メニューの基本向き
        Vector3 viewForward =
            Vector3.Cross(
                viewRight,
                Vector3.up
            ).normalized;

        Quaternion menuRotation =
            Quaternion.LookRotation(
                viewForward,
                Vector3.up
            );

        menuRotation *=
            Quaternion.Euler(menuLocalEulerAngles);

        Vector3 menuRight =
            Vector3.ProjectOnPlane(
                menuRotation * Vector3.right,
                Vector3.up
            ).normalized;

        Vector3 menuForward =
            menuRotation * Vector3.forward;

        // 手の現在位置
        Vector3 handPosition =
            menuHand.position;

        // メニューの表示位置
        Vector3 menuOffset =
            menuRight * menuLocalPosition.x +
            Vector3.up * menuLocalPosition.y +
            menuForward * menuLocalPosition.z;

        Vector3 menuPosition =
            handPosition + menuOffset;

        // 親を設定せずワールド空間に生成
        activeMenu = Instantiate(splitMenuPrefab);

        activeMenu.transform.SetPositionAndRotation(
            menuPosition,
            menuRotation
        );

        // 表示方向と選択方向を一致させる
        activeMenu.Begin(
            handPosition,
            menuRight
        );

        Debug.Log(
            $"Asteroid Menu Opened : {Side}"
        );
    }

    // ==================================================
    // Split Preview Cube
    // ==================================================

    private bool SplitPreviewCube(int divisionCount)
    {
        // 分割操作を行った手を取得する
        Transform splitHand = activeInputSource != null
            ? activeInputSource.HandAttachPoint
            : HandAttachPoint;

        Transform splitView = activeInputSource != null
            ? activeInputSource.MenuAnchor
            : MenuAnchor;

        if (previewPiece == null || splitHand == null)
            return false;

        if (divisionCount <= 1)
        {
            isSplit = false;
            return true;
        }

        Transform root = previewPiece.transform;

        // ----------------------------------------------
        // 分割前の情報を保存
        // ----------------------------------------------

        Matrix4x4 originalMatrix =
            root.localToWorldMatrix;

        Vector3 originalWorldPosition =
            root.position;

        Vector3 originalScale =
            root.localScale;

        Quaternion originalWorldRotation =
            root.rotation;

        if (!TryCalculateRootLocalBounds(
                root,
                out Bounds localBounds))
        {
            Debug.LogError(
                "Asteroid : Cube Bounds are invalid.",
                root
            );

            return false;
        }

        Vector3 boundsSize = localBounds.size;

        // 分割前のキューブのBounds中心（ワールド座標）
        Vector3 originalBoundsCenterWorld =
            originalMatrix.MultiplyPoint3x4(
                localBounds.center
            );

        // HMD基準の水平方向
        Vector3 splitForward = splitView != null
            ? Vector3.ProjectOnPlane(
                splitView.forward,
                Vector3.up)
            : Vector3.forward;

        if (splitForward.sqrMagnitude < 0.0001f)
        {
            splitForward = Vector3.forward;
        }

        splitForward.Normalize();

        // HMD基準の右方向
        Vector3 splitRight =
            Vector3.Cross(
                Vector3.up,
                splitForward
            ).normalized;

        // 上方向はワールドの真上
        Vector3 splitUp = Vector3.up;

        // 元のBoundsの各軸のワールドサイズ
        Vector3 worldSize = new Vector3(
            originalMatrix.MultiplyVector(
                Vector3.right * boundsSize.x
            ).magnitude,

            originalMatrix.MultiplyVector(
                Vector3.up * boundsSize.y
            ).magnitude,

            originalMatrix.MultiplyVector(
                Vector3.forward * boundsSize.z
            ).magnitude
        );

        // 1区画あたりのワールドサイズ
        Vector3 cellWorldSize =
            worldSize / divisionCount;

        int totalCount =
            divisionCount *
            divisionCount *
            divisionCount;

        List<AsteroidCubePiece> splitPieces =
            new List<AsteroidCubePiece>(totalCount);

        List<AsteroidCubePiece> createdClones =
            new List<AsteroidCubePiece>();

        int createdCount = 0;

        float gapRatio =
            Mathf.Clamp(splitGapRatio, 0f, 0.25f);

        float randomRatio =
            Mathf.Clamp01(splitRandomOffsetRatio);

        // ----------------------------------------------
        // N x N x Nで配置
        // ----------------------------------------------

        for (int x = 0; x < divisionCount; x++)
        {
            for (int y = 0; y < divisionCount; y++)
            {
                for (int z = 0; z < divisionCount; z++)
                {
                    AsteroidCubePiece piece;

                    // 最初の1個は元のキューブを利用
                    if (createdCount == 0)
                    {
                        piece = previewPiece;
                    }
                    else
                    {
                        piece = CreateCubePieceObject(
                            false,
                            originalWorldPosition,
                            originalWorldRotation
                        );

                        if (piece == null)
                        {
                            RestoreFailedSplit(
                                createdClones,
                                originalWorldPosition,
                                originalWorldRotation,
                                originalScale,
                                splitHand
                            );

                            return false;
                        }

                        createdClones.Add(piece);
                    }

                    Transform pieceTransform =
                        piece.transform;

                    // ワールド空間で管理
                    pieceTransform.SetParent(null, true);

                    pieceTransform.rotation =
                        originalWorldRotation;

                    // ----------------------------------
                    // 分割数に応じて縮小
                    // ----------------------------------

                    pieceTransform.localScale =
                        originalScale *
                        ((1f - gapRatio) / divisionCount);

                    // ----------------------------------
                    // 分割アニメーションの開始位置
                    // ----------------------------------

                    pieceTransform.position =
                        originalWorldPosition;

                    // 現在位置から手への追従を開始
                    if (!piece.BeginFollowing(
                            splitHand,
                            followSmoothTime,
                            followRotationSpeed))
                    {
                        RestoreFailedSplit(
                            createdClones,
                            originalWorldPosition,
                            originalWorldRotation,
                            originalScale,
                            splitHand
                        );

                        return false;
                    }

                    // ----------------------------------
                    // 格子状の最終位置を計算
                    // ----------------------------------

                    // 分割位置をHMD基準のワールド座標で計算
                    Vector3 cellOffset = new Vector3(
                        ((x + 0.5f) / divisionCount - 0.5f)
                            * worldSize.x,

                        ((y + 0.5f) / divisionCount - 0.5f)
                            * worldSize.y,

                        ((z + 0.5f) / divisionCount - 0.5f)
                            * worldSize.z
                    );

                    // キューブ間に隙間を作る
                    cellOffset *= 1f + gapRatio;

                    // ランダムな位置ずれ
                    Vector3 randomOffset = new Vector3(
                        Random.Range(
                            -cellWorldSize.x * randomRatio,
                            cellWorldSize.x * randomRatio
                        ),

                        Random.Range(
                            -cellWorldSize.y * randomRatio,
                            cellWorldSize.y * randomRatio
                        ),

                        Random.Range(
                            -cellWorldSize.z * randomRatio,
                            cellWorldSize.z * randomRatio
                        )
                    );

                    // HMD基準の配置方向へ変換
                    Vector3 desiredCenter =
                        originalBoundsCenterWorld +

                        splitRight * (cellOffset.x + randomOffset.x) +

                        splitUp * (cellOffset.y + randomOffset.y) +

                        splitForward * (cellOffset.z + randomOffset.z);


                    // Pivotが中心以外の場合の補正
                    Vector3 desiredRootPosition =
                        desiredCenter -
                        pieceTransform.TransformVector(
                            localBounds.center
                        );


                    // 手の位置から目標位置までのワールド座標差分
                    Vector3 targetWorldOffset =
                        desiredRootPosition - splitHand.position;
                    // ----------------------------------
                    // 分割アニメーション開始
                    // ----------------------------------

                    float randomDelay =
                        Random.Range(
                            0f,
                            splitStaggerMax
                        );

                    // 分割アニメーション開始
                    piece.AnimateFollowOffset(
                        targetWorldOffset,
                        splitSpreadDuration,
                        randomDelay
                    );
                    
                    splitPieces.Add(piece);

                    createdCount++;
                }
            }
        }

        // ----------------------------------------------
        // 分割数に応じた威力倍率を設定
        // ----------------------------------------------

        if (splitPieces.Count == 0)
        {
            RestoreFailedSplit(
                createdClones,
                originalWorldPosition,
                originalWorldRotation,
                originalScale,
                splitHand
            );

            return false;
        }

        // 実際に生成したキューブ数で割る
        float perPieceDamageMultiplier =
            1f / splitPieces.Count;

        foreach (AsteroidCubePiece piece in splitPieces)
        {
            if (piece == null ||
                !piece.SetRuntimeDamageMultiplier(
                    perPieceDamageMultiplier))
            {
                Debug.LogError(
                    "Asteroid: 分割キューブの威力倍率を設定できませんでした。",
                    this
                );

                RestoreFailedSplit(
                    createdClones,
                    originalWorldPosition,
                    originalWorldRotation,
                    originalScale,
                    splitHand
                );

                return false;
            }
        }

        // ----------------------------------------------
        // 管理リスト更新
        // ----------------------------------------------

        Pieces.Clear();

        Pieces.AddRange(splitPieces);

        isSplit = divisionCount > 1;

        return true;
    }

    // ==================================================
    // Split Recovery
    // ==================================================
    private void RestoreFailedSplit(
     List<AsteroidCubePiece> createdClones,
     Vector3 originalWorldPosition,
     Quaternion originalWorldRotation,
     Vector3 originalScale,
     Transform splitHand)
    {
        foreach (AsteroidCubePiece piece in createdClones)
        {
            if (piece != null)
            {
                DestroySpawned(piece.gameObject);
            }
        }

        if (previewPiece != null)
        {
            Transform root = previewPiece.transform;

            root.SetParent(null, true);

            root.position = originalWorldPosition;
            root.rotation = originalWorldRotation;
            root.localScale = originalScale;

            Transform recoveryHand =
                splitHand != null
                    ? splitHand
                    : HandAttachPoint;

            previewPiece.SetRuntimeDamageMultiplier(1f);

            if (recoveryHand != null)
            {
                previewPiece.BeginFollowing(
                    recoveryHand,
                    followSmoothTime,
                    followRotationSpeed
                );
            }
        }

        Pieces.Clear();

        if (previewPiece != null)
            Pieces.Add(previewPiece);

        isSplit = false;
    }

    // ==================================================
    // Calculate Bounds
    // ==================================================

    private static bool TryCalculateRootLocalBounds(
        Transform root,
        out Bounds result)
    {
        result = new Bounds();

        if (root == null)
            return false;

        // RootのBoxColliderを優先
        BoxCollider rootBox =
            root.GetComponent<BoxCollider>();

        if (rootBox != null)
        {
            result = new Bounds(
                rootBox.center,
                rootBox.size
            );

            return result.size.sqrMagnitude > 0.000001f;
        }

        bool found = false;

        // RendererからBounds取得
        Renderer[] renderers =
            root.GetComponentsInChildren<Renderer>(true);

        foreach (Renderer renderer in renderers)
        {
            EncapsulateLocalBounds(
                root,
                renderer.transform,
                renderer.localBounds,
                ref found,
                ref result
            );
        }

        // Rendererがない場合はColliderから取得
        if (!found)
        {
            Collider[] colliders =
                root.GetComponentsInChildren<Collider>(true);

            foreach (Collider collider in colliders)
            {
                EncapsulateWorldBounds(
                    root,
                    collider.bounds,
                    ref found,
                    ref result
                );
            }
        }

        return found &&
               result.size.sqrMagnitude > 0.000001f;
    }

    private static void EncapsulateLocalBounds(
        Transform root,
        Transform source,
        Bounds bounds,
        ref bool found,
        ref Bounds result)
    {
        Vector3 min = bounds.min;
        Vector3 max = bounds.max;

        for (int x = 0; x < 2; x++)
        {
            for (int y = 0; y < 2; y++)
            {
                for (int z = 0; z < 2; z++)
                {
                    Vector3 localPoint = new Vector3(
                        x == 0 ? min.x : max.x,
                        y == 0 ? min.y : max.y,
                        z == 0 ? min.z : max.z
                    );

                    Vector3 worldPoint =
                        source.TransformPoint(localPoint);

                    Vector3 rootPoint =
                        root.InverseTransformPoint(worldPoint);

                    AddBoundsPoint(
                        rootPoint,
                        ref found,
                        ref result
                    );
                }
            }
        }
    }

    private static void EncapsulateWorldBounds(
        Transform root,
        Bounds bounds,
        ref bool found,
        ref Bounds result)
    {
        Vector3 min = bounds.min;
        Vector3 max = bounds.max;

        for (int x = 0; x < 2; x++)
        {
            for (int y = 0; y < 2; y++)
            {
                for (int z = 0; z < 2; z++)
                {
                    Vector3 worldPoint = new Vector3(
                        x == 0 ? min.x : max.x,
                        y == 0 ? min.y : max.y,
                        z == 0 ? min.z : max.z
                    );

                    Vector3 rootPoint =
                        root.InverseTransformPoint(worldPoint);

                    AddBoundsPoint(
                        rootPoint,
                        ref found,
                        ref result
                    );
                }
            }
        }
    }

    private static void AddBoundsPoint(
        Vector3 point,
        ref bool found,
        ref Bounds result)
    {
        if (!found)
        {
            result = new Bounds(
                point,
                Vector3.zero
            );

            found = true;
        }
        else
        {
            result.Encapsulate(point);
        }
    }

    // ==================================================
    // Launch
    // ==================================================

    private void LaunchExistingPieces()
    {
        RemoveDestroyedPieces();

        if (Pieces.Count == 0)
            return;

        Transform launchHand = activeInputSource != null
    ? activeInputSource.HandAttachPoint
    : HandAttachPoint;

        Vector3 direction = launchHand != null
            ? launchHand.forward
            : runtimeOwnerRoot != null ? runtimeOwnerRoot.forward : Vector3.forward;

        int requestedCount = Pieces.Count;

        List<AsteroidCubePiece> launchedPieces =
            new List<AsteroidCubePiece>();

        foreach (AsteroidCubePiece piece in Pieces)
        {
            if (piece == null)
                continue;

            // 追従中・浮遊中・散開中のすべてから発射可能
            if (piece.RequestLaunch(direction))
            {
                launchedPieces.Add(piece);
            }
        }

        // 発射要求に成功したものだけ管理から除外
        foreach (AsteroidCubePiece piece in launchedPieces)
        {
            Pieces.Remove(piece);
        }

        Debug.Log(
            $"Asteroid : Launch Requested " +
            $"{launchedPieces.Count}/{requestedCount} [{Side}]"
        );

        if (Pieces.Count == 0)
        {
            ReleasePieceOwnership();
        }
        else
        {
            if (previewPiece == null ||
                !Pieces.Contains(previewPiece))
            {
                previewPiece = Pieces[0];
            }
        }
    }

    // ==================================================
    // Sequential Split Launch
    // ==================================================

    /// <summary>
    /// 分割済みキューブをランダムな順番で連続発射する。
    /// </summary>
    private void BeginSplitSequentialLaunch()
    {
        RemoveDestroyedPieces();

        if (Pieces.Count == 0)
            return;

        // 発射方向は連続発射開始時に固定する
        Transform launchHand = activeInputSource != null
            ? activeInputSource.HandAttachPoint
            : HandAttachPoint;

        Vector3 direction = launchHand != null
            ? launchHand.forward
            : runtimeOwnerRoot != null
                ? runtimeOwnerRoot.forward
                : Vector3.forward;

        if (direction.sqrMagnitude < 0.0001f)
            direction = Vector3.forward;

        splitSequentialLaunchDirection = direction.normalized;

        // 発射対象をコピー
        if (splitSequentialLaunchQueue == null)
        {
            splitSequentialLaunchQueue =
                new List<AsteroidCubePiece>();
        }
        else
        {
            splitSequentialLaunchQueue.Clear();
        }

        foreach (AsteroidCubePiece piece in Pieces)
        {
            if (piece != null)
                splitSequentialLaunchQueue.Add(piece);
        }

        // Fisher-Yates Shuffle
        // 毎回、独立したランダム順序にする
        for (int i = splitSequentialLaunchQueue.Count - 1; i > 0; i--)
        {
            int randomIndex = Random.Range(0, i + 1);

            AsteroidCubePiece temporary =
                splitSequentialLaunchQueue[i];

            splitSequentialLaunchQueue[i] =
                splitSequentialLaunchQueue[randomIndex];

            splitSequentialLaunchQueue[randomIndex] =
                temporary;
        }

        splitSequentialLaunchTimer = 0f;

        splitSequentialLaunchActive =
            splitSequentialLaunchQueue.Count > 0;

        if (!splitSequentialLaunchActive)
            return;

        Debug.Log(
            $"Asteroid Sequential Launch Started : " +
            $"{splitSequentialLaunchQueue.Count} Pieces [{Side}]"
        );

        // 最初の1発は長押し成立と同時に発射
        LaunchNextSplitPiece();
    }

    /// <summary>
    /// 次の発射タイミングを管理する。
    /// </summary>
    private void TickSplitSequentialLaunch(float deltaTime)
    {
        if (!splitSequentialLaunchActive)
            return;

        if (splitSequentialLaunchQueue == null ||
            splitSequentialLaunchQueue.Count == 0)
        {
            FinishSplitSequentialLaunch();
            return;
        }

        splitSequentialLaunchTimer += deltaTime;

        float interval =
            Mathf.Max(0.01f, splitSequentialLaunchInterval);

        if (splitSequentialLaunchTimer < interval)
            return;

        // フレーム落ちで一度に複数発射しないよう、
        // 1フレームにつき最大1発にする。
        splitSequentialLaunchTimer = 0f;

        LaunchNextSplitPiece();
    }

    /// <summary>
    /// ランダムキューから次のキューブを発射する。
    /// </summary>
    private void LaunchNextSplitPiece()
    {
        if (!splitSequentialLaunchActive ||
            splitSequentialLaunchQueue == null)
        {
            FinishSplitSequentialLaunch();
            return;
        }

        while (splitSequentialLaunchQueue.Count > 0)
        {
            AsteroidCubePiece piece =
                splitSequentialLaunchQueue[0];

            splitSequentialLaunchQueue.RemoveAt(0);

            if (piece == null)
                continue;

            // 既に管理対象から外れている場合はスキップ
            if (!Pieces.Contains(piece))
                continue;

            // 発射に成功した場合だけ管理対象から除外
            if (!piece.RequestLaunch(
                    splitSequentialLaunchDirection))
            {
                continue;
            }

            Pieces.Remove(piece);

            Debug.Log(
                $"Asteroid Sequential Launch : " +
                $"{piece.name} [{Side}]"
            );

            // 1個発射したら次の間隔まで待つ
            break;
        }

        if (splitSequentialLaunchQueue.Count == 0)
            FinishSplitSequentialLaunch();
    }

    /// <summary>
    /// 連続発射終了後の管理状態を整理する。
    /// </summary>
    private void FinishSplitSequentialLaunch()
    {
        splitSequentialLaunchActive = false;
        splitSequentialLaunchTimer = 0f;

        if (Pieces.Count == 0)
        {
            ReleasePieceOwnership();
            return;
        }

        // 発射に失敗して残ったキューブがある場合
        // 次の操作対象を正常に設定する。
        if (previewPiece == null ||
            !Pieces.Contains(previewPiece))
        {
            previewPiece = Pieces[0];
        }
    }

    // ==================================================
    // Grip Press
    // ==================================================

    private void HandleGripPressed()
    {
        if ((!IsSelected && activeInputSource == null) ||
            gripPressing ||
            triggerHeld ||
            splitSequentialLaunchActive)
        {
            return;
        }

        RemoveDestroyedPieces();

        if (Pieces.Count == 0)
            return;

        gripPressing = true;

        // 今回のGrip操作を初期化
        scatterTriggered = false;
        gripScatterRequested =
            isSplit &&
            latestGripValue >= scatterGripThreshold;

        gripStaggerScatterActive = false;
        gripHoldTime = 0f;
        gripStaggerTimer = 0f;
        gripScatterIndex = 0;

        if (gripScatterQueue == null)
            gripScatterQueue = new List<AsteroidCubePiece>();
        else
            gripScatterQueue.Clear();

        foreach (AsteroidCubePiece piece in Pieces)
        {
            if (piece == null)
                continue;

            if (isSplit && piece.IsFollowing)
            {
                // 分割済みキューブは現在位置で一時停止。
                // 長押しと判定されたときに追従を再開する。
                piece.PauseFollowingAtCurrentPosition();
            }
            else
            {
                // 未分割キューブ、または追従していないキューブは
                // 従来どおりその場で浮遊させる。
                piece.DetachAndHold();
            }
        }

        Debug.Log(
            $"Asteroid Grip Pressed : {Side}"
        );
    }

    // ==================================================
    // Grip Release
    // ==================================================

    private void HandleGripReleased()
    {
        if (!gripPressing)
            return;

        bool forceRelease =
            IsForceReleasingInput ||
            (activeInputSource != null &&
             activeInputSource.IsForceReleasingInput);

        // OnTickより先にGrip解放が届いた場合にも、
        // 長押し判定を取りこぼさないようにする。
        if (!forceRelease &&
            gripScatterRequested &&
            !scatterTriggered &&
            isSplit &&
            gripHoldTime >= Mathf.Max(0.05f, gripLongPressSeconds))
        {
            BeginGripStaggerScatter();
        }

        gripPressing = false;

        // ----------------------------------------------
        // 強制入力解除
        // ----------------------------------------------

        if (forceRelease)
        {
            if (gripStaggerScatterActive)
            {
                HoldRemainingGripScatterPieces();
            }
            else if (!scatterTriggered)
            {
                HoldPieces();
            }

            ResetGripScatterState();
            return;
        }

        // ----------------------------------------------
        // 通常のGrip解放
        // ----------------------------------------------

        if (gripStaggerScatterActive)
        {
            // 長押し途中で離した場合。
            // 既に散開したキューブはそのまま動かし、
            // 残りだけを現在位置に置いておく。
            HoldRemainingGripScatterPieces();
        }
        else if (!scatterTriggered)
        {
            if (gripScatterRequested && isSplit)
            {
                // 短押しの場合は全キューブを一斉に散開
                scatterTriggered = true;
                ScatterPieces();
            }
            else
            {
                // 散開条件を満たさなかった場合はその場で浮遊
                HoldPieces();
            }
        }

        ResetGripScatterState();
    }

    // ==================================================
    // Hold
    // ==================================================

    private void HoldPieces()
    {
        Debug.Log(
            $"Asteroid : Float {Pieces.Count} Cubes [{Side}]"
        );

        foreach (AsteroidCubePiece piece in Pieces)
        {
            if (piece == null)
                continue;

            // その場に浮遊させる
            piece.DropAtCurrentPosition();
        }

        // 重要：
        // 所有権・管理リストは解除しない。
        // その後のTrigger発射を可能にする。
    }

    // ==================================================
    // Scatter
    // ==================================================

    private void ScatterPieces()
    {
        Debug.Log(
            $"Asteroid : Scatter {Pieces.Count} Cubes [{Side}]"
        );

        foreach (AsteroidCubePiece piece in Pieces)
        {
            if (piece == null)
                continue;

            piece.Scatter(
                scatterRadius,
                scatterDuration
            );
        }

        // 重要：
        // 散開後もPiecesに保持する。
        // その後のTrigger発射を可能にする。
    }

    /// <summary>
    /// 長押しによる段階散開を開始する。
    /// </summary>
    private void BeginGripStaggerScatter()
    {
        if (!gripPressing ||
            !gripScatterRequested ||
            scatterTriggered ||
            !isSplit)
        {
            return;
        }

        RemoveDestroyedPieces();

        if (gripScatterQueue == null)
            gripScatterQueue = new List<AsteroidCubePiece>();
        else
            gripScatterQueue.Clear();

        foreach (AsteroidCubePiece piece in Pieces)
        {
            if (piece != null)
                gripScatterQueue.Add(piece);
        }

        if (gripScatterQueue.Count == 0)
        {
            gripScatterRequested = false;
            return;
        }

        scatterTriggered = true;
        gripStaggerScatterActive = true;

        gripScatterIndex = 0;
        gripStaggerTimer = 0f;

        // 最初の1個は即座に切り離すため、
        // 残りの間隔数はキューブ数 - 1。
        gripStaggerInterval =
            gripScatterQueue.Count > 1
                ? Mathf.Max(0.1f, gripStaggerTotalDuration) /
                  (gripScatterQueue.Count - 1)
                : 0f;

        // 段階散開の開始時に、残りのキューブは手への追従を再開する。
        foreach (AsteroidCubePiece piece in gripScatterQueue)
        {
            if (piece != null)
                piece.ResumeFollowing();
        }

        Debug.Log(
            $"Asteroid Grip Stagger Scatter Started : {Side}"
        );

        // 最初の1個はすぐに散開させる
        ScatterNextGripPiece();
    }

    /// <summary>
    /// 次のキューブを1個だけ散開させる。
    /// </summary>
    private void ScatterNextGripPiece()
    {
        if (gripScatterQueue == null)
        {
            gripStaggerScatterActive = false;
            return;
        }

        while (gripScatterIndex < gripScatterQueue.Count)
        {
            AsteroidCubePiece piece =
                gripScatterQueue[gripScatterIndex];

            gripScatterIndex++;

            if (piece == null)
                continue;

            piece.Scatter(
                scatterRadius,
                scatterDuration
            );

            break;
        }

        if (gripScatterIndex >= gripScatterQueue.Count)
        {
            gripStaggerScatterActive = false;
            gripStaggerTimer = 0f;
        }
    }

    /// <summary>
    /// 段階散開を中断したとき、まだ散開していないキューブを
    /// 現在位置で浮遊させる。
    /// </summary>
    private void HoldRemainingGripScatterPieces()
    {
        if (gripScatterQueue == null)
        {
            gripStaggerScatterActive = false;
            return;
        }

        for (int i = gripScatterIndex;
             i < gripScatterQueue.Count;
             i++)
        {
            AsteroidCubePiece piece = gripScatterQueue[i];

            if (piece == null)
                continue;

            piece.DropAtCurrentPosition();
        }

        gripStaggerScatterActive = false;
        gripStaggerTimer = 0f;
    }

    /// <summary>
    /// Grip散開状態を初期化する。
    /// </summary>
    private void ResetGripScatterState()
    {
        gripScatterRequested = false;
        gripStaggerScatterActive = false;

        gripHoldTime = 0f;
        gripStaggerTimer = 0f;
        gripScatterIndex = 0;
        gripStaggerInterval = 0f;

        if (gripScatterQueue != null)
        {
            gripScatterQueue.Clear();
            gripScatterQueue = null;
        }

        scatterTriggered = false;
    }

    // ==================================================
    // Release Ownership
    // ==================================================

    private void ReleasePieceOwnership()
    {
        if (compositePartner != null)
            compositePartner.ReleaseCompositeDelegate(this);

        if (compositeCoordinator != null)
            compositeCoordinator.RemoveCandidate(this);

        compositePartner = null;
        compositeDelegate = null;
        compositeProfileOverride = null;
        compositeReady = false;


        splitSequentialLaunchActive = false;
        splitSequentialLaunchTimer = 0f;

        if (splitSequentialLaunchQueue != null)
            splitSequentialLaunchQueue.Clear();

        Pieces.Clear();

        previewPiece = null;

        isSplit = false;

        runtimeOwnerInitialized = false;
        runtimeOwnerId = 0;
        runtimeOwnerRoot = null;
    }

    // ==================================================
    // Tick
    // ==================================================

    protected override void OnTick(float deltaTime)
    {
        if (!IsSelected &&
            activeInputSource == null &&
            !splitSequentialLaunchActive)
        {
            return;
        }

        deltaTime = Mathf.Max(0f, deltaTime);

        // ----------------------------------------------
        // Grip長押し・段階散開
        // ----------------------------------------------

        if (gripPressing)
        {
            gripHoldTime += deltaTime;

            if (gripScatterRequested &&
                !scatterTriggered &&
                gripHoldTime >= Mathf.Max(0.05f, gripLongPressSeconds))
            {
                BeginGripStaggerScatter();
            }
            else if (gripStaggerScatterActive)
            {
                gripStaggerTimer += deltaTime;

                while (gripStaggerScatterActive &&
                       gripStaggerInterval > 0f &&
                       gripStaggerTimer >= gripStaggerInterval)
                {
                    gripStaggerTimer -= gripStaggerInterval;

                    ScatterNextGripPiece();
                }
            }
        }

        // ----------------------------------------------
        // Trigger長押し
        // ----------------------------------------------

        if (triggerHeld)
        {
            triggerHoldTime += deltaTime;

            bool splitLaunchInput =
                launchExistingOnRelease && isSplit;

            if (splitLaunchInput)
            {
                // 分割済みの場合は連続発射
                if (!splitSequentialLaunchTriggered &&
                    triggerHoldTime >=
                    Mathf.Max(0.05f, splitSequentialLaunchHoldSeconds))
                {
                    splitSequentialLaunchTriggered = true;

                    BeginSplitSequentialLaunch();
                }
            }
            else if (!splitSequentialLaunchTriggered)
            {
                // 未分割の場合は従来どおり分割メニュー
                if (!menuOpenAttempted &&
                    triggerHoldTime >= menuHoldSeconds)
                {
                    menuOpenAttempted = true;

                    OpenMenu();
                }
            }

            // メニューの方向選択は従来どおり
            if (activeMenu != null)
            {
                Transform selectionHand = activeInputSource != null
                    ? activeInputSource.HandAttachPoint
                    : HandAttachPoint;

                if (selectionHand != null)
                    activeMenu.UpdateSelection(selectionHand.position);
            }
        }

        // ----------------------------------------------
        // 分割済みキューブの連続発射
        //
        // Triggerを離した後もここで処理を継続する。
        // ----------------------------------------------

        if (splitSequentialLaunchActive)
        {
            TickSplitSequentialLaunch(deltaTime);
        }
    }

    internal bool IsCompositeCandidate(AsteroidCubePiece piece)
    {
        return IsRegistered &&
               !isSplit &&
               !compositeReady &&
               Pieces.Count == 1 &&
               previewPiece == piece &&
               piece != null &&
               !piece.LaunchFlag;
    }

    internal bool CompleteCompositeAssembly(
        Asteroid partner,
        AsteroidCubePiece ownPiece,
        AsteroidCubePiece partnerPiece,
        CompositeProjectileProfile compositeProfile)
    {
        if (partner == null || ownPiece == null || partnerPiece == null || compositeProfile == null ||
            !IsCompositeCandidate(ownPiece) || !partner.IsCompositeCandidate(partnerPiece))
        {
            return false;
        }

        if (!ownPiece.SetProjectileProfile(compositeProfile))
            return false;


        Bounds ownBounds = ownPiece.WorldBounds;
        Bounds partnerBounds = partnerPiece.WorldBounds;
        Vector3 separation = partnerBounds.center - ownBounds.center;
        Vector3 combinedCenter = (ownBounds.center + partnerBounds.center) * 0.5f;

        ownPiece.DetachAndHold();
        partnerPiece.DetachAndHold();

        Quaternion combinedRotation = ownPiece.transform.rotation;
        if (separation.sqrMagnitude > 0.0001f)
        {
            combinedRotation = Quaternion.FromToRotation(
                combinedRotation * Vector3.right,
                separation.normalized) * combinedRotation;
        }

        ownPiece.transform.SetPositionAndRotation(combinedCenter, combinedRotation);
        Vector3 combinedScale = ownPiece.transform.localScale;
        combinedScale.x *= 2f;
        ownPiece.transform.localScale = combinedScale;


        // 2つの見た目を横長の1個のキューブにまとめるため、2個目の物理オブジェクトは破棄します。
        DestroySpawned(partnerPiece.gameObject);

        if (HandAttachPoint != null)
            ownPiece.BeginFollowing(HandAttachPoint, followSmoothTime, followRotationSpeed);

        Pieces.Clear();
        Pieces.Add(ownPiece);
        previewPiece = ownPiece;
        isSplit = false;

        compositeProfileOverride = compositeProfile;
        compositeReady = true;
        compositePartner = partner;

        partner.Pieces.Clear();
        partner.previewPiece = null;
        partner.isSplit = false;
        partner.compositeDelegate = this;
        partner.compositePartner = this;
        partner.compositeProfileOverride = compositeProfile;

        Debug.Log($"Composite cube ready: {compositeProfile.name}", this);
        return true;
    }

    private void ReleaseCompositeDelegate(Asteroid master)
    {
        if (compositeDelegate != master)
            return;

        compositeDelegate = null;
        compositePartner = null;
        compositeProfileOverride = null;
    }


    // ==================================================
    // Remove Destroyed Pieces
    // ==================================================

    private void RemoveDestroyedPieces()
    {
        Pieces.RemoveAll(
            piece => piece == null
        );

        if (Pieces.Count == 0)
        {
            previewPiece = null;
            isSplit = false;

            runtimeOwnerInitialized = false;
            runtimeOwnerId = 0;
            runtimeOwnerRoot = null;
        }
        else if (previewPiece == null)
        {
            previewPiece = Pieces[0];
        }
    }

    // ==================================================
    // Cleanup
    // ==================================================

    private void CleanupRuntimeObjects()
    {
        CloseMenu();

        foreach (AsteroidCubePiece piece in Pieces)
        {
            if (piece == null)
                continue;

            DestroySpawned(piece.gameObject);
        }

        ReleasePieceOwnership();
    }

    // ==================================================
    // Menu
    // ==================================================

    private void CloseMenu()
    {
        if (activeMenu == null)
            return;

        Destroy(activeMenu.gameObject);

        activeMenu = null;

        Debug.Log(
            $"Asteroid Menu Closed : {Side}"
        );
    }

    private void CancelTrigger()
    {
        CloseMenu();

        triggerHeld = false;

        triggerHoldTime = 0f;

        menuOpenAttempted = false;

        splitSequentialLaunchTriggered = false;

        Debug.Log(
            $"Asteroid Trigger Canceled : {Side}"
        );
    }

    // ==================================================
    // Reset
    // ==================================================

    private void ResetInputState()
    {
        triggerHeld = false;
        triggerHoldTime = 0f;
        menuOpenAttempted = false;

        gripPressing = false;
        latestGripValue = 0f;

        ResetGripScatterState();

        activeInputSource = null;
        createdPreviewThisPress = false;
        launchExistingOnRelease = false;

        splitSequentialLaunchTriggered = false;
        splitSequentialLaunchActive = false;
        splitSequentialLaunchTimer = 0f;
        splitSequentialLaunchDirection = Vector3.zero;

        if (splitSequentialLaunchQueue != null)
            splitSequentialLaunchQueue.Clear();

    }

    // ==================================================
    // Unregistered
    // ==================================================

    protected override void OnUnregistered()
    {
        if (compositeCoordinator != null)
            compositeCoordinator.RemoveCandidate(this);


        ResetInputState();

        CleanupRuntimeObjects();

        Debug.Log(
            $"Asteroid Unregistered : {Side}"
        );
    }
}