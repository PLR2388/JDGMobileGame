using System;
using System.Collections.Generic;
using JDG.Application.Cards;
using JDG.Domain;

namespace JDG.Application.Services
{
    /// <summary>
    /// F60: the rules of the invocation cards whose ability acts on what the screen shows (the two PlayerCards of
    /// the scene): when a card is put down, when the board changes, when a card is attacked, when it goes to the
    /// yellow bin, at the start of a turn, and through "Action spéciale". The rules are those of the classes of the
    /// release 2.1.1. A card for which <see cref="IsScreenCard"/> is true has none of its modern abilities run.
    /// </summary>
    public interface IInvocationCardScreen
    {
        /// <summary>True for exactly the ability names this screen carries out.</summary>
        bool Handles(AbilityName name);

        /// <summary>True when one of the abilities of the card is handled by this screen.</summary>
        bool IsScreenCard(IInGameInvocationCard card);

        /// <summary>The card was put down (it is in the invocations of its owner and out of its hand).</summary>
        /// <param name="canvas">The Unity Transform of the canvas (passed as object to avoid a Unity dependency).</param>
        void OnPutDown(IInGameInvocationCard card, IPlayerCardCollection owner, IPlayerCardCollection opponent, object canvas);

        /// <summary>The board of a side gained a card: the bonuses and flags that depend on the two boards are recomputed.</summary>
        void OnInvocationAdded(IInGameInvocationCard added, IPlayerCardCollection side, IPlayerCardCollection other);

        /// <summary>The board of a side lost a card: the card gives up its own bonus, the two boards are recomputed.</summary>
        void OnInvocationRemoved(IInGameInvocationCard removed, IPlayerCardCollection side, IPlayerCardCollection other);

        /// <summary>The card that takes the attack aimed at <paramref name="target"/>; it may ask the defending player. <paramref name="onChosen"/> is called once, with that card.</summary>
        void ChooseDefender(IInGameInvocationCard attacker, IInGameInvocationCard target, IPlayerCardCollection defenderSide, object canvas, Action<IInGameInvocationCard> onChosen);

        /// <summary>The cards that can take the attack aimed at <paramref name="target"/> in its place. Empty when none can.</summary>
        IReadOnlyList<IInGameInvocationCard> Protectors(IInGameInvocationCard target, IPlayerCardCollection defenderSide);

        /// <summary>False when the card cannot be destroyed by the other one.</summary>
        bool CanBeDestroyedBy(IInGameInvocationCard card, IInGameInvocationCard other);

        /// <summary>
        /// Runs after the damage of an attack, once for each side of the fight: one of <paramref name="fighters"/> that was destroyed may
        /// take <paramref name="enemies"/> with it. A combination gives its two cards, the one that fought first, and is taken once.
        /// The two boards, in any order: in Danse de la victoire both cards were on the same one.
        /// </summary>
        void AfterAttack(IReadOnlyList<IInGameInvocationCard> fighters, IReadOnlyList<IInGameInvocationCard> enemies,
            IPlayerCardCollection side, IPlayerCardCollection other);

        /// <summary>The card is in the yellow bin of its owner (called from the yellow bin event).</summary>
        void OnSentToYellowBin(IInGameInvocationCard card, IPlayerCardCollection owner, IPlayerCardCollection opponent, object canvas);

        /// <summary>
        /// A turn of <paramref name="currentPlayer"/> starts: the cards of its board that act again (Bébé Terreur-Nocturne),
        /// and the cards of both boards that stay one turn (Papy Grenier).
        /// </summary>
        void OnTurnStart(IPlayerCardCollection currentPlayer, IPlayerCardCollection opponent, object canvas);

        /// <summary>A turn of <paramref name="currentPlayer"/> ends: the invocations of both boards that stay one turn go to the yellow bin (Papy Grenier).</summary>
        void OnTurnEnd(IPlayerCardCollection currentPlayer, IPlayerCardCollection opponent, object canvas);

        /// <summary>The invocations of both boards that cannot stay without another card go to the yellow bin.</summary>
        void SendAwayWhatCannotStay(IPlayerCardCollection currentPlayer, IPlayerCardCollection opponent);

        /// <summary>True when the card has an "Action spéciale".</summary>
        bool HasAction(IInGameInvocationCard card);

        /// <summary>True when the "Action spéciale" of the card can be used now.</summary>
        bool CanUseAction(IInGameInvocationCard card, IPlayerCardCollection owner, IPlayerCardCollection opponent);

        /// <summary>Uses the "Action spéciale" of the card.</summary>
        void UseAction(IInGameInvocationCard card, IPlayerCardCollection owner, IPlayerCardCollection opponent, object canvas);
    }
}
