using System.Collections.Generic;
using Effekseer;
using UnityEngine;

/// <summary>
/// 損傷した部位からトリオンが漏出するEffekseer演出を管理する。
/// EffekseerEmitterを設定したGameObject prefabを部位ごとに生成する。
/// </summary>
[DisallowMultipleComponent]
public sealed class PlayerTrionLeakageEffect : MonoBehaviour
{
    [Header("Leak Effect Prefab")]
    [Tooltip("EffekseerEmitterを設定したGameObject prefab。PrefabのTransformでサイズや子Emitterの位置・回転を調整する。")]
    [SerializeField]
    private GameObject trionLeakEffectPrefab;

    [Header("Spawn Adjustment")]
    [Tooltip("命中点から表面法線方向へずらす距離。")]
    [SerializeField, Min(0f)]
    private float surfaceOffset = 0.01f;

    [Tooltip("命中面に向けた回転に追加する角度。")]
    [SerializeField]
    private Vector3 effectRotationOffset;

    private sealed class LeakInstance
    {
        public GameObject Root { get; }
        public EffekseerEmitter Emitter { get; }

        public LeakInstance(GameObject root, EffekseerEmitter emitter)
        {
            Root = root;
            Emitter = emitter;
        }
    }

    // 部位ごとに再生中の漏出演出を1つだけ保持する。
    private readonly Dictionary<PlayerBodyPart, LeakInstance> activeLeaks =
        new Dictionary<PlayerBodyPart, LeakInstance>(6);

    // StopRoot後、子エフェクトが寿命で消えるまでPrefabを保持する。
    private readonly List<LeakInstance> stoppingLeaks =
        new List<LeakInstance>();

    private IPlayerDamageSystem damageSystem;
    private bool warnedMissingPrefab;

    private void Awake()
    {
        MonoBehaviour[] components = GetComponentsInParent<MonoBehaviour>(true);

        for (int i = 0; i < components.Length; i++)
        {
            if (components[i] is IPlayerDamageSystem found)
            {
                damageSystem = found;
                damageSystem.HealthRestored += StopAllLeaks;
                break;
            }
        }
    }

    private void Update()
    {
        // StopRootで発生源を停止した後、残った子エフェクトが消えたPrefabを破棄する。
        for (int i = stoppingLeaks.Count - 1; i >= 0; i--)
        {
            LeakInstance leak = stoppingLeaks[i];

            if (leak.Root == null || leak.Emitter == null || !leak.Emitter.exists)
            {
                if (leak.Root != null)
                    Destroy(leak.Root);

                stoppingLeaks.RemoveAt(i);
            }
        }
    }

    /// <summary>
    /// 指定部位の漏出演出を開始する。
    /// 同じ部位ですでに再生中なら新しいPrefabは生成しない。
    /// </summary>
    public void ShowLeak(
        PlayerBodyPart bodyPart,
        Vector3 hitPoint,
        Vector3 outwardDirection)
    {
        if (trionLeakEffectPrefab == null)
        {
            if (!warnedMissingPrefab)
            {
                Debug.LogWarning(
                    "PlayerTrionLeakageEffect: Trion Leak Effect Prefab is not assigned.",
                    this);
                warnedMissingPrefab = true;
            }
            return;
        }

        if (activeLeaks.TryGetValue(bodyPart, out LeakInstance existing))
        {
            if (existing.Root != null &&
                existing.Emitter != null &&
                existing.Emitter.exists)
            {
                return;
            }

            if (existing.Root != null)
                Destroy(existing.Root);

            activeLeaks.Remove(bodyPart);
        }

        Vector3 direction = outwardDirection.sqrMagnitude > 0.000001f
            ? outwardDirection.normalized
            : transform.forward;

        Vector3 position = hitPoint + direction * surfaceOffset;
        Quaternion rotation =
            Quaternion.FromToRotation(Vector3.forward, direction) *
            Quaternion.Euler(effectRotationOffset);

        GameObject instance = Instantiate(
            trionLeakEffectPrefab,
            position,
            rotation);

        EffekseerEmitter emitter =
            instance.GetComponentInChildren<EffekseerEmitter>(true);

        if (emitter == null)
        {
            Debug.LogError(
                "PlayerTrionLeakageEffect: Prefab must contain an EffekseerEmitter component.",
                instance);
            Destroy(instance);
            return;
        }

        if (!emitter.gameObject.activeInHierarchy)
        {
            Debug.LogError(
                "PlayerTrionLeakageEffect: EffekseerEmitter must be on an active GameObject in the prefab.",
                emitter);
            Destroy(instance);
            return;
        }

        // 再生開始はこのクラスが管理する。Emitter側の自動再生・自動ループは使わない。
        emitter.playOnStart = false;
        emitter.isLooping = false;

        EffekseerHandle handle = emitter.Play();
        if (!handle.enabled)
        {
            Debug.LogWarning(
                "PlayerTrionLeakageEffect: EffekseerEmitter failed to start the effect.",
                emitter);
            Destroy(instance);
            return;
        }

        activeLeaks[bodyPart] = new LeakInstance(instance, emitter);
    }

    /// <summary>
    /// 指定部位の漏出発生を停止する。
    /// 既に放出された子エフェクトは寿命まで残してからPrefabを破棄する。
    /// </summary>
    public void StopLeak(PlayerBodyPart bodyPart)
    {
        if (!activeLeaks.TryGetValue(bodyPart, out LeakInstance leak))
            return;

        activeLeaks.Remove(bodyPart);
        BeginFadeOut(leak);
    }

    /// <summary>
    /// 全部位の漏出発生を停止する。完全回復時に使用する。
    /// </summary>
    public void StopAllLeaks()
    {
        if (activeLeaks.Count == 0)
            return;

        List<LeakInstance> leaks = new List<LeakInstance>(activeLeaks.Values);
        activeLeaks.Clear();

        for (int i = 0; i < leaks.Count; i++)
            BeginFadeOut(leaks[i]);
    }

    private void BeginFadeOut(LeakInstance leak)
    {
        if (leak == null || leak.Root == null)
            return;

        if (leak.Emitter == null || !leak.Emitter.exists)
        {
            Destroy(leak.Root);
            return;
        }

        // ルートからの新規発生だけを停止し、既存の子エフェクトは自然に消す。
        leak.Emitter.StopRoot();
        stoppingLeaks.Add(leak);
    }

    private void StopAllLeaksImmediately()
    {
        foreach (LeakInstance leak in activeLeaks.Values)
            DestroyLeakImmediately(leak);

        for (int i = 0; i < stoppingLeaks.Count; i++)
            DestroyLeakImmediately(stoppingLeaks[i]);

        activeLeaks.Clear();
        stoppingLeaks.Clear();
    }

    private static void DestroyLeakImmediately(LeakInstance leak)
    {
        if (leak == null)
            return;

        if (leak.Emitter != null && leak.Emitter.exists)
            leak.Emitter.Stop();

        if (leak.Root != null)
            Destroy(leak.Root);
    }

    private void OnDisable()
    {
        StopAllLeaksImmediately();
    }

    private void OnDestroy()
    {
        if (damageSystem != null)
            damageSystem.HealthRestored -= StopAllLeaks;

        StopAllLeaksImmediately();
    }

    private void OnValidate()
    {
        surfaceOffset = Mathf.Max(0f, surfaceOffset);
    }
}
