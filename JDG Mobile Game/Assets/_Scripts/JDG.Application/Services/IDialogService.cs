using System;
using System.Collections.Generic;
using System.Threading.Tasks;

namespace JDG.Application.Services
{
    /// <summary>
    /// Types of message boxes that can be displayed.
    /// </summary>
    public enum MessageBoxType
    {
        YesNo,
        Ok,
        OkCancel,
        Custom
    }

    /// <summary>
    /// Configuration for card selector dialog.
    /// </summary>
    public class CardSelectorConfig
    {
        public string Title { get; set; }
        public List<Guid> CardIds { get; set; }
        public int MinSelection { get; set; }
        public int MaxSelection { get; set; }
        public bool AllowCancel { get; set; }
    }

    /// <summary>
    /// Configuration for synchronous message box with callbacks.
    /// Phase 35: Added to support callback-based dialog pattern.
    /// </summary>
    public class MessageBoxOptions
    {
        public string Title { get; set; }
        public string Message { get; set; }
        public bool ShowOkButton { get; set; }
        public bool ShowPositiveButton { get; set; }
        public bool ShowNegativeButton { get; set; }
        /// <summary>Text of the positive button; null shows « Oui ».</summary>
        public string PositiveButtonText { get; set; }
        /// <summary>Text of the negative button; null shows « Non ».</summary>
        public string NegativeButtonText { get; set; }
        /// <summary>Text of the OK button; null shows « OK ».</summary>
        public string OkButtonText { get; set; }
        /// <summary>The window opens on a tap where its button may be: the second tap of a double tap does not close it.</summary>
        public bool IgnoresDoubleTap { get; set; }
        public Action OnOk { get; set; }
        public Action OnPositive { get; set; }
        public Action OnNegative { get; set; }
    }

    /// <summary>
    /// Configuration for synchronous card selector with callbacks.
    /// Phase 35: Added to support callback-based card selection pattern.
    /// Uses object type for cards to avoid Unity dependency in Application layer.
    /// </summary>
    public class CardSelectorOptions
    {
        public string Title { get; set; }
        public List<object> Cards { get; set; }
        public bool ShowOkButton { get; set; }
        public bool ShowPositiveButton { get; set; }
        public bool ShowNegativeButton { get; set; }
        public Action<object> OnOkSingle { get; set; }
        public Action<List<object>> OnOkMultiple { get; set; }
        public Action<object> OnPositiveSingle { get; set; }
        public Action<List<object>> OnPositiveMultiple { get; set; }
        public Action OnNegative { get; set; }
        /// <summary>
        /// The number of cards to choose; 0: the window only shows its cards. A confirmation with fewer warns the player, leaves
        /// the window open and calls nothing.
        /// </summary>
        public int NumberCardSelection { get; set; } = 1;
        public bool ShowOrder { get; set; }
        /// <summary>When set, Ok with a card it refuses unselects the card and warns with <see cref="RefusedMessage"/>.</summary>
        public Func<object, bool> Accepts { get; set; }
        public string RefusedMessage { get; set; }
        /// <summary>The window does not give its card objects back to the pool when it closes.</summary>
        public bool KeepCardsOnClose { get; set; }
    }

    /// <summary>
    /// Service for showing dialogs and UI prompts.
    /// Replaces MessageBox and CardSelector singletons.
    /// Phase 35: Added synchronous callback methods to support legacy patterns.
    /// </summary>
    public interface IDialogService
    {
        /// <summary>
        /// Shows a message box with the specified title, message, and type.
        /// Returns true if user confirms, false otherwise.
        /// </summary>
        Task<bool> ShowMessageBoxAsync(string title, string message, MessageBoxType type);

        /// <summary>
        /// Shows a card selector dialog and returns selected card IDs.
        /// Returns null if canceled.
        /// </summary>
        Task<List<Guid>> ShowCardSelectorAsync(CardSelectorConfig config);

        /// <summary>
        /// Shows a simple yes/no prompt.
        /// </summary>
        Task<bool> ShowConfirmAsync(string message);

        /// <summary>
        /// Shows an information message with OK button.
        /// </summary>
        Task ShowInfoAsync(string message);

        // Phase 35: Synchronous callback-based methods for legacy pattern support
        // These methods accept an object canvas parameter to support UnityEngine.Transform
        // without adding Unity dependency to JDG.Application layer

        /// <summary>
        /// Shows a message box with callback actions.
        /// Synchronous version for legacy code migration.
        /// </summary>
        /// <param name="canvas">The Unity Transform canvas (passed as object to avoid Unity dependency)</param>
        /// <param name="options">Message box configuration</param>
        void ShowMessageBox(object canvas, MessageBoxOptions options);

        /// <summary>
        /// Shows a card selector dialog with callback actions.
        /// Synchronous version for legacy code migration.
        /// </summary>
        /// <param name="canvas">The Unity Transform canvas</param>
        /// <param name="options">Card selector configuration</param>
        void ShowCardSelector(object canvas, CardSelectorOptions options);

        // Phase 38: Legacy config support methods for Ability base class migration
        // These methods accept the legacy config types directly to simplify migration

        /// <summary>
        /// Shows a message box using the legacy MessageBoxConfig type.
        /// Phase 38: Added for legacy Ability class migration.
        /// </summary>
        /// <param name="canvas">The Unity Transform canvas</param>
        /// <param name="config">Legacy MessageBoxConfig object</param>
        void ShowMessageBoxLegacy(object canvas, object config);

        /// <summary>
        /// Shows a card selector using the legacy CardSelectorConfig type.
        /// Phase 38: Added for legacy Ability class migration.
        /// </summary>
        /// <param name="canvas">The Unity Transform canvas</param>
        /// <param name="config">Legacy CardSelectorConfig object</param>
        void ShowCardSelectorLegacy(object canvas, object config);
    }
}
