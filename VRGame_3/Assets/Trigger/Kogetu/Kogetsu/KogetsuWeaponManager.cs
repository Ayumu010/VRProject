
using UnityEngine;

/// <summary>
/// プレイヤー単位で、左右それぞれの弧月・鞘・Socketを管理する。
/// TriggerBehaviour の寿命とは独立しているため、スロット変更後も武器を保持できる。
/// </summary>
[DisallowMultipleComponent]
public sealed class KogetsuWeaponManager : MonoBehaviour
{
    private const string LeftAnchorName = "Kogetsu_LeftWaistAnchor";
    private const string RightAnchorName = "Kogetsu_RightWaistAnchor";

    /// <summary>
    /// 片手分の弧月セット。
    /// Mainは右手に登録した弧月、Subは左手に登録した弧月。
    /// </summary>
    private sealed class WeaponSet
    {
        public readonly TriggerSide SourceSide;

        public GameObject SwordPrefab;
        public GameObject ScabbardPrefab;

        public KogetsuWeapon Weapon;
        public GameObject Scabbard;
        public KogetsuScabbardSocket Socket;

        public WeaponSet(TriggerSide sourceSide)
        {
            SourceSide = sourceSide;
        }
    }

    private readonly WeaponSet mainSet =
        new WeaponSet(TriggerSide.Main);

    private readonly WeaponSet subSet =
        new WeaponSet(TriggerSide.Sub);

    private TriggerSlotManager slotManager;
    private Animator ownerAnimator;
    private Transform playerRoot;

    private Vector3 leftWaistLocalPosition;
    private Vector3 leftWaistLocalEulerAngles;
    private Vector3 rightWaistLocalPosition;
    private Vector3 rightWaistLocalEulerAngles;

    private Transform hips;
    private Transform leftWaistAnchor;
    private Transform rightWaistAnchor;

    // 現段階では旋空の待機・Active管理は従来どおり1組。
    // 左右別の旋空状態管理は次段階で実装する。
    private SenkuTriggerBehaviour armedSenkuBehaviour;
    private SenkuTriggerBehaviour activeSenkuBehaviour;

    private KogetsuWeapon armedSenkuWeapon;
    private KogetsuWeapon activeSenkuWeapon;

    /// <summary>
    /// 既存コードとの互換性用。
    /// 保持中の武器を優先し、両方保持中ならMainを返す。
    /// 新しい処理ではGetWeapon / GetHeldWeaponを使用すること。
    /// </summary>
    public KogetsuWeapon CurrentWeapon
    {
        get
        {
            return GetHeldWeapon(TriggerSide.Main)
                ?? GetHeldWeapon(TriggerSide.Sub)
                ?? mainSet.Weapon
                ?? subSet.Weapon;
        }
    }

    public Transform PlayerRoot => playerRoot;

    public TriggerSide CurrentSourceSide =>
        CurrentWeapon != null
            ? CurrentWeapon.SourceSide
            : TriggerSide.Main;

    public bool HasActiveSet =>
        mainSet.Weapon != null ||
        subSet.Weapon != null;

    // ==================================================
    // 初期設定
    // ==================================================

    public void Configure(
        TriggerSlotManager manager,
        Animator animator,
        Transform skeletonRoot,
        TriggerSide sourceSide,
        GameObject weaponPrefab,
        GameObject sheathPrefab,
        Vector3 leftPosition,
        Vector3 leftEuler,
        Vector3 rightPosition,
        Vector3 rightEuler)
    {
        if (manager == null ||
            animator == null ||
            skeletonRoot == null)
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

        WeaponSet set = GetWeaponSet(sourceSide);

        if (set == null)
        {
            Debug.LogError(
                $"KogetsuWeaponManager: Invalid source side ({sourceSide}).",
                this);
            return;
        }

        slotManager = manager;
        ownerAnimator = animator;
        playerRoot = skeletonRoot;

        // Prefabは左右別に保持する。
        set.SwordPrefab = weaponPrefab;
        set.ScabbardPrefab = sheathPrefab;

        leftWaistLocalPosition = leftPosition;
        leftWaistLocalEulerAngles = leftEuler;
        rightWaistLocalPosition = rightPosition;
        rightWaistLocalEulerAngles = rightEuler;

        ResolveHipsAndAnchors();
    }

    // ==================================================
    // 弧月・鞘生成
    // ==================================================

    /// <summary>
    /// 指定された側の弧月セットだけを生成する。
    /// 反対側の弧月セットには触れない。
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

