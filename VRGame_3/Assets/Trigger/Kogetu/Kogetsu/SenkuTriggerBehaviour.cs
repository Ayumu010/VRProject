using UnityEngine;

[CreateAssetMenu(
    fileName = "SenkuBehaviour",
    menuName = "Game/Triggers/Behaviours/Senku")]
public sealed class SenkuTriggerBehaviour : TriggerBehaviour
{
    private enum RuntimeState
    {
        Idle,
        Armed,
        Active,
        Cooldown
    }

    [Header("Senku Settings")]
    [SerializeField, Min(0.01f)]
    private float extensionLength = 5f;

    [SerializeField, Min(0.01f)]
    private float activationWindow = 0.7f;

    [SerializeField, Min(0.01f)]
    private float activeDuration = 0.4f;

    [SerializeField, Min(0f)]
    private float cooldown = 1.5f;

    [SerializeField, Min(0.01f)]
    private float damageMultiplier = 1.5f;

    [SerializeField, Min(0f)]
    private float minimumSwingSpeed = 1.5f;

    [System.NonSerialized]
    private RuntimeState runtimeState;

    [System.NonSerialized]
    private float stateTimeRemaining;

    [System.NonSerialized]
    private bool triggerHeld;

    public bool IsArmed => runtimeState == RuntimeState.Armed;
    public bool IsActive => runtimeState == RuntimeState.Active;
    public bool IsInCooldown => runtimeState == RuntimeState.Cooldown;

    public TriggerSide RegisteredSide => Side;
    public int RegisteredSlotIndex => SlotIndex;

    public float ExtensionLength => extensionLength;
    public float ActivationWindow => activationWindow;
    public float ActiveDuration => activeDuration;
    public float Cooldown => cooldown;
    public float DamageMultiplier => damageMultiplier;
    public float MinimumSwingSpeed => minimumSwingSpeed;

    // Senkuはオプショントリガーなので、非選択でも入力を受け取る。
    protected override bool ReceivesInputWhenNotSelected => true;

    /// <summary>
    /// 旋空の待機を開始する。
    /// 選択状態ではなく、スロットへの登録状態で判定する。
    /// </summary>
    public bool TryArm()
    {
        if (!IsRegistered ||
            runtimeState != RuntimeState.Idle ||
            Manager == null)
        {
            return false;
        }

        // 登録されているスロットとRuntimeInstanceが一致するか確認。
        if (Manager.GetRuntimeTrigger(
                Side,
                RegisteredSlotIndex) != this)
        {
            return false;
        }

        KogetsuWeaponManager weaponManager =
            ResolveWeaponManager();

        if (weaponManager == null)
            return false;

        if (!weaponManager.TryArmSenku(Side, this))
            return false;

        runtimeState = RuntimeState.Armed;
        stateTimeRemaining = activationWindow;

        return true;
    }

    /// <summary>
    /// 既存APIとの互換性用。
    /// </summary>
    public bool TryActivate()
    {
        return TryArm();
    }

    protected override void OnInput(
        TriggerControl control,
        bool pressed)
    {
        if (control != TriggerControl.Trigger)
            return;

        triggerHeld = pressed;

        if (pressed)
        {
            TryArm();
            return;
        }

        // 待機中のトリガー解除は旋空待機をキャンセルする。
        if (runtimeState == RuntimeState.Armed)
        {
            KogetsuWeaponManager weaponManager =
                ResolveWeaponManager();

            weaponManager?.CancelArmedSenku(this);

            runtimeState = RuntimeState.Idle;
            stateTimeRemaining = 0f;
        }
    }

    protected override void OnTick(float deltaTime)
    {
        // 非選択でも登録されていれば動作を継続する。
        if (Manager == null ||
            Manager.GetRuntimeTrigger(
                Side,
                RegisteredSlotIndex) != this)
        {
            CancelForLifecycle();
            return;
        }

        switch (runtimeState)
        {
            case RuntimeState.Armed:
                {
                    stateTimeRemaining -= deltaTime;

                    if (stateTimeRemaining <= 0f)
                    {
                        runtimeState = RuntimeState.Idle;
                        stateTimeRemaining = 0f;

                        KogetsuWeaponManager weaponManager =
                            ResolveWeaponManager();

                        weaponManager?.CancelArmedSenku(this);

                        // トリガーを保持していれば再度待機する。
                        if (triggerHeld)
                            TryArm();
                    }

                    break;
                }

            case RuntimeState.Active:
                {
                    stateTimeRemaining -= deltaTime;

                    if (stateTimeRemaining <= 0f)
                    {
                        runtimeState = RuntimeState.Cooldown;
                        stateTimeRemaining = cooldown;

                        KogetsuWeaponManager weaponManager =
                            ResolveWeaponManager();

                        weaponManager?.EndSenku(this);
                    }

                    break;
                }

            case RuntimeState.Cooldown:
                {
                    stateTimeRemaining -= deltaTime;

                    if (stateTimeRemaining <= 0f)
                    {
                        runtimeState = RuntimeState.Idle;
                        stateTimeRemaining = 0f;

                        // CT終了後、自動的に再待機。
                        if (triggerHeld)
                            TryArm();
                    }

                    break;
                }
        }
    }

    /// <summary>
    /// WeaponManagerからActive開始を通知された場合に呼ぶ。
    /// </summary>
    internal bool BeginActiveFromManager()
    {
        if (runtimeState != RuntimeState.Armed)
            return false;

        runtimeState = RuntimeState.Active;
        stateTimeRemaining = activeDuration;

        return true;
    }

    /// <summary>
    /// 登録解除時に旋空を終了する。
    /// 単なる非選択化では終了しない。
    /// </summary>
    protected override void OnUnregistered()
    {
        triggerHeld = false;
        CancelForLifecycle();
    }

    private void CancelForLifecycle()
    {
        if (runtimeState != RuntimeState.Armed &&
            runtimeState != RuntimeState.Active)
        {
            return;
        }

        bool wasActive =
            runtimeState == RuntimeState.Active;

        KogetsuWeaponManager weaponManager =
            ResolveWeaponManager();

        if (weaponManager != null)
        {
            weaponManager.CancelSenku(this, wasActive);
        }
        else
        {
            CancelFromWeaponManager(wasActive);
        }
    }

    private KogetsuWeaponManager ResolveWeaponManager()
    {
        if (PlayerRoot == null)
            return null;

        Animator animator =
            PlayerRoot.GetComponentInParent<Animator>();

        return animator != null
            ? animator.GetComponent<KogetsuWeaponManager>()
            : null;
    }

    /// <summary>
    /// WeaponManager側から強制キャンセルされた場合の状態同期。
    /// </summary>
    internal void CancelFromWeaponManager(bool enterCooldown)
    {
        bool wasActive = runtimeState == RuntimeState.Active;
        bool wasArmed = runtimeState == RuntimeState.Armed;

        if (!wasActive && !wasArmed)
            return;

        if (enterCooldown && wasActive)
        {
            runtimeState = RuntimeState.Cooldown;
            stateTimeRemaining = cooldown;
        }
        else
        {
            runtimeState = RuntimeState.Idle;
            stateTimeRemaining = 0f;
        }
    }

    private void OnValidate()
    {
        extensionLength = Mathf.Max(0.01f, extensionLength);
        activationWindow = Mathf.Max(0.01f, activationWindow);
        activeDuration = Mathf.Max(0.01f, activeDuration);
        cooldown = Mathf.Max(0f, cooldown);
        damageMultiplier = Mathf.Max(0.01f, damageMultiplier);
        minimumSwingSpeed = Mathf.Max(0f, minimumSwingSpeed);
    }
}