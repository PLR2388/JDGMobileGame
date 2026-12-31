using System.Linq;
using JDG.Application.Abilities.Implementations;
using JDG.Application.Cards;
using JDG.Domain.Enums;

namespace JDG.Infrastructure.Cards
{
    /// <summary>
    /// F64: what the effect cards on the board change for the field cards, read by the field readers
    /// (AbilityExecutorAdapter, TurnService, CardDrawService).
    /// </summary>
    public static class EffectCardRules
    {
        /// <summary>
        /// True when the effect cards of either side hold Filtre dégueulasse FMV (CancelFieldCardEffects).
        /// A null side counts as empty.
        /// </summary>
        public static bool FieldEffectsCancelled(IPlayerCardCollection one, IPlayerCardCollection two) =>
            Holds(one, EffectAbilityName.CancelFieldCardEffects) || Holds(two, EffectAbilityName.CancelFieldCardEffects);

        /// <summary>
        /// The families an invocation has on the board of <paramref name="side"/>: its own ones, or the one the field card
        /// of that board puts in their place (Studio de développement names two invocations), then the family of the
        /// field card when that side holds Convocation au lycée.
        /// </summary>
        public static CardFamily[] FamiliesOn(InGameInvocationCard card, IPlayerCardCollection side, IPlayerCardCollection other)
        {
            var own = card.BaseInvocationCard.BaseInvocationCardStats.Families ?? new CardFamily[0];
            if (!(side?.FieldCard is InGameFieldCard field)) return own;

            var change = field.ModernFieldAbilities.OfType<ChangeByNameFieldAbility>().FirstOrDefault(each => each.CardName == card.Title);
            if (change != null && !FieldEffectsCancelled(side, other)) own = new[] { change.NewFamily };

            return Holds(side, EffectAbilityName.ApplyFamilyFieldToInvocations) ? WithFieldFamily(own, field.Family) : own;
        }

        /// <summary>
        /// F69: Convocation au lycée adds the family of the field card to the families the invocation has by itself
        /// and takes none away (a family it already has is not added twice).
        /// </summary>
        public static CardFamily[] WithFieldFamily(CardFamily[] own, CardFamily family) =>
            own.Union(new[] { family }).ToArray();

        private static bool Holds(IPlayerCardCollection side, EffectAbilityName name) =>
            side?.EffectCards != null &&
            side.EffectCards.OfType<InGameEffectCard>().Any(card => card.EffectAbilityNames.Contains(name));
    }
}
