using System.Collections;
using JDG.Application;
using JDG.Application.Services;
using JDG.Domain.Events;
using OnePlayer.DialogueBox;
using UnityEngine;
using UnityEngine.UI;
using UnityEngine.Video;
using VContainer;

/// <summary>
/// Observes a VideoPlayer component and provides functionality when the video reaches its end point.
/// Phase 123: Uses EventBus instead of static DialogueUI.TriggerDoneEvent.
/// </summary>
public class VideoPlayerObserver : MonoBehaviour
{
    // What the phone may need to prepare the video, added to its length
    private const float PreparationSeconds = 5f;

    [SerializeField] [Tooltip("Music of the phase the video is shown in.")]
    private Music musicAfter = Music.Fight;

    private VideoPlayer videoPlayer;

    private IAudioService _audioService;

    // Phase 123: EventBus for dialogue trigger events
    private IEventBus _eventBus;

    /// <summary>
    /// VContainer method injection for dependencies.
    /// Phase 123: Added IEventBus for DialogueTriggerCompletedEvent.
    /// </summary>
    [Inject]
    public void Construct(IEventBus eventBus)
    {
        _eventBus = eventBus;
    }

    /// <summary>
    /// Initializes the VideoPlayerObserver by acquiring the VideoPlayer component and setting up event listeners.
    /// </summary>
    private void Start()
    {
        videoPlayer = GetComponent<VideoPlayer>();

        if(videoPlayer != null)
        {
            videoPlayer.loopPointReached += OnVideoEnd;
            videoPlayer.errorReceived += OnVideoError;
            StartCoroutine(EndWhenVideoIsStuck());
        }
        else
        {
            Debug.LogError("No VideoPlayer component found on this GameObject!", this);
            EndVideo();
        }

        // On a screen wider than the video, the picture keeps its shape; this object stays behind it, black, and hides the board
        var screen = GetComponent<RawImage>();
        var picture = new GameObject("Picture", typeof(RawImage)).GetComponent<RawImage>();
        picture.transform.SetParent(transform, false);
        picture.transform.SetAsFirstSibling();
        picture.texture = screen.texture;
        picture.raycastTarget = false;
        var fitter = picture.gameObject.AddComponent<AspectRatioFitter>();
        fitter.aspectRatio = 16f / 9f;
        fitter.aspectMode = AspectRatioFitter.AspectMode.FitInParent;
        screen.texture = null;
        screen.color = Color.black;
    }
    
    /// <summary>
    /// Ensures that event listeners are cleaned up when the object is destroyed.
    /// </summary>
    private void OnDestroy()
    {
        if(videoPlayer != null)
        {
            videoPlayer.loopPointReached -= OnVideoEnd;
            videoPlayer.errorReceived -= OnVideoError;
        }
    }

    private void OnVideoEnd(VideoPlayer vp) => EndVideo();

    /// <summary>
    /// A phone that cannot decode the video: the tutorial goes on without it.
    /// </summary>
    private void OnVideoError(VideoPlayer vp, string message)
    {
        Debug.LogWarning($"VideoPlayerObserver: the video cannot be played, the tutorial goes on without it: {message}");
        EndVideo();
    }

    /// <summary>
    /// Some decoders neither play nor report an error; the dialogue would wait for the end of the video forever.
    /// </summary>
    private IEnumerator EndWhenVideoIsStuck()
    {
        var length = videoPlayer.clip != null ? (float)videoPlayer.clip.length : 0f;
        yield return new WaitForSeconds(length + PreparationSeconds);
        Debug.LogWarning("VideoPlayerObserver: the video did not reach its end in time, the tutorial goes on without it");
        EndVideo();
    }

    /// <summary>
    /// Triggers the corresponding dialogue event and deactivates the game object (which also stops the coroutine).
    /// Phase 123: Uses EventBus instead of static TriggerDoneEvent.
    /// </summary>
    private void EndVideo()
    {
        // Phase 123: Publish via EventBus instead of static TriggerDoneEvent
        _eventBus?.Publish(new DialogueTriggerCompletedEvent { TriggerType = (int)NextDialogueTrigger.EndVideo });
        _audioService?.PlayMusic(musicAfter.ToString());
        ClearPicture();
        gameObject.SetActive(false);
    }

    /// <summary>
    /// The two videos share their texture: the second one would start on the last picture of the first.
    /// </summary>
    private void ClearPicture()
    {
        if (videoPlayer == null || videoPlayer.targetTexture == null) return;
        var active = RenderTexture.active;
        RenderTexture.active = videoPlayer.targetTexture;
        GL.Clear(false, true, Color.black);
        RenderTexture.active = active;
    }

    /// <summary>
    /// VContainer method injection for the music.
    /// </summary>
    [Inject]
    public void ConstructMusic(IAudioService audioService) => _audioService = audioService;

    /// <summary>
    /// The video has its own sound: the music is silent until its end.
    /// </summary>
    private void OnEnable() => _audioService?.StopMusic();
}