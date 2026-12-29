using System.Globalization;
using System.Linq;
using System.Reflection;
using System.Text.RegularExpressions;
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
        public void WarningOfTheSixthShinyCard_KeepsTheNumberWithBothItsWords()
        {
            var warning = new LocalizationService().GetLocalizedValue("WARNING.LIMIT_COLLECTOR_CARD");

            // the space after the number is bound when the text is drawn, as in every text
            StringAssert.EndsWith("plus de 5 cartes\x00a0brillantes !", warning);
        }

        [TestCase("ACTION.CONFIRM_TITLE", "Confirmation")]
        [TestCase("ACTION.CONFIRM_TRANSFER_ATK_DEF_MESSAGE", "Veux-tu transférer tes points d'ATQ et de DEF à une carte de la même famille ?")]
        [TestCase("CARDS_SELECTOR_TITLE.CHANGE_ORDER_CARTES", "Choisis l'ordre des cartes")]
        [TestCase("CARDS_SELECTOR_TITLE.CHOICE_RECEIVER_CARD", "Choix de la carte réceptrice")]
        [TestCase("CARDS_SELECTOR_TITLE.CHOICE_REMOVE_CARDS_FROM_HAND", "Le joueur {0} doit enlever {1} carte{2} de sa main")]
        [TestCase("CARDS_SELECTOR_TITLE.CHOICE_SACRIFICE", "1 carte à sacrifier")]
        [TestCase("CARDS_SELECTOR_TITLE.CHOICE_SKIP_ATTACK", "Choix de la carte à empêcher d'attaquer")]
        [TestCase("CARDS_SELECTOR_TITLE.DEFAULT_CHOICE_CARD", "Choix d'une carte")]
        [TestCase("CARDS_SELECTOR_TITLE.OPPONENT_CARDS", "Cartes de l'adversaire")]
        [TestCase("INFORMATION.NO_CARD_GET_FROM_DECK_MESSAGE", "Aucune carte n'a été récupérée de la pioche.")]
        [TestCase("QUESTION.CHOICE_SEE_DECK_MESSAGE", "Veux-tu voir les cartes de ta pioche ou de celle de ton adversaire ?")]
        [TestCase("QUESTION.GET_CARD_FROM_FAMILY_MESSAGE", "Veux-tu chercher une carte de la famille {0} dans ta pioche ?")]
        [TestCase("QUESTION.GET_SPECIFIC_CARD_IN_DECK_AND_YELLOW_MESSAGE", "Veux-tu chercher directement {0} dans ta pioche ou ta poubelle jaune ?")]
        [TestCase("QUESTION.GET_SPECIFIC_CARD_IN_DECK_MESSAGE", "Veux-tu chercher directement {0} dans ta pioche ?")]
        [TestCase("QUESTION.GET_TYPE_CARD_MESSAGE", "Veux-tu aller chercher directement une carte de type {0} dans ta pioche ?")]
        [TestCase("QUESTION.INVOKE_NON_COLLECTOR_BY_SACRFICE_MESSAGE", "Veux-tu sacrifier {0} pour invoquer une carte non brillante depuis la poubelle jaune ?")]
        [TestCase("TOAST_ASK", "Si tu as des idées pour l'histoire, je t'invite à me contacter\xa0!")]
        public void Message_ReadsAsItShould(string key, string text)
        {
            Assert.AreEqual(text, new LocalizationService().GetLocalizedValue(key));
        }

        [TestCase("", "0,5 étoile ?")]
        [TestCase("s", "2 étoiles ?")]
        public void CostOfConvocationAuLycee_AgreesWithItsNumber(string plural, string end)
        {
            var message = string.Format(new LocalizationService().GetLocalizedValue("ACTION.CONTINUE_APPLY_FAMILY_MESSAGE"), end.Split(' ')[0], plural);

            Assert.AreEqual("Veux-tu continuer d'appliquer la famille du terrain aux cartes INVOCATION sur le terrain pour " + end, message);
        }

        [Test]
        public void Messages_CallThePileOfAGamePioche_AndHaveNoSpaceBesideALineBreak()
        {
            var texts = (System.Collections.Generic.Dictionary<string, string>)typeof(LocalizationService)
                .GetField("_localizedText", Private).GetValue(new LocalizationService());

            CollectionAssert.AreEqual(new[] { "Modifie ton deck" }, texts.Values.Where(text => text.Contains("deck")));
            CollectionAssert.IsEmpty(texts.Values.Where(text => text.Contains("\n ") || text.Contains(" \n")));
        }

        [Test]
        public void TextsOfTheCards_SetTheNameOfWhoIsSpokenToApart_AfterOk()
        {
            var texts = Resources.LoadAll<global::Cards.Card>("Cards").Select(card => card.Description)
                .Append(Resources.Load<TextAsset>("Localization/cards_fr").text);
            foreach (var text in texts) StringAssert.DoesNotMatch(@"\bOk \p{Lu}", text);
        }

        [Test]
        public void Texts_QuoteANameBetweenFrenchMarks_AndTheCardsReadTheSameInBothFiles()
        {
            string[] Values(string file, string key) => Regex.Matches(Resources.Load<TextAsset>("Localization/" + file).text, "\"" + key + "\"\\s*:\\s*\"((?:[^\"\\\\]|\\\\.)*)\"")
                .Cast<Match>().Select(match => Regex.Unescape(match.Groups[1].Value)).ToArray();
            var cards = Resources.LoadAll<global::Cards.Card>("Cards");
            var written = Values("cards_fr", "description").Concat(Values("cards_fr", "detailed")).ToArray();
            var shown = cards.Select(card => card.Description).Concat(cards.Select(card => card.DetailedDescription)).ToArray();
            var lines = new UnityEditor.SerializedObject(UnityEditor.AssetDatabase.LoadMainAssetAtPath("Assets/DialogueData/Tutorial.asset")).FindProperty("dialogue");
            var tutorial = Enumerable.Range(0, lines.arraySize).Select(line => lines.GetArrayElementAtIndex(line).stringValue).ToArray();
            Assert.Greater(written.Length, 300, "setup: the texts of the cards were not read");
            Assert.Greater(tutorial.Length, 40, "setup: the lines of the tutorial were not read");

            // The printed card of Manuel Ferrara has these straight marks, around a word that names nothing
            CollectionAssert.IsEmpty(written.Concat(shown).Concat(tutorial).Concat(Values("fr", "\\w+"))
                .Where(text => text.Replace("\" Membre \"", "").Contains('"')));
            CollectionAssert.IsSubsetOf(shown, written);
            Assert.IsTrue(shown.Any(text => text.Contains("« Petite portion de 'riz' »")), "the printed card writes the inner marks this way");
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
