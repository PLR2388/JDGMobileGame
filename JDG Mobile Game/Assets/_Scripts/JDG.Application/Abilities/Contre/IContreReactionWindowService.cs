using System.Collections.Generic;
using JDG.Application.Cards;
using JDG.Domain;
using JDG.Domain.Events;

namespace JDG.Application.Abilities.Contre
{
    /// <summary>
    /// Tracks whether a reactive Contre "interrupt window" is currently open for the non-active
    /// (waiting) player, letting them play a Contre card during their opponent's turn - matching
    /// the real "Joueur du Grenier" TCG rule that Contre cards can be used at any time, even
    /// during the opponent's turn, as a reaction to a trigger.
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
        /// True from the opening to the close of a window on the loss of the last life points, the answers to its Contre
        /// card included: the end of the duel waits for it.
        /// </summary>
        bool IsLastChance { get; }

        /// <summary>Contre cards of the waiting player playable for <see cref="CurrentTrigger"/>.</summary>
        IReadOnlyList<IInGameCard> EligibleCards { get; }

        /// <summary>
        /// Offers a reaction to the non-active player. Opens a window only if they hold an
        /// eligible Contre card for this trigger. Returns true when a window opened. A death, a loss of life or a
        /// fight won that comes while a window is open is kept, and offered when that window closes. The loss of the last
        /// life points goes first: it takes the place of the open window, which is then the one kept.
        /// </summary>
        bool Offer(ContreTriggerInfo trigger);

        /// <summary>
        /// Chain: while a window is open, hands it to the other player to answer a Contre that
        /// was just played (trigger Kind ContrePlayed). An answer can be answered in turn, to any depth. Returns false
        /// (window untouched) when they hold no eligible answer. <see cref="Close"/> / a resolved answer then pops back.
        /// </summary>
        bool OfferChain(ContreTriggerInfo trigger);

        /// <summary>
        /// Closes the currently open window (called on Pass, on the waiting player's Contre
        /// resolving, or defensively on a turn/phase boundary). No-op if already closed. The next kept trigger may
        /// open another window at once.
        /// </summary>
        void Close();
    }
}
