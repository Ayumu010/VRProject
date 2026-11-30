
using UnityEngine;

/// <summary>
/// プレイヤー単位で弧月と鞘の1セットを管理する。
/// TriggerBehaviour の寿命とは独立しているため、スロット変更後も武器を保持できる。
/// </summary>
[DisallowMultipleComponent]
public sealed class KogetsuWeaponManager : MonoBehaviour
{
    private const string LeftAnchorName = "Kogetsu_LeftWaistAnchor";
    private const string RightAnchorName = "Kogetsu_RightWaistAnchor";

    private TriggerSlotManager slotManager;
    private Animator ownerAnimator;
    private Transform playerRoot;
    private GameObject swordPrefab;
    private GameObject scabbardPrefab;

    private Vector3 leftWaistLocalPosition;
    private Vector3 leftWaistLocalEulerAngles;
    private Vector3 rightWaistLocalPosition;
    private Vector3 rightWaistLocalEulerAngles;

    private Transform hips;
    private Transform leftWaistAnchor;
    private Transform rightWaistAnchor;

    private KogetsuWeapon currentWeapon;
    private GameObject currentScabbard;
    private KogetsuScabbardSocket currentSocket;
    private TriggerSide currentSourceSide;
    private bool hasActiveSet;
    private SenkuTriggerBehaviour armedSenkuBehaviour;
    private SenkuTriggerBehaviour activeSenkuBehaviour;

    public KogetsuWeapon CurrentWeapon => currentWeapon;
    public Transform PlayerRoot => playerRoot;
    public TriggerSide CurrentSourceSide => currentSourceSide;
    public bool HasActiveSet => hasActiveSet && currentWeapon != null;

    public void Configure(
        TriggerSlotManager manager,
        Animator animator,
        Transform skeletonRoot,
        GameObject weaponPrefab,
        GameObject sheathPrefab,
        Vector3 leftPosition,
        Vector3 leftEuler,
        Vector3 rightPosition,
        Vector3 rightEuler)
    {
        if (manager == null || animator == null || skeletonRoot == null)
        {
            Debug.LogError(
                "KogetsuWeaponManager: Required player references are missing.",
                this);
            return;
        }

        if (slotManager != null && slotManager != manager)
        {
            Debug.LogError(
                "KogetsuWeaponManager: Cannot be shared by different TriggerSlotManagers.",
                this);
            return;
        }

        slotManager = manager;
        ownerAnimator = animator;
        playerRoot = skeletonRoot;
        swordPrefab = weaponPrefab;
        scabbardPrefab = sheathPrefab;

        leftWaistLocalPosition = leftPosition;
        leftWaistLocalEulerAngles = leftEuler;
        rightWaistLocalPosition = rightPosition;
        rightWaistLocalEulerAngles = rightEuler;

        ResolveHipsAndAnchors();
    }

