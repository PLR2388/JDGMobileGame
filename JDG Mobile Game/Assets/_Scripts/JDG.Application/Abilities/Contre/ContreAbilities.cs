using System.Collections.Generic;
using System.Linq;
using JDG.Application.Cards;
using JDG.Domain;
using JDG.Domain.Enums;
using JDG.Domain.Events;

namespace JDG.Application.Abilities.Contre
{
    // ============================================================================
    // Concrete Contre (counter) abilities - one per playable Contre card.
    //
    // Each card acts on what it answers, read in the trigger: the declared attack before its damage and the card being
    // played before it acts, both through the pending action (cancel, redirect, end of the phase); the fight that was
    // won, the invocation that died or the life lost after the fact. Cards move through IContreBoard.
    // ============================================================================

    /// <summary>"Assist' !" - Swap the attacked invocation for an invocation of your hand, which takes the attack.</summary>
    public sealed class AssistAbility : IContreChoiceAbility
    {
        public ContreAbilityName Name => ContreAbilityName.Assist;
        public string Description => "Swap one of your field invocations for an invocation in your hand.";

        public IReadOnlyList<IInGameCard> Choices(ContreAbilityContext c) => ContreOps.HandInvocations(c.OwnerCards);

        public bool CanActivate(ContreAbilityContext c)
            => ContreOps.TargetInPlay(c) != null
               && Choices(c).Count > 0
               && (!ContreOps.IsDeclaredAttack(c) || !c.Trigger.IsDirect);

        public ContreAbilityResult Execute(ContreAbilityContext c)
        {
            var leaving = ContreOps.TargetInPlay(c);
            var choices = Choices(c);
            if (leaving == null || !(ContreOps.ChosenOr(c, choices, choices.FirstOrDefault()) is IInGameInvocationCard incoming))
                return ContreAbilityResult.Failure("No invocation available to swap.");

            c.Board.ReturnToHand(leaving);
            c.OwnerCards.RemoveFromHand(incoming);
            c.Board.SpecialSummon(c.Owner, incoming);
            if (ContreOps.IsDeclaredAttack(c)) c.Pending?.Redirect(incoming);
            return ContreAbilityResult.Success($"Swapped {leaving.Title} for {incoming.Title}.");
        }
    }

    /// <summary>"Canard-signal" - Against a direct attack on an empty field, special summon a blocker from your hand or deck.</summary>
    public sealed class CanardSignalAbility : IContreChoiceAbility
    {
        public ContreAbilityName Name => ContreAbilityName.CanardSignal;
        public string Description => "With an empty field, special summon an invocation from your hand or deck to block.";

        public IReadOnlyList<IInGameCard> Choices(ContreAbilityContext c)
            => ContreOps.HandInvocations(c.OwnerCards).Concat(c.Board.DeckInvocations(c.Owner)).ToList();

        public bool CanActivate(ContreAbilityContext c)
            => c.OwnerCards.InvocationCards.Count == 0
               && (!ContreOps.IsDeclaredAttack(c) || c.Trigger.IsDirect)
               && Choices(c).Count > 0;

        public ContreAbilityResult Execute(ContreAbilityContext c)
        {
            var choices = Choices(c);
            if (!(ContreOps.ChosenOr(c, choices, choices.FirstOrDefault()) is IInGameInvocationCard blocker))
                return ContreAbilityResult.Failure("No invocation available to summon.");

            if (!c.OwnerCards.RemoveFromHand(blocker))
            {
                c.OwnerCards.RemoveFromDeck(blocker);
                c.Board.ShuffleDeck(c.Owner);
            }
            c.Board.SpecialSummon(c.Owner, blocker);
            if (ContreOps.IsDeclaredAttack(c)) c.Pending?.Redirect(blocker); // the blocker takes the hit
            return ContreAbilityResult.Success($"Special summoned {blocker.Title}.");
        }
    }

    /// <summary>"Cependant !" - Add twice the life just lost to your life.</summary>
    public sealed class CependantAbility : IContreAbility
    {
        public ContreAbilityName Name => ContreAbilityName.Cependant;
        public string Description => "Gain twice the life points you just lost.";

