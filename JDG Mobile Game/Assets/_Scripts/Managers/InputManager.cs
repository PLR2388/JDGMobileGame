using JDG.Application;
using JDG.Domain.Events;
using JDG.Domain.ValueObjects;
using UnityEngine;
using UnityEngine.Events;
using VContainer;

/// <summary>
/// Handles input detection including touch/click and Android back button.
/// Phase 19-20: Converted from singleton to regular MonoBehaviour with VContainer registration.
/// Phase 23: Migrated static UnityEvents to EventBus.
/// </summary>
public class InputManager : MonoBehaviour
{
    [SerializeField] private float clickDuration = 0.6f;

    private bool isTouchDetectionDisabled;
    private bool isTouchInProgress;
    private float totalDownTime;

    // Phase 23: EventBus for static UnityEvent migration
    private IEventBus _eventBus;

    /// <summary>
    /// VContainer method injection for EventBus.
    /// Phase 23: Inject IEventBus for static UnityEvent migration.
    /// </summary>
    [Inject]
    public void Construct(IEventBus eventBus)
    {
        _eventBus = eventBus;
    }

    /// <summary>
    /// Checks if the user tap at a random location. A finger that stays down is one tap, at its first frame.
    ///
    /// [OBSOLETE] Use IInputService with EventBus (TouchStartedEvent) instead.
    /// </summary>
    [System.Obsolete("Use IInputService.SubscribeToTouchStarted() or EventBus TouchStartedEvent instead.")]
    public static bool IsTap
    {
        get
        {
#if UNITY_EDITOR
            return Input.GetKeyDown(KeyCode.Space);
#elif UNITY_ANDROID || UNITY_IOS
        return HasNewTouch(Input.touches);
#else
        return false;
#endif
        }
    }

    // The mouse that Unity makes of the touches is the mean of all the fingers, and it is not pressed again by a second one
    private static int followedFinger;

    /// <summary>
    /// The finger that came down last is the one the board answers: another one may rest on the screen.
    /// </summary>
    private static bool TryGetFollowedFinger(out Touch finger)
    {
        var touches = Input.touches;
        foreach (var touch in touches)
        {
            if (touch.phase == TouchPhase.Began) followedFinger = touch.fingerId;
        }

        finger = System.Array.Find(touches, touch => touch.fingerId == followedFinger);
        return System.Array.Exists(touches, touch => touch.fingerId == followedFinger);
    }

    private static bool HasNewTouch(Touch[] touches) => System.Array.Exists(touches, touch => touch.phase == TouchPhase.Began);

    /// <summary>
    /// Checks if the user started a touch or click input.
    /// </summary>
    private static bool IsTouch => Input.touchCount > 0
        ? TryGetFollowedFinger(out var finger) && finger.phase == TouchPhase.Began
        : Input.GetMouseButtonDown(0);

    /// <summary>
    /// Checks if the user is continuously touching or clicking.
    /// </summary>
    public static bool IsTouching => Input.touchCount > 0
        ? TryGetFollowedFinger(out var finger) && finger.phase is not (TouchPhase.Ended or TouchPhase.Canceled)
        : Input.GetMouseButton(0);

    /// <summary>
    /// Gets the position of the current touch or click input.
    ///
    /// [OBSOLETE] Use IInputService.GetCurrentTouchPosition() instead.
    /// </summary>
    [System.Obsolete("Use IInputService.GetCurrentTouchPosition() instead for better testability.")]
    public static Vector3 TouchPosition
    {
        get
        {
            return TryGetFollowedFinger(out var finger) ? (Vector3)finger.position : Input.mousePosition;
        }
    }

    /// <summary>
    /// Enables touch detection.
    /// </summary>
    public void EnableDetectionTouch()
    {
        isTouchDetectionDisabled = false;
    }

    /// <summary>
    /// Disables touch detection.
    /// </summary>
    public void DisableDetectionTouch()
    {
        isTouchDetectionDisabled = true;
    }

    private void Update()
    {
        HandleTouchInput();
        HandleAndroidBackButton();
    }

    /// <summary>
    /// Handles touch and click input detection.
    /// Phase 23: Publishes to EventBus (static UnityEvents removed).
    /// </summary>
    private void HandleTouchInput()
    {
        var isTouch = IsTouch; // read at each frame: the finger to follow may come down while the detection is disabled
        if (isTouchDetectionDisabled) return;
        if (isTouch)
        {
            totalDownTime = 0;
            isTouchInProgress = true;
            var mousePos = TouchPosition;
            _eventBus.Publish(new TouchStartedEvent
            {
                Position = new JDG.Domain.ValueObjects.Vector2(mousePos.x, mousePos.y),
                Timestamp = Time.time
            });
        }

        if (!isTouchInProgress) return;
        if (IsTouching)
        {
            totalDownTime += Time.deltaTime;

            if (totalDownTime >= clickDuration)
            {
#if UNITY_EDITOR
                Debug.Log("Long click");
#endif
                var mousePos = TouchPosition;
                _eventBus.Publish(new LongTouchEvent
                {
                    Position = new JDG.Domain.ValueObjects.Vector2(mousePos.x, mousePos.y),
                    Duration = totalDownTime
                });
            }
        }
        else
        {
            isTouchInProgress = false;
            var mousePos = TouchPosition;
            _eventBus.Publish(new TouchEndedEvent
            {
                Position = new JDG.Domain.ValueObjects.Vector2(mousePos.x, mousePos.y),
                Duration = totalDownTime
            });
        }
    }

    /// <summary>
    /// Handles the behavior for the Android back button.
    /// Phase 23: Publishes to EventBus (static UnityEvent removed).
    /// </summary>
    private void HandleAndroidBackButton()
    {
        if (Application.platform == RuntimePlatform.Android &&
            Input.GetKeyDown(KeyCode.Escape))
        {
            // Make sure user is on Android platform
            // Check if Back was pressed this frame
            _eventBus.Publish(new BackButtonPressedEvent
            {
                Timestamp = Time.time
            });
        }
    }
}