using JDG.Application;
using JDG.Application.Abilities.Contre;
using JDG.Application.Services;
using JDG.Domain.Events;
using JDG.Infrastructure.Cards;

namespace Cards.ContreCards
{
    /// <summary>
    /// What the four components that put a card down share: the other player may answer with a Contre card before the
    /// card is put down and acts.
    /// </summary>
    public static class ContrePlayDeclaration
    {
        /// <summary>
        /// Calls <paramref name="play"/> unless a Contre card cancelled it, else <paramref name="cancelled"/>. Without
        /// a gate, or for a card that cannot be put down (play then tells why), nothing is declared.
        /// <paramref name="play"/> is told whether a reaction window was shown first.
        /// </summary>
        public static void DeclarePlay(this IAttackReactionGate gate, ICardPlacementService placement, InGameCard card,
            System.Action<bool> play, System.Action cancelled, bool onOpponentSide = false)
        {
            if (gate == null || !placement.CanPlace(card, onOpponentSide))
            {
                play(false);
                return;
            }

            var windowShown = false; // the answer comes at once when no window opens
            gate.DeclareCardPlayed(new ContreTriggerInfo { Actor = card.CardOwner, PlayedCard = card }, outcome =>
            {
                // The window may also have been closed by the end of the phase, of the turn or of the game
                if (outcome.Cancelled || !placement.CanPlace(card, onOpponentSide)) cancelled();
                else play(windowShown);
            });
            windowShown = true;
        }

        /// <summary>
        /// The reactions took what the card needs: its player is told, once the return screen is gone, that it stays in the
        /// hand. Dispose of the result with the scene: the event bus outlives it.
        /// </summary>
        public static System.IDisposable TellItStaysInTheHand(this IEventBus eventBus, ICardPlacementService placement,
            IDialogService dialogs, ILocalizationService localization, object canvas, InGameCard card)
        {
            System.IDisposable waiting = null;
            waiting = eventBus.Subscribe<ContreHandoffEndedEvent>(_ =>
            {
                waiting.Dispose();
                if (!placement.CanPlace(card)) return; // the duel is over: its result is on the screen

                dialogs.ShowMessageBox(canvas, new MessageBoxOptions
                {
                    Title = localization.GetLocalizedValue(LocalizationKeys.WARNING_TITLE),
                    Message = string.Format(localization.GetLocalizedValue(LocalizationKeys.WARNING_CARD_STAYS_IN_HAND_MESSAGE), card.Title),
                    ShowOkButton = true,
                    IgnoresDoubleTap = true // it opens on the tap of "Continuer"
                });
            });
            return waiting;
        }
    }
}