        // Not on the last life points: only Sauvegarde effacée, which cancels the damage, can save the duel
        public bool CanActivate(ContreAbilityContext c) => c.Trigger.Damage > 0f && !c.Trigger.IsLethal;

        public ContreAbilityResult Execute(ContreAbilityContext c)
        {
            var damage = c.Trigger.Damage;
            if (damage <= 0f) return ContreAbilityResult.Failure("No life was lost.");
            // The loss is already subtracted, as the card says
            c.PlayerService.ChangeHealth(c.Owner, 2f * damage);
            return ContreAbilityResult.Success($"Gained {2f * damage} life (double the {damage} lost).");
        }
    }

    /// <summary>"Claquement de doigts" - Cancel an opponent Contre card, sending it to the graveyard.</summary>
    public sealed class ClaquementDeDoigtsAbility : IContreAbility
    {
        public ContreAbilityName Name => ContreAbilityName.ClaquementDeDoigts;
        public string Description => "Cancel an opponent Contre card and send it to the graveyard.";

        public bool CanActivate(ContreAbilityContext c) => ContreOps.AnsweredContre(c) != null;

        public ContreAbilityResult Execute(ContreAbilityContext c) => ContreOps.DestroyPlayedCard(c);
    }

    /// <summary>"Classe de Segpa" - Cancel the attack and end the opponent's attack phase.</summary>
    public sealed class ClasseDeSegpaAbility : IContreAbility
    {
        public ContreAbilityName Name => ContreAbilityName.ClasseDeSegpa;
        public string Description => "Cancel the current attack and end the opponent's attack phase.";

        public bool CanActivate(ContreAbilityContext c)
            => ContreOps.IsDeclaredAttack(c) || c.OpponentCards.InvocationCards.Count > 0;

        public ContreAbilityResult Execute(ContreAbilityContext c)
        {
            c.Pending?.Cancel();
            c.Pending?.EndPhase();
            ContreOps.BlockAllAttacks(c.OpponentCards);
            return ContreAbilityResult.Success("Opponent attack phase ended.");
        }
    }

    /// <summary>"Clochette de 10 grammes" - The invocation with a bonus effect that the opponent plays goes to the yellow bin.</summary>
    public sealed class ClochetteDe10GrammesAbility : IContreAbility
    {
        public ContreAbilityName Name => ContreAbilityName.ClochetteDe10Grammes;
        public string Description => "Send the invocation with a bonus effect being played to the graveyard.";

        // The ability that does nothing, and what the texts call conditions: the sacrifice to invoke the card and the card
        // it needs to stay ("ne peut être invoquée et subsister que si...")
        private static readonly HashSet<AbilityName> NotABonus = new HashSet<AbilityName>
        {
            AbilityName.Default,
            AbilityName.SacrificeArchibaldVonGrenier,
            AbilityName.SacrificeBenzaieJeune,
            AbilityName.SacrificeJoueurDuGrenier,
            AbilityName.SacrificeSebDuGrenier,
            AbilityName.SacrificeGranolax,
            AbilityName.SacrificeClicheRaciste,
            AbilityName.Sacrifice3Atk3Def,
            AbilityName.SacrificeDeveloper3Atk3Def,
            AbilityName.SacrificeHardCorner3Atk3Def,
            AbilityName.SacrificeWizard,
            AbilityName.Sacrifice2Japan,
            AbilityName.Sacrifice2Incarnation,
            AbilityName.CantLiveWithoutBenzaieOrBenzaieJeune,
            AbilityName.CantLiveWithoutJDG,
            AbilityName.CantLiveWithoutGranolaxOrMechaGranolax,
            AbilityName.CantLiveWithoutComics,
            AbilityName.CantLiveWithoutHuman,
            AbilityName.CantLiveWithoutJapon
        };

        public bool CanActivate(ContreAbilityContext c)
            => ContreOps.PlayedCard(c) is IInGameInvocationCard played && HasBonusEffect(played);

