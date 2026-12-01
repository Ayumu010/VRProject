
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

    [Header("Playback Speed")]
    [SerializeField, Min(0.01f)]
    private float playbackSpeed = 2f;

    [Header("Playback Settings")]
    [SerializeField]
    private bool destroyAfterResume = true;

    private EffekseerEmitter emitter;

    private Coroutine prepareCoroutine;
    private Coroutine finishCoroutine;

    private bool playbackCommandReceived;

    public float PlaybackSpeed
    {
        get => playbackSpeed;
        set
        {
            playbackSpeed = Mathf.Max(0.01f, value);
            ApplyPlaybackSpeed();
        }
    }

    private void Awake()
    {
        emitter = GetComponent<EffekseerEmitter>();

        if (emitter != null)
        {
            emitter.isLooping = false;
            ApplyPlaybackSpeed();
        }
    }

    private void OnValidate()
    {
        playbackSpeed = Mathf.Max(0.01f, playbackSpeed);
        pauseAfterFrames = Mathf.Max(0, pauseAfterFrames);
    }

    private void ApplyPlaybackSpeed()
    {
        if (emitter != null)
        {
            emitter.speed = playbackSpeed;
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
    // External Playback Control
    // ==================================================

    /// <summary>
    /// 外部システムが再生タイミングを管理する場合に呼ぶ。
    /// Startからの自動再生・自動停止を無効化する。
    /// </summary>
    public void UseExternalPlaybackControl()
    {
        playbackCommandReceived = true;
        StopPrepareRoutine();
    }

    // ==================================================
    // Prepare
    // ==================================================

    private IEnumerator PrepareAndPause()
    {
        ApplyPlaybackSpeed();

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
        if (emitter != null)
        {
            emitter.paused = true;
        }
    }

    public void ResumeEffect()
    {
        if (emitter == null)
            return;

        StopPrepareRoutine();

        playbackCommandReceived = true;

        ApplyPlaybackSpeed();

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
        if (emitter != null)
        {
            emitter.StopRoot();
        }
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

        ApplyPlaybackSpeed();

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