    /// <summary>
    /// KogetsuTriggerBehaviour.RequestSpawn から呼び出す。
    /// Main(右手)で登録された弧月は左腰、Sub(左手)で登録された弧月は右腰に生成する。
    /// </summary>
    public bool TrySpawn(TriggerSide sourceSide)
    {
        if (!IsSourceKogetsuSelected(sourceSide))
        {
            Debug.LogWarning(
                $"Kogetsu: Source trigger is not selected ({sourceSide}).",
                this);
            return false;
        }

        if (swordPrefab == null || scabbardPrefab == null)
        {
            Debug.LogError(
                "Kogetsu: Sword Prefab or Scabbard Prefab is not assigned on KogetsuBehaviour.",
                this);
            return false;
        }

        if (!ResolveHipsAndAnchors())
            return false;

        Transform waistAnchor = sourceSide == TriggerSide.Main
            ? leftWaistAnchor
            : rightWaistAnchor;

        // ==================================================
        // 追加：弧月保持中の再生成を禁止
        // ==================================================

        if (currentWeapon != null && currentWeapon.IsHeld)
        {
            Debug.LogWarning(
                "Kogetsu: Cannot spawn another sword while the current sword is held.",
                this);

            return false;
        }

        // ==================================================
        // 古い弧月セットの破棄
        // ==================================================

        // 古いセットを先に無効化する。Destroy自体はUnityのフレーム終端だが、
        // Collider/Interactorを含むGameObjectはその場で非アクティブにする。
        DestroyCurrentSet();

        // ==================================================
        // 鞘の生成
        // ==================================================

        GameObject scabbardInstance = Instantiate(
            scabbardPrefab,
            waistAnchor.position,
            waistAnchor.rotation,
            waistAnchor);

        scabbardInstance.name = "Kogetsu_Scabbard_Runtime";
        scabbardInstance.transform.localScale = Vector3.one;

        KogetsuScabbardSocket socket =
            scabbardInstance.GetComponentInChildren<KogetsuScabbardSocket>(true);

        if (socket == null || !socket.HasValidReferences)
        {
            Debug.LogError(
                "Kogetsu: Scabbard Prefab needs a configured KogetsuScabbardSocket.",
                scabbardInstance);

            Destroy(scabbardInstance);
            return false;
        }

        // ==================================================
        // 剣の生成
        // ==================================================

        GameObject swordInstance = Instantiate(swordPrefab);

        swordInstance.name = "Kogetsu_Sword_Runtime";
        swordInstance.transform.localScale = Vector3.one;

        KogetsuWeapon weapon =
            swordInstance.GetComponent<KogetsuWeapon>();

        if (weapon == null || !weapon.Initialize(this, sourceSide))
        {
            Debug.LogError(
                "Kogetsu: Sword Prefab needs a valid KogetsuWeapon and XRGrabInteractable.",
                swordInstance);

            Destroy(swordInstance);
            Destroy(scabbardInstance);
            return false;
        }

        currentWeapon = weapon;
        currentScabbard = scabbardInstance;
        currentSocket = socket;
        currentSourceSide = sourceSide;
        hasActiveSet = true;

        // 自分のプレイヤーとの衝突を無視する。
        weapon.IgnoreCollisionsWith(
            playerRoot,
            scabbardInstance.transform);

        // ==================================================
        // 鞘と剣のAttach位置取得
        // ==================================================

        Transform socketAttach = socket.SocketAttachTransform;
        Transform gripAttach = weapon.GripAttachTransform;

        // 剣がSocketZoneに入る前にSocketを有効化する
        socket.Initialize(weapon);

        if (socketAttach == null || gripAttach == null)
        {
            Debug.LogError(
                "Kogetsu: GripAttach or SocketAttach is missing.",
                swordInstance);

            DestroyCurrentSet();
            return false;
        }

        // ==================================================
        // 初期位置合わせ
        // ==================================================

        // GripAttach のワールド位置・回転を SocketAttach に一致させる。
        // FBXのモデル原点が異なっていても、アタッチ用Transformを基準に抜き差しできる。
        Quaternion rootRotation =
            socketAttach.rotation * Quaternion.Inverse(gripAttach.localRotation);

        Vector3 scaledLocalAttach =
            Vector3.Scale(
                gripAttach.localPosition,
                swordInstance.transform.lossyScale);

        Vector3 rootPosition =
            socketAttach.position - rootRotation * scaledLocalAttach;

        swordInstance.transform.SetPositionAndRotation(
            rootPosition,
            rootRotation);

        // 剣の初期位置をSocket位置に合わせ、物理状態を初期化する。
        weapon.ResetToDroppedAtSocket();

        // TransformとPhysicsの位置情報を同期する。
        Physics.SyncTransforms();

        // ==================================================
        // 初期納刀
        // ==================================================

        // 生成した剣をSocketに明示的に選択させる。
        if (!socket.TrySelectSpawnedWeapon(weapon))
        {
            Debug.LogError(
                "Kogetsu: Failed to sheathe spawned sword.",
                swordInstance);

            DestroyCurrentSet();
            return false;
        }

        // Socket選択イベントによってSheathedになったことを確認する。
        if (weapon.State != KogetsuWeaponState.Sheathed)
        {
            Debug.LogError(
                "Kogetsu: Weapon was selected but did not enter Sheathed state.",
                swordInstance);

            DestroyCurrentSet();
            return false;
        }

        return true;
    }

    // ==================================================
    // 攻撃可能判定
    // ==================================================

    public bool CanDealDamage(KogetsuWeapon weapon)
    {
        return weapon != null &&
               weapon == currentWeapon &&
               hasActiveSet &&
               weapon.IsHeld &&
               weapon.CurrentHolderSide.HasValue &&
               weapon.SourceSide == currentSourceSide &&
               IsSourceKogetsuSelected(currentSourceSide);
    }

    public bool IsOwnPlayerTransform(Transform target)
    {
        return playerRoot != null && target != null &&
               (target == playerRoot || target.IsChildOf(playerRoot));
    }

    // ==================================================
    // 旋空：待機開始
    // ==================================================

