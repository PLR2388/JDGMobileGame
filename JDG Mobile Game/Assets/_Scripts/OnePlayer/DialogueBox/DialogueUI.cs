using System;
using System.Collections;
using System.Linq;
using JDG.Application;
using JDG.Application.Services;
using JDG.Domain.Events;
using OnePlayer.DialogueBox;
using TMPro;
using UnityEngine;
using VContainer;

/// <summary>
/// Represents the user interface for dialogues in the game.
/// Phase 55: Uses ISceneLoaderService instead of SceneLoaderSystem static calls.
/// Phase 123: Removed static UnityEvents - uses EventBus for DialogueTriggerCompletedEvent and DialogueIndexChangedEvent.
/// </summary>
public class DialogueUI : MonoBehaviour
{
    [SerializeField] private GameObject dialogueBox;
    [SerializeField] private TMP_Text textLabel;
    [SerializeField] private DialogueObject testDialogue;

    // The last words of a line that hides for a move, or ends the tutorial, would be gone as soon as they are written
    private const float SilentReadingSeconds = 1.5f;

    // Phase 148: CanvasGroup for hiding dialogue without disabling GameObject (keeps coroutines running)
    [SerializeField] private CanvasGroup dialogueCanvasGroup;

    // The first of the menus of a card in the canvas: drawn under the text, but over it while a line asks for a move
    [SerializeField] private Transform cardsMenu;
    private int layerOverTheMenus;

    // The detail of a card and the big picture of a long press: the text is hidden while one of them is shown
    [SerializeField] private GameObject[] shownInsteadOfTheText = Array.Empty<GameObject>();
    private bool isVisible;
    private bool letsTouchesThrough;

    // The open hand takes the middle of the screen: the text goes above its cards, in the strip they leave free
    [SerializeField] private GameObject hand;
    private const float HeightAboveTheHand = 240f; // three lines of text, clear of the cards on every screen: past 20:9 the canvas only gets wider
    private Vector2 place;
    private Vector2 size;

    private NextDialogueTrigger currentTrigger = NextDialogueTrigger.Undefined;

    private ResponseHandler responseHandler;
    private TypewriterEffect typewriterEffect;
    private int currentSoundIndex = 0;

    private AudioSource audioSource;

    // Phase 55: ISceneLoaderService instead of SceneLoaderSystem static calls
    private ISceneLoaderService _sceneLoaderService;

    // Phase 90: ITutorialStateService replaces DialogueTutoHandler singleton
    private ITutorialStateService _tutorialStateService;

    private IAudioService _audioService;

    // Phase 123: EventBus for dialogue events
    private IEventBus _eventBus;
    private IDisposable _triggerSubscription;

    /// <summary>
    /// VContainer method injection for dependencies.
    /// Phase 55: Added ISceneLoaderService to replace SceneLoaderSystem static calls.
    /// Phase 90: Added ITutorialStateService to replace DialogueTutoHandler singleton.
    /// Phase 123: Added IEventBus for dialogue events.
    /// </summary>
    [Inject]
    public void Construct(ISceneLoaderService sceneLoaderService, ITutorialStateService tutorialStateService, IEventBus eventBus)
    {
        _sceneLoaderService = sceneLoaderService;
        _tutorialStateService = tutorialStateService;
        _eventBus = eventBus;
    }

    /// <summary>
    /// Initialization method.
    /// Phase 123: Subscribe to DialogueTriggerCompletedEvent via EventBus.
    /// Phase 158: Added null checks for GetComponent results to prevent NullReferenceException.
    /// </summary>
    private void Start()
    {
        currentSoundIndex = 0;
        layerOverTheMenus = dialogueBox.transform.GetSiblingIndex();
        place = ((RectTransform)dialogueBox.transform).anchoredPosition;
        size = ((RectTransform)dialogueBox.transform).sizeDelta;
        typewriterEffect = GetComponent<TypewriterEffect>();
        responseHandler = GetComponent<ResponseHandler>();
        // Its own source: on the one of the music, each spoken line stopped the music
        audioSource = gameObject.AddComponent<AudioSource>();
        audioSource.volume = _audioService?.GetSfxVolume() ?? 1f;

        // Phase 158: Log warnings for missing components to aid debugging
        if (typewriterEffect == null)
        {
            Debug.LogWarning("DialogueUI: TypewriterEffect component not found on GameObject");
        }
        if (responseHandler == null)
        {
            Debug.LogWarning("DialogueUI: ResponseHandler component not found on GameObject");
        }
        if (audioSource == null)
        {
            Debug.LogWarning("DialogueUI: AudioSource not found in scene - dialogue sounds will be silent");
        }

        if (textLabel != null) textLabel.textPreprocessor = new FrenchSpacing();
        CloseDialogueBox();
        ShowDialogue(testDialogue);
        // Phase 123: Subscribe via EventBus
        _triggerSubscription = _eventBus?.Subscribe<DialogueTriggerCompletedEvent>(OnTriggerCompleted);
    }

