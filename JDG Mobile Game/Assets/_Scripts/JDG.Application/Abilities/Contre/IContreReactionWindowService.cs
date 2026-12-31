using System.Collections.Generic;
using JDG.Application.Cards;
using JDG.Domain;
using JDG.Domain.Events;

namespace JDG.Application.Abilities.Contre
{
    /// <summary>
    /// Tracks whether a reactive Contre "interrupt window" is currently open for a player, letting them play a Contre
    /// card - matching the real "Joueur du Grenier" TCG rule that Contre cards can be used at any time, even during the
    /// opponent's turn, as a reaction to a trigger. In their own turn a player only answers what a Contre card of the
    /// other one does to them.
    /// </summary>
    public interface IContreReactionWindowService
    {
        /// <summary>True while a reactive window is open.</summary>
        bool IsOpen { get; }

        /// <summary>The player currently allowed to react, or null if no window is open.</summary>
        CardOwner? WaitingPlayer { get; }

        /// <summary>Trigger that opened the current window (Kind None when closed).</summary>
        ContreTriggerInfo CurrentTrigger { get; }

        /// <summary>
        /// True until the close of a window on the loss of the last life points, the answers to its Contre card included, and
        /// from the loss itself when a Contre card took them: the end of the duel waits for it.
        /// </summary>
        bool IsLastChance { get; }

        /// <summary>Contre cards of the waiting player playable for <see cref="CurrentTrigger"/>.</summary>
        IReadOnlyList<IInGameCard> EligibleCards { get; }

        /// <summary>
        /// Offers a reaction to the player who did not cause the trigger. Opens a window only if they hold an
        /// eligible Contre card for this trigger. Returns true when a window opened. A death, a loss of life or a
        /// fight won that comes while a window is open is kept, and offered when that window closes. The loss of the last
        /// life points goes first: it takes the place of the open window, which is then the one kept. What a Contre card
        /// does to the other player is kept too, and answered once its own window closes; what it costs its player is not.
        /// </summary>
        bool Offer(ContreTriggerInfo trigger);

        /// <summary>
        /// Chain: while a window is open, hands it to the other player to answer a Contre that
        /// was just played (trigger Kind ContrePlayed). An answer can be answered in turn, to any depth. Returns false
        /// (window untouched) when they hold no eligible answer. <see cref="Close"/> / a resolved answer then pops back.
        /// </summary>
        bool OfferChain(ContreTriggerInfo trigger);

        /// <summary>
        /// While a Contre card resolves, hands the window to the other player for a choice they must make
        /// (<see cref="ContreTrigger.ProtectorChoice"/>): the cards are the <see cref="EligibleCards"/> until
        /// <see cref="Choose"/>.
        /// </summary>
        void AskToChoose(ContreTriggerInfo trigger, IReadOnlyList<IInGameCard> cards);

        /// <summary>The choice asked by <see cref="AskToChoose"/> is made: the Contre card goes on with it.</summary>
        void Choose(IInGameCard card);

        /// <summary>
        /// Closes the currently open window (called on Pass, on the waiting player's Contre
        /// resolving, or defensively on a turn/phase boundary). No-op if already closed. The next kept trigger may
        /// open another window at once.
        /// </summary>
        void Close();
    }
}