        // Mecha-Granolax: no ability names its immunity to the effect cards
        private static bool HasBonusEffect(IInGameInvocationCard card)
            => !card.IsAffectedByEffectCard
               || card.Abilities?.Any(each => !(each is IAbility ability && NotABonus.Contains(ability.Name))) == true;

        public ContreAbilityResult Execute(ContreAbilityContext c) => ContreOps.DestroyPlayedCard(c);
    }

    /// <summary>"Crotte de nez" - The opponent loses 3 life per invocation they summoned this turn, the one being played included.</summary>
    public sealed class CrotteDeNezAbility : IContreAbility
    {
        public ContreAbilityName Name => ContreAbilityName.CrotteDeNez;
        public string Description => "Deal 3 damage to the opponent for each invocation they summoned this turn.";

        public bool CanActivate(ContreAbilityContext c) => Summoned(c) > 0;

        public ContreAbilityResult Execute(ContreAbilityContext c)
        {
            var count = Summoned(c);
            if (count <= 0) return ContreAbilityResult.Failure("Opponent summoned nothing this turn.");
            var damage = 3 * count;
            c.Board.LoseLife(c.Opponent, damage);
            return ContreAbilityResult.Success($"Dealt {damage} damage ({count} x 3).");
        }

        // The invocation being played is counted once it is on the board: not yet
        private static int Summoned(ContreAbilityContext c)
            => c.Reaction.InvocationsSummonedThisTurn(c.Opponent) + (ContreOps.PlayedCard(c) is IInGameInvocationCard ? 1 : 0);
    }

    /// <summary>"Danse de la victoire" - The invocation that won the fight attacks each other invocation of its own board.</summary>
    public sealed class DanseDeLaVictoireAbility : IContreAbility
    {
        public ContreAbilityName Name => ContreAbilityName.DanseDeLaVictoire;
        public string Description => "The invocation that destroyed yours attacks each of its allies.";

        public bool CanActivate(ContreAbilityContext c)
            => ContreOps.Winner(c) != null && c.OpponentCards.InvocationCards.Count >= 2;

        public ContreAbilityResult Execute(ContreAbilityContext c)
        {
            var winner = ContreOps.Winner(c);
            if (winner == null) return ContreAbilityResult.Failure("The attacker is not on its board any more.");

            c.Board.StrikeAllies(winner);
            return ContreAbilityResult.Success($"{winner.Title} attacked its allies.");
        }
    }

    /// <summary>"Hitbox buguée" - Cancel the attack and reflect the attacker's ATK directly to the opponent's life.</summary>
    public sealed class HitboxBugueeAbility : IContreAbility
    {
        public ContreAbilityName Name => ContreAbilityName.HitboxBuguee;
        public string Description => "Cancel the attack and subtract the attacker's ATK from the opponent's life.";

        public bool CanActivate(ContreAbilityContext c)
            => ContreOps.IsDeclaredAttack(c) || c.OpponentCards.InvocationCards.Count > 0 || c.Reaction.DamageTakenThisTurn(c.Owner) > 0f;

        public ContreAbilityResult Execute(ContreAbilityContext c)
        {
            var attacker = ContreOps.AttackerOf(c);
            var atk = attacker?.Attack ?? c.Reaction.DamageTakenThisTurn(c.Owner);
            if (attacker == null && atk <= 0f) return ContreAbilityResult.Failure("No attack to reflect.");
            ContreOps.CancelAttack(c); // an attack of 0 star is cancelled too
            if (atk > 0f) c.Board.LoseLife(c.Opponent, atk);
            return ContreAbilityResult.Success($"Cancelled the attack and reflected {atk} damage.");
        }
    }

    /// <summary>"Injonction du tribunal" - Discard a card to cancel the shiny (collector) card that the opponent plays.</summary>
    public sealed class InjonctionDuTribunalAbility : IContreChoiceAbility
    {
        public ContreAbilityName Name => ContreAbilityName.InjonctionDuTribunal;
        public string Description => "Discard a card to cancel the shiny card being played and send it to the graveyard.";

        public IReadOnlyList<IInGameCard> Choices(ContreAbilityContext c) => ContreOps.DiscardChoices(c);

