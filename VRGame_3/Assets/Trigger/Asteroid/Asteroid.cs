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

    [Tooltip("�����ς݃L���[�u�ւ�Trigger���������莞��")]
    [SerializeField, Min(0.05f)]
    private float splitSequentialLaunchHoldSeconds = 0.35f;

    [Tooltip("�����ς݃L���[�u�����Ԃɔ��˂���Ԋu")]
    [SerializeField, Min(0.01f)]
    private float splitSequentialLaunchInterval = 0.12f;

    [Header("Grip")]

    [Tooltip("Grip�̉������ݗʂ����̒l�ȏ�ɂȂ�ƎU�J���삪�L���ɂȂ�")]
    [SerializeField, Range(0f, 1f)]
    private float scatterGripThreshold = 0.8f;

    [Tooltip("���̎��Ԉȏ�Grip��ێ�����ƁA�L���[�u�����ԂɎU�J������")]
    [SerializeField, Min(0.05f)]
    private float gripLongPressSeconds = 0.35f;

    [Tooltip("������������A�S�L���[�u��؂藣���I����܂ł̎���")]
    [SerializeField, Min(0.1f)]
    private float gripStaggerTotalDuration = 5f;

    [Header("Projectile")]
    [SerializeField]
    private ProjectileProfile projectileProfile;


    /// <summary>
    /// Asteroid�h��Trigger������Profile�������ւ��邽�߂̊g���_�B
    /// </summary>
    protected virtual ProjectileProfile ProjectileProfileForSpawn => projectileProfile;

    [Tooltip("Cube�̎U�J����")]
    [SerializeField, Min(0f)]
    private float scatterRadius = 0.5f;

    [Tooltip("Cube�̎U�J�ɂ����鎞��")]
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

    // �����ς݃L���[�u�̘A������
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

    // ���݂�Grip����ł��łɎU�J������
    [NonSerialized]
    private bool scatterTriggered;

    // ���݂�Grip�̃A�i���O���͒l
    [NonSerialized]
    private float latestGripValue;

    // �U�J�����𖞂�������
    [NonSerialized]
    private bool gripScatterRequested;

    // �������ɂ��i�K�U�J����
    [NonSerialized]
    private bool gripStaggerScatterActive;

    // Grip�������Ă���̎���
    [NonSerialized]
    private float gripHoldTime;

    // ���̃L���[�u���U�J����܂ł̎���
    [NonSerialized]
    private float gripStaggerTimer;

    // ����������v�Z�������ۂ̐؂藣���Ԋu
    [NonSerialized]
    private float gripStaggerInterval;

    // ���ɎU�J����L���[�u�̃C���f�b�N�X
    [NonSerialized]
    private int gripScatterIndex;

    // ����̒i�K�U�J�Ώ�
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


        // ���݂�Grip�l��ۑ�����
        if (control == TriggerValueControl.Grip)
            latestGripValue = Mathf.Clamp01(value);

        if (control != TriggerValueControl.Grip)
            return;

        // �����������͎U�J�����Ȃ�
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

        // �U�J�����𖞂�������L�^����B
        // ���ۂ̎U�J���@��Grip�̕ێ����ԂŌ��肷��B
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

        // ���݂�Unity���s���ɂ����郍�[�J��Owner ID�B
        // ����PlayerRoot���琶�������L���[�u�ɂ͓���ID��n���B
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
            // ������Spawn�Ǘ��𗘗p
            instance = SpawnOnHand(asteroidCubePrefab);
        }
        else
        {
            // �����p�̒ǉ��L���[�u
            instance = Instantiate(asteroidCubePrefab);
        }

        if (instance == null)
            return null;

        Transform instanceTransform =
            instance.transform;

        // �ȍ~�͐e�q�֌W���g�킸���[���h��ԂŊǗ�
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

        // ���ˎҏ���BulletController�֓n��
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
    /// PlayerRoot����v���C���[�̃g���I���Ǘ��V�X�e�����擾����B
    /// </summary>
    private IPlayerDamageSystem FindPlayerDamageSystem()
    {
        if (runtimeOwnerRoot == null)
            return null;

        // PlayerRoot���g�Ɛe�K�w������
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

        // ������Ȃ��ꍇ�͎q�K�w������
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
    /// �V�����L���[�u�𐶐�����Ƃ������g���I���������B
    /// </summary>
    private bool TryConsumeTrionForCubeGeneration()
    {
        ProjectileProfile profile =
            RuntimeProjectileProfileForSpawn;

        // Profile���ݒ�̏ꍇ�͏]���d�l�ɍ��킹�ď���Ȃ�
        float cost = profile != null
            ? profile.TrionCost
            : 0f;

        if (float.IsNaN(cost) ||
            float.IsInfinity(cost) ||
            cost < 0f)
        {
            Debug.LogError(
                "Asteroid: TrionCost���s���ł��B",
                this
            );

            return false;
        }

        IPlayerDamageSystem damageSystem =
            FindPlayerDamageSystem();

        // �R�X�g���ݒ肳��Ă���̂ɊǗ��V�X�e�����Ȃ��ꍇ��
        // �����Ő����ł��Ă��܂�Ȃ��悤�ɒ��~����
        if (damageSystem == null)
        {
            if (cost <= 0f)
                return true;

            Debug.LogError(
                "Asteroid: IPlayerDamageSystem��������܂���B",
                this
            );

            return false;
        }

        if (!damageSystem.TryConsumeTrion(cost))
        {
            Debug.LogWarning(
                $"Asteroid: �g���I���s���ŃL���[�u�𐶐��ł��܂���B" +
                $" �K�v��:{cost:F2} / �c��:{damageSystem.CurrentTrion:F2}",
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
    /// �L���[�u��Bounds���g���A��̉��ɐ�������B
    /// </summary>
    private void PositionCubeBelowHand(Transform cube)
    {
        if (cube == null || HandAttachPoint == null)
            return;

        if (!TryCalculateRootLocalBounds(
                cube,
                out Bounds localBounds))
        {
            // Bounds���擾�ł��Ȃ��ꍇ��Fallback
            cube.position =
                HandAttachPoint.position +
                Vector3.down * 0.15f +
                HandAttachPoint.forward * spawnForwardOffset;

            return;
        }

        // �L���[�u�̃��[�J��Bounds�����[���h��Ԃ֕ϊ�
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

        // ���[���hY�����ɑ΂��铊�e���a
        float halfHeight =
            Mathf.Abs(Vector3.Dot(axisX, Vector3.up)) +
            Mathf.Abs(Vector3.Dot(axisY, Vector3.up)) +
            Mathf.Abs(Vector3.Dot(axisZ, Vector3.up));

        // �L���[�u��Bounds���S����̉��֔z�u
        Vector3 desiredBoundsCenter =
            HandAttachPoint.position +
            Vector3.down * (halfHeight + spawnClearance) +
            HandAttachPoint.forward * spawnForwardOffset;

        // Pivot�����S�łȂ����f���ɂ��Ή�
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

        // �L���[�u�̐���������ɍs�����ԂɂȂ��Ă�������B
        // �s�����Ă���ΐ��������L���[�u��j������B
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
        // �A�����˒��̍ē��͂�h��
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

        // ����̉����ɑ΂��钷���������������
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
        // �������͉���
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
        // �������j���[�̊m��
        // ----------------------------------------------

        if (activeMenu != null)
        {
            int division = activeMenu.SelectedDivisionPerAxis;

            if (division > 1)
                SplitPreviewCube(division);

            CloseMenu();
        }
        // ----------------------------------------------
        // �ʏ픭��
        // ----------------------------------------------
        else if (launchExistingOnRelease &&
                 !splitSequentialLaunchTriggered)
        {
            // �Z�����Ȃ�A�ێ����Ă���L���[�u��S�Ĕ��˂���B
            //
            // ��������Ă���ꍇ���A����������O�ɗ�����
            // �S�e��Ĕ��˂ɂȂ�B
            LaunchExistingPieces();
        }

        // ----------------------------------------------
        // �������o�^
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
        // ���͏�Ԃ����Z�b�g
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

        // �J������̍��E����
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

        // ���j���[�̊�{����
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

        // ��̌��݈ʒu
        Vector3 handPosition =
            menuHand.position;

        // ���j���[�̕\���ʒu
        Vector3 menuOffset =
            menuRight * menuLocalPosition.x +
            Vector3.up * menuLocalPosition.y +
            menuForward * menuLocalPosition.z;

        Vector3 menuPosition =
            handPosition + menuOffset;

        // �e��ݒ肹�����[���h��Ԃɐ���
        activeMenu = Instantiate(splitMenuPrefab);

        activeMenu.transform.SetPositionAndRotation(
            menuPosition,
            menuRotation
        );

        // �\�������ƑI���������v������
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
        // ����������s��������擾����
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
        // �����O�̏���ۑ�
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

        // �����O�̃L���[�u��Bounds���S�i���[���h���W�j
        Vector3 originalBoundsCenterWorld =
            originalMatrix.MultiplyPoint3x4(
                localBounds.center
            );

        // HMD��̐�������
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

        // HMD��̉E����
        Vector3 splitRight =
            Vector3.Cross(
                Vector3.up,
                splitForward
            ).normalized;

        // ������̓��[���h�̐^��
        Vector3 splitUp = Vector3.up;

        // ����Bounds�̊e���̃��[���h�T�C�Y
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

        // 1��悠����̃��[���h�T�C�Y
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
        // N x N x N�Ŕz�u
        // ----------------------------------------------

        for (int x = 0; x < divisionCount; x++)
        {
            for (int y = 0; y < divisionCount; y++)
            {
                for (int z = 0; z < divisionCount; z++)
                {
                    AsteroidCubePiece piece;

                    // �ŏ���1�͌��̃L���[�u�𗘗p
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

                    // ���[���h��ԂŊǗ�
                    pieceTransform.SetParent(null, true);

                    pieceTransform.rotation =
                        originalWorldRotation;

                    // ----------------------------------
                    // �������ɉ����ďk��
                    // ----------------------------------

                    pieceTransform.localScale =
                        originalScale *
                        ((1f - gapRatio) / divisionCount);

                    // ----------------------------------
                    // �����A�j���[�V�����̊J�n�ʒu
                    // ----------------------------------

                    pieceTransform.position =
                        originalWorldPosition;

                    // ���݈ʒu�����ւ̒Ǐ]���J�n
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
                    // �i�q��̍ŏI�ʒu���v�Z
                    // ----------------------------------

                    // �����ʒu��HMD��̃��[���h���W�Ōv�Z
                    Vector3 cellOffset = new Vector3(
                        ((x + 0.5f) / divisionCount - 0.5f)
                            * worldSize.x,

                        ((y + 0.5f) / divisionCount - 0.5f)
                            * worldSize.y,

                        ((z + 0.5f) / divisionCount - 0.5f)
                            * worldSize.z
                    );

                    // �L���[�u�ԂɌ��Ԃ����
                    cellOffset *= 1f + gapRatio;

                    // �����_���Ȉʒu����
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

                    // HMD��̔z�u�����֕ϊ�
                    Vector3 desiredCenter =
                        originalBoundsCenterWorld +

                        splitRight * (cellOffset.x + randomOffset.x) +

                        splitUp * (cellOffset.y + randomOffset.y) +

                        splitForward * (cellOffset.z + randomOffset.z);


                    // Pivot�����S�ȊO�̏ꍇ�̕␳
                    Vector3 desiredRootPosition =
                        desiredCenter -
                        pieceTransform.TransformVector(
                            localBounds.center
                        );


                    // ��̈ʒu����ڕW�ʒu�܂ł̃��[���h���W����
                    Vector3 targetWorldOffset =
                        desiredRootPosition - splitHand.position;
                    // ----------------------------------
                    // �����A�j���[�V�����J�n
                    // ----------------------------------

                    float randomDelay =
                        Random.Range(
                            0f,
                            splitStaggerMax
                        );

                    // �����A�j���[�V�����J�n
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
        // �������ɉ������З͔{����ݒ�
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

        // ���ۂɐ��������L���[�u���Ŋ���
        float perPieceDamageMultiplier =
            1f / splitPieces.Count;

        foreach (AsteroidCubePiece piece in splitPieces)
        {
            if (piece == null ||
                !piece.SetRuntimeDamageMultiplier(
                    perPieceDamageMultiplier))
            {
                Debug.LogError(
                    "Asteroid: �����L���[�u�̈З͔{����ݒ�ł��܂���ł����B",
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
        // �Ǘ����X�g�X�V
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

        // Root��BoxCollider��D��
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

        // Renderer����Bounds�擾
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

        // Renderer���Ȃ��ꍇ��Collider����擾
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

            // �Ǐ]���E���V���E�U�J���̂��ׂĂ��甭�ˉ\
            if (piece.RequestLaunch(direction))
            {
                launchedPieces.Add(piece);
            }
        }

        // ���˗v���ɐ����������̂����Ǘ����珜�O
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
    /// �����ς݃L���[�u�������_���ȏ��ԂŘA�����˂���B
    /// </summary>
    private void BeginSplitSequentialLaunch()
    {
        RemoveDestroyedPieces();

        if (Pieces.Count == 0)
            return;

        // ���˕����͘A�����ˊJ�n���ɌŒ肷��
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

        // ���ˑΏۂ��R�s�[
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
        // ����A�Ɨ����������_�������ɂ���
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

        // �ŏ���1���͒����������Ɠ����ɔ���
        LaunchNextSplitPiece();
    }

    /// <summary>
    /// ���̔��˃^�C�~���O���Ǘ�����B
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

        // �t���[�������ň�x�ɕ������˂��Ȃ��悤�A
        // 1�t���[���ɂ��ő�1���ɂ���B
        splitSequentialLaunchTimer = 0f;

        LaunchNextSplitPiece();
    }

    /// <summary>
    /// �����_���L���[���玟�̃L���[�u�𔭎˂���B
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

            // ���ɊǗ��Ώۂ���O��Ă���ꍇ�̓X�L�b�v
            if (!Pieces.Contains(piece))
                continue;

            // ���˂ɐ��������ꍇ�����Ǘ��Ώۂ��珜�O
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

            // 1���˂����玟�̊Ԋu�܂ő҂�
            break;
        }

        if (splitSequentialLaunchQueue.Count == 0)
            FinishSplitSequentialLaunch();
    }

    /// <summary>
    /// �A�����ˏI����̊Ǘ���Ԃ𐮗�����B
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

        // ���˂Ɏ��s���Ďc�����L���[�u������ꍇ
        // ���̑���Ώۂ𐳏�ɐݒ肷��B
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

        // �����Grip�����������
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
                // �����ς݃L���[�u�͌��݈ʒu�ňꎞ��~�B
                // �������Ɣ��肳�ꂽ�Ƃ��ɒǏ]���ĊJ����B
                piece.PauseFollowingAtCurrentPosition();
            }
            else
            {
                // �������L���[�u�A�܂��͒Ǐ]���Ă��Ȃ��L���[�u��
                // �]���ǂ��肻�̏�ŕ��V������B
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

        // OnTick�����Grip������͂����ꍇ�ɂ��A
        // �������������肱�ڂ��Ȃ��悤�ɂ���B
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
        // �������͉���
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
        // �ʏ��Grip���
        // ----------------------------------------------

        if (gripStaggerScatterActive)
        {
            // �������r���ŗ������ꍇ�B
            // ���ɎU�J�����L���[�u�͂��̂܂ܓ������A
            // �c�肾�������݈ʒu�ɒu���Ă����B
            HoldRemainingGripScatterPieces();
        }
        else if (!scatterTriggered)
        {
            if (gripScatterRequested && isSplit)
            {
                // �Z�����̏ꍇ�͑S�L���[�u����ĂɎU�J
                scatterTriggered = true;
                ScatterPieces();
            }
            else
            {
                // �U�J�����𖞂����Ȃ������ꍇ�͂��̏�ŕ��V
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

            // ���̏�ɕ��V������
            piece.DropAtCurrentPosition();
        }

        // �d�v�F
        // ���L���E�Ǘ����X�g�͉������Ȃ��B
        // ���̌��Trigger���˂��\�ɂ���B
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

        // �d�v�F
        // �U�J���Pieces�ɕێ�����B
        // ���̌��Trigger���˂��\�ɂ���B
    }

    /// <summary>
    /// �������ɂ��i�K�U�J���J�n����B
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

        // �ŏ���1�͑����ɐ؂藣�����߁A
        // �c��̊Ԋu���̓L���[�u�� - 1�B
        gripStaggerInterval =
            gripScatterQueue.Count > 1
                ? Mathf.Max(0.1f, gripStaggerTotalDuration) /
                  (gripScatterQueue.Count - 1)
                : 0f;

        // �i�K�U�J�̊J�n���ɁA�c��̃L���[�u�͎�ւ̒Ǐ]���ĊJ����B
        foreach (AsteroidCubePiece piece in gripScatterQueue)
        {
            if (piece != null)
                piece.ResumeFollowing();
        }

        Debug.Log(
            $"Asteroid Grip Stagger Scatter Started : {Side}"
        );

        // �ŏ���1�͂����ɎU�J������
        ScatterNextGripPiece();
    }

    /// <summary>
    /// ���̃L���[�u��1�����U�J������B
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
    /// �i�K�U�J�𒆒f�����Ƃ��A�܂��U�J���Ă��Ȃ��L���[�u��
    /// ���݈ʒu�ŕ��V������B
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
    /// Grip�U�J��Ԃ�����������B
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
        // Grip�������E�i�K�U�J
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
        // Trigger������
        // ----------------------------------------------

        if (triggerHeld)
        {
            triggerHoldTime += deltaTime;

            bool splitLaunchInput =
                launchExistingOnRelease && isSplit;

            if (splitLaunchInput)
            {
                // �����ς݂̏ꍇ�͘A������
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
                // �������̏ꍇ�͏]���ǂ��蕪�����j���[
                if (!menuOpenAttempted &&
                    triggerHoldTime >= menuHoldSeconds)
                {
                    menuOpenAttempted = true;

                    OpenMenu();
                }
            }

            // ���j���[�̕����I���͏]���ǂ���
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
        // �����ς݃L���[�u�̘A������
        //
        // Trigger�𗣂�����������ŏ������p������B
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


        // 2�̌����ڂ�������1�̃L���[�u�ɂ܂Ƃ߂邽�߁A2�ڂ̕����I�u�W�F�N�g�͔j�����܂��B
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