    public bool TryArmSenku(
        TriggerSide holderSide,
        SenkuTriggerBehaviour senkuBehaviour)
    {
        if (armedSenkuBehaviour != null ||
            activeSenkuBehaviour != null)
        {
            return false;
        }

        if (!CanUseSenku(holderSide, senkuBehaviour))
            return false;

        armedSenkuBehaviour = senkuBehaviour;

        return true;
    }

    // ==================================================
    // 旋空：剣速による発動
    // ==================================================

    /// <summary>
    /// BladeDamage から剣速を通知された場合に呼び出す。
    /// 速度条件を満たしていれば Active に移行する。
    /// </summary>
    public bool TryActivateArmedSenku(float swingSpeed)
    {
        SenkuTriggerBehaviour senkuBehaviour =
            armedSenkuBehaviour;

        if (senkuBehaviour == null || currentWeapon == null)
            return false;

        float requiredSpeed =
            Mathf.Max(0.05f, senkuBehaviour.MinimumSwingSpeed);

        if (swingSpeed < requiredSpeed)
            return false;

        if (!CanUseSenku(
                senkuBehaviour.RegisteredSide,
                senkuBehaviour))
        {
            CancelSenku(senkuBehaviour, false);
            return false;
        }

        if (!senkuBehaviour.BeginActiveFromManager())
        {
            armedSenkuBehaviour = null;
            senkuBehaviour.CancelFromWeaponManager(false);
            return false;
        }

        armedSenkuBehaviour = null;
        activeSenkuBehaviour = senkuBehaviour;

        currentWeapon.SetSenkuExtension(
            true,
            senkuBehaviour.ExtensionLength,
            senkuBehaviour.DamageMultiplier,
            senkuBehaviour.MinimumSwingSpeed);

        return true;
    }

    // ==================================================
    // 旋空：待機キャンセル
    // ==================================================

    public void CancelArmedSenku(
        SenkuTriggerBehaviour senkuBehaviour)
    {
        if (senkuBehaviour != null &&
            armedSenkuBehaviour == senkuBehaviour)
        {
            armedSenkuBehaviour = null;
        }
    }

    // ==================================================
    // 旋空：終了
    // ==================================================

    public void EndSenku(
        SenkuTriggerBehaviour senkuBehaviour)
    {
        if (senkuBehaviour == null ||
            senkuBehaviour != activeSenkuBehaviour)
        {
            return;
        }

        activeSenkuBehaviour = null;

        if (currentWeapon != null)
        {
            currentWeapon.SetSenkuExtension(
                false,
                0f,
                1f,
                0f);
        }
    }

    // ==================================================
    // 旋空：使用条件判定
    // ==================================================

    /// <summary>
    /// 旋空を使用できる条件をまとめて検証する。
    /// </summary>
    private bool CanUseSenku(
        TriggerSide holderSide,
        SenkuTriggerBehaviour senkuBehaviour)
    {
        if (senkuBehaviour == null ||
            currentWeapon == null ||
            !hasActiveSet)
        {
            return false;
        }

        if (!CanDealDamageSourceOnly())
            return false;

        if (!currentWeapon.IsHeld ||
            currentWeapon.CurrentHolderSide != holderSide)
        {
            return false;
        }

        if (senkuBehaviour.RegisteredSide != holderSide)
            return false;

        if (slotManager == null ||
            slotManager.GetSelectedTrigger(holderSide) != senkuBehaviour)
        {
            return false;
        }

        return senkuBehaviour.IsSelected;
    }

    // ==================================================
    // 旋空：強制終了
    // ==================================================

    /// <summary>
    /// Armed / Active を強制終了する。
    /// </summary>
    public void CancelSenku(
        SenkuTriggerBehaviour senkuBehaviour,
        bool enterCooldown)
    {
        if (senkuBehaviour == null)
            return;

        bool wasArmed =
            armedSenkuBehaviour == senkuBehaviour;

        bool wasActive =
            activeSenkuBehaviour == senkuBehaviour;

        if (wasArmed)
            armedSenkuBehaviour = null;

        if (wasActive)
        {
            activeSenkuBehaviour = null;

            if (currentWeapon != null)
            {
                currentWeapon.SetSenkuExtension(
                    false,
                    0f,
                    1f,
                    0f);
            }
        }

        senkuBehaviour.CancelFromWeaponManager(
            enterCooldown && wasActive);
    }

    // ==================================================
    // 弧月トリガー選択解除
    // ==================================================