        public bool CanActivate(ContreAbilityContext c)
            => ContreOps.PlayedCard(c)?.Collector == true && ContreOps.DiscardCandidate(c) != null;

        public ContreAbilityResult Execute(ContreAbilityContext c)
        {
            var discard = ContreOps.DiscardCandidate(c);
            if (discard == null) return ContreAbilityResult.Failure("No card in hand to discard.");

            c.Board.SendToYellowBin(discard);
            return ContreOps.DestroyPlayedCard(c);
        }
    }

    /// <summary>"Kenavo !" - One of your invocations attacks the attacker first; if the attacker dies, its attack is cancelled.</summary>
    public sealed class KenavoAbility : IContreChoiceAbility
    {
        public ContreAbilityName Name => ContreAbilityName.Kenavo;
        public string Description => "Attack first with your invocation; destroy the attacker if you can, cancelling its attack.";

        public IReadOnlyList<IInGameCard> Choices(ContreAbilityContext c)
            => c.OwnerCards.InvocationCards.Where(i => c.Board.AttackTargets(i).Count > 0).ToList();

        public IReadOnlyList<IInGameCard> NextChoices(ContreAbilityContext c)
            => Striker(c) is { } striker ? c.Board.AttackTargets(striker) : System.Array.Empty<IInGameCard>();

        public bool CanActivate(ContreAbilityContext c)
            => Choices(c).Count > 0 && ContreOps.AttackerInPlay(c) != null
               && (!ContreOps.IsDeclaredAttack(c) || !c.Trigger.IsDirect);

        public ContreAbilityResult Execute(ContreAbilityContext c)
        {
            var attacker = ContreOps.AttackerInPlay(c);
            var striker = Striker(c);
            if (attacker == null || striker == null) return ContreAbilityResult.Failure("Missing invocation for the exchange.");

            var target = Target(c);
            // Of several, the one its player chose (ContreCardResolutionService asks), which nobody protects in turn; nobody to
            // ask, the one with the most defence
            target = c.Protector ?? c.Board.Protectors(target).OrderByDescending(i => i.Defense).FirstOrDefault() ?? target;
            c.Board.Strike(striker, target);
            if (c.OpponentCards.InvocationCards.Contains(attacker)) // the suspended attack goes on
                return ContreAbilityResult.Success($"{striker.Title} attacked {target.Title}; the attack of {attacker.Title} goes on.");

            ContreOps.CancelAttack(c);
            return ContreAbilityResult.Success($"{striker.Title} attacked {target.Title}; {attacker.Title} is destroyed, attack cancelled.");
        }

        /// <summary>What the invocation chosen aims at. Only when the card can act.</summary>
        public IInGameInvocationCard Target(ContreAbilityContext c)
        {
            var targets = c.Board.AttackTargets(Striker(c));
            return (IInGameInvocationCard)ContreOps.ChosenOr(c, targets,
                targets.FirstOrDefault(i => ReferenceEquals(i, ContreOps.AttackerInPlay(c))) ?? targets[0]);
        }

        private IInGameInvocationCard Striker(ContreAbilityContext c)
        {
            var choices = Choices(c);
            var automatic = choices.FirstOrDefault(i => ReferenceEquals(i, ContreOps.TargetInPlay(c)))
                ?? choices.Cast<IInGameInvocationCard>().OrderByDescending(i => i.Attack).FirstOrDefault();
            return ContreOps.ChosenOr(c, choices, automatic) as IInGameInvocationCard;
        }
    }

    /// <summary>"Le cancer" - The invocation that the opponent plays, or special summons with another card, goes to the yellow bin.</summary>
    public sealed class LeCancerAbility : IContreAbility
    {
        public ContreAbilityName Name => ContreAbilityName.LeCancer;
        public string Description => "Send the invocation being played to the graveyard.";

        public bool CanActivate(ContreAbilityContext c)
            => ContreOps.PlayedCard(c) is IInGameInvocationCard || SpecialSummoned(c) != null;

