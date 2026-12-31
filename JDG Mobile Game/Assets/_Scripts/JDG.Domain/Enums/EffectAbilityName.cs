namespace JDG.Domain.Enums
{
    /// <summary>
    /// Enumeration of names for various effect card abilities.
    /// Effect abilities trigger one-time or turn-based effects.
    /// </summary>
    public enum EffectAbilityName
    {
        /// <summary>Default/none value - no ability assigned.</summary>
        Default = 0,
        LimitHandCardTo5,
        Lose2Point5StarsByInvocations,
        ApplyFamilyFieldToInvocations,
        DestroyAllCardsUnderManyConditions,
        GetHPFor1Sacrifice3ATKDEFCondition,
        DirectAttackIfUnder5HP,
        ChangeFieldCardFromDeck,
        DestroyOneCardByRemovingOneHandCard,
        DestroyFieldFor7HalfCost,
        Get7HalfHPFor1Sacrifice,
        GetCardFromYellowDeck,
        ManiabilitePourrieSkipAttackForOpponent,
        SwitchAtkDef,
        LookAndOrderDeckCards,
        LoseHPBasedOnNumberInvocation,
        DestroyEquipmentCard,
        LookOpponentHandCardsAndChangeIt,
        DoubleAttackPerTurn,
        InvokeCardFromYellowTrash,
        DivideDEFOpponentBy2,
        Add3ShieldsForUser,
        DestroyOpponentInvocationCard,
        Lose1HPPerOpponentHandCards,
        GetBackAllHPBySacrifice5AtkDef,
        Control1OpponentInvocationCard,
        /// <summary>Cancels the effects of every field card for this turn and the next (Filtre dégueulasse FMV).</summary>
        CancelFieldCardEffects,
        // The card assets store the number of a name
        /// <summary>No Contre card can be used until the turn ends, nor answer this card (Blague interdite).</summary>
        ForbidContreThisTurn = 28,
        /// <summary>Two invocations of the player count as one card until the turn ends (Attaque de la tour Eiffel).</summary>
        CombineTwoInvocations = 29
    }
}
