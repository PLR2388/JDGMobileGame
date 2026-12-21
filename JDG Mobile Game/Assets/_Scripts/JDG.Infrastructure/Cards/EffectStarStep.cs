namespace JDG.Infrastructure.Cards
{
    /// <summary>
    /// F65: what an effect card does to the stars of an invocation, in the order the cards were played.
    /// </summary>
    public enum EffectStarStep
    {
        /// <summary>Mauvais doublage: the attack becomes the defence and the defence the attack.</summary>
        SwapAttackAndDefense,

        /// <summary>Quart de smiley sur la main: the defence is cut by half.</summary>
        HalveDefense
    }
}
