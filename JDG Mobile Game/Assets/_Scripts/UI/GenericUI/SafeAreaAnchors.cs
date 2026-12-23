using UnityEngine;

/// <summary>
/// Anchors a rect to a fraction of the safe area of the screen (outside the notch and the home bar), so its content
/// is never cut. The parent of the rect must fill the screen.
/// </summary>
public static class SafeAreaAnchors
{
    public static void Place(RectTransform rect, Vector2 min, Vector2 max)
    {
        var safeArea = Screen.safeArea;
        var screen = new Vector2(Screen.width, Screen.height);
        rect.anchorMin = (safeArea.position + Vector2.Scale(min, safeArea.size)) / screen;
        rect.anchorMax = (safeArea.position + Vector2.Scale(max, safeArea.size)) / screen;
        rect.offsetMin = rect.offsetMax = Vector2.zero;
    }
}