        public ContreAbilityResult Execute(ContreAbilityContext c)
        {
            var summoned = SpecialSummoned(c);
            if (summoned == null) return ContreOps.DestroyPlayedCard(c);
            c.Board.SendToYellowBin(summoned);
            return ContreAbilityResult.Success($"Sent {summoned.Title} to the yellow bin.");
        }

        // Another card has already put it on the board: there is no action to cancel
        private static IInGameInvocationCard SpecialSummoned(ContreAbilityContext c)
            => c.Trigger.Kind == ContreTrigger.SpecialSummon
                ? c.OpponentCards.InvocationCards.FirstOrDefault(i => ReferenceEquals(i, c.Trigger.Target))
                : null;
    }

    /// <summary>"Le triple dwa" - Special summon up to three of your invocations sent to the yellow bin during this turn.</summary>
    public sealed class LeTripleDwaAbility : IContreChoiceAbility
    {
        public ContreAbilityName Name => ContreAbilityName.LeTripleDwa;
        public string Description => "Special summon up to 3 of your invocations sent to the graveyard this turn.";

        /// <summary>The invocations of the player that died this turn and are still in the yellow bin, last one first.</summary>
        public IReadOnlyList<IInGameCard> Choices(ContreAbilityContext c)
        {
            var bin = ContreOps.GraveyardInvocations(c.OwnerCards);
            return c.Reaction.InvocationsDiedThisTurn(c.Owner).Reverse().Distinct().Where(bin.Contains).ToList();
        }

        public int ChoiceCount(ContreAbilityContext c)
            => System.Math.Min(3, ContreOps.MaxFieldInvocations - c.OwnerCards.InvocationCards.Count);

        public bool CanActivate(ContreAbilityContext c) => ChoiceCount(c) > 0 && Choices(c).Count > 0;

        public ContreAbilityResult Execute(ContreAbilityContext c)
        {
            var choices = Choices(c);
            var chosen = choices.Where(card => ContreOps.IsChosen(c, card)).ToList();
            var toRevive = (chosen.Count > 0 ? chosen : choices).Take(ChoiceCount(c)).Cast<IInGameInvocationCard>().ToList();
            if (toRevive.Count == 0) return ContreAbilityResult.Failure("Nothing to revive.");

            foreach (var invocation in toRevive)
                ContreOps.SummonFromGraveyard(c, invocation);
            return ContreAbilityResult.Success($"Special summoned {toRevive.Count} invocation(s) from the graveyard.");
        }
    }

    /// <summary>"Mauvaise traduction" - The effect card that the opponent plays is cancelled and goes to the yellow bin.</summary>
    public sealed class MauvaiseTraductionAbility : IContreAbility
    {
        public ContreAbilityName Name => ContreAbilityName.MauvaiseTraduction;
        public string Description => "Cancel the Effect card being played and send it to the graveyard.";

        public bool CanActivate(ContreAbilityContext c) => ContreOps.PlayedCard(c) is IInGameEffectCard;

        public ContreAbilityResult Execute(ContreAbilityContext c) => ContreOps.DestroyPlayedCard(c);
    }

    /// <summary>"Repop" - The invocation that was just sent to your yellow bin comes back on the board.</summary>
    public sealed class RepopAbility : IContreAbility
    {
        public ContreAbilityName Name => ContreAbilityName.Repop;
        public string Description => "Immediately special summon the invocation that was just sent to your graveyard.";

        public bool CanActivate(ContreAbilityContext c) => ContreOps.HasFieldRoom(c.OwnerCards) && Dead(c) != null;

        public ContreAbilityResult Execute(ContreAbilityContext c)
        {
            var target = Dead(c);
            if (target == null) return ContreAbilityResult.Failure("The invocation is not in the graveyard any more.");
            ContreOps.SummonFromGraveyard(c, target);
            return ContreAbilityResult.Success($"Re-summoned {target.Title}.");
        }

        // It may have left the yellow bin by itself (Jean-Marc Soul)
        private static IInGameInvocationCard Dead(ContreAbilityContext c)
            => ContreOps.GraveyardInvocations(c.OwnerCards).FirstOrDefault(i => ReferenceEquals(i, c.Trigger.Target));
    }

