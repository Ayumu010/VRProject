using UnityEngine;

/// <summary>
/// Main/Subそれぞれの通常刃を独立して登録し、必要なときだけマンティスとして連結制御する。
/// 通常時の左右同時生成は許可し、マンティス中だけ個別操作・個別攻撃を一時停止する。
/// </summary>
[DisallowMultipleComponent]
[RequireComponent(typeof(TriggerSlotManager))]
public sealed class ScorpionPlayerCoordinator : MonoBehaviour
{
    private sealed class BladeEntry
    {
        public ScorpionTriggerBehaviour Owner;
        public GameObject Instance;
        public ScorpionBladeVisual Visual;
    }

    private readonly BladeEntry mainBlade = new BladeEntry();
    private readonly BladeEntry subBlade = new BladeEntry();

    private GameObject mantisRuntimeObject;
    private ScorpionMantisBladeVisual mantisVisual;
    private ScorpionMantisBladeAttack mantisAttack;

    public bool IsMantisActive { get; private set; }

    public static ScorpionPlayerCoordinator GetOrCreate(TriggerSlotManager manager)
    {
        if (manager == null)
            return null;

        ScorpionPlayerCoordinator coordinator =
            manager.GetComponent<ScorpionPlayerCoordinator>();

        if (coordinator == null)
            coordinator = manager.gameObject.AddComponent<ScorpionPlayerCoordinator>();

        return coordinator;
    }

    /// <summary>
    /// 指定した手の通常刃を登録する。
    /// MainとSubは独立しているため、反対側に刃が存在していても登録できる。
    /// 同じ手に別の所有者が残っている場合のみ二重登録を防ぐ。
    /// </summary>
    public bool TryRegisterNormalBlade(
        ScorpionTriggerBehaviour owner,
        TriggerSide side,
        GameObject instance,
        ScorpionBladeVisual visual)
    {
        if (owner == null || instance == null || visual == null)
            return false;

        BladeEntry entry = GetEntry(side);
        if (entry == null)
            return false;

        if (entry.Owner == null || entry.Instance == null || entry.Visual == null)
            Clear(entry);

        if (entry.Owner != null && entry.Owner != owner)
            return false;

        entry.Owner = owner;
        entry.Instance = instance;
        entry.Visual = visual;
        return true;
    }

    public void UnregisterNormalBlade(ScorpionTriggerBehaviour owner, TriggerSide side)
    {
        if (owner == null)
            return;

        BladeEntry entry = GetEntry(side);
        if (entry == null || entry.Owner != owner)
            return;

        // 片側の刃が消えるとマンティスを維持できない。
        if (IsMantisActive)
            StopMantis();

        Clear(entry);
    }

    /// <summary>指定した手の通常刃を取得する。反対側の刃の有無は影響しない。</summary>
    public bool TryGetNormalBlade(
        TriggerSide side,
        out GameObject instance,
        out ScorpionBladeVisual visual)
    {
        instance = null;
        visual = null;

        BladeEntry entry = GetEntry(side);
        if (entry == null)
            return false;

        if (entry.Owner == null || entry.Instance == null || entry.Visual == null)
        {
            Clear(entry);
            return false;
        }

        instance = entry.Instance;
        visual = entry.Visual;
        return true;
    }

    public bool HasBothNormalBlades
    {
        get
        {
            bool hasMain = TryGetNormalBlade(TriggerSide.Main, out _, out _);
            bool hasSub = TryGetNormalBlade(TriggerSide.Sub, out _, out _);
            return hasMain && hasSub;
        }
    }

