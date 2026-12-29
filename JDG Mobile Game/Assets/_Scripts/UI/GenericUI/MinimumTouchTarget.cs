using System.Collections;
using TMPro;
using UnityEngine;
using UnityEngine.SceneManagement;
using UnityEngine.UI;

/// <summary>
/// A button with a label is at least 45 pt high and wide, so that a thumb can hit it (44 pt is the least the
/// platform guidelines ask for; the point of margin is for a measure on a picture, which reads a few pixels short.
/// More would move the scenes further from their reference pictures than the screenshot check allows).
/// The scenes are laid out for a canvas that scales with the screen width (reference 2340 px for the game scenes,
/// 1280 px for the menu); a phone held in landscape is about 780 pt wide, so 45 pt is 45 / 780 of the reference
/// width: 135 canvas units on the game scenes (3 px per pt), about 74 on the menu.
/// A button smaller than that is made as large as that when its scene loads, from here and not in the scenes.
/// </summary>
public static class MinimumTouchTarget
{
    public const float MinimumPoints = 45f;
    public const float ScreenWidthInPoints = 780f;

    /// <summary>The least size, in canvas units, of a button on a canvas of this reference width.</summary>
    public static float MinimumCanvasUnits(float referenceWidth) => MinimumPoints * referenceWidth / ScreenWidthInPoints;

