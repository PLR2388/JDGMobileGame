using JDG.Domain.Enums;

namespace JDG.Application.Abilities.Contre
{
    /// <summary>
    /// Pure rules for when Contre cards may be touched/placed. Contre cards are reactive-only:
    /// playable solely while a reaction window is open, never as a normal own-turn card.
    /// Other card types defer to the normal turn rules.
    /// </summary>
    public static class ContreCardPlayRules
    {
        public static bool CanInteract(CardType cardType, bool windowOpen, bool normalRuleAllows)
        {
            if (cardType == CardType.Contre && windowOpen) return true;
            return normalRuleAllows;
        }

        public static bool CanPlace(CardType cardType, bool windowOpen, bool isGameOver, bool normalRuleAllows)
        {
            if (cardType == CardType.Contre) return windowOpen && !isGameOver;
            return normalRuleAllows;
        }

        /// <summary>While a window is open, only Contre cards may be acted on.</summary>
        public static bool IsBlockedByOpenWindow(CardType cardType, bool windowOpen)
        {
            return windowOpen && cardType != CardType.Contre;
        }
    }
}
