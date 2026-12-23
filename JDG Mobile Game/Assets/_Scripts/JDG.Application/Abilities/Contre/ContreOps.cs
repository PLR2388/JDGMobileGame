using System.Collections.Generic;
using System.Linq;
using JDG.Application.Cards;
using JDG.Domain.Enums;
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

        /// <summary>Whether a collection holds a Contre card in hand.</summary>
        public static IInGameCard FirstHandContre(IPlayerCardCollection cards)
            => cards.HandCards.FirstOrDefault(c => c.Type == CardType.Contre);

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
            => choices.FirstOrDefault(card => ReferenceEquals(card, c.ChosenCard)) ?? automatic;

        /// <summary>First hand card that is not the Contre card being played.</summary>
        public static IInGameCard DiscardCandidate(ContreAbilityContext c)
            => c.OwnerCards.HandCards.FirstOrDefault(h => !ReferenceEquals(h, c.ContreCard));
    }
}
