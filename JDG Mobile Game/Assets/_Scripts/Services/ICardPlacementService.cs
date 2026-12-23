using Cards;
using JDG.Infrastructure.Cards;
using UnityEngine;

/// <summary>
/// Service for managing card placement operations.
/// Replaces business logic from *Functions MonoBehaviours.
/// Part of Phase 6 - MonoBehaviour logic extraction.
///
/// Note: This service is in the default assembly because it depends on legacy types.
/// </summary>
public interface ICardPlacementService
{
    /// <summary>
    /// Whether the current player can put this card down now: the game goes on, the phase is Choose and there is a
    /// free slot (for a field card, on the side asked). Every Place method refuses a card this refuses.
    /// </summary>
    bool CanPlace(InGameCard card, bool onOpponentSide = false);

    /// <summary>
    /// Places an invocation card on the field.
    /// </summary>
    /// <param name="card">The invocation card to place.</param>
    /// <param name="canvas">Canvas for UI operations.</param>
    /// <returns>True if placement was successful, false otherwise.</returns>
    bool PlaceInvocationCard(InGameInvocationCard card, Transform canvas);

    /// <summary>
    /// Places an effect card on the field.
    /// </summary>
    /// <param name="card">The effect card to place.</param>
    /// <param name="canvas">Canvas for UI operations.</param>
    /// <returns>True if placement was successful, false otherwise.</returns>
    bool PlaceEffectCard(InGameEffectCard card, Transform canvas);

    /// <summary>
    /// Places a field card on the field.
    /// </summary>
    /// <param name="card">The field card to place.</param>
    /// <returns>True if placement was successful, false otherwise.</returns>
    bool PlaceFieldCard(InGameFieldCard card);

    /// <summary>Lays a field card from the current player's hand on the current player's side, or on the opponent's side when <paramref name="onOpponentSide"/> is true. False when that side already holds a field card.</summary>
    bool PlaceFieldCardOnSide(InGameFieldCard card, bool onOpponentSide);

    /// <summary>
    /// Checks if an equipment card can be placed and returns valid targets.
    /// </summary>
    /// <param name="card">The equipment card to check.</param>
    /// <returns>List of valid invocation targets for the equipment.</returns>
    System.Collections.Generic.List<InGameCard> GetEquipmentTargets(InGameEquipmentCard card);

    /// <summary>
    /// Places an equipment card on a target invocation.
    /// </summary>
    /// <param name="equipment">The equipment card to place.</param>
    /// <param name="target">The target invocation card.</param>
    /// <param name="canvas">Canvas for UI operations.</param>
    /// <returns>True if placement was successful, false otherwise.</returns>
    bool PlaceEquipmentCard(InGameEquipmentCard equipment, InGameInvocationCard target, Transform canvas);

    /// <summary>
    /// Handles cancellation/reactivation of invocation card effects.
    /// </summary>
    /// <param name="card">The invocation card to process.</param>
    void HandleInvocationCancelEffect(InGameInvocationCard card);
}