        WeaponSet set = GetWeaponSet(sourceSide);

        if (set == null)
            return false;

        if (set.SwordPrefab == null ||
            set.ScabbardPrefab == null)
        {
            Debug.LogError(
                $"Kogetsu: Sword Prefab or Scabbard Prefab is not assigned ({sourceSide}).",
                this);
            return false;
        }

        if (!ResolveHipsAndAnchors())
            return false;

        // 同じ側の弧月を保持中なら再生成しない。
        // 反対側の弧月が保持中でも生成可能。
        if (set.Weapon != null && set.Weapon.IsHeld)
        {
            Debug.LogWarning(
                $"Kogetsu: Cannot respawn the {sourceSide} weapon while it is held.",
                this);
            return false;
        }

        // 古いセットを破棄するのは同じ側だけ。
        DestroyWeaponSet(set);

        Transform waistAnchor =
            sourceSide == TriggerSide.Main
                ? leftWaistAnchor
                : rightWaistAnchor;

        // --------------------------------------------------
        // 鞘生成
        // --------------------------------------------------

        GameObject scabbardInstance = Instantiate(
            set.ScabbardPrefab,
            waistAnchor.position,
            waistAnchor.rotation,
            waistAnchor);

        scabbardInstance.name =
            $"Kogetsu_{sourceSide}_Scabbard_Runtime";

        scabbardInstance.transform.localScale = Vector3.one;

        set.Scabbard = scabbardInstance;

        KogetsuScabbardSocket socket =
            scabbardInstance.GetComponentInChildren<KogetsuScabbardSocket>(true);

        if (socket == null || !socket.HasValidReferences)
        {
            Debug.LogError(
                $"Kogetsu: Scabbard Prefab needs a configured KogetsuScabbardSocket ({sourceSide}).",
                scabbardInstance);

            DestroyWeaponSet(set);
            return false;
        }

        set.Socket = socket;

        // --------------------------------------------------
        // 剣生成
        // --------------------------------------------------

        GameObject swordInstance =
            Instantiate(set.SwordPrefab);

        swordInstance.name =
            $"Kogetsu_{sourceSide}_Sword_Runtime";

        swordInstance.transform.localScale = Vector3.one;

        KogetsuWeapon weapon =
            swordInstance.GetComponent<KogetsuWeapon>();

        if (weapon == null ||
            !weapon.Initialize(this, sourceSide))
        {
            Debug.LogError(
                $"Kogetsu: Sword Prefab needs a valid KogetsuWeapon and XRGrabInteractable ({sourceSide}).",
                swordInstance);

            Destroy(swordInstance);
            DestroyWeaponSet(set);
            return false;
        }

        // Socket選択イベントより前にManagerへ登録する。
        set.Weapon = weapon;

        // 自分のプレイヤーとの衝突を無視する。
        weapon.IgnoreCollisionsWith(
            playerRoot,
            scabbardInstance.transform);



        // --------------------------------------------------
        // Socket初期化
        // --------------------------------------------------

        Transform socketAttach =
            socket.SocketAttachTransform;

        // 鞘への収納専用Attachを取得する。
        Transform scabbardAttach =
            weapon.ScabbardAttachTransform;

        socket.Initialize(weapon);

        if (socketAttach == null ||
            scabbardAttach == null)
        {
            Debug.LogError(
                "Kogetsu: ScabbardAttach or SocketAttach is missing.",
                swordInstance);

            DestroyWeaponSet(set);
            return false;
        }

        // --------------------------------------------------
        // 初期位置合わせ
        // --------------------------------------------------

        // ScabbardAttachをSocketAttachに一致させる。
        // GripAttachはこの計算には使用しない。
        Quaternion rootRotation =
            socketAttach.rotation *
            Quaternion.Inverse(scabbardAttach.localRotation);

        Vector3 scaledLocalAttach =
            Vector3.Scale(
                scabbardAttach.localPosition,
                swordInstance.transform.lossyScale);

        Vector3 rootPosition =
            socketAttach.position -
            rootRotation * scaledLocalAttach;

        swordInstance.transform.SetPositionAndRotation(
            rootPosition,
            rootRotation);

        weapon.ResetToDroppedAtSocket();

        Physics.SyncTransforms();

        // --------------------------------------------------
        // 初期納刀
        // --------------------------------------------------

        if (!socket.TrySelectSpawnedWeapon(weapon))
        {
            Debug.LogError(
                $"Kogetsu: Failed to sheathe spawned weapon ({sourceSide}).",
                swordInstance);

            DestroyWeaponSet(set);
            return false;
        }