    public void NotifySourceKogetsuDeselected(
        TriggerSide sourceSide)
    {
        if (sourceSide != currentSourceSide)
            return;

        if (armedSenkuBehaviour != null)
            CancelSenku(armedSenkuBehaviour, false);

        if (activeSenkuBehaviour != null)
            CancelSenku(activeSenkuBehaviour, true);
    }

    // ==================================================
    // 保持手変更
    // ==================================================

    public void NotifyWeaponHolderChanged(
        TriggerSide? newHolderSide)
    {
        if (armedSenkuBehaviour != null)
        {
            if (!newHolderSide.HasValue ||
                armedSenkuBehaviour.RegisteredSide != newHolderSide.Value)
            {
                CancelSenku(armedSenkuBehaviour, false);
            }
        }

        if (activeSenkuBehaviour != null)
        {
            if (!newHolderSide.HasValue ||
                activeSenkuBehaviour.RegisteredSide != newHolderSide.Value)
            {
                CancelSenku(activeSenkuBehaviour, true);
            }
        }
    }

    // ==================================================
    // 武器破棄通知
    // ==================================================

    /// <summary>
    /// 管理対象の弧月が外部から破棄された場合の後始末。
    /// Armed / Active の両方を解除し、鞘とSocketも破棄する。
    /// </summary>
    public void NotifyWeaponDestroyed(KogetsuWeapon destroyedWeapon)
    {
        // 現在管理している武器以外の破棄通知は無視する。
        if (!ReferenceEquals(currentWeapon, destroyedWeapon))
            return;

        // Armed状態を解除する。
        if (armedSenkuBehaviour != null)
            CancelSenku(armedSenkuBehaviour, false);

        // Active状態を解除し、延長メッシュとTrailを停止する。
        if (activeSenkuBehaviour != null)
            CancelSenku(activeSenkuBehaviour, false);

        // Socketを無効化する。
        if (currentSocket != null)
            currentSocket.SetSocketActive(false);

        // 鞘も破棄して、古い武器セットを残さない。
        if (currentScabbard != null)
        {
            currentScabbard.SetActive(false);
            Destroy(currentScabbard);
        }

        // Managerの参照をすべてクリアする。
        currentWeapon = null;
        currentScabbard = null;
        currentSocket = null;
        hasActiveSet = false;
    }

    // ==================================================
    // 内部：ダメージ元判定
    // ==================================================

    private bool CanDealDamageSourceOnly()
    {
        return hasActiveSet && currentWeapon != null &&
               currentWeapon.SourceSide == currentSourceSide &&
               IsSourceKogetsuSelected(currentSourceSide);
    }

    // ==================================================
    // 内部：弧月トリガー選択判定
    // ==================================================

    private bool IsSourceKogetsuSelected(TriggerSide side)
    {
        if (slotManager == null)
            return false;

        TriggerBehaviour selected =
            slotManager.GetSelectedTrigger(side);

        return selected is KogetsuTriggerBehaviour && selected.IsSelected;
    }

    // ==================================================
    // 腰アンカー取得・生成
    // ==================================================

    private bool ResolveHipsAndAnchors()
    {
        if (ownerAnimator == null)
        {
            Debug.LogError(
                "KogetsuWeaponManager: Animator reference is missing.",
                this);
            return false;
        }

        hips = ownerAnimator.GetBoneTransform(HumanBodyBones.Hips);

        if (hips == null)
        {
            Debug.LogError(
                "KogetsuWeaponManager: Humanoid Hips bone is unavailable. Check the Animator Avatar is Humanoid.",
                this);
            return false;
        }

        leftWaistAnchor = GetOrCreateAnchor(
            hips,
            LeftAnchorName,
            leftWaistLocalPosition,
            leftWaistLocalEulerAngles);

        rightWaistAnchor = GetOrCreateAnchor(
            hips,
            RightAnchorName,
            rightWaistLocalPosition,
            rightWaistLocalEulerAngles);

        return leftWaistAnchor != null && rightWaistAnchor != null;
    }

