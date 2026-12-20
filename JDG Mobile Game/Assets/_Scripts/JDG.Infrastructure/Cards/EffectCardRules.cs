using System.Linq;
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
        /// True when the effect cards of the owner hold Convocation au lycée (ApplyFamilyFieldToInvocations)
        /// and the owner has a field card.
        /// </summary>
        public static bool GivesFieldFamily(IPlayerCardCollection owner) =>
            owner?.FieldCard != null && Holds(owner, EffectAbilityName.ApplyFamilyFieldToInvocations);

        private static bool Holds(IPlayerCardCollection side, EffectAbilityName name) =>
            side?.EffectCards != null &&
            side.EffectCards.OfType<InGameEffectCard>().Any(card => card.EffectAbilityNames.Contains(name));
    }
}