    /// <summary>
    /// Cleanup when the object is destroyed.
    /// Phase 123: Dispose EventBus subscription.
    /// </summary>
    private void OnDestroy()
    {
        _triggerSubscription?.Dispose();
    }

    /// <summary>
    /// VContainer method injection: the voice is as loud as the sound effects.
    /// </summary>
    [Inject]
    public void ConstructVoice(IAudioService audioService) => _audioService = audioService;

    /// <summary>
    /// Handles DialogueTriggerCompletedEvent from EventBus.
    /// Phase 123: Replaces static TriggerDoneEvent listener.
    /// </summary>
    private void OnTriggerCompleted(DialogueTriggerCompletedEvent evt)
    {
        TriggerReceived((NextDialogueTrigger)evt.TriggerType);
    }

    /// <summary>
    /// Updates the current dialogue trigger.
    /// </summary>
    /// <param name="nextDialogueTrigger">The next dialogue trigger.</param>
    private void TriggerReceived(NextDialogueTrigger nextDialogueTrigger)
    {
        currentTrigger = nextDialogueTrigger;
    }

    /// <summary>
    /// Displays the given dialogue on the UI.
    /// </summary>
    /// <param name="dialogueObject">The dialogue data to be displayed.</param>
    public void ShowDialogue(DialogueObject dialogueObject)
    {
        SetDialogueVisible(true);
        StartCoroutine(StepThroughDialogue(dialogueObject));
    }

    /// <summary>
    /// Steps through each line of dialogue.
    /// </summary>
    /// <param name="dialogueObject">The dialogue data to be stepped through.</param>
    /// <returns>An IEnumerator for coroutine.</returns>
    private IEnumerator StepThroughDialogue(DialogueObject dialogueObject)
    {
        if (dialogueObject == null || dialogueObject.Dialogue == null)
        {
            Debug.LogError("DialogueUI.StepThroughDialogue: dialogueObject or Dialogue is null");
            yield break;
        }

        var soundDialogIndex = dialogueObject.SoundDialogueIndex ?? Array.Empty<int>();
        var audioClips = dialogueObject.AudioClips ?? Array.Empty<AudioClip>();

        for (int i = 0; i < dialogueObject.Dialogue.Length; i++)
        {
            // Phase 123: Publish via EventBus
            _eventBus?.Publish(new DialogueIndexChangedEvent { DialogueIndex = i });
            // Phase 90: Also update tutorial state service
            _tutorialStateService?.SetDialogIndex(i);
            string dialogue = dialogueObject.Dialogue[i];
            var trigger = dialogueObject.NextDialogueTriggers?.ElementAtOrDefault(i);

            if (soundDialogIndex.Contains(i))
            {
                // Bounds check for audioClips array
                if (currentSoundIndex >= 0 && currentSoundIndex < audioClips.Length)
                {
                    var currentAudioClip = audioClips[currentSoundIndex];
                    if (currentAudioClip != null)
                    {
                        var length = ComputeLengthText(dialogueObject, dialogue, soundDialogIndex, i);
                        typewriterEffect?.AdaptSpeedToLength(currentAudioClip.length, length);
                        PlaySound(currentAudioClip);
                    }
                }
                else
                {
                    Debug.LogWarning($"DialogueUI: currentSoundIndex {currentSoundIndex} out of bounds for audioClips length {audioClips.Length}");
                }
            }

            // The cards and buttons under the text answer, and their menus are drawn over it, while the line asks for a move;
            // the move brings the blocking and the order back
            if (dialogueCanvasGroup != null
                && trigger is NextDialogueTrigger.PutCard or NextDialogueTrigger.NextPhase or NextDialogueTrigger.PutEffectCard)
            {
                letsTouchesThrough = true;
                ShowOrHideTheText();
                if (cardsMenu != null) dialogueBox.transform.SetSiblingIndex(cardsMenu.GetSiblingIndex());
            }

            // Null check for typewriterEffect
            if (typewriterEffect != null)
            {
                yield return typewriterEffect.Run(dialogue, textLabel, trigger == NextDialogueTrigger.Automatic);
            }

            if (i == dialogueObject.Dialogue.Length - 1 && dialogueObject.HasResponses) break;

            // Bounds check for NextDialogueTriggers array
            var triggers = dialogueObject.NextDialogueTriggers;
            if (triggers != null && i < triggers.Length)
            {
                NextDialogueTrigger nextDialogueTrigger = triggers[i];
                if (nextDialogueTrigger is not (NextDialogueTrigger.Tap or NextDialogueTrigger.EndVideo or NextDialogueTrigger.Automatic))
                {
                    // ends with the expected move: a second quick move would replace it and the wait would never end
                    var readFor = 0f;
                    yield return new WaitUntil(() =>
                    {
                        if (!IsCovered) readFor += Time.deltaTime;
                        return readFor >= SilentReadingSeconds || currentTrigger == nextDialogueTrigger;
                    });
                }
                yield return new WaitUntil(() => IsNextDialogueReady(nextDialogueTrigger));
            }
        }

        if (dialogueObject.HasResponses)
        {
            // Phase 158: Add null check for responseHandler
            if (responseHandler != null)
            {
                responseHandler.ShowResponses(dialogueObject.Responses);
            }
            else
            {
                Debug.LogError("DialogueUI: Cannot show responses - ResponseHandler is null");
            }
        }
        else
        {
            CloseDialogueBox();
        }
    }
    
