using System.Linq;
using JDG.Application.Services;
using TMPro;
using UnityEngine;

/// <summary>
/// Represents the core functionalities required for a message box component.
/// </summary>
public interface IMessageBoxBaseComponent
{
    /// <summary>
    /// Sets the values of UI elements for a given game object based on the provided UI configuration.
    /// </summary>
    /// <param name="newGameObject">The game object whose UI values need to be set.</param>
    /// <param name="config">Configuration details for the UI.</param>
    void SetNewValueGameObject(GameObject newGameObject, UIConfig config);
}

/// <summary>
/// Constants related to the message box base component's UI elements.
/// </summary>
static class MessageBoxBaseComponentConstants
{
    public const string TitleText = "TitleText";
    public const string PositiveButton = "PositiveButton";
    public const string NegativeButton = "NegativeButton";
    public const string OkButton = "OkButton";
}

/// <summary>
/// Extension methods for the IMessageBoxBaseComponent interface.
/// Phase 39: Uses ILocalizationService instead of LocalizationSystem.Instance.
/// </summary>
public static class MessageBoxBaseComponentExtensions
{
    /// <summary>
    /// Shared ILocalizationService instance for MessageBox extensions.
    /// Phase 39: Set once at initialization to remove LocalizationSystem.Instance calls.
    /// </summary>
    public static ILocalizationService LocalizationService { get; set; }

    // The screen on which a window of the prefab has its size
    private const float ReferenceWidth = 2340f;

    /// <summary>
    /// Puts a window in the middle of the canvas, at the same share of the width of every screen.
    /// </summary>
    public static void PlaceWindow(GameObject window, Transform canvas)
    {
        var rect = (RectTransform)window.transform;
        rect.SetParent(canvas, false);
        rect.anchorMin = rect.anchorMax = rect.pivot = new Vector2(0.5f, 0.5f);
        rect.anchoredPosition = Vector2.zero;
        var root = (RectTransform)canvas.GetComponentInParent<Canvas>().rootCanvas.transform;
        rect.localScale = Vector3.one * (root.rect.width / ReferenceWidth);
    }

    /// <summary>
    /// Finds a child transform within a parent game object based on the child's name.
    /// </summary>
    /// <param name="parent">The parent game object.</param>
    /// <param name="childName">The name of the child transform to find.</param>
    /// <returns>The found child transform.</returns>
    private static Transform FindChildTransform(GameObject parent, string childName)
    {
        return parent.transform.GetChild(0).Find(childName);
    }

    /// <summary>
    /// Sets UI element values such as texts and visibility for a given game object based on the provided UI configuration.
    /// </summary>
    /// <param name="baseComponent">The instance of IMessageBoxBaseComponent.</param>
    /// <param name="newGameObject">The game object whose UI values need to be set.</param>
    /// <param name="config">Configuration details for the UI.</param>
    public static void SetValueGameObject(this IMessageBoxBaseComponent baseComponent, GameObject newGameObject, UIConfig config)
    {
        SetTitleText(newGameObject, config.Title);
        var box = config as MessageBoxConfig;
        ConfigureButton(newGameObject, MessageBoxBaseComponentConstants.PositiveButton, config.ShowPositiveButton, LocalizationKeys.BUTTON_YES, box?.PositiveButtonText);
        ConfigureButton(newGameObject, MessageBoxBaseComponentConstants.OkButton, config.ShowOkButton, LocalizationKeys.BUTTON_OK, box?.OkButtonText);
        ConfigureButton(newGameObject, MessageBoxBaseComponentConstants.NegativeButton, config.ShowNegativeButton, LocalizationKeys.BUTTON_NO, box?.NegativeButtonText);

        if (config.ShowPositiveButton && config.ShowOkButton && config.ShowNegativeButton) ShareTheRow(newGameObject);

        // Alone, "Oui" or "Non" stands in the middle, where "Ok" does
        if (config.ShowOkButton || config.ShowPositiveButton == config.ShowNegativeButton) return;
        var only = config.ShowPositiveButton ? MessageBoxBaseComponentConstants.PositiveButton : MessageBoxBaseComponentConstants.NegativeButton;
        FindChildTransform(newGameObject, only).localPosition = FindChildTransform(newGameObject, MessageBoxBaseComponentConstants.OkButton).localPosition;
    }
    
    /// <summary>The three buttons side by side, over the width that "Oui" and "Non" fill: at their own size "Ok" covers a part of both.</summary>
    private static void ShareTheRow(GameObject window)
    {
        var buttons = new[] { MessageBoxBaseComponentConstants.PositiveButton, MessageBoxBaseComponentConstants.OkButton, MessageBoxBaseComponentConstants.NegativeButton }
            .Select(name => (RectTransform)FindChildTransform(window, name)).ToArray();
        var left = buttons[0].localPosition.x + buttons[0].rect.xMin * buttons[0].localScale.x;
        var right = buttons[2].localPosition.x + buttons[2].rect.xMax * buttons[2].localScale.x;
        var width = (right - left) / buttons.Length;
        for (var i = 0; i < buttons.Length; i++)
        {
            var button = buttons[i];
            button.SetSizeWithCurrentAnchors(RectTransform.Axis.Horizontal, width / button.localScale.x);
            var place = button.localPosition;
            place.x = left + width * i - button.rect.xMin * button.localScale.x;
            button.localPosition = place;
        }
    }

    /// <summary>
    /// Sets the title text for a UI element within the provided game object.
    /// </summary>
    /// <param name="parent">The game object containing the title text UI element.</param>
    /// <param name="title">The title text to set.</param>
    private static void SetTitleText(GameObject parent, string title)
    {
        var titleTextTransform = FindChildTransform(parent, MessageBoxBaseComponentConstants.TitleText);
        var titleText = titleTextTransform.GetComponent<TextMeshProUGUI>();
        titleText.textPreprocessor = new FrenchSpacing();
        titleText.text = title;
    }
    
    /// <summary>
    /// Configures a button's text and visibility within the provided game object based on specified parameters.
    /// Phase 39: Uses ILocalizationService instead of LocalizationSystem.Instance.
    /// </summary>
    /// <param name="parent">The game object containing the button.</param>
    /// <param name="buttonName">The name of the button within the game object.</param>
    /// <param name="setActive">Determines whether the button should be visible or not.</param>
    /// <param name="localizationKey">The localization key for the button's text.</param>
    /// <param name="text">F67: text shown instead of the localized one when not null.</param>
    private static void ConfigureButton(GameObject parent, string buttonName, bool setActive, LocalizationKeys localizationKey, string text = null)
    {
        var buttonTransform = FindChildTransform(parent, buttonName);
        var buttonText = buttonTransform.GetComponentInChildren<TextMeshProUGUI>();
        var button = buttonTransform.gameObject;

        // Phase 63: Removed fallback - LocalizationService is set by LegacySystemInitializer
        if (LocalizationService == null)
        {
            throw new System.InvalidOperationException(
                "MessageBoxBaseComponentExtensions.LocalizationService is not set. " +
                "Ensure LegacySystemInitializer.Initialize() is called before using message box components.");
        }
        buttonText.text = text ?? LocalizationService.GetLocalizedValue(localizationKey.ToString());

        button.SetActive(setActive);
    }
}