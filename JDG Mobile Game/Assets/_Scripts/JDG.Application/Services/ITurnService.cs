using JDG.Domain;

namespace JDG.Application.Services
{
    /// <summary>
    /// Service for managing turn lifecycle (start, end, card processing).
    /// Replaces CardManager's turn management responsibilities.
    /// Part of Phase 4 - CardManager decomposition.
    /// Phase 166: Moved to JDG.Application.Services (no concrete type dependencies).
    /// </summary>
    public interface ITurnService
    {
        /// <summary>
        /// Handles all processing at the start of a turn.
        /// Applies invocation, effect, and field card abilities for both players.
        /// </summary>
        void OnTurnStart();

        /// <summary>
        /// Handles all processing at the end of a turn for the current player, but <see cref="SendAwayWhatCannotStay"/>.
        /// </summary>
        void HandleEndTurn();

        /// <summary>
        /// The very last thing of a turn: the invocations of both boards that need a card, a family or a yellow bin that is
        /// not there any more leave. Called once the questions of the end of the turn are answered and what was held until
        /// then is back home, while the current player is still the one whose turn ends.
        /// </summary>
        void SendAwayWhatCannotStay();

        /// <summary>
        /// Asked once everything of the turn that ends is over: its player has no card left in the pile, so the duel ends
        /// and the player with the most life wins, NotDefined for a draw (rule sheet). Null when the duel goes on.
        /// </summary>
        CardOwner? WinnerOnceThePileIsEmpty();
    }
}
