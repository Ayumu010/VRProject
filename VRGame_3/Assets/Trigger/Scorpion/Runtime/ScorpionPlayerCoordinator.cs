using UnityEngine;

/// <summary>
/// Main/Subそれぞれの通常刃を独立して登録するプレイヤー単位の管理コンポーネント。
/// 通常刃の左右同時生成を禁止しない。
/// 将来のマンティス連結延長で、左右両方の刃を取得するための共有レジストリとして使用する。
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

        // Unity Objectの破棄済み参照もnullとして扱う。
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
        if (entry != null && entry.Owner == owner)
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

    /// <summary>
    /// マンティスの左右連結延長を開始できるか確認するための状態。
    /// ここでは開始・延長そのものは行わない。
    /// </summary>
    public bool HasBothNormalBlades
    {
        get
        {
            bool hasMain = TryGetNormalBlade(TriggerSide.Main, out _, out _);
            bool hasSub = TryGetNormalBlade(TriggerSide.Sub, out _, out _);
            return hasMain && hasSub;
        }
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

    private void OnDestroy()
    {
        Clear(mainBlade);
        Clear(subBlade);
    }
}
