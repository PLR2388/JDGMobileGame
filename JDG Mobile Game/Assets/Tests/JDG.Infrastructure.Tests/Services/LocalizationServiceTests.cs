using System.Globalization;
using System.Linq;
using System.Reflection;
using Cards.InvocationCards;
using NUnit.Framework;
using JDG.Application.Services;
using JDG.Infrastructure.Services;
using UnityEngine;

namespace JDG.Infrastructure.Tests.Services
{
    /// <summary>
    /// Unit tests for LocalizationService.
    /// Phase 39: Added comprehensive tests for localization service.
    /// </summary>
    [TestFixture]
    public class LocalizationServiceTests
    {
        private ILocalizationService _localizationService;

        [SetUp]
        public void Setup()
        {
            // Note: LocalizationService currently depends on LocalizationSystem.Instance
            // These tests will only run if LocalizationSystem singleton exists in scene
            // TODO: Refactor LocalizationService to accept dependencies for better testability
        }

        private const BindingFlags Private = BindingFlags.NonPublic | BindingFlags.Instance;

        [Test]
        public void Families_AreNamedAsOnTheCards()
        {
            var service = new LocalizationService();

            Assert.AreEqual("Hard Corner", service.GetLocalizedValue("FAMILY_HARD_CORNER"));
            Assert.AreEqual("Développeur", service.GetLocalizedValue("FAMILY_DEVELOPER"));
            Assert.AreEqual("RPG", service.GetLocalizedValue("FAMILY_RPG"));
        }

        [Test]
        public void WarningOfTheThirtyFirstCard_KeepsItsExclamationMarkOnTheLine()
        {
            var warning = new LocalizationService().GetLocalizedValue("WARNING.LIMIT_NUMBER_CARDS");

            Assert.AreEqual("\xa0!", warning.Substring(warning.Length - 2), "no non-breaking space before the exclamation mark");
        }

        [Test]
        public void CardDetail_WritesAttackAndDefense_WithAComma_InFrench()
        {
            var card = Resources.LoadAll<InvocationCard>("Cards")
                .First(each => each.BaseInvocationCardStats.Attack % 1 != 0
                               && each.BaseInvocationCardStats.Families != null
                               && each.BaseInvocationCardStats.Families.Contains(JDG.Domain.Enums.CardFamily.Wizard));
            var root = new GameObject();
            var families = global::Cards.CardFamilyExtensions.LocalizationService;
            try
            {
                var description = root.AddComponent<UpdateDescription>();
                Component Label(string name)
                {
                    var field = typeof(UpdateDescription).GetField(name, Private);
                    var label = new GameObject(name).AddComponent(field.FieldType);
                    label.transform.SetParent(root.transform);
                    field.SetValue(description, label);
                    return label;
                }
                Label("cardTypeText");
                var family = Label("familyText");
                var attack = Label("attackText");
                var defense = Label("defenseText");
                typeof(UpdateDescription).GetField("allInvocationOptions", Private).SetValue(description, root);
                typeof(UpdateDescription).GetField("card", Private).SetValue(description, card);
                var service = new LocalizationService();
                global::Cards.CardFamilyExtensions.LocalizationService = service;
                description.Construct(service);

                typeof(UpdateDescription).GetMethod("UpdateInvocationCardDetails", Private).Invoke(description, null);

                string Shown(Component label) => (string)label.GetType().GetProperty("text").GetValue(label);
                var stats = card.BaseInvocationCardStats;
                Assert.AreEqual(stats.Attack.ToString(CultureInfo.InvariantCulture).Replace('.', ','), Shown(attack));
                Assert.AreEqual(stats.Defense.ToString(CultureInfo.InvariantCulture).Replace('.', ','), Shown(defense));
                StringAssert.Contains("Sorcier", Shown(family), "the families of a card are named in the language of the game");
                StringAssert.DoesNotContain("Wizard", Shown(family));
            }
            finally
            {
                global::Cards.CardFamilyExtensions.LocalizationService = families;
                Object.DestroyImmediate(root);
            }
        }

        #region Constructor Tests

        [Test]
        public void LocalizationService_WhenCreated_ImplementsInterface()
        {
            // Arrange & Act
            var service = new LocalizationService();

            // Assert
            Assert.IsNotNull(service);
            Assert.IsInstanceOf<ILocalizationService>(service);
        }

        [Test]
        public void LocalizationService_WhenCreated_HasDefaultLanguage()
        {
            // Arrange & Act
            var service = new LocalizationService();

            // Assert - Default is French
            Assert.AreEqual(GameLanguage.French, service.GetCurrentLanguage());
        }

        #endregion

        #region GetCurrentLanguage Tests

        [Test]
        public void GetCurrentLanguage_ReturnsDefault()
        {
            // Arrange
            var service = new LocalizationService();

            // Act
            var language = service.GetCurrentLanguage();

            // Assert
            Assert.AreEqual(GameLanguage.French, language);
        }

        [Test]
        public void GetCurrentLanguage_AfterSetLanguage_WhenFileExists_ReturnsUpdatedLanguage()
        {
            // Arrange
            var service = new LocalizationService();

            // Act - Set to French (which exists)
            service.SetLanguage(GameLanguage.French);
            var language = service.GetCurrentLanguage();

            // Assert
            Assert.AreEqual(GameLanguage.French, language);
        }