    private static Transform GetOrCreateAnchor(
        Transform parent,
        string anchorName,
        Vector3 localPosition,
        Vector3 localEulerAngles)
    {
        Transform anchor = parent.Find(anchorName);

        if (anchor == null)
        {
            GameObject anchorObject = new GameObject(anchorName);
            anchor = anchorObject.transform;
            anchor.SetParent(parent, false);
        }

        Vector3 parentScale = parent.lossyScale;

        Vector3 inverseParentScale = new Vector3(
            InverseScale(parentScale.x),
            InverseScale(parentScale.y),
            InverseScale(parentScale.z));

        // 位置オフセットと子のワールドスケールを両方補正し、
        // PlayerModel が 0.735 倍などでも腰オフセットをメートル単位で調整できるようにする。
        anchor.localPosition =
            Vector3.Scale(localPosition, inverseParentScale);

        anchor.localRotation =
            Quaternion.Euler(localEulerAngles);

        anchor.localScale =
            inverseParentScale;

        return anchor;
    }

    private static float InverseScale(float value)
    {
        return Mathf.Abs(value) < 0.0001f ? 1f : 1f / value;
    }

    // ==================================================
    // 弧月・鞘セット破棄
    // ==================================================

    private void DestroyCurrentSet()
    {
        if (currentSocket != null)
            currentSocket.SetSocketActive(false);

        if (armedSenkuBehaviour != null)
            CancelSenku(armedSenkuBehaviour, false);

        if (activeSenkuBehaviour != null)
            CancelSenku(activeSenkuBehaviour, false);

        if (currentWeapon != null)
        {
            currentWeapon.CancelSenkuImmediately();
            currentWeapon.transform.SetParent(null, true);
            currentWeapon.gameObject.SetActive(false);
            Destroy(currentWeapon.gameObject);
        }

        if (currentScabbard != null)
        {
            currentScabbard.SetActive(false);
            Destroy(currentScabbard);
        }

        currentWeapon = null;
        currentScabbard = null;
        currentSocket = null;
        hasActiveSet = false;
    }

    // ==================================================
    // デバッグ：弧月生成
    // ==================================================

    [ContextMenu("Debug/Spawn Kogetsu From Main (Right Hand) Slot")]
    private void DebugSpawnFromMain()
    {
        DebugSpawnForSide(TriggerSide.Main);
    }

    [ContextMenu("Debug/Spawn Kogetsu From Sub (Left Hand) Slot")]
    private void DebugSpawnFromSub()
    {
        DebugSpawnForSide(TriggerSide.Sub);
    }

    [ContextMenu("Debug/Spawn Kogetsu From Selected Source (Main First)")]
    private void DebugSpawnFromSelectedSource()
    {
        if (IsSourceKogetsuSelected(TriggerSide.Main))
        {
            DebugSpawnForSide(TriggerSide.Main);
            return;
        }

        DebugSpawnForSide(TriggerSide.Sub);
    }

    private void DebugSpawnForSide(TriggerSide side)
    {
        if (slotManager == null)
        {
            Debug.LogWarning(
                "Kogetsu: TriggerSlotManager is not configured.",
                this);
            return;
        }

        if (!IsSourceKogetsuSelected(side))
        {
            Debug.LogWarning(
                $"Kogetsu: {side} Kogetsu trigger is not selected.",
                this);
            return;
        }

        TrySpawn(side);
    }

    // ==================================================
    // デバッグ：旋空発動
    // ==================================================

    [ContextMenu("Debug/Activate Senku From Current Holder Hand")]
    private void DebugActivateSenku()
    {
        if (slotManager == null || currentWeapon == null)
        {
            Debug.LogWarning(
                "Senku: Weapon or SlotManager is missing.",
                this);
            return;
        }

        if (!currentWeapon.IsHeld ||
            !currentWeapon.CurrentHolderSide.HasValue)
        {
            Debug.LogWarning(
                "Senku: Sword must be held first.",
                this);
            return;
        }

        TriggerSide holderSide =
            currentWeapon.CurrentHolderSide.Value;

        TriggerBehaviour selectedTrigger =
            slotManager.GetSelectedTrigger(holderSide);

        if (!(selectedTrigger is SenkuTriggerBehaviour senku))
        {
            Debug.LogWarning(
                $"Senku: Senku must be selected on the holder side ({holderSide}).",
                this);
            return;
        }

        if (!senku.TryActivate())
        {
            Debug.LogWarning(
                "Senku: Activation rejected. Check source Kogetsu, holder side, and cooldown.",
                this);
            return;
        }

        Debug.Log(
            $"Senku activated: Length={senku.ExtensionLength}m, " +
            $"Duration={senku.ActiveDuration}s, " +
            $"DamageMultiplier={senku.DamageMultiplier}x",
            this);
    }

    // ==================================================
    // 終了処理
    // ==================================================

    private void OnDestroy()
    {
        DestroyCurrentSet();
    }
}