    /// <summary>"Revers du droit" - Cancel the attack; the attacker receives an attack of twice its own ATK.</summary>
    public sealed class ReversDuDroitAbility : IContreAbility
    {
        public ContreAbilityName Name => ContreAbilityName.ReversDuDroit;
        public string Description => "Cancel the attack and send twice its power back to the attacking invocation.";

        public bool CanActivate(ContreAbilityContext c) => ContreOps.AttackerInPlay(c) != null;

        public ContreAbilityResult Execute(ContreAbilityContext c)
        {
            var attacker = ContreOps.AttackerInPlay(c);
            if (attacker == null) return ContreAbilityResult.Failure("No attack to reflect.");

            ContreOps.CancelAttack(c);
            var difference = 2f * attacker.Attack - attacker.Defense; // before the yellow bin, which gives the base stars back
            if (difference < 0f) return ContreAbilityResult.Success($"{attacker.Title} resisted its own attack ({difference}).");

            // The effect of a Contre card: it also destroys an invocation that no other invocation can destroy
            var before = c.OpponentCards.InvocationCards.Count;
            c.Board.SendToYellowBin(attacker);
            var destroyed = c.OpponentCards.InvocationCards.Count < before; // else its equipment left in its place
            if (destroyed && difference > 0f) c.Board.LoseLife(c.Opponent, difference);
            return ContreAbilityResult.Success($"Sent its attack back to {attacker.Title} ({difference}).");
        }
    }

    /// <summary>"Salut métalleux" - Cancel the attack; the attacker is yours until the end of your next turn. Not without a free slot for it.</summary>
    public sealed class SalutMetalleuxAbility : IContreAbility
    {
        public ContreAbilityName Name => ContreAbilityName.SalutMetalleux;
        public string Description => "Cancel the attack and take control of the attacking invocation.";

        public bool CanActivate(ContreAbilityContext c)
            => ContreOps.AttackerInPlay(c) != null && ContreOps.HasFieldRoom(c.OwnerCards)
               && (!ContreOps.IsDeclaredAttack(c) || !c.Trigger.IsDirect);

        public ContreAbilityResult Execute(ContreAbilityContext c)
        {
            var attacker = ContreOps.AttackerInPlay(c);
            if (attacker == null) return ContreAbilityResult.Failure("No opponent invocation to seize.");

            ContreOps.CancelAttack(c);
            c.Board.TakeControl(attacker, c.Owner);
            return ContreAbilityResult.Success($"Took control of {attacker.Title}.");
        }
    }

    /// <summary>"Sauvegarde effacée" - Give back the life just lost and send everything the opponent played this turn to the yellow bin.</summary>
    public sealed class SauvegardeEffaceeAbility : IContreAbility
    {
        public ContreAbilityName Name => ContreAbilityName.SauvegardeEffacee;
        public string Description => "Refund the life just lost and graveyard every card the opponent played this turn.";

        public bool CanActivate(ContreAbilityContext c) => c.Trigger.Damage > 0f;

        public ContreAbilityResult Execute(ContreAbilityContext c)
        {
            var damage = c.Trigger.Damage;
            if (damage <= 0f) return ContreAbilityResult.Failure("No life was lost.");
            c.PlayerService.ChangeHealth(c.Owner, damage);

            // The equipment first: a Turbo Cradozaure played this turn must not save the invocation that wears it. Then the effect
            // cards: Attaque de la tour Eiffel must not send away an older invocation with the one of this turn
            var played = c.Reaction.CardsPlayedThisTurn(c.Opponent)
                .OrderBy(each => each.CardType == CardType.Equipment ? 0 : each.CardType == CardType.Effect ? 1 : 2)
                .Select(each => each.Card)
                .Distinct() // put down, then brought back by another card: one that a Turbo Cradozaure saves is not sent again
                .ToList();
            var removed = 0;
            foreach (var card in played)
            {
                if (!ContreOps.IsOnBoard(c, card)) continue; // back in a hand, or gone with another one
                c.Board.SendToYellowBin(card);
                removed++;
            }
            return ContreAbilityResult.Success($"Refunded {damage} life and graveyarded {removed} card(s).");
        }
    }