    /// <summary>
    /// Determines if the conditions for the next dialogue are met.
    /// Phase 148: Uses SetDialogueVisible instead of SetActive to keep coroutines running.
    /// </summary>
    /// <param name="nextDialogueTrigger">The type of trigger for the next dialogue.</param>
    /// <returns>True if conditions are met; otherwise, false.</returns>
    private bool IsNextDialogueReady(NextDialogueTrigger nextDialogueTrigger)
    {
        // A window waits for its answer: the story does not go on behind it, nor with the touch that gives the answer
        if (nextDialogueTrigger is NextDialogueTrigger.Tap or NextDialogueTrigger.Automatic or NextDialogueTrigger.EndVideo or NextDialogueTrigger.EndGame
            && OpenDialogWindow.AnyOpen) return false;

        switch (nextDialogueTrigger)
        {
            case NextDialogueTrigger.Tap:
                return !IsCovered && InputManager.IsTap;
            case NextDialogueTrigger.Automatic:
                return true;
            case NextDialogueTrigger.PutCard:
                SetDialogueVisible(false);
                if (currentTrigger == NextDialogueTrigger.PutCard)
                {
                    SetDialogueVisible(true);
                    currentTrigger = NextDialogueTrigger.Undefined;
                    return true;
                }
                break;
            case NextDialogueTrigger.NextPhase:
                SetDialogueVisible(false);
                if (currentTrigger == NextDialogueTrigger.NextPhase)
                {
                    SetDialogueVisible(true);
                    currentTrigger = NextDialogueTrigger.Undefined;
                    return true;
                }
                break;
            case NextDialogueTrigger.PutEffectCard:
                SetDialogueVisible(false);
                if (currentTrigger == NextDialogueTrigger.PutEffectCard)
                {
                    SetDialogueVisible(true);
                    currentTrigger = NextDialogueTrigger.Undefined;
                    return true;
                }
                break;
            case NextDialogueTrigger.Undefined:
                break;
            case NextDialogueTrigger.Attack:
                SetDialogueVisible(false);
                // Phase 148: Fixed bug - was checking NextPhase instead of Attack
                if (currentTrigger == NextDialogueTrigger.Attack)
                {
                    SetDialogueVisible(true);
                    currentTrigger = NextDialogueTrigger.Undefined;
                    return true;
                }
                break;
            case NextDialogueTrigger.EndVideo:
                SetDialogueVisible(false);
                if (currentTrigger == NextDialogueTrigger.EndVideo)
                {
                    SetDialogueVisible(true);
                    currentTrigger = NextDialogueTrigger.Undefined;
                    return true;
                }
                break;
            case NextDialogueTrigger.EndGame:
                // Phase 55: Use ISceneLoaderService instead of SceneLoaderSystem
                _sceneLoaderService.LoadMainScreen();
                return true;
            default:
                throw new ArgumentOutOfRangeException();
        }

        return false;
    }

