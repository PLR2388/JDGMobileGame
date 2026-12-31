using System;
using System.Collections.Generic;
using JDG.Application.Cards;
using JDG.Application.Services;
using JDG.Domain;
using JDG.Domain.Events;

namespace JDG.Application.Abilities.Contre
{
    /// <summary>Eligible = card's catalog trigger matches AND the ability's CanActivate holds for that trigger.</summary>
    public sealed class ContreEligibility : IContreEligibility
    {
        private readonly IContreCardZones _zones;
        private readonly IPlayerService _playerService;
        private readonly ContreAbilityRegistry _registry;
        private readonly ContreAbilityResolver _resolver;
        private readonly IContreReactionSnapshot _reaction;
        private readonly IContreBoard _board;

        public ContreEligibility(
            IContreCardZones zones,
            IPlayerService playerService,
            ContreAbilityRegistry registry,
            ContreAbilityResolver resolver,
            IContreReactionSnapshot reaction,
            IContreBoard board = null)
        {
            _board = board;
            _zones = zones ?? throw new ArgumentNullException(nameof(zones));
            _playerService = playerService ?? throw new ArgumentNullException(nameof(playerService));
            _registry = registry ?? throw new ArgumentNullException(nameof(registry));
            _resolver = resolver ?? throw new ArgumentNullException(nameof(resolver));
            _reaction = reaction ?? throw new ArgumentNullException(nameof(reaction));
        }

        public bool IsEligible(IInGameCard contreCard, CardOwner owner, ContreTriggerInfo trigger)
        {
            if (contreCard == null) return false;
            var name = _resolver.Resolve(contreCard.Title);
            if (!ContreTriggerCatalog.Answers(name, trigger.Kind)) return false;
            if (_board?.IsPlayForbidden(contreCard) == true) return false; // sent back to the hand by Slime
            if (_board?.AreContreCardsForbidden(trigger.PlayedCard as IInGameCard) == true) return false;
            if (!_registry.TryGetAbility(name, out var ability)) return false;

            var ctx = ContextFor(contreCard, owner, trigger);
            if (ctx == null) return false;
            try { return ability.CanActivate(ctx); }
            catch (Exception) { return false; }
        }

        public IReadOnlyList<IInGameCard> ChoicesFor(IInGameCard contreCard, CardOwner owner, ContreTriggerInfo trigger)
            => TryGetChoice(contreCard, owner, trigger, out var choice, out var ctx)
                ? choice.Choices(ctx)
                : Array.Empty<IInGameCard>();

        public int ChoiceCountFor(IInGameCard contreCard, CardOwner owner, ContreTriggerInfo trigger)
            => TryGetChoice(contreCard, owner, trigger, out var choice, out var ctx) ? Math.Max(1, choice.ChoiceCount(ctx)) : 1;

        public IReadOnlyList<IInGameCard> NextChoicesFor(IInGameCard contreCard, CardOwner owner, ContreTriggerInfo trigger,
            IReadOnlyList<IInGameCard> chosen)
            => TryGetChoice(contreCard, owner, trigger, out var choice, out var ctx, chosen)
                ? choice.NextChoices(ctx)
                : Array.Empty<IInGameCard>();

        private bool TryGetChoice(IInGameCard contreCard, CardOwner owner, ContreTriggerInfo trigger,
            out IContreChoiceAbility choice, out ContreAbilityContext ctx, IReadOnlyList<IInGameCard> chosen = null)
        {
            choice = null;
            ctx = null;
            if (contreCard == null || !_registry.TryGetAbility(_resolver.Resolve(contreCard.Title), out var ability)) return false;
            choice = ability as IContreChoiceAbility;
            if (choice != null) ctx = ContextFor(contreCard, owner, trigger, chosen);
            return ctx != null;
        }

        private ContreAbilityContext ContextFor(IInGameCard contreCard, CardOwner owner, ContreTriggerInfo trigger,
            IReadOnlyList<IInGameCard> chosen = null)
        {
            var ownerCards = _zones.GetCards(owner);
            var opponent = owner.Opponent();
            var opponentCards = _zones.GetCards(opponent);
            if (ownerCards == null || opponentCards == null) return null;

            return new ContreAbilityContext(owner, opponent, ownerCards, opponentCards,
                _playerService, _reaction, contreCard, trigger, board: _board, chosenCards: chosen);
        }
    }
}