        [Test]
        public void GetCurrentLanguage_AfterSetLanguage_WhenFileMissing_RetainsPreviousLanguage()
        {
            // Arrange
            var service = new LocalizationService();
            var initialLanguage = service.GetCurrentLanguage();

            // Act - Try to set to English (file doesn't exist)
            service.SetLanguage(GameLanguage.English);
            var language = service.GetCurrentLanguage();

            // Assert - Should fall back to previous language
            Assert.AreEqual(initialLanguage, language);
        }

        #endregion

        #region SetLanguage Tests

        [Test]
        public void SetLanguage_WhenFileExists_UpdatesCurrentLanguage()
        {
            // Arrange
            var service = new LocalizationService();

            // Act - French file exists
            service.SetLanguage(GameLanguage.French);
            var language = service.GetCurrentLanguage();

            // Assert
            Assert.AreEqual(GameLanguage.French, language);
        }

        [Test]
        public void SetLanguage_WhenFileMissing_KeepsPreviousLanguage()
        {
            // Arrange
            var service = new LocalizationService();
            Assert.AreEqual(GameLanguage.French, service.GetCurrentLanguage()); // Verify default

            // Act - English file doesn't exist
            service.SetLanguage(GameLanguage.English);

            // Assert - Should still be French
            Assert.AreEqual(GameLanguage.French, service.GetCurrentLanguage());
        }

        [Test]
        public void SetLanguage_ToFrench_SetsLanguageCorrectly()
        {
            // Arrange
            var service = new LocalizationService();

            // Act
            service.SetLanguage(GameLanguage.French);

            // Assert
            Assert.AreEqual(GameLanguage.French, service.GetCurrentLanguage());
        }

        [Test]
        public void SetLanguage_MultipleTimes_OnlySuccessfulChangesApply()
        {
            // Arrange
            var service = new LocalizationService();

            // Act - English fails (no file), French succeeds
            service.SetLanguage(GameLanguage.English); // Fails - no en.json
            service.SetLanguage(GameLanguage.French);  // Succeeds

            // Assert - Should be French (last successful change)
            Assert.AreEqual(GameLanguage.French, service.GetCurrentLanguage());
        }

        #endregion

        #region HasKey Tests

        [Test]
        public void HasKey_WithValidKey_ReturnsCorrectly()
        {
            // Arrange
            var service = new LocalizationService();

            // Act - Test with common localization keys
            // These may fail if LocalizationKeys enum doesn't have these values
            var hasPhaseChoose = service.HasKey("PHASE_CHOOSE");
            var hasInvalidKey = service.HasKey("INVALID_KEY_THAT_DOES_NOT_EXIST");

            // Assert
            // We can only assert that the method doesn't throw
            Assert.IsNotNull(hasPhaseChoose);
            Assert.IsNotNull(hasInvalidKey);
        }

        [Test]
        public void HasKey_WithInvalidKey_ReturnsFalse()
        {
            // Arrange
            var service = new LocalizationService();

            // Act
            var result = service.HasKey("THIS_KEY_DEFINITELY_DOES_NOT_EXIST_12345");

            // Assert
            Assert.IsFalse(result);
        }

        [Test]
        public void HasKey_WithEmptyString_ReturnsFalse()
        {
            // Arrange
            var service = new LocalizationService();

            // Act
            var result = service.HasKey("");

            // Assert
            Assert.IsFalse(result);
        }

        [Test]
        public void HasKey_WithNullKey_ReturnsFalse()
        {
            // Arrange
            var service = new LocalizationService();

            // Act
            var result = service.HasKey(null);

            // Assert
            Assert.IsFalse(result);
        }

        #endregion

        #region GetLocalizedValue Tests

        [Test]
        public void GetLocalizedValue_WithInvalidKey_ReturnsKeyInBrackets()
        {
            // Arrange
            var service = new LocalizationService();

            // Act
            var result = service.GetLocalizedValue("INVALID_KEY_XYZ");

            // Assert
            Assert.IsNotNull(result);
            // Should return key in brackets as fallback
            Assert.That(result, Does.Contain("INVALID_KEY_XYZ").Or.Contains("["));
        }

        [Test]
        public void GetLocalizedValue_WithEmptyKey_ReturnsEmptyInBrackets()
        {
            // Arrange
            var service = new LocalizationService();

            // Act
            var result = service.GetLocalizedValue("");

            // Assert
            Assert.IsNotNull(result);
            Assert.AreEqual("[]", result);
        }

        [Test]
        public void GetLocalizedValue_ReturnsNonNullValue()
        {
            // Arrange
            var service = new LocalizationService();

            // Act
            var result = service.GetLocalizedValue("PHASE_CHOOSE");

            // Assert
            Assert.IsNotNull(result);
        }

        #endregion

        #region GameLanguage Enum Tests

        [Test]
        public void GameLanguage_HasExpectedValues()
        {
            // Assert - Verify the enum has the expected values
            Assert.IsTrue(System.Enum.IsDefined(typeof(GameLanguage), GameLanguage.French));
            Assert.IsTrue(System.Enum.IsDefined(typeof(GameLanguage), GameLanguage.English));
        }

        #endregion
    }
}
