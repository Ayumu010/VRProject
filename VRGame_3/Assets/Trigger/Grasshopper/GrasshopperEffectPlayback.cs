
using System.Collections;
using UnityEngine;
using Effekseer;

[DisallowMultipleComponent]
[RequireComponent(typeof(EffekseerEmitter))]
public sealed class GrasshopperEffectPlayback : MonoBehaviour
{
    [Header("Pre-Playback Settings")]
    [SerializeField]
    private bool prepareOnStart = true;

    [SerializeField, Min(0)]
    private int pauseAfterFrames = 3;

    [Header("Playback Settings")]
    [SerializeField]
    private bool destroyAfterResume = true;

    private EffekseerEmitter emitter;

    private Coroutine prepareCoroutine;
    private Coroutine finishCoroutine;

    private bool playbackCommandReceived;

    private void Awake()
    {
        emitter = GetComponent<EffekseerEmitter>();

        if (emitter != null)
        {
            emitter.isLooping = false;
        }
    }

    private void Start()
    {
        if (!prepareOnStart ||
            playbackCommandReceived ||
            emitter == null)
        {
            return;
        }

        prepareCoroutine =
            StartCoroutine(PrepareAndPause());
    }

    // ==================================================
    // Prepare
    // ==================================================

    private IEnumerator PrepareAndPause()
    {
        emitter.paused = false;

        emitter.Stop();
        emitter.Play();

        for (int i = 0; i < pauseAfterFrames; i++)
        {
            yield return null;
        }

        if (emitter != null && emitter.exists)
        {
            emitter.paused = true;
        }

        prepareCoroutine = null;
    }

    // ==================================================
    // Pause / Resume
    // ==================================================

    public void PauseEffect()
    {
        if (emitter == null)
            return;

        emitter.paused = true;
    }

    public void ResumeEffect()
    {
        if (emitter == null)
            return;

        StopPrepareRoutine();

        playbackCommandReceived = true;

        emitter.paused = false;

        if (!emitter.exists)
        {
            emitter.Play();
        }
    }

    public void ResumeAndDestroyWhenFinished()
    {
        if (emitter == null)
        {
            Destroy(gameObject);
            return;
        }

        ResumeEffect();

        if (destroyAfterResume)
        {
            StartFinishRoutine();
        }
    }

    // ==================================================
    // Stop
    // ==================================================

    public void StopEffect()
    {
        StopPrepareRoutine();
        StopFinishRoutine();

        if (emitter == null)
            return;

        emitter.paused = false;
        emitter.Stop();
    }

    public void StopRootEffect()
    {
        if (emitter == null)
            return;

        emitter.StopRoot();
    }

    public void StopRootAndDestroyWhenFinished()
    {
        StopPrepareRoutine();

        playbackCommandReceived = true;

        if (emitter == null)
        {
            Destroy(gameObject);
            return;
        }

        emitter.StopRoot();

        StartFinishRoutine();
    }

    // ==================================================
    // Play From Start
    // ==================================================

    public void PlayFromStart()
    {
        StopPrepareRoutine();
        StopFinishRoutine();

        playbackCommandReceived = true;

        if (emitter == null)
            return;

        emitter.paused = false;

        emitter.Stop();
        emitter.Play();
    }

    public void PlayFromStartAndDestroy()
    {
        PlayFromStart();

        if (emitter == null)
        {
            Destroy(gameObject);
            return;
        }

        StartFinishRoutine();
    }

    /// <summary>
    /// 生成直後に再生し、エフェクト終了後に削除する。
    /// ジャンプエフェクトなどのワンショット再生用。
    /// </summary>
    public void PlayImmediateAndDestroy()
    {
        PlayFromStartAndDestroy();
    }

    // ==================================================
    // Finish
    // ==================================================

    private void StartFinishRoutine()
    {
        if (emitter == null)
        {
            Destroy(gameObject);
            return;
        }

        StopFinishRoutine();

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

        Destroy(gameObject);
    }

    // ==================================================
    // Coroutine Control
    // ==================================================

    private void StopPrepareRoutine()
    {
        if (prepareCoroutine == null)
            return;

        StopCoroutine(prepareCoroutine);
        prepareCoroutine = null;
    }

    private void StopFinishRoutine()
    {
        if (finishCoroutine == null)
            return;

        StopCoroutine(finishCoroutine);
        finishCoroutine = null;
    }
}
