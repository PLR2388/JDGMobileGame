using System.Collections.Generic;
using System.Linq;
using JDG.Application.Cards;
using JDG.Domain.Events;

namespace JDG.Application.Abilities.Contre
{
    /// <summary>
    /// Shared helpers for Contre abilities so each effect stays small and reads like its rules text.
    /// </summary>
    internal static class ContreOps
    {
        public const int MaxFieldInvocations = 4;

        /// <summary>The strongest (highest ATK) invocation on a collection's field, or null.</summary>
        public static IInGameInvocationCard Strongest(IPlayerCardCollection cards)
            => cards.InvocationCards.OrderByDescending(i => i.Attack).FirstOrDefault();

        /// <summary>The most recently added invocation on a collection's field, or null.</summary>
        public static IInGameInvocationCard LastSummoned(IPlayerCardCollection cards)
        {
            var list = cards.InvocationCards;
            return list.Count > 0 ? list[list.Count - 1] : null;
        }

        /// <summary>Blocks every invocation on a field from attacking (cancels the attack phase).</summary>
        public static void BlockAllAttacks(IPlayerCardCollection cards)
        {
            foreach (var invocation in cards.InvocationCards.ToList())
            {
                invocation.BlockAttack();
            }
        }

        /// <summary>Invocation cards currently in a collection's graveyard, most recent last.</summary>
        public static List<IInGameInvocationCard> GraveyardInvocations(IPlayerCardCollection cards)
            => cards.GraveyardCards.OfType<IInGameInvocationCard>().ToList();

        /// <summary>Whether a field has room for another invocation.</summary>
        public static bool HasFieldRoom(IPlayerCardCollection cards)
            => cards.InvocationCards.Count < MaxFieldInvocations;

        /// <summary>The Contre card this one answers, or null. It has left the hand of the opponent and has not acted.</summary>
        public static IInGameCard AnsweredContre(ContreAbilityContext c)
            => c.Trigger.Kind == ContreTrigger.ContrePlayed ? c.Trigger.PlayedCard as IInGameCard : null;

        /// <summary>True when the card is played in answer to a declared (not yet resolved) attack.</summary>
        public static bool IsDeclaredAttack(ContreAbilityContext c) => c.Trigger.Kind == ContreTrigger.AttackDeclared;

        /// <summary>The attacking invocation: trigger info first, else the strongest opposing invocation (legacy).</summary>
        public static IInGameInvocationCard AttackerOf(ContreAbilityContext c)
            => c.Trigger.Attacker as IInGameInvocationCard ?? Strongest(c.OpponentCards);

        /// <summary>Cancels the interrupted attack when a pending seam exists, else blocks every attacker (legacy).</summary>
        public static void CancelAttack(ContreAbilityContext c)
        {
            if (c.Pending != null) c.Pending.Cancel();
            else BlockAllAttacks(c.OpponentCards);
        }

        /// <summary>The attacking invocation while it is still on the opponent's board, else null.</summary>
        public static IInGameInvocationCard AttackerInPlay(ContreAbilityContext c)
        {
            var attacker = AttackerOf(c);
            return c.OpponentCards.InvocationCards.FirstOrDefault(i => ReferenceEquals(i, attacker));
        }

        /// <summary>The attacked invocation while it is still on its board, else null. Outside an attack, the last summoned.</summary>
        public static IInGameInvocationCard TargetInPlay(ContreAbilityContext c)
        {
            var target = c.Trigger.Target ?? LastSummoned(c.OwnerCards);
            return c.OwnerCards.InvocationCards.FirstOrDefault(i => ReferenceEquals(i, target));
        }

        /// <summary>The invocations of a hand.</summary>
        public static List<IInGameInvocationCard> HandInvocations(IPlayerCardCollection cards)
            => cards.HandCards.OfType<IInGameInvocationCard>().ToList();

        /// <summary>The card the player chose when it is one of the choices, else the automatic one.</summary>
        public static IInGameCard ChosenOr(ContreAbilityContext c, IReadOnlyList<IInGameCard> choices, IInGameCard automatic)
            => choices.FirstOrDefault(card => IsChosen(c, card)) ?? automatic;

        public static bool IsChosen(ContreAbilityContext c, IInGameCard card)
            => c.ChosenCards.Any(chosen => ReferenceEquals(chosen, card));

        /// <summary>The card the opponent is playing, or null: still in their hand, or the Contre card this one answers.</summary>
        public static IInGameCard PlayedCard(ContreAbilityContext c)
            => c.Trigger.Kind == ContreTrigger.CardPlayed ? c.Trigger.PlayedCard as IInGameCard : AnsweredContre(c);

        /// <summary>The card being played goes to the yellow bin of its owner and does not act.</summary>
        public static ContreAbilityResult DestroyPlayedCard(ContreAbilityContext c)
        {
            var played = PlayedCard(c);
            if (played != null && ReferenceEquals(played, AnsweredContre(c)))
            {
                c.OpponentCards.AddToGraveyard(played); // the pending action is the one that Contre card answered: not cancelled
                return ContreAbilityResult.Success($"Cancelled {played.Title}.");
            }

            if (played == null) return ContreAbilityResult.Failure("No card is being played.");
            c.Board.SendToYellowBin(played);
            c.Pending?.Cancel();
            return ContreAbilityResult.Success($"Cancelled {played.Title}.");
        }

        /// <summary>The attacker that destroyed its target, while it is still on the opponent's board, else null.</summary>
        public static IInGameInvocationCard Winner(ContreAbilityContext c)
            => c.Trigger.TargetDestroyed
                ? c.OpponentCards.InvocationCards.FirstOrDefault(i => ReferenceEquals(i, c.Trigger.Attacker))
                : null;

        /// <summary>Whether a card is on one of the two boards, an equipment on its invocation included.</summary>
        public static bool IsOnBoard(ContreAbilityContext c, IInGameCard card)
            => card != null && new IPlayerCardCollection[] { c.OwnerCards, c.OpponentCards }.Any(side =>
                side.InvocationCards.Any(i => ReferenceEquals(i, card) || ReferenceEquals(i.EquipmentCard, card))
                || side.EffectCards.Any(e => ReferenceEquals(e, card))
                || ReferenceEquals(side.FieldCard, card));

        /// <summary>Special summon: neither its conditions nor its bonus effect.</summary>
        public static void SpecialSummon(IPlayerCardCollectionMutable cards, IInGameInvocationCard invocation)
        {
            cards.AddToField(invocation);
            invocation.UnblockAttack(); // it comes in the turn of the other player: its next turn is not its turn of invocation (Cicatrice maudite)
        }

        public static void SummonFromGraveyard(IPlayerCardCollectionMutable cards, IInGameInvocationCard invocation)
        {
            cards.RemoveFromGraveyard(invocation);
            SpecialSummon(cards, invocation);
        }

        /// <summary>The cards of the hand without the Contre card being played, nor the card its player is putting down.</summary>
        public static List<IInGameCard> DiscardChoices(ContreAbilityContext c)
            => c.OwnerCards.HandCards.Where(h => !ReferenceEquals(h, c.ContreCard) && !ReferenceEquals(h, c.Trigger.CardBeingPlayed)).ToList();

        /// <summary>The card to discard: the chosen one, or null when it has left the hand. The first one when none was chosen.</summary>
        public static IInGameCard DiscardCandidate(ContreAbilityContext c)
            => DiscardChoices(c).FirstOrDefault(h => c.ChosenCards.Count == 0 || IsChosen(c, h));
    }
}
