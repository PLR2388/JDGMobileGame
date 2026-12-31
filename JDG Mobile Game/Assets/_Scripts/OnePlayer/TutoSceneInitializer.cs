using UnityEngine;
using VContainer;

/// <summary>
/// Initializer for the tutorial scene that ensures decks are built before gameplay starts.
/// This fixes the issue where loading TutoPlayerGame directly from the Unity Editor
/// (instead of through SceneLoader.GoToTutorial()) results in empty decks.
///
/// With empty decks the hands are empty too, and the script of the tutorial finds none of its cards.
///
/// This script must run BEFORE PlayerCards.Construct() tries to access the decks.
/// By using VContainer injection, we ensure decks are populated during the DI phase.
/// </summary>
public class TutoSceneInitializer : MonoBehaviour
{
    /// <summary>
    /// VContainer injection point. Called during container build phase.
    /// Ensures tutorial decks are populated before any gameplay MonoBehaviour needs them.
    /// </summary>
    [Inject]
    public void Construct(IDeckManagementService deckManagementService)
    {
        // Check if decks are empty (happens when loading from Editor directly)
        if (deckManagementService.Player1DeckCards == null ||
            deckManagementService.Player1DeckCards.Count == 0 ||
            deckManagementService.Player2DeckCards == null ||
            deckManagementService.Player2DeckCards.Count == 0)
        {
#if UNITY_EDITOR
            Debug.Log("TutoSceneInitializer: Decks empty, building tutorial decks for Editor playback");
#endif
            deckManagementService.BuildTutorialDecks();
#if UNITY_EDITOR
            Debug.Log($"TutoSceneInitializer: Built tutorial decks - P1: {deckManagementService.Player1DeckCards?.Count ?? 0} cards, P2: {deckManagementService.Player2DeckCards?.Count ?? 0} cards");
#endif
        }
        else
        {
#if UNITY_EDITOR
            Debug.Log($"TutoSceneInitializer: Decks already populated - P1: {deckManagementService.Player1DeckCards.Count} cards, P2: {deckManagementService.Player2DeckCards.Count} cards");
#endif
        }
    }
}
