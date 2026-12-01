
using System.Collections;
using Effekseer;
using UnityEngine;

[DisallowMultipleComponent]
[RequireComponent(typeof(EffekseerEmitter))]
public sealed class GrasshopperEffectPlayback : MonoBehaviour
{
    public enum PlaybackState
    {
        Uninitialized,
        Preparing,
        Paused,
        Playing,
        Stopping,
        Completed,
        Stopped
    }

    [Header("Preparation")]
    [Tooltip("生成時に自動再生して一時停止状態を作る")]
    [SerializeField]
    private bool prepareOnStart = true;

    [Tooltip("生成後、一時停止するまでのフレーム数")]
    [SerializeField, Min(1)]
    private int pauseAfterFrames = 3;

    [Tooltip("再開後、再生が終了したらGameObjectを削除する")]
    [SerializeField]
    private bool destroyAfterResume = true;

    private EffekseerEmitter emitter;

    private Coroutine prepareCoroutine;
    private Coroutine finishCoroutine;

    private PlaybackState state =
        PlaybackState.Uninitialized;

    public PlaybackState State => state;

    public bool IsPaused =>
        state == PlaybackState.Paused;

    public bool IsPlaying =>
        emitter != null &&
        emitter.exists &&
        !emitter.paused;

    public bool IsEffectAlive =>
        emitter != null &&
        emitter.exists;

    private void Awake()
    {
        emitter = GetComponent<EffekseerEmitter>();

        if (emitter == null)
        {
            Debug.LogError(
                "GrasshopperEffectPlayback: EffekseerEmitter is missing.",
                this
            );

            enabled = false;
            return;
        }

        // 再生終了を検出できるようにループを禁止する。
        emitter.isLooping = false;

        state = PlaybackState.Uninitialized;
    }

    private void Start()
    {
        if (prepareOnStart)
        {
            PrepareAndPause();
        }
    }

    // =========================================================
    // Prepare
    // =========================================================

    /// <summary>
    /// エフェクトを最初から再生し、指定フレーム後に一時停止する。
    /// </summary>
    public bool PrepareAndPause()
    {
        if (emitter == null || !isActiveAndEnabled)
            return false;

        StopCoroutines();

        emitter.paused = false;

        // 以前の再生を完全に破棄する。
        emitter.Stop();

        // 新しい再生を開始する。
        emitter.Play();

        state = PlaybackState.Preparing;

        prepareCoroutine =
            StartCoroutine(PauseAfterFrames());

        return true;
    }

    private IEnumerator PauseAfterFrames()
    {
        int frames = Mathf.Max(1, pauseAfterFrames);

        for (int i = 0; i < frames; i++)
        {
            yield return null;
        }

        prepareCoroutine = null;

        if (emitter == null)
            yield break;

        if (!emitter.exists)
        {
            state = PlaybackState.Completed;
            yield break;
        }

        // 再生中のフレームを維持したまま一時停止。
        emitter.paused = true;

        state = PlaybackState.Paused;
    }

    // =========================================================
    // Pause / Resume
    // =========================================================

    /// <summary>
    /// 現在のフレームで一時停止する。
    /// </summary>
    public bool PauseEffect()
    {
        if (emitter == null || !emitter.exists)
            return false;

        emitter.paused = true;
        state = PlaybackState.Paused;

        return true;
    }

    /// <summary>
    /// 一時停止した位置から再生を再開する。
    /// </summary>
    public bool ResumeEffect()
    {
        if (emitter == null || !emitter.exists)
            return false;

        emitter.paused = false;
        state = PlaybackState.Playing;

        return true;
    }

    /// <summary>
    /// 一時停止状態から再生を再開し、
    /// エフェクト終了後にGameObjectを削除する。
    /// </summary>
    public bool ResumeAndDestroyWhenFinished()
    {
        if (!ResumeEffect())
            return false;

        if (destroyAfterResume)
        {
            StartFinishRoutine();
        }

        return true;
    }

    // =========================================================
    // Stop
    // =========================================================

    /// <summary>
    /// エフェクトを即座に完全停止する。
    /// 再開ではなく、再生し直す必要がある。
    /// </summary>
    public void StopEffect()
    {
        if (emitter == null)
            return;

        StopCoroutines();

        emitter.paused = false;
        emitter.Stop();

        state = PlaybackState.Stopped;
    }

    /// <summary>
    /// ルートエミッターだけ停止し、
    /// 生成済みの子エフェクトは寿命まで再生させる。
    /// </summary>
    public bool StopRootEffect()
    {
        if (emitter == null || !emitter.exists)
            return false;

        emitter.paused = false;
        emitter.StopRoot();

        state = PlaybackState.Stopping;

        return true;
    }

    /// <summary>
    /// StopRoot後、全エフェクトの終了を待ってGameObjectを削除する。
    /// </summary>
    public bool StopRootAndDestroyWhenFinished()
    {
        if (!StopRootEffect())
            return false;

        StartFinishRoutine();

        return true;
    }

    // =========================================================
    // Restart
    // =========================================================

    /// <summary>
    /// 現在の再生を破棄して最初から再生する。
    /// </summary>
    public bool PlayFromStart()
    {
        if (emitter == null || !isActiveAndEnabled)
            return false;

        StopCoroutines();

        emitter.paused = false;
        emitter.Stop();
        emitter.Play();

        state = PlaybackState.Playing;

        return true;
    }

    /// <summary>
    /// 最初から再生し、終了後にGameObjectを削除する。
    /// </summary>
    public bool PlayFromStartAndDestroy()
    {
        if (!PlayFromStart())
            return false;

        StartFinishRoutine();

        return true;
    }

    // =========================================================
    // Finish
    // =========================================================


    private void StartFinishRoutine()
    {
        if (finishCoroutine != null)
        {
            StopCoroutine(finishCoroutine);
        }

        finishCoroutine =
            StartCoroutine(WaitForFinishAndDestroy());
    }

    private IEnumerator WaitForFinishAndDestroy()
    {
        while (emitter != null && emitter.exists)
        {
            yield return null;
        }

        finishCoroutine = null;
        state = PlaybackState.Completed;

        Destroy(gameObject);
    }

    // =========================================================
    // Cleanup
    // =========================================================

    private void StopCoroutines()
    {
        if (prepareCoroutine != null)
        {
            StopCoroutine(prepareCoroutine);
            prepareCoroutine = null;
        }

        if (finishCoroutine != null)
        {
            StopCoroutine(finishCoroutine);
            finishCoroutine = null;
        }
    }

    private void OnDisable()
    {
        StopCoroutines();
    }

    private void OnValidate()
    {
        pauseAfterFrames = Mathf.Max(1, pauseAfterFrames);
    }
}
