using System.Collections.Generic;
using System.Linq;
using JDG.Application.Cards;
using JDG.Domain;
using JDG.Domain.Enums;

namespace JDG.Application.Abilities.Contre
{
    // ============================================================================
    // Concrete Contre (counter) abilities - one per playable Contre card.
    //
    // Fidelity note: the engine resolves combat synchronously (no interrupt window)
    // and has no per-turn action history beyond what ContreReactionTracker observes
    // from existing events. Each ability therefore resolves against current board
    // state at the moment the Contre card is played, using the reaction snapshot for
    // amounts (damage taken, invocations summoned, cards played this turn). Effects
    // that in the physical rules interrupt a specific in-flight attack instead target
    // the opponent's strongest / most recently summoned invocation, which is the
    // deterministic proxy for "the attacker". Every ability performs a real state
    // mutation - none are stubs.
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
            c.OwnerCards.AddToField(incoming); // special summon: neither its conditions nor its bonus effect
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
            c.OwnerCards.AddToField(blocker); // special summon: neither its conditions nor its bonus effect
            if (ContreOps.IsDeclaredAttack(c)) c.Pending?.Redirect(blocker); // the blocker takes the hit
            return ContreAbilityResult.Success($"Special summoned {blocker.Title}.");
        }
    }

    /// <summary>"Cependant !" - Refund the damage just taken and add double that amount to your life.</summary>
    public sealed class CependantAbility : IContreAbility
    {
        public ContreAbilityName Name => ContreAbilityName.Cependant;
        public string Description => "Regain double the life points you lost this turn.";

        public bool CanActivate(ContreAbilityContext c) => c.Reaction.DamageTakenThisTurn(c.Owner) > 0f;

        public ContreAbilityResult Execute(ContreAbilityContext c)
        {
            var damage = c.Reaction.DamageTakenThisTurn(c.Owner);
            if (damage <= 0f) return ContreAbilityResult.Failure("No damage was taken this turn.");
            // Damage was already subtracted; adding 2x yields a net gain equal to the damage taken.
            c.PlayerService.ChangeHealth(c.Owner, 2f * damage);
            return ContreAbilityResult.Success($"Gained {2f * damage} life (double the {damage} lost).");
        }
    }

    /// <summary>"Claquement de doigts" - Cancel an opponent Contre card, sending it to the graveyard.</summary>
    public sealed class ClaquementDeDoigtsAbility : IContreAbility
    {
        public ContreAbilityName Name => ContreAbilityName.ClaquementDeDoigts;
        public string Description => "Cancel an opponent Contre card and send it to the graveyard.";

        public bool CanActivate(ContreAbilityContext c) => ContreOps.FirstHandContre(c.OpponentCards) != null;

        public ContreAbilityResult Execute(ContreAbilityContext c)
        {
            var contre = ContreOps.FirstHandContre(c.OpponentCards);
            if (contre == null) return ContreAbilityResult.Failure("Opponent has no Contre card to cancel.");
            c.OpponentCards.RemoveFromHand(contre);
            c.OpponentCards.AddToGraveyard(contre);
            return ContreAbilityResult.Success($"Cancelled {contre.Title}.");
        }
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

    /// <summary>"Clochette de 10 grammes" - Destroy an invocation the opponent just summoned.</summary>
    public sealed class ClochetteDe10GrammesAbility : IContreAbility
    {
        public ContreAbilityName Name => ContreAbilityName.ClochetteDe10Grammes;
        public string Description => "Send a freshly summoned opponent invocation to the graveyard.";

        public bool CanActivate(ContreAbilityContext c)
            => c.Reaction.InvocationsSummonedThisTurn(c.Opponent) > 0 && c.OpponentCards.InvocationCards.Count > 0;

        public ContreAbilityResult Execute(ContreAbilityContext c)
        {
            var target = ContreOps.LastSummoned(c.OpponentCards);
            if (target == null) return ContreAbilityResult.Failure("No opponent invocation to destroy.");
            c.Board.SendToYellowBin(target);
            return ContreAbilityResult.Success($"Destroyed {target.Title}.");
        }
    }

    /// <summary>"Crotte de nez" - Deal 3 damage per invocation the opponent summoned this turn.</summary>
    public sealed class CrotteDeNezAbility : IContreAbility
    {
        public ContreAbilityName Name => ContreAbilityName.CrotteDeNez;
        public string Description => "Deal 3 damage to the opponent for each invocation they summoned this turn.";

        public bool CanActivate(ContreAbilityContext c) => c.Reaction.InvocationsSummonedThisTurn(c.Opponent) > 0;

        public ContreAbilityResult Execute(ContreAbilityContext c)
        {
            var count = c.Reaction.InvocationsSummonedThisTurn(c.Opponent);
            if (count <= 0) return ContreAbilityResult.Failure("Opponent summoned nothing this turn.");
            var damage = 3 * count;
            c.PlayerService.ChangeHealth(c.Opponent, -damage);
            return ContreAbilityResult.Success($"Dealt {damage} damage ({count} x 3).");
        }
    }

    /// <summary>"Danse de la victoire" - The winning invocation turns on its own allies, destroying them.</summary>
    public sealed class DanseDeLaVictoireAbility : IContreAbility
    {
        public ContreAbilityName Name => ContreAbilityName.DanseDeLaVictoire;
        public string Description => "The opponent's strongest invocation destroys all of its allies.";

        public bool CanActivate(ContreAbilityContext c) => c.OpponentCards.InvocationCards.Count >= 2;

        public ContreAbilityResult Execute(ContreAbilityContext c)
        {
            var winner = ContreOps.Strongest(c.OpponentCards);
            var victims = c.OpponentCards.InvocationCards.Where(i => !ReferenceEquals(i, winner)).ToList();
            if (victims.Count == 0) return ContreAbilityResult.Failure("No allied invocations to destroy.");
            foreach (var victim in victims)
                c.Board.SendToYellowBin(victim);
            return ContreAbilityResult.Success($"{winner?.Title} destroyed {victims.Count} of its allies.");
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
            if (atk <= 0f) return ContreAbilityResult.Failure("No attack to reflect.");
            ContreOps.CancelAttack(c);
            c.PlayerService.ChangeHealth(c.Opponent, -atk);
            return ContreAbilityResult.Success($"Cancelled the attack and reflected {atk} damage.");
        }
    }

    /// <summary>"Injonction du tribunal" - Discard a card to cancel an opponent shiny (collector) card.</summary>
    public sealed class InjonctionDuTribunalAbility : IContreAbility
    {
        public ContreAbilityName Name => ContreAbilityName.InjonctionDuTribunal;
        public string Description => "Discard a card to cancel and graveyard an opponent's shiny card.";

        public bool CanActivate(ContreAbilityContext c)
            => ContreOps.DiscardCandidate(c) != null && FindShiny(c.OpponentCards) != null;

        public ContreAbilityResult Execute(ContreAbilityContext c)
        {
            var shiny = FindShiny(c.OpponentCards);
            if (shiny == null) return ContreAbilityResult.Failure("Opponent has no shiny card to cancel.");
            var discard = ContreOps.DiscardCandidate(c);
            if (discard == null) return ContreAbilityResult.Failure("No card in hand to discard.");

            c.Board.SendToYellowBin(discard);
            c.Board.SendToYellowBin(shiny);
            return ContreAbilityResult.Success($"Cancelled shiny {shiny.Title} (discarded {discard.Title}).");
        }

        private static IInGameCard FindShiny(IPlayerCardCollection cards)
        {
            var onField = cards.InvocationCards.FirstOrDefault(i => i.Collector);
            if (onField != null) return onField;
            var effect = cards.EffectCards.FirstOrDefault(e => e.Collector);
            if (effect != null) return effect;
            return cards.HandCards.FirstOrDefault(h => h.Collector);
        }
    }

    /// <summary>"Kenavo !" - One of your invocations attacks the attacker first; if the attacker dies, its attack is cancelled.</summary>
    public sealed class KenavoAbility : IContreChoiceAbility
    {
        public ContreAbilityName Name => ContreAbilityName.Kenavo;
        public string Description => "Attack first with your invocation; destroy the attacker if you can, cancelling its attack.";

        public IReadOnlyList<IInGameCard> Choices(ContreAbilityContext c) => c.OwnerCards.InvocationCards;

        public bool CanActivate(ContreAbilityContext c)
            => c.OwnerCards.InvocationCards.Count > 0 && ContreOps.AttackerInPlay(c) != null
               && (!ContreOps.IsDeclaredAttack(c) || !c.Trigger.IsDirect);

        public ContreAbilityResult Execute(ContreAbilityContext c)
        {
            var attacker = ContreOps.AttackerInPlay(c);
            var automatic = ContreOps.TargetInPlay(c) ?? ContreOps.Strongest(c.OwnerCards);
            if (attacker == null || !(ContreOps.ChosenOr(c, Choices(c), automatic) is IInGameInvocationCard striker))
                return ContreAbilityResult.Failure("Missing invocation for the exchange.");

            var strike = c.Board.Strike(striker, attacker);
            if (!strike.DefenderDied) // the suspended attack goes on
                return ContreAbilityResult.Success($"{striker.Title} could not destroy {attacker.Title} ({strike.Difference}); the attack goes on.");

            ContreOps.CancelAttack(c);
            return ContreAbilityResult.Success($"{striker.Title} destroyed {attacker.Title} ({strike.Difference}); attack cancelled.");
        }
    }

    /// <summary>"Le cancer" - Destroy an invocation the opponent just summoned (special or normal).</summary>
    public sealed class LeCancerAbility : IContreAbility
    {
        public ContreAbilityName Name => ContreAbilityName.LeCancer;
        public string Description => "Send a freshly summoned opponent invocation to the graveyard.";

        public bool CanActivate(ContreAbilityContext c)
            => c.Reaction.InvocationsSummonedThisTurn(c.Opponent) > 0 && c.OpponentCards.InvocationCards.Count > 0;

        public ContreAbilityResult Execute(ContreAbilityContext c)
        {
            var target = ContreOps.LastSummoned(c.OpponentCards);
            if (target == null) return ContreAbilityResult.Failure("No opponent invocation to destroy.");
            c.Board.SendToYellowBin(target);
            return ContreAbilityResult.Success($"Destroyed {target.Title}.");
        }
    }

    /// <summary>"Le triple dwa" - Special summon up to three of your invocations back from the graveyard.</summary>
    public sealed class LeTripleDwaAbility : IContreAbility
    {
        public ContreAbilityName Name => ContreAbilityName.LeTripleDwa;
        public string Description => "Special summon up to 3 of your invocations from the graveyard.";

        public bool CanActivate(ContreAbilityContext c)
            => ContreOps.HasFieldRoom(c.OwnerCards) && ContreOps.GraveyardInvocations(c.OwnerCards).Count > 0;

        public ContreAbilityResult Execute(ContreAbilityContext c)
        {
            var room = ContreOps.MaxFieldInvocations - c.OwnerCards.InvocationCards.Count;
            var toRevive = ContreOps.GraveyardInvocations(c.OwnerCards)
                .AsEnumerable().Reverse()   // most recently buried first
                .Take(System.Math.Min(3, room))
                .ToList();
            if (toRevive.Count == 0) return ContreAbilityResult.Failure("Nothing to revive.");

            foreach (var invocation in toRevive)
            {
                c.OwnerCards.RemoveFromGraveyard(invocation);
                c.OwnerCards.AddToField(invocation);
            }
            return ContreAbilityResult.Success($"Special summoned {toRevive.Count} invocation(s) from the graveyard.");
        }
    }

    /// <summary>"Mauvaise traduction" - Cancel an opponent Effect card, sending it to the graveyard.</summary>
    public sealed class MauvaiseTraductionAbility : IContreAbility
    {
        public ContreAbilityName Name => ContreAbilityName.MauvaiseTraduction;
        public string Description => "Cancel an opponent Effect card and send it to the graveyard.";

        public bool CanActivate(ContreAbilityContext c) => c.OpponentCards.EffectCards.Count > 0;

        public ContreAbilityResult Execute(ContreAbilityContext c)
        {
            var effects = c.OpponentCards.EffectCards;
            var target = effects[effects.Count - 1];
            c.Board.SendToYellowBin(target);
            return ContreAbilityResult.Success($"Cancelled Effect card {target.Title}.");
        }
    }

    /// <summary>"Repop" - Re-summon one of your invocations the moment it hits the graveyard.</summary>
    public sealed class RepopAbility : IContreAbility
    {
        public ContreAbilityName Name => ContreAbilityName.Repop;
        public string Description => "Immediately special summon one of your invocations from the graveyard.";

        public bool CanActivate(ContreAbilityContext c)
            => ContreOps.HasFieldRoom(c.OwnerCards) && ContreOps.GraveyardInvocations(c.OwnerCards).Count > 0;

        public ContreAbilityResult Execute(ContreAbilityContext c)
        {
            var invocations = ContreOps.GraveyardInvocations(c.OwnerCards);
            if (invocations.Count == 0) return ContreAbilityResult.Failure("No invocation in the graveyard.");
            var target = invocations[invocations.Count - 1]; // most recently buried
            c.OwnerCards.RemoveFromGraveyard(target);
            c.OwnerCards.AddToField(target);
            return ContreAbilityResult.Success($"Re-summoned {target.Title}.");
        }
    }

    /// <summary>"Revers du droit" - Cancel the attack and reflect double the attacker's ATK to the opponent.</summary>
    public sealed class ReversDuDroitAbility : IContreAbility
    {
        public ContreAbilityName Name => ContreAbilityName.ReversDuDroit;
        public string Description => "Cancel the attack and deal double the attacker's ATK to the opponent.";

        public bool CanActivate(ContreAbilityContext c)
            => ContreOps.IsDeclaredAttack(c) || c.OpponentCards.InvocationCards.Count > 0 || c.Reaction.DamageTakenThisTurn(c.Owner) > 0f;

        public ContreAbilityResult Execute(ContreAbilityContext c)
        {
            var attacker = ContreOps.AttackerOf(c);
            var atk = attacker?.Attack ?? c.Reaction.DamageTakenThisTurn(c.Owner);
            if (atk <= 0f) return ContreAbilityResult.Failure("No attack to reflect.");
            ContreOps.CancelAttack(c);
            c.PlayerService.ChangeHealth(c.Opponent, -2f * atk);
            return ContreAbilityResult.Success($"Reflected {2f * atk} damage (2 x {atk}).");
        }
    }

    /// <summary>"Salut métalleux" - Cancel the attack; the attacker is yours until the end of your next turn if you have a free slot.</summary>
    public sealed class SalutMetalleuxAbility : IContreAbility
    {
        public ContreAbilityName Name => ContreAbilityName.SalutMetalleux;
        public string Description => "Cancel the attack and take control of the attacking invocation.";

        // A full field does not prevent the card: the attack is cancelled all the same
        public bool CanActivate(ContreAbilityContext c)
            => ContreOps.AttackerInPlay(c) != null && (!ContreOps.IsDeclaredAttack(c) || !c.Trigger.IsDirect);

        public ContreAbilityResult Execute(ContreAbilityContext c)
        {
            var attacker = ContreOps.AttackerInPlay(c);
            if (attacker == null) return ContreAbilityResult.Failure("No opponent invocation to seize.");

            ContreOps.CancelAttack(c);
            if (!ContreOps.HasFieldRoom(c.OwnerCards))
                return ContreAbilityResult.Success($"Cancelled the attack of {attacker.Title}; no free slot to take it.");

            c.Board.TakeControl(attacker, c.Owner);
            return ContreAbilityResult.Success($"Took control of {attacker.Title}.");
        }
    }

    /// <summary>"Sauvegarde effacée" - Cancel the damage and send everything the opponent played this turn to the graveyard.</summary>
    public sealed class SauvegardeEffaceeAbility : IContreAbility
    {
        public ContreAbilityName Name => ContreAbilityName.SauvegardeEffacee;
        public string Description => "Refund the damage taken and graveyard every card the opponent played this turn.";

        public bool CanActivate(ContreAbilityContext c)
            => c.Reaction.DamageTakenThisTurn(c.Owner) > 0f || c.Reaction.CardsPlayedThisTurn(c.Opponent).Count > 0;

        public ContreAbilityResult Execute(ContreAbilityContext c)
        {
            var damage = c.Reaction.DamageTakenThisTurn(c.Owner);
            if (damage > 0f) c.PlayerService.ChangeHealth(c.Owner, damage); // refund

            var playedTitles = new HashSet<string>(
                c.Reaction.CardsPlayedThisTurn(c.Opponent).Select(p => p.Title),
                System.StringComparer.OrdinalIgnoreCase);

            var removed = 0;
            foreach (var invocation in c.OpponentCards.InvocationCards.Where(i => playedTitles.Contains(i.Title)).ToList())
            {
                c.Board.SendToYellowBin(invocation);
                removed++;
            }
            foreach (var effect in c.OpponentCards.EffectCards.Where(e => playedTitles.Contains(e.Title)).ToList())
            {
                c.Board.SendToYellowBin(effect);
                removed++;
            }
            return ContreAbilityResult.Success($"Refunded {damage} life and graveyarded {removed} card(s).");
        }
    }

    /// <summary>"Slime" - Bounce the opponent's most recent play back to their hand.</summary>
    public sealed class SlimeAbility : IContreAbility
    {
        public ContreAbilityName Name => ContreAbilityName.Slime;
        public string Description => "Return the opponent's most recently played card to their hand.";

        public bool CanActivate(ContreAbilityContext c) => FindTarget(c) != null;

        public ContreAbilityResult Execute(ContreAbilityContext c)
        {
            var target = FindTarget(c);
            if (target == null) return ContreAbilityResult.Failure("Nothing to bounce.");

            c.Board.ReturnToHand(target);
            return ContreAbilityResult.Success($"Returned {target.Title} to hand.");
        }

        private static IInGameCard FindTarget(ContreAbilityContext c)
        {
            var played = c.Reaction.CardsPlayedThisTurn(c.Opponent);
            for (int i = played.Count - 1; i >= 0; i--)
            {
                var title = played[i].Title;
                var invocation = c.OpponentCards.InvocationCards.FirstOrDefault(x => TitleMatch(x.Title, title));
                if (invocation != null) return invocation;
                var effect = c.OpponentCards.EffectCards.FirstOrDefault(x => TitleMatch(x.Title, title));
                if (effect != null) return effect;
            }
            return null;
        }

        private static bool TitleMatch(string a, string b)
            => string.Equals(a, b, System.StringComparison.OrdinalIgnoreCase);
    }

    /// <summary>"Steelbook vide" - Cancel an opponent Contre card and shuffle it back into their deck.</summary>
    public sealed class SteelbookVideAbility : IContreAbility
    {
        public ContreAbilityName Name => ContreAbilityName.SteelbookVide;
        public string Description => "Cancel an opponent Contre card and return it to their deck.";

        public bool CanActivate(ContreAbilityContext c) => ContreOps.FirstHandContre(c.OpponentCards) != null;

        public ContreAbilityResult Execute(ContreAbilityContext c)
        {
            var contre = ContreOps.FirstHandContre(c.OpponentCards);
            if (contre == null) return ContreAbilityResult.Failure("Opponent has no Contre card to cancel.");
            c.OpponentCards.RemoveFromHand(contre);
            c.OpponentCards.AddToDeck(contre);
            return ContreAbilityResult.Success($"Returned {contre.Title} to the deck.");
        }
    }

    /// <summary>"Écran de fin nul" - The winning invocation can no longer attack for the rest of the duel.</summary>
    public sealed class EcranDeFinNulAbility : IContreAbility
    {
        public ContreAbilityName Name => ContreAbilityName.EcranDeFinNul;
        public string Description => "Prevent the opponent's strongest invocation from attacking.";

        public bool CanActivate(ContreAbilityContext c) => c.OpponentCards.InvocationCards.Count > 0;

        public ContreAbilityResult Execute(ContreAbilityContext c)
        {
            var target = ContreOps.Strongest(c.OpponentCards);
            if (target == null) return ContreAbilityResult.Failure("No opponent invocation to disable.");
            target.BlockAttack();
            return ContreAbilityResult.Success($"{target.Title} can no longer attack.");
        }
    }

    /// <summary>"Étouffé sous les jeux de merde" - Discard a card to cancel the attack and destroy the attacker.</summary>
    public sealed class EtouffeSousLesJeuxDeMerdeAbility : IContreChoiceAbility
    {
        public ContreAbilityName Name => ContreAbilityName.EtouffeSousLesJeuxDeMerde;
        public string Description => "Discard a card to cancel the attack and send the attacker to the graveyard.";

        public IReadOnlyList<IInGameCard> Choices(ContreAbilityContext c)
            => c.OwnerCards.HandCards.Where(h => !ReferenceEquals(h, c.ContreCard)).ToList();

        public bool CanActivate(ContreAbilityContext c)
            => ContreOps.DiscardCandidate(c) != null && ContreOps.AttackerInPlay(c) != null;

        public ContreAbilityResult Execute(ContreAbilityContext c)
        {
            var discard = ContreOps.ChosenOr(c, Choices(c), ContreOps.DiscardCandidate(c));
            var attacker = ContreOps.AttackerInPlay(c);
            if (discard == null || attacker == null) return ContreAbilityResult.Failure("Missing discard or target.");

            c.Board.SendToYellowBin(discard);
            c.Board.SendToYellowBin(attacker);
            ContreOps.CancelAttack(c);
            return ContreAbilityResult.Success($"Destroyed {attacker.Title} (discarded {discard.Title}).");
        }
    }
}