    /// <summary>
    /// 両手の既存通常刃を一体のマンティスとして連結する。
    /// 中央の柔軟な刃はSplineメッシュで生成し、両端は各通常刃の先端へ接続する。
    /// </summary>
    public bool TryStartMantis(
        TriggerSide activationSide,
        Transform playerRoot,
        float tangentLength,
        float flexResponseTime,
        int curveResolution,
        float bladeWidth,
        float bladeThickness,
        float damage,
        float minimumSwingSpeed,
        float sweepRadius,
        float swingResetDelay,
        LayerMask damageLayers,
        bool logHits)
    {
        if (IsMantisActive)
            return false;

        if (!TryGetNormalBlade(TriggerSide.Main, out GameObject mainInstance, out ScorpionBladeVisual mainVisual) ||
            !TryGetNormalBlade(TriggerSide.Sub, out GameObject subInstance, out ScorpionBladeVisual subVisual))
        {
            Debug.LogWarning(
                "Scorpion Mantis: both Main/right and Sub/left normal blades must exist before activation.",
                this);
            return false;
        }

        ScorpionTriggerBehaviour mainOwner = mainBlade.Owner;
        ScorpionTriggerBehaviour subOwner = subBlade.Owner;
        if (mainOwner == null || subOwner == null ||
            !mainOwner.CanStartMantis || !subOwner.CanStartMantis)
        {
            Debug.LogWarning(
                "Scorpion Mantis: activation is blocked while either hand has a Branch Blade or a held Throw Scorpion.",
                this);
            return false;
        }

        if (playerRoot == null ||
            mainVisual.BladeBase == null || mainVisual.BladeTip == null ||
            subVisual.BladeBase == null || subVisual.BladeTip == null)
        {
            Debug.LogError(
                "Scorpion Mantis: PlayerRoot or blade base/tip anchors are missing.",
                this);
            return false;
        }

        // Mantisでは両手の通常刃を最大長にし、通常刃単体の攻撃判定を止める。
        mainOwner.SetMantisMode(true);
        subOwner.SetMantisMode(true);

        GameObject runtimeObject = null;
        try
        {
            runtimeObject = new GameObject("Scorpion_Mantis_Runtime");
            runtimeObject.transform.SetParent(transform, false);

            ScorpionMantisBladeVisual visual =
                runtimeObject.AddComponent<ScorpionMantisBladeVisual>();

            if (!visual.Initialize(
                    transform,
                    mainVisual,
                    subVisual,
                    tangentLength,
                    flexResponseTime,
                    curveResolution,
                    bladeWidth,
                    bladeThickness))
            {
                throw new System.InvalidOperationException(
                    "Scorpion Mantis: failed to create the flexible connecting blade mesh.");
            }

            ScorpionMantisBladeAttack attack =
                runtimeObject.AddComponent<ScorpionMantisBladeAttack>();

            if (!attack.Initialize(
                    visual,
                    playerRoot,
                    mainInstance.transform,
                    subInstance.transform,
                    activationSide,
                    damage,
                    minimumSwingSpeed,
                    sweepRadius,
                    swingResetDelay,
                    damageLayers,
                    logHits))
            {
                throw new System.InvalidOperationException(
                    "Scorpion Mantis: failed to initialize the curved blade attack detection.");
            }

            mantisRuntimeObject = runtimeObject;
            mantisVisual = visual;
            mantisAttack = attack;
            IsMantisActive = true;

            Debug.Log(
                $"Scorpion Mantis activated: tangentLength={Mathf.Max(0.05f, tangentLength):F2}m, " +
                $"curveResolution={Mathf.Clamp(curveResolution, 8, 96)}",
                this);
            return true;
        }
        catch (System.Exception exception)
        {
            if (runtimeObject != null)
            {
                runtimeObject.SetActive(false);
                Destroy(runtimeObject);
            }

            mainOwner.SetMantisMode(false);
            subOwner.SetMantisMode(false);
            Debug.LogException(exception, this);
            return false;
        }
    }

    /// <summary>
    /// 解除時は連結メッシュ・攻撃判定を破棄し、左右の通常刃を元の長さ・攻撃状態へ戻す。
    /// </summary>
    public void StopMantis()
    {
        bool wasActive = IsMantisActive;
        IsMantisActive = false;

        if (mantisRuntimeObject != null)
        {
            mantisRuntimeObject.SetActive(false);
            Destroy(mantisRuntimeObject);
        }

        mantisRuntimeObject = null;
        mantisVisual = null;
        mantisAttack = null;

        if (mainBlade.Owner != null)
            mainBlade.Owner.SetMantisMode(false);

        if (subBlade.Owner != null && subBlade.Owner != mainBlade.Owner)
            subBlade.Owner.SetMantisMode(false);

        if (wasActive)
            Debug.Log("Scorpion Mantis deactivated.", this);
    }

    private BladeEntry GetEntry(TriggerSide side)
    {
        switch (side)
        {
            case TriggerSide.Main: return mainBlade;
            case TriggerSide.Sub: return subBlade;
            default: return null;
        }
    }

    private static void Clear(BladeEntry entry)
    {
        if (entry == null)
            return;

        entry.Owner = null;
        entry.Instance = null;
        entry.Visual = null;
    }

    private void OnDisable()
    {
        StopMantis();
    }

    private void OnDestroy()
    {
        StopMantis();
        Clear(mainBlade);
        Clear(subBlade);
    }
}
