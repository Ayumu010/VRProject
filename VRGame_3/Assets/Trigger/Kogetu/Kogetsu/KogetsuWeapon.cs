using UnityEngine;
using UnityEngine.XR.Interaction.Toolkit;
using UnityEngine.XR.Interaction.Toolkit.Interactors;

[DisallowMultipleComponent]
[RequireComponent(typeof(Rigidbody))]
[RequireComponent(typeof(KogetsuGrabInteractable))]
public sealed class KogetsuWeapon : MonoBehaviour
{
    [Header("XR Grab")]
    [SerializeField]
    private KogetsuGrabInteractable grabInteractable;

    [SerializeField]
    private Transform gripAttachTransform;

    [SerializeField]
    private KogetsuCollisionGrabTransformer collisionTransformer;

    [Header("Attack")]
    [SerializeField]
    private KogetsuBladeDamage bladeDamage;

    [SerializeField]
    private KogetsuBladeExtensionVisual extensionVisual;

    private KogetsuWeaponManager weaponManager;
    private TriggerSide sourceSide;
    private TriggerSide? currentHolderSide;
    private KogetsuWeaponState state = KogetsuWeaponState.NotSpawned;

    public KogetsuWeaponState State => state;
    public TriggerSide SourceSide => sourceSide;
    public TriggerSide? CurrentHolderSide => currentHolderSide;

    public bool IsHeld =>
        state == KogetsuWeaponState.HeldLeft ||
        state == KogetsuWeaponState.HeldRight;

    public bool CanSheathe =>
        state == KogetsuWeaponState.Dropped ||
        state == KogetsuWeaponState.Sheathed;

    /// <summary>
    /// 手で持つためのAttach位置。
    /// </summary>
    public Transform GripAttachTransform =>
        grabInteractable != null &&
        grabInteractable.attachTransform != null
            ? grabInteractable.attachTransform
            : gripAttachTransform;

    /// <summary>
    /// 鞘に収納するためのAttach位置。
    /// GripAttachとは独立している。
    /// </summary>
    public Transform ScabbardAttachTransform =>
        grabInteractable != null
            ? grabInteractable.ScabbardAttachTransform
            : null;

    public KogetsuGrabInteractable GrabInteractable =>
        grabInteractable;

    public Rigidbody Rigidbody { get; private set; }

    public KogetsuCollisionGrabTransformer CollisionTransformer =>
        collisionTransformer;

    private void Awake()
    {
        CacheComponents();
    }

    private void OnEnable()
    {
        if (grabInteractable != null)
        {
            grabInteractable.selectEntered.AddListener(OnSelectEntered);
            grabInteractable.selectExited.AddListener(OnSelectExited);
        }
    }

    private void OnDisable()
    {
        if (grabInteractable != null)
        {
            grabInteractable.selectEntered.RemoveListener(OnSelectEntered);
            grabInteractable.selectExited.RemoveListener(OnSelectExited);
        }
    }

    private bool warnedMissingInteractionManagerForRelease;

    /// <summary>
    /// 保持中に手の損傷が保持制限を超えた場合、
    /// XR Interaction Manager経由で弧月を強制解除する。
    /// </summary>
    private void Update()
    {
        if (!IsHeld ||
            !currentHolderSide.HasValue ||
            CanBeHeldBy(currentHolderSide.Value))
        {
            return;
        }

        ForceReleaseDueToHandDamage();
    }

    private void ForceReleaseDueToHandDamage()
    {
        if (grabInteractable == null)
            return;

        IXRSelectInteractor selectingInteractor =
            grabInteractable.firstInteractorSelecting;

        if (selectingInteractor == null)
            return;

        XRInteractionManager interactionManager =
            grabInteractable.interactionManager;

        if (interactionManager == null)
        {
            if (!warnedMissingInteractionManagerForRelease)
            {
                Debug.LogError(
                    "KogetsuWeapon: XRInteractionManager is missing. " +
                    "Cannot force release injured hand.",
                    this);

                warnedMissingInteractionManagerForRelease = true;
            }

            return;
        }

        // 通常のXR選択解除イベントを発生させる。
        interactionManager.SelectExit(
            selectingInteractor,
            grabInteractable);
    }

