using JDG.Application.Cards;
using DomainEffectAbilityName = JDG.Domain.Enums.EffectAbilityName;

namespace JDG.Application.Services
{
    /// <summary>
    /// F58: the effect cards whose effect is carried out on what the screen shows (the two PlayerCards of the scene):
    /// when a card can be put down, the choice windows it opens, what it does, and how long it lasts.
    /// The rules are those of the classes of the release 2.1.1.
    /// </summary>
    public interface IEffectCardScreen
    {
        /// <summary>True for the effects this screen carries out (the 19 screen cards).</summary>
        bool Handles(DomainEffectAbilityName name);

        /// <summary>The card rule: whether the effect can be used, read on the screen.</summary>
        bool CanUse(DomainEffectAbilityName name, IPlayerCardCollection owner, IPlayerCardCollection opponent);

        /// <summary>
        /// Opens the windows of the effect and applies what is chosen. Called once per put-down,
        /// after the card is already in the effect cards of its owner.
        /// </summary>
        /// <param name="canvas">The Unity Transform of the canvas (passed as object to avoid a Unity dependency).</param>
        void Apply(IInGameEffectCard card, DomainEffectAbilityName name, IPlayerCardCollection owner,
            IPlayerCardCollection opponent, object canvas);

        /// <summary>
        /// Undoes the effect of each effect card whose time ends, then moves that card from the effect cards
        /// to the yellow bin of its owner.
        /// </summary>
        void OnTurnStart(IPlayerCardCollection currentPlayer, IPlayerCardCollection opponent);

        /// <summary>
        /// F64: called at the end of a turn. The effects whose end changes what an invocation needs to stay end here,
        /// then Convocation au lycée of <paramref name="currentPlayer"/> asks whether it is kept.
        /// </summary>
        /// <param name="canvas">The Unity Transform of the canvas (passed as object to avoid a Unity dependency).</param>
        void OnTurnEnd(IPlayerCardCollection currentPlayer, IPlayerCardCollection opponent, object canvas);
    }
}
