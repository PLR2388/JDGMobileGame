namespace JDG.Domain
{
    /// <summary>
    /// Shared helpers for <see cref="CardOwner"/>.
    /// </summary>
    public static class CardOwnerExtensions
    {
        /// <summary>
        /// Returns the other player. Promoted from a private helper duplicated in
        /// ContreCardResolutionService so the Contre reaction window can share the same logic.
        /// </summary>
        public static CardOwner Opponent(this CardOwner owner)
        {
            // Matches the original private helper in ContreCardResolutionService:
            // anything that isn't Player1 (including NotDefined) flips to Player1.
            return owner == CardOwner.Player1 ? CardOwner.Player2 : CardOwner.Player1;
        }
    }
}
