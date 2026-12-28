using JDG.Application.Cards;

namespace JDG.Application.Services
{
    /// <summary>
    /// Service for raycasting to detect card interactions in the game.
    /// Provides a testable abstraction over Unity's physics raycasting.
    ///
    /// Phase 166: Refactored to use IInGameCard interface instead of concrete InGameCard.
    /// Moved to JDG.Application.Services.
    ///
    /// Part of Phase 1 migration - removes CardRaycastManager singleton.
    /// </summary>
    public interface IRaycastService
    {
        /// <summary>
        /// Retrieves the card under the user's current touch or click position, never a card lying face down.
        /// </summary>
        /// <returns>The IInGameCard being touched, or null if no face-up card is detected.</returns>
        IInGameCard GetTouchedCard();

        /// <summary>
        /// Retrieves the card that the player sees under the touch: never a card lying face down, nor a card behind the
        /// hand or a window. Where cards overlap, it is the one on top.
        /// </summary>
        /// <returns>The IInGameCard seen under the touch, or null if there is none.</returns>
        IInGameCard GetTouchedVisibleCard();

        /// <summary>
        /// Retrieves the face-down card under the touch: the top of a deck or of a yellow bin.
        /// </summary>
        /// <returns>The IInGameCard being touched, or null if no face-down card is detected.</returns>
        IInGameCard GetTouchedFaceDownCard();

        /// <summary>
        /// Tells whether the touch is on an item of the interface: a window, the hand, a button or a text.
        /// </summary>
        bool IsTouchOverUI();
    }
}