    /// <summary>"Slime" - The card that the opponent plays is cancelled: it stays in their hand, not to be played before the next turn.</summary>
    public sealed class SlimeAbility : IContreAbility
    {
        public ContreAbilityName Name => ContreAbilityName.Slime;
        public string Description => "Cancel the card being played; it cannot be played again before the next turn.";

        public bool CanActivate(ContreAbilityContext c) => ContreOps.PlayedCard(c) != null;

        public ContreAbilityResult Execute(ContreAbilityContext c)
        {
            var played = ContreOps.PlayedCard(c);
            if (played == null) return ContreAbilityResult.Failure("No card is being played.");

            c.Board.ForbidPlayThisTurn(played);
            if (ContreOps.AnsweredContre(c) != null) c.OpponentCards.AddToHand(played);
            else c.Pending?.Cancel(); // it has not left the hand
            return ContreAbilityResult.Success($"{played.Title} stays in the hand.");
        }
    }

    /// <summary>"Steelbook vide" - Cancel an opponent Contre card and shuffle it back into their deck.</summary>
    public sealed class SteelbookVideAbility : IContreAbility
    {
        public ContreAbilityName Name => ContreAbilityName.SteelbookVide;
        public string Description => "Cancel an opponent Contre card and return it to their deck.";

        public bool CanActivate(ContreAbilityContext c) => ContreOps.AnsweredContre(c) != null;

        public ContreAbilityResult Execute(ContreAbilityContext c)
        {
            var contre = ContreOps.AnsweredContre(c);
            if (contre == null) return ContreAbilityResult.Failure("There is no Contre card to cancel.");
            c.OpponentCards.AddToDeck(contre);
            c.Board.ShuffleDeck(c.Opponent);
            return ContreAbilityResult.Success($"Returned {contre.Title} to the deck.");
        }
    }

    /// <summary>"Écran de fin nul" - The invocation that won the fight never attacks again in this duel.</summary>
    public sealed class EcranDeFinNulAbility : IContreAbility
    {
        public ContreAbilityName Name => ContreAbilityName.EcranDeFinNul;
        public string Description => "The invocation that destroyed yours cannot attack for the rest of the duel.";

        public bool CanActivate(ContreAbilityContext c) => ContreOps.Winner(c) != null;

        public ContreAbilityResult Execute(ContreAbilityContext c)
        {
            var winner = ContreOps.Winner(c);
            if (winner == null) return ContreAbilityResult.Failure("The attacker is not on its board any more.");
            c.Board.LockAttackForDuel(winner);
            return ContreAbilityResult.Success($"{winner.Title} can no longer attack.");
        }
    }

    /// <summary>"Étouffé sous les jeux de merde" - Discard a card to cancel the attack and destroy the attacker.</summary>
    public sealed class EtouffeSousLesJeuxDeMerdeAbility : IContreChoiceAbility
    {
        public ContreAbilityName Name => ContreAbilityName.EtouffeSousLesJeuxDeMerde;
        public string Description => "Discard a card to cancel the attack and send the attacker to the graveyard.";

        public IReadOnlyList<IInGameCard> Choices(ContreAbilityContext c) => ContreOps.DiscardChoices(c);

        public bool CanActivate(ContreAbilityContext c)
            => ContreOps.DiscardCandidate(c) != null && ContreOps.AttackerInPlay(c) != null;

        public ContreAbilityResult Execute(ContreAbilityContext c)
        {
            var discard = ContreOps.DiscardCandidate(c);
            var attacker = ContreOps.AttackerInPlay(c);
            if (discard == null || attacker == null) return ContreAbilityResult.Failure("Missing discard or target.");

            c.Board.SendToYellowBin(discard);
            c.Board.SendToYellowBin(attacker);
            ContreOps.CancelAttack(c);
            return ContreAbilityResult.Success($"Destroyed {attacker.Title} (discarded {discard.Title}).");
        }
    }
}