    public bool Initialize(
        KogetsuWeaponManager manager,
        TriggerSide registeredSide)
    {
        CacheComponents();

        if (manager == null ||
            grabInteractable == null ||
            gripAttachTransform == null ||
            ScabbardAttachTransform == null ||
            Rigidbody == null ||
            collisionTransformer == null)
        {
            Debug.LogError(
                "KogetsuWeapon: Manager, Rigidbody, KogetsuGrabInteractable, " +
                "GripAttach, ScabbardAttach, or KogetsuCollisionGrabTransformer is missing.",
                this);

            return false;
        }

        weaponManager = manager;
        sourceSide = registeredSide;
        currentHolderSide = null;

        // 弧月は同時に片手だけで保持する。
        grabInteractable.selectMode = UnityEngine.XR.Interaction.Toolkit.Interactables.InteractableSelectMode.Single;

        // 手で持つときはGripAttachを使う。
        grabInteractable.attachTransform = gripAttachTransform;

        grabInteractable.throwOnDetach = true;

        state = KogetsuWeaponState.Dropped;

        if (extensionVisual != null)
            extensionVisual.Initialize();

        if (bladeDamage != null)
        {
            bladeDamage.Initialize(this, weaponManager);

            // 旋空の防御判定を登録する。
            if (bladeDamage.BladeBase != null &&
                bladeDamage.BladeTip != null)
            {
                SenkuSlashDefense defense =
                    GetComponent<SenkuSlashDefense>();

                if (defense == null)
                {
                    defense =
                        gameObject.AddComponent<SenkuSlashDefense>();
                }

                defense.Initialize(
                    bladeDamage.BladeBase,
                    bladeDamage.BladeTip,
                    weaponManager.PlayerRoot,
                    this);
            }
        }

        return true;
    }

    public bool CanDealDamageNow()
    {
        return weaponManager != null &&
               currentHolderSide.HasValue &&
               weaponManager.CanDealDamage(this);
    }

    /// <summary>
    /// 指定された手でこの弧月を保持できるか。
    /// </summary>
    public bool CanBeHeldBy(TriggerSide side)
    {
        return weaponManager == null ||
               weaponManager.CanGripWeapon(side);
    }

    public void IgnoreCollisionsWith(
        Transform playerRoot,
        Transform excludedRoot = null)
    {
        if (collisionTransformer != null)
            collisionTransformer.SetIgnoredRoots(playerRoot, excludedRoot);

        if (playerRoot == null)
            return;

        Collider[] weaponColliders =
            GetComponentsInChildren<Collider>(true);

        Collider[] playerColliders =
            playerRoot.GetComponentsInChildren<Collider>(true);

        for (int weaponIndex = 0;
             weaponIndex < weaponColliders.Length;
             weaponIndex++)
        {
            Collider weaponCollider =
                weaponColliders[weaponIndex];

            if (weaponCollider == null)
                continue;

            for (int playerIndex = 0;
                 playerIndex < playerColliders.Length;
                 playerIndex++)
            {
                Collider playerCollider =
                    playerColliders[playerIndex];

                if (playerCollider == null ||
                    weaponCollider == playerCollider)
                    continue;

                // 鞘側のColliderは衝突無視の対象から除外する。
                if (excludedRoot != null &&
                    (playerCollider.transform == excludedRoot ||
                     playerCollider.transform.IsChildOf(excludedRoot)))
                {
                    continue;
                }

                Physics.IgnoreCollision(
                    weaponCollider,
                    playerCollider,
                    true);
            }
        }
    }

    public void ResetToDroppedAtSocket()
    {
        if (collisionTransformer != null)
            collisionTransformer.ResetCollisionState();

        currentHolderSide = null;
        state = KogetsuWeaponState.Dropped;

        if (Rigidbody != null)
        {
            // Transform配置後の初期PoseをPhysics側にも明示する。
            Rigidbody.position = transform.position;
            Rigidbody.rotation = transform.rotation;
            Rigidbody.linearVelocity = Vector3.zero;
            Rigidbody.angularVelocity = Vector3.zero;
        }
    }