    [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.AfterSceneLoad)]
    private static void Install()
    {
        SceneManager.sceneLoaded -= OnSceneLoaded;
        SceneManager.sceneLoaded += OnSceneLoaded;
        OnSceneLoaded(SceneManager.GetActiveScene(), LoadSceneMode.Single);  // the first scene is loaded already
    }

    private static void OnSceneLoaded(Scene scene, LoadSceneMode mode)
    {
        // The canvases give their scale to what they hold in their first frames: the buttons are measured after that.
        var host = new GameObject("MinimumTouchTarget") { hideFlags = HideFlags.HideAndDontSave };
        host.AddComponent<Runner>().Scene = scene;
    }

    /// <summary>Enlarges the buttons of a scene (inactive ones too). Returns how many changed.</summary>
    public static int Apply(Scene scene)
    {
        var enlarged = 0;
        foreach (var button in Object.FindObjectsByType<Button>(FindObjectsInactive.Include, FindObjectsSortMode.None))
        {
            if (button.gameObject.scene != scene || !Enlarge(button))
                continue;

            enlarged++;
            Debug.Log($"MinimumTouchTarget: {Describe(button)}");
        }

        return enlarged;
    }

    /// <summary>
    /// Makes a button with a label at least MinimumPoints high and wide. Left as they are: a button with no label (an icon),
    /// a button laid out by a LayoutGroup, an axis the anchors stretch, a canvas that does not scale with the screen
    /// width, and a button that would run into a sibling button by growing. Returns true when the button changed.
    /// </summary>
    public static bool Enlarge(Button button)
    {
        if (!TryMeasure(button, out var rect, out var minimum, out var unitsPerLocalUnit))
            return false;

        var oldPosition = rect.anchoredPosition;
        var oldSizeDelta = rect.sizeDelta;
        var horizontal = Grow(rect, RectTransform.Axis.Horizontal, minimum, unitsPerLocalUnit.x);
        var vertical = Grow(rect, RectTransform.Axis.Vertical, minimum, unitsPerLocalUnit.y);
        if (!horizontal && !vertical)
            return false;

        if (RunsIntoASibling(rect, oldPosition, oldSizeDelta))
        {
            rect.anchoredPosition = oldPosition;
            rect.sizeDelta = oldSizeDelta;
            return false;
        }

        return true;
    }

    /// <summary>The name of a button and its size in canvas units and in points, for the log.</summary>
    public static string Describe(Button button)
    {
        if (!TryMeasure(button, out var rect, out var minimum, out var unitsPerLocalUnit))
            return button.name;

        var canvasUnits = new Vector2(rect.rect.width * unitsPerLocalUnit.x, rect.rect.height * unitsPerLocalUnit.y);
        var points = canvasUnits * MinimumPoints / minimum;
        return $"{PathOf(button.transform)} is {canvasUnits.x:0}x{canvasUnits.y:0} canvas units ({points.x:0.#}x{points.y:0.#} pt)";
    }

    private static bool TryMeasure(Button button, out RectTransform rect, out float minimum, out Vector2 unitsPerLocalUnit)
    {
        rect = null;
        minimum = 0f;
        unitsPerLocalUnit = Vector2.zero;
        if (button == null || !(button.transform is RectTransform buttonRect))
            return false;
        rect = buttonRect;
        if (rect.parent != null && rect.parent.GetComponent<LayoutGroup>() != null)
            return false;
        if (button.GetComponentInChildren<Text>(true) == null && button.GetComponentInChildren<TMP_Text>(true) == null)
            return false;

        var canvas = button.GetComponentInParent<Canvas>(true);
        canvas = canvas == null ? null : canvas.rootCanvas;
        var scaler = canvas == null ? null : canvas.GetComponent<CanvasScaler>();
        if (scaler == null
            || scaler.uiScaleMode != CanvasScaler.ScaleMode.ScaleWithScreenSize
            || (scaler.screenMatchMode != CanvasScaler.ScreenMatchMode.Expand
                && (scaler.screenMatchMode != CanvasScaler.ScreenMatchMode.MatchWidthOrHeight || scaler.matchWidthOrHeight != 0f)))
            return false;

        // Canvas units: the size a button has on the reference canvas, whatever the scales between it and the canvas.
        var canvasScale = canvas.transform.lossyScale;
        if (canvasScale.x == 0f || canvasScale.y == 0f)
            return false;

        minimum = MinimumCanvasUnits(scaler.referenceResolution.x);
        unitsPerLocalUnit = new Vector2(
            Mathf.Abs(rect.lossyScale.x / canvasScale.x),
            Mathf.Abs(rect.lossyScale.y / canvasScale.y));
        return true;
    }

    private static bool Grow(RectTransform rect, RectTransform.Axis axis, float minimum, float canvasUnitsPerLocalUnit)
    {
        var stretched = axis == RectTransform.Axis.Horizontal
            ? !Mathf.Approximately(rect.anchorMin.x, rect.anchorMax.x)
            : !Mathf.Approximately(rect.anchorMin.y, rect.anchorMax.y);
        if (stretched || canvasUnitsPerLocalUnit <= 0f)
            return false;

        var size = axis == RectTransform.Axis.Horizontal ? rect.rect.width : rect.rect.height;
        if (size * canvasUnitsPerLocalUnit >= minimum - 0.01f)
            return false;

        rect.SetSizeWithCurrentAnchors(axis, minimum / canvasUnitsPerLocalUnit);
        return true;
    }

    /// <summary>True when the button, now grown, overlaps a sibling button it did not overlap before.</summary>
    private static bool RunsIntoASibling(RectTransform rect, Vector2 oldPosition, Vector2 oldSizeDelta)
    {
        if (rect.parent == null)
            return false;

        var grown = WorldRect(rect);
        var grownSizeDelta = rect.sizeDelta;
        var grownPosition = rect.anchoredPosition;
        rect.anchoredPosition = oldPosition;
        rect.sizeDelta = oldSizeDelta;
        var original = WorldRect(rect);
        rect.anchoredPosition = grownPosition;
        rect.sizeDelta = grownSizeDelta;

        foreach (Transform sibling in rect.parent)
        {
            if (sibling == rect || !(sibling is RectTransform siblingRect) || sibling.GetComponent<Button>() == null)
                continue;

            var other = WorldRect(siblingRect);
            if (grown.Overlaps(other) && !original.Overlaps(other))
                return true;
        }

        return false;
    }

    private static Rect WorldRect(RectTransform rect)
    {
        var corners = new Vector3[4];
        rect.GetWorldCorners(corners);
        return Rect.MinMaxRect(
            Mathf.Min(corners[0].x, corners[2].x), Mathf.Min(corners[0].y, corners[2].y),
            Mathf.Max(corners[0].x, corners[2].x), Mathf.Max(corners[0].y, corners[2].y));
    }

    private static string PathOf(Transform transform)
    {
        var path = transform.name;
        for (var parent = transform.parent; parent != null; parent = parent.parent)
            path = parent.name + "/" + path;
        return path;
    }

    private sealed class Runner : MonoBehaviour
    {
        public Scene Scene;

        private IEnumerator Start()
        {
            yield return null;
            yield return null;
            Apply(Scene);
            Destroy(gameObject);
        }
    }
}