    /// <summary>
    /// Plays the given sound.
    /// Phase 158: Added null check for audioSource.
    /// </summary>
    /// <param name="audioClip">The audio clip to be played.</param>
    private void PlaySound(AudioClip audioClip)
    {
        // Phase 158: Add null check for audioSource
        if (audioSource == null)
        {
            currentSoundIndex++;
            return;
        }
        audioSource.Stop();
        audioSource.PlayOneShot(audioClip);
        currentSoundIndex++;
    }
    
    /// <summary>
    /// Computes the total length of the text based on the dialogue object and the current sound index.
    /// </summary>
    /// <param name="dialogueObject">The dialogue data.</param>
    /// <param name="dialogue">The current dialogue text.</param>
    /// <param name="soundDialogIndex">Array of sound dialogue indices.</param>
    /// <param name="i">The current index in the dialogue array.</param>
    /// <returns>The computed length of the text.</returns>
    private static int ComputeLengthText(DialogueObject dialogueObject, string dialogue, int[] soundDialogIndex, int i)
    {

        var length = dialogue.Length;
        var indexInSound = Array.IndexOf(soundDialogIndex, i);
        if (indexInSound < (soundDialogIndex.Length - 1))
        {
            var nextSoundDialogIndex = soundDialogIndex[indexInSound + 1]; // next DialogIndex
            if (nextSoundDialogIndex > (i + 1)) // if greater than the next one, there is multiple text so duration is longer
            {
                for (int j = (i + 1); j < nextSoundDialogIndex; j++)
                {
                    length += dialogueObject.Dialogue[j].Length;
                }
            }
        }
        else
        {
            // indexSound == soundDialogIndex.Length - 1
            // Get all text till the end
            for (int j = (i + 1); j < dialogueObject.Dialogue.Length; j++)
            {
                length += dialogueObject.Dialogue[j].Length;
            }
        }
        return length;
    }

    /// <summary>
    /// Sets the visibility of the dialogue box without disabling the GameObject.
    /// Phase 148: Uses CanvasGroup to hide/show dialogue while keeping coroutines running.
    /// When dialogueBox.SetActive(false) was called, it stopped all coroutines because
    /// DialogueUI is on the same GameObject as dialogueBox.
    /// </summary>
    /// <param name="visible">Whether the dialogue should be visible.</param>
    private void SetDialogueVisible(bool visible)
    {
        if (dialogueCanvasGroup != null)
        {
            isVisible = visible;
            letsTouchesThrough = false;
            dialogueCanvasGroup.interactable = visible;
            ShowOrHideTheText();
            if (visible) dialogueBox.transform.SetSiblingIndex(layerOverTheMenus);
        }
        else
        {
            // Fallback for backwards compatibility (will stop coroutines if dialogueBox == this.gameObject)
            dialogueBox.SetActive(visible);
        }
    }

    private bool IsCovered => Array.Exists(shownInsteadOfTheText, panel => panel.activeInHierarchy);

    // After every touch of the frame: the text and what hides it are never drawn together
    private void LateUpdate()
    {
        if (dialogueCanvasGroup != null) ShowOrHideTheText();
        if (hand != null) PlaceTheText(hand.activeInHierarchy);
    }

    private void PlaceTheText(bool aboveTheHand)
    {
        var box = (RectTransform)dialogueBox.transform;
        var top = ((RectTransform)box.parent).rect.height / 2f;  // the box is anchored to the middle, by its lower edge
        box.sizeDelta = aboveTheHand ? new Vector2(size.x, HeightAboveTheHand) : size;
        box.anchoredPosition = aboveTheHand ? new Vector2(place.x, top - HeightAboveTheHand) : place;
    }

    private void ShowOrHideTheText()
    {
        var isShown = isVisible && !IsCovered;
        dialogueCanvasGroup.alpha = isShown ? 1f : 0f;
        dialogueCanvasGroup.blocksRaycasts = isShown && !letsTouchesThrough;
    }

    /// <summary>
    /// Closes the dialogue box UI.
    /// </summary>
    private void CloseDialogueBox()
    {
        SetDialogueVisible(false);
        textLabel.text = String.Empty;
    }
}