    public void SetSenkuExtension(
        bool active,
        float extensionLength,
        float damageMultiplier,
        float minimumSwingSpeed)
    {
        if (bladeDamage != null)
        {
            bladeDamage.SetSenkuParameters(
                active,
                extensionLength,
                damageMultiplier,
                minimumSwingSpeed);
        }

        // 旋空では刀身を伸ばさない。
        // 既存の延長メッシュ・Collider・Trailは無効化する。
        if (extensionVisual != null)
        {
            extensionVisual.SetExtensionLength(0f);
            extensionVisual.SetTrailEmitting(false);
        }
    }

    /// <summary>
    /// 旋空Trailの発生を切り替える。
    /// </summary>
    public void SetSenkuTrailEmitting(bool emitting)
    {
        if (extensionVisual == null)
            return;

        extensionVisual.SetTrailEmitting(emitting);
    }

    public void CancelSenkuImmediately()
    {
        SetSenkuExtension(false, 0f, 1f, 0f);
    }

    private void CacheComponents()
    {
        if (grabInteractable == null)
            grabInteractable = GetComponent<KogetsuGrabInteractable>();

        if (Rigidbody == null)
            Rigidbody = GetComponent<Rigidbody>();

        if (bladeDamage == null)
            bladeDamage = GetComponent<KogetsuBladeDamage>();

        if (extensionVisual == null)
            extensionVisual =
                GetComponentInChildren<KogetsuBladeExtensionVisual>(true);

        if (collisionTransformer == null)
            collisionTransformer =
                GetComponent<KogetsuCollisionGrabTransformer>();
    }

    private void OnSelectEntered(SelectEnterEventArgs args)
    {
        if (args == null || args.interactorObject == null)
            return;

        if (args.interactorObject is XRSocketInteractor)
        {
            currentHolderSide = null;

            if (collisionTransformer != null)
                collisionTransformer.ResetCollisionState();

            state = KogetsuWeaponState.Sheathed;

            if (weaponManager != null)
                weaponManager.NotifyWeaponHolderChanged(this, null);
            CancelSenkuImmediately();
            return;
        }

        if (args.interactorObject is XRBaseInteractor baseInteractor)
        {
            switch (baseInteractor.handedness)
            {
                case InteractorHandedness.Left:
                    currentHolderSide = TriggerSide.Sub;
                    state = KogetsuWeaponState.HeldLeft;
                    break;

                case InteractorHandedness.Right:
                    currentHolderSide = TriggerSide.Main;
                    state = KogetsuWeaponState.HeldRight;
                    break;

                default:
                    currentHolderSide = null;
                    state = KogetsuWeaponState.Dropped;
                    break;
            }
        }
        else
        {
            currentHolderSide = null;
            state = KogetsuWeaponState.Dropped;
        }

        if (weaponManager != null)
            weaponManager.NotifyWeaponHolderChanged(
                this,
                currentHolderSide);
    }

    private void OnSelectExited(SelectExitEventArgs args)
    {
        if (args == null || args.interactorObject == null)
            return;

        if (args.interactorObject is XRSocketInteractor)
        {
            if (state == KogetsuWeaponState.Sheathed)
            {
                state = KogetsuWeaponState.Dropped;
                currentHolderSide = null;
            }

            if (collisionTransformer != null)
                collisionTransformer.ResetCollisionState();

            // Socket解除と手による再取得のイベント順序に依存しないよう、
            // 現在の保持手情報をそのままManagerへ通知する。
            if (weaponManager != null)
                weaponManager.NotifyWeaponHolderChanged(
                    this,
                    currentHolderSide);
            return;
        }

        TriggerSide? exitingSide = null;

        if (args.interactorObject is XRBaseInteractor baseInteractor)
        {
            if (baseInteractor.handedness == InteractorHandedness.Left)
                exitingSide = TriggerSide.Sub;
            else if (baseInteractor.handedness == InteractorHandedness.Right)
                exitingSide = TriggerSide.Main;
        }

        if (exitingSide.HasValue && currentHolderSide == exitingSide)
        {
            currentHolderSide = null;
            state = KogetsuWeaponState.Dropped;

            if (collisionTransformer != null)
                collisionTransformer.ResetCollisionState();

            if (weaponManager != null)
                weaponManager.NotifyWeaponHolderChanged(this, null);
        }
    }

    private void OnDestroy()
    {
        if (weaponManager != null)
            weaponManager.NotifyWeaponDestroyed(this);
    }
}