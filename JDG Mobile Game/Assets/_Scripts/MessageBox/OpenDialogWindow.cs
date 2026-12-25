using UnityEngine;

/// <summary>
/// Marks a message box or a card selector that is open. While one is open the board behind it waits:
/// the phase does not pass and the hand neither opens nor closes.
/// </summary>
public class OpenDialogWindow : MonoBehaviour
{
    public static bool AnyOpen => FindFirstObjectByType<OpenDialogWindow>() != null;
}