        if (weapon.State != KogetsuWeaponState.Sheathed)
        {
            Debug.LogError(
                $"Kogetsu: Weapon did not enter Sheathed state ({sourceSide}).",
                swordInstance);

            DestroyWeaponSet(set);
            return false;
        }

        return true;
    }

    // ==================================================
    // 武器取得
    // ==================================================

    /// <summary>
    /// Kogetsuを登録した側の武器を取得する。
    /// Main = 右手側に登録した弧月
    /// Sub = 左手側に登録した弧月
    /// </summary>
    public KogetsuWeapon GetWeapon(TriggerSide sourceSide)
    {
        WeaponSet set = GetWeaponSet(sourceSide);
        return set != null ? set.Weapon : null;
    }

    /// <summary>
    /// 現在指定された手で保持している弧月を取得する。
    /// 左右の弧月を持ち替えた場合も、実際の保持手を基準に取得する。
    /// </summary>
    public KogetsuWeapon GetHeldWeapon(TriggerSide holderSide)
    {
        if (IsHeldBy(mainSet.Weapon, holderSide))
            return mainSet.Weapon;

        if (IsHeldBy(subSet.Weapon, holderSide))
            return subSet.Weapon;

        return null;
    }

    private static bool IsHeldBy(
        KogetsuWeapon weapon,
        TriggerSide holderSide)
    {
        return weapon != null &&
               weapon.IsHeld &&
               weapon.CurrentHolderSide.HasValue &&
               weapon.CurrentHolderSide.Value == holderSide;
    }

    private WeaponSet GetWeaponSet(TriggerSide side)
    {
        switch (side)
        {
            case TriggerSide.Main:
                return mainSet;

            case TriggerSide.Sub:
                return subSet;

            default:
                return null;
        }
    }

    private WeaponSet FindWeaponSet(KogetsuWeapon weapon)
    {
        if (weapon == null)
            return null;

        if (mainSet.Weapon == weapon)
            return mainSet;

        if (subSet.Weapon == weapon)
            return subSet;

        return null;
    }

    // ==================================================
    // 攻撃可能判定
    // ==================================================

    public bool CanDealDamage(KogetsuWeapon weapon)
    {
        WeaponSet set = FindWeaponSet(weapon);

        return set != null &&
               set.Weapon == weapon &&
               weapon.IsHeld &&
               weapon.CurrentHolderSide.HasValue &&
               weapon.SourceSide == set.SourceSide &&
               IsSourceKogetsuSelected(set.SourceSide);
    }

    public bool IsOwnPlayerTransform(Transform target)
    {
        return playerRoot != null &&
               target != null &&
               (target == playerRoot ||
                target.IsChildOf(playerRoot));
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

        KogetsuWeapon weapon =
            GetHeldWeapon(holderSide);

        if (!CanUseSenku(
                holderSide,
                senkuBehaviour,
                weapon))
        {
            return false;
        }

        armedSenkuBehaviour = senkuBehaviour;
        armedSenkuWeapon = weapon;

        return true;
    }

    // ==================================================
    // 旋空：剣速による発動
    // ==================================================

    public bool TryActivateArmedSenku(
        KogetsuWeapon attackingWeapon,
        float swingSpeed)
    {
        SenkuTriggerBehaviour senkuBehaviour =
            armedSenkuBehaviour;

        if (senkuBehaviour == null ||
            attackingWeapon == null ||
            armedSenkuWeapon != attackingWeapon)
        {
            return false;
        }

        float requiredSpeed =
            Mathf.Max(
                0.05f,
                senkuBehaviour.MinimumSwingSpeed);

        if (swingSpeed < requiredSpeed)
            return false;

        if (!CanUseSenku(
                senkuBehaviour.RegisteredSide,
                senkuBehaviour,
                attackingWeapon))
        {
            CancelSenku(senkuBehaviour, false);
            return false;
        }

        if (!senkuBehaviour.BeginActiveFromManager())
        {
            armedSenkuBehaviour = null;
            armedSenkuWeapon = null;

            senkuBehaviour.CancelFromWeaponManager(false);
            return false;
        }

        armedSenkuBehaviour = null;
        armedSenkuWeapon = null;

        activeSenkuBehaviour = senkuBehaviour;
        activeSenkuWeapon = attackingWeapon;

        activeSenkuWeapon.SetSenkuExtension(
            true,
            senkuBehaviour.ExtensionLength,
            senkuBehaviour.DamageMultiplier,
            senkuBehaviour.MinimumSwingSpeed);

        return true;
    }

    /// <summary>
    /// 既存コードとの互換性用。
    /// </summary>
    public bool TryActivateArmedSenku(float swingSpeed)
    {
        return TryActivateArmedSenku(
            armedSenkuWeapon,
            swingSpeed);
    }

    // ==================================================
    // 旋空：待機キャンセル
    // ==================================================

    public void CancelArmedSenku(
        SenkuTriggerBehaviour senkuBehaviour)
    {
        if (senkuBehaviour == null ||
            armedSenkuBehaviour != senkuBehaviour)
        {
            return;
        }

        armedSenkuBehaviour = null;
        armedSenkuWeapon = null;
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

        KogetsuWeapon weapon = activeSenkuWeapon;

        activeSenkuBehaviour = null;
        activeSenkuWeapon = null;

        if (weapon != null)
        {
            weapon.SetSenkuExtension(
                false,
                0f,
                1f,
                0f);
        }
    }

    // ==================================================
    // 旋空：使用条件判定
    // ==================================================

    private bool CanUseSenku(
        TriggerSide holderSide,
        SenkuTriggerBehaviour senkuBehaviour,
        KogetsuWeapon weapon)
    {
        if (senkuBehaviour == null ||
            weapon == null ||
            FindWeaponSet(weapon) == null)
        {
            return false;
        }

        if (!CanDealDamageSourceOnly(weapon))
            return false;

        if (!weapon.IsHeld ||
            !weapon.CurrentHolderSide.HasValue ||
            weapon.CurrentHolderSide.Value != holderSide ||
            GetHeldWeapon(holderSide) != weapon)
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
        {
            armedSenkuBehaviour = null;
            armedSenkuWeapon = null;
        }

        if (wasActive)
        {
            KogetsuWeapon weapon = activeSenkuWeapon;

            activeSenkuBehaviour = null;
            activeSenkuWeapon = null;

            if (weapon != null)
            {
                weapon.SetSenkuExtension(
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
        if (armedSenkuWeapon != null &&
            armedSenkuWeapon.SourceSide == sourceSide &&
            armedSenkuBehaviour != null)
        {
            CancelSenku(armedSenkuBehaviour, false);
        }

        if (activeSenkuWeapon != null &&
            activeSenkuWeapon.SourceSide == sourceSide &&
            activeSenkuBehaviour != null)
        {
            CancelSenku(activeSenkuBehaviour, true);
        }
    }

    // ==================================================
    // 保持手変更
    // ==================================================

    public void NotifyWeaponHolderChanged(
        KogetsuWeapon weapon,
        TriggerSide? newHolderSide)
    {
        if (weapon == null)
            return;

        if (armedSenkuWeapon == weapon &&
            armedSenkuBehaviour != null)
        {
            if (!newHolderSide.HasValue ||
                armedSenkuBehaviour.RegisteredSide != newHolderSide.Value)
            {
                CancelSenku(armedSenkuBehaviour, false);
            }
        }

        if (activeSenkuWeapon == weapon &&
            activeSenkuBehaviour != null)
        {
            if (!newHolderSide.HasValue ||
                activeSenkuBehaviour.RegisteredSide != newHolderSide.Value)
            {
                CancelSenku(activeSenkuBehaviour, true);
            }
        }
    }

    /// <summary>
    /// 旧APIとの互換性用。
    /// 新しいコードでは対象の武器を明示すること。
    /// </summary>
    [System.Obsolete("Pass the affected KogetsuWeapon explicitly.")]
    public void NotifyWeaponHolderChanged(
        TriggerSide? newHolderSide)
    {
        KogetsuWeapon weapon = CurrentWeapon;

        if (weapon != null)
            NotifyWeaponHolderChanged(weapon, newHolderSide);
    }

    // ==================================================
    // 武器破棄通知
    // ==================================================

    public void NotifyWeaponDestroyed(
        KogetsuWeapon destroyedWeapon)
    {
        WeaponSet set = FindWeaponSet(destroyedWeapon);

        if (set == null)
            return;

        if (armedSenkuWeapon == destroyedWeapon &&
            armedSenkuBehaviour != null)
        {
            CancelSenku(armedSenkuBehaviour, false);
        }

        if (activeSenkuWeapon == destroyedWeapon &&
            activeSenkuBehaviour != null)
        {
            CancelSenku(activeSenkuBehaviour, false);
        }

        if (set.Socket != null)
            set.Socket.SetSocketActive(false);

        if (set.Scabbard != null)
        {
            set.Scabbard.SetActive(false);
            Destroy(set.Scabbard);
        }

        set.Weapon = null;
        set.Scabbard = null;
        set.Socket = null;
    }

    // ==================================================
    // 内部：ダメージ元判定
    // ==================================================

    private bool CanDealDamageSourceOnly(
        KogetsuWeapon weapon)
    {
        WeaponSet set = FindWeaponSet(weapon);

        return set != null &&
               set.Weapon == weapon &&
               weapon.SourceSide == set.SourceSide &&
               IsSourceKogetsuSelected(set.SourceSide);
    }

    // ==================================================
    // 内部：弧月トリガー選択判定
    // ==================================================

    private bool IsSourceKogetsuSelected(
        TriggerSide side)
    {
        if (slotManager == null)
            return false;

        TriggerBehaviour selected =
            slotManager.GetSelectedTrigger(side);

        return selected is KogetsuTriggerBehaviour &&
               selected.IsSelected;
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

        hips =
            ownerAnimator.GetBoneTransform(HumanBodyBones.Hips);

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

        return leftWaistAnchor != null &&
               rightWaistAnchor != null;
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
            GameObject anchorObject =
                new GameObject(anchorName);

            anchor = anchorObject.transform;
            anchor.SetParent(parent, false);
        }

        Vector3 parentScale = parent.lossyScale;

        Vector3 inverseParentScale = new Vector3(
            InverseScale(parentScale.x),
            InverseScale(parentScale.y),
            InverseScale(parentScale.z));

        anchor.localPosition =
            Vector3.Scale(
                localPosition,
                inverseParentScale);

        anchor.localRotation =
            Quaternion.Euler(localEulerAngles);

        anchor.localScale =
            inverseParentScale;

        return anchor;
    }

    private static float InverseScale(float value)
    {
        return Mathf.Abs(value) < 0.0001f
            ? 1f
            : 1f / value;
    }

    // ==================================================
    // 弧月・鞘セット破棄
    // ==================================================

    private void DestroyWeaponSet(WeaponSet set)
    {
        if (set == null)
            return;

        KogetsuWeapon oldWeapon = set.Weapon;
        GameObject oldScabbard = set.Scabbard;
        KogetsuScabbardSocket oldSocket = set.Socket;

        if (oldWeapon != null)
        {
            if (armedSenkuWeapon == oldWeapon &&
                armedSenkuBehaviour != null)
            {
                CancelSenku(armedSenkuBehaviour, false);
            }

            if (activeSenkuWeapon == oldWeapon &&
                activeSenkuBehaviour != null)
            {
                CancelSenku(activeSenkuBehaviour, false);
            }
        }

        if (oldSocket != null)
            oldSocket.SetSocketActive(false);

        // Destroy前に参照をクリアする。
        // Weapon.OnDestroyからの通知で二重処理しないため。
        set.Weapon = null;
        set.Scabbard = null;
        set.Socket = null;

        if (oldWeapon != null)
        {
            oldWeapon.CancelSenkuImmediately();
            oldWeapon.transform.SetParent(null, true);
            oldWeapon.gameObject.SetActive(false);
            Destroy(oldWeapon.gameObject);
        }

        if (oldScabbard != null)
        {
            oldScabbard.SetActive(false);
            Destroy(oldScabbard);
        }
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
        KogetsuWeapon weapon =
            GetHeldWeapon(TriggerSide.Main)
            ?? GetHeldWeapon(TriggerSide.Sub);

        if (slotManager == null || weapon == null)
        {
            Debug.LogWarning(
                "Senku: Weapon or SlotManager is missing.",
                this);
            return;
        }

        if (!weapon.CurrentHolderSide.HasValue)
        {
            Debug.LogWarning(
                "Senku: Sword must be held first.",
                this);
            return;
        }

        TriggerSide holderSide =
            weapon.CurrentHolderSide.Value;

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
            $"Senku armed: Length={senku.ExtensionLength}m, " +
            $"Duration={senku.ActiveDuration}s, " +
            $"DamageMultiplier={senku.DamageMultiplier}x",
            this);
    }

    // ==================================================
    // 終了処理
    // ==================================================

    private void OnDestroy()
    {
        DestroyWeaponSet(mainSet);
        DestroyWeaponSet(subSet);
    }
}
