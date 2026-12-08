using Effekseer;
using UnityEngine;

/// <summary>
/// EffekseerのワンショットEffect終了後に、Emitter用GameObjectを破棄する。
/// EffectAssetの再生時間が長い場合でも、最大寿命でリークを防ぐ。
/// </summary>
[DisallowMultipleComponent]
public sealed class EffekseerOneShotLifetime : MonoBehaviour
{
    private EffekseerEmitter emitter;
    private float maximumLifetime = 8f;
    private float elapsed;
    private bool initialized;

    public void Initialize(
        EffekseerEmitter targetEmitter,
        float maximumLifetimeSeconds)
    {
        emitter = targetEmitter;
        maximumLifetime = Mathf.Max(0.25f, maximumLifetimeSeconds);
        elapsed = 0f;
        initialized = true;
    }

    private void Update()
    {
        if (!initialized)
            return;

        elapsed += Time.unscaledDeltaTime;

        // Play直後のEffekseerHandle初期化猶予を設ける。
        if (elapsed < 0.25f)
            return;

        if (emitter == null || !emitter.exists || elapsed >= maximumLifetime)
            Destroy(gameObject);
    }
}
