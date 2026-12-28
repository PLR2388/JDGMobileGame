using JDG.Infrastructure.Services;
using NUnit.Framework;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;
using UnityEngine.TestTools;
using UnityEngine.TextCore.LowLevel;

namespace JDG.Infrastructure.Tests.Services
{
    /// <summary>
    /// The game loop hides the next-phase button while a choice window is open (the target of an attack, the
    /// protector of Patate), and a long press on a card of the board shows it large. The scenes must give the
    /// loop that button and that image, or the turn passes during a choice and the long press shows nothing.
    /// </summary>
    [TestFixture]
    public class GameSceneWiringTests
    {
        [Test]
        public void GameLoopOfTheGameScene_HoldsTheNextPhaseButton()
        {
            WithFieldOfTheLoop("Assets/Scenes/Game.unity", "GameLoop", "nextPhaseButton", button =>
            {
                Assert.IsNotNull(button, "GameLoop.nextPhaseButton is not assigned in Game.unity");
                Assert.AreEqual("NextActionButton", button.name);
            });
        }

        [TestCase("Assets/Scenes/Game.unity")]
        [TestCase("Assets/Scenes/TutoPlayerGame.unity")]
        public void ALongPress_EnlargesACardAfterSixTenthsOfASecond(string scenePath)
        {
            InScene(scenePath, behaviours => Assert.AreEqual(0.6f,
                new SerializedObject(System.Array.Find(behaviours, each => each.GetType().Name == "InputManager")).FindProperty("clickDuration").floatValue, 1e-4f));
        }

        [TestCase("Assets/Scenes/Game.unity", "GameLoop")]
        [TestCase("Assets/Scenes/TutoPlayerGame.unity", "TutoPlayerGameLoop")]
        public void TheLoopOfAScene_HoldsTheLargeCardImage(string scenePath, string loop)
        {
            WithFieldOfTheLoop(scenePath, loop, "bigImageCard", value =>
            {
                var image = value as GameObject;
                Assert.IsNotNull(image, $"{loop}.bigImageCard is not assigned in {scenePath}: a long press shows nothing");
                Assert.IsNotNull(image.GetComponent<UnityEngine.UI.Image>(), "the large card has no Image to draw the card on");
                Assert.IsFalse(image.GetComponent<UnityEngine.UI.Image>().raycastTarget,
                    "the large card catches the touch: the finger that slides to another card does not show it");
            });
        }

        [TestCase("Assets/Scenes/Game.unity")]
        [TestCase("Assets/Scenes/TutoPlayerGame.unity")]
        public void TheDetailOfACard_IsDarkEnoughForItsWhiteTexts(string scenePath)
        {
            InScene(scenePath, behaviours =>
            {
                var background = (UnityEngine.UI.Image)System.Array.Find(behaviours,
                    each => each.name == "DetailCardPanel" && each is UnityEngine.UI.Image);
                Assert.IsNotNull(background, $"no background on DetailCardPanel in {scenePath}");
                Assert.LessOrEqual(background.color.maxColorComponent, 0.3f, "white texts on a light panel");
                Assert.AreEqual(1f, background.color.a, "the board shows through the panel");
            });
        }

        /// <summary>The atlas of the font is filled while the game runs: a character is drawn when the font file has it.</summary>
        [TestCase("Assets/Scenes/Game.unity")]
        [TestCase("Assets/Scenes/TutoPlayerGame.unity")]
        public void TheDetailOfACard_CanDrawFrench(string scenePath)
        {
            InScene(scenePath, behaviours =>
                AssertItsFontsDrawFrench(System.Array.Find(behaviours, each => each.name == "DetailCardPanel").transform));
        }

        [Test]
        public void TheTextOfTheTutorial_CanDrawFrench()
        {
            InScene("Assets/Scenes/TutoPlayerGame.unity", behaviours =>
                AssertItsFontsDrawFrench(System.Array.Find(behaviours, each => each.name == "DialogueBox").transform));
        }

        [Test]
        public void TheMessageBox_CanDrawFrench() =>
            AssertItsFontsDrawFrench(AssetDatabase.LoadAssetAtPath<GameObject>("Assets/Prefabs/MessageBox.prefab").transform);

        private static void AssertItsFontsDrawFrench(Transform parent)
        {
            var fonts = new System.Collections.Generic.HashSet<Object>();
            foreach (var text in parent.GetComponentsInChildren<UnityEngine.UI.MaskableGraphic>(true))
            {
                var font = new SerializedObject(text).FindProperty("m_fontAsset");
                if (font != null) fonts.Add(font.objectReferenceValue);
            }

            Assert.IsNotEmpty(fonts, $"no text on {parent.name}");
            foreach (var font in fonts)
            {
                foreach (var character in "œŒÉÈÀÇÔÙ€")
                {
                    Assert.IsTrue(CanDraw(font, character), $"{font.name} has no « {character} »: a phone shows a square");
                }

                Assert.IsTrue(CanDraw(font, 0xa0), $"{font.name} has no non-breaking space: a phone shows a square");
                Assert.IsFalse(CanDraw(font, 0x4e2d), "the check finds a Chinese character, which the font does not have");
            }
        }

        // The font file is read directly: asking the font asset would add the character to it and change the asset
        private static bool CanDraw(Object fontAsset, uint character)
        {
            var asset = new SerializedObject(fontAsset);
            var file = asset.FindProperty("m_SourceFontFile").objectReferenceValue as Font;
            if (asset.FindProperty("m_AtlasPopulationMode").intValue == 1 && file != null
                && FontEngine.LoadFontFace(file, 90) == FontEngineError.Success
                && FontEngine.TryGetGlyphIndex(character, out var glyph) && glyph != 0) return true;

            var fallbacks = asset.FindProperty("m_FallbackFontAssetTable");
            for (var i = 0; i < fallbacks.arraySize; i++)
            {
                if (CanDraw(fallbacks.GetArrayElementAtIndex(i).objectReferenceValue, character)) return true;
            }

            return false;
        }

        [Test]
        public void TheTitleOfAMessageBox_ShrinksInsteadOfWrapping()
        {
            var prefab = AssetDatabase.LoadAssetAtPath<GameObject>("Assets/Prefabs/MessageBox.prefab");
            var title = System.Array.Find(prefab.GetComponentsInChildren<Transform>(true), each => each.name == "TitleText");
            var text = new SerializedObject(title.GetComponent("TMP_Text"));
            Assert.IsTrue(text.FindProperty("m_enableAutoSizing").boolValue, "the title of a window keeps its size");
            Assert.AreEqual(36f, text.FindProperty("m_fontSizeMax").floatValue, "the title of a window grows");
        }

        [Test]
        public void TheLabelOfTheCardChoiceButton_IsCentredWithAMargin()
        {
            InScene("Assets/Scenes/MainScreen.unity", behaviours =>
            {
                var label = (RectTransform)System.Array.Find(behaviours, each => each.name == "CardChoiceButton")
                    .transform.Find("Text");
                Assert.AreEqual(0f, label.anchoredPosition.x, "the label is off centre");
                Assert.AreEqual(-60f, label.sizeDelta.x, "the label has no margin in its button");
            });
        }

        [Test]
        public void TheCredits_AreInThePlural_AndTheirButtonIsCentred()
        {
            InScene("Assets/Scenes/MainScreen.unity", behaviours =>
            {
                var button = System.Array.Find(behaviours, each => each.name == "CreditButton").GetComponentInChildren<UnityEngine.UI.Text>(true);
                var title = System.Array.Find(behaviours, each => each.name == "Dev").transform.parent.Find("Header").GetComponent<UnityEngine.UI.Text>();
                Assert.AreEqual("Crédits", button.text);
                Assert.AreEqual("Crédits", title.text);
                Assert.AreEqual(Vector2.zero, button.rectTransform.anchoredPosition, "the label is off centre in its button");
                Assert.AreEqual(TextAnchor.MiddleCenter, button.alignment, "the label is off centre in its rectangle");
            });
        }

        [Test]
        public void TheCreditLines_AreInTheColumnOfTheMenuButtons()
        {
            InScene("Assets/Scenes/MainScreen.unity", behaviours =>
            {
                var lines = System.Array.Find(behaviours, each => each.name == "Dev").transform.parent;
                foreach (var name in new[] { "Dev", "Graphiste", "Musique", "Sound Effect", "Musique2" })
                {
                    Assert.AreEqual(693f, ((RectTransform)lines.Find(name)).anchoredPosition.x, $"{name} is off centre");
                }
            });
        }

        [Test]
        public void TheCreditLines_AreAllWrittenAsARoleAndAName_WithoutAWordInCapitals()
        {
            InScene("Assets/Scenes/MainScreen.unity", behaviours =>
            {
                var lines = System.Array.Find(behaviours, each => each.name == "Dev").transform.parent;
                foreach (var name in new[] { "Dev", "Graphiste", "Musique", "Sound Effect", "Musique2" })
                    StringAssert.IsMatch(@"^\p{Lu}[\p{Ll} ]+ - (?!.*\p{Lu}{2}).+$", lines.Find(name).GetComponent<UnityEngine.UI.Text>().text);
            });
        }

        [Test]
        public void TheCreditLines_AreEvenlySpaced()
        {
            InScene("Assets/Scenes/MainScreen.unity", behaviours =>
            {
                var lines = System.Array.Find(behaviours, each => each.name == "Dev").transform.parent;
                var heights = System.Array.ConvertAll(new[] { "Dev", "Graphiste", "Musique", "Sound Effect", "Musique2" },
                    name => ((RectTransform)lines.Find(name)).anchoredPosition.y);
                for (var i = 1; i < heights.Length; i++)
                    Assert.AreEqual(48f, heights[i - 1] - heights[i], 0.01f, $"between the lines {i} and {i + 1}");
            });
        }

        [Test]
        public void TheChoiceOfCards_IsCentred_WithItsButtonsAtOneHeight_AndTheTextsOfPlayerOne()
        {
            InScene("Assets/Scenes/MainScreen.unity", behaviours =>
            {
                var choice = System.Array.Find(behaviours, each => each.name == "GameButton").transform.parent;
                var title = choice.Find("Label").GetComponent<UnityEngine.UI.Text>();
                var next = choice.Find("GameButton");
                Assert.AreEqual(0f, title.rectTransform.anchoredPosition.x, "the title is off centre");
                Assert.AreEqual(((RectTransform)next).anchoredPosition.y, ((RectTransform)choice.Find("BackButton")).anchoredPosition.y, "one button is higher");

                // the scene holds the texts of the first opening, the language file those of every change of player
                var service = new LocalizationService();
                Assert.AreEqual("Choix des cartes du joueur 1", title.text);
                Assert.AreEqual(title.text, service.GetLocalizedValue("CARD_CHOICE.TITLE.PLAYER_ONE"));
                Assert.AreEqual("Choix des cartes du joueur 2", service.GetLocalizedValue("CARD_CHOICE.TITLE.PLAYER_TWO"));
                Assert.AreEqual("Au joueur 2", next.GetComponentInChildren<UnityEngine.UI.Text>(true).text);
                Assert.AreEqual("Au joueur 2", service.GetLocalizedValue("CARD_CHOICE.BUTTON.PLAYER_ONE"));
            });
        }

        [TestCase("Assets/Scenes/Game.unity", "PutCardButton", "DetailCardButton", "AttackButton", "SpecialButton", "NextActionButton", "InHandButton")]
        [TestCase("Assets/Scenes/TutoPlayerGame.unity", "PutCardButton", "DetailCardButton", "AttackButton", "SpecialButton", "NextActionButton", "InHandButton")]
        public void AButtonThatIsOff_IsOpaque_AndLooksOff(string scenePath, params string[] buttons)
        {
            InScene(scenePath, behaviours =>
            {
                foreach (var name in buttons)
                {
                    var button = System.Array.Find(behaviours, each => each.name == name && each is UnityEngine.UI.Button)
                        .GetComponent<UnityEngine.UI.Button>();
                    var (colors, drawn) = (button.colors, button.targetGraphic.color);  // the colour of the state multiplies the one of the graphic: black stays black
                    Assert.AreEqual(1f, colors.disabledColor.a, $"what is under {name} shows through it");
                    Assert.LessOrEqual((drawn * colors.disabledColor).grayscale, (drawn * colors.normalColor).grayscale - 0.25f, $"{name} looks as if it could be pressed");
                }
            });
        }

        /// <summary>The strip of an equipment that its invocation leaves free is the top of the card, for the player who reads it.</summary>
        [Test]
        public void TheEquipments_ShowTheirTitle_InTheColumnOfTheirInvocation()
        {
            const float height = 22.9f;  // of a card on the board
            foreach (var (player, up) in new[] { ("Player1Locations", 1f), ("Player2Locations", -1f) })
            {
                var places = (PlayerCardLocations)typeof(global::Cards.CardLocation)
                    .GetField(player, System.Reflection.BindingFlags.NonPublic | System.Reflection.BindingFlags.Static).GetValue(null);
                for (var slot = 0; slot < 4; slot++)
                {
                    var (invocation, equipment, effect) = (places.InvocationCards[slot], places.EquipmentCards[slot], places.EffectCards[slot]);
                    Assert.AreEqual(invocation.x, equipment.x, $"{player} {slot}: the equipment is beside its invocation");
                    Assert.GreaterOrEqual((equipment.z - invocation.z) * up, 8f, $"{player} {slot}: the title of the equipment is covered");
                    Assert.Less(equipment.z * up + height / 2f, 0f, $"{player} {slot}: the equipment reaches the one of the opponent");
                    Assert.Less(effect.z * up + height / 2f, invocation.z * up - height / 2f, $"{player} {slot}: the effect card is covered");
                }
            }
        }

        [Test]
        public void TheLabelsTheTutorialPulses_AreDark()
        {
            InScene("Assets/Scenes/TutoPlayerGame.unity", behaviours =>
            {
                foreach (var name in new[] { "NextActionButton", "InHandButton" })
                {
                    var button = System.Array.Find(behaviours, each => each.name == name);
                    var text = new SerializedObject(button.transform.GetChild(0).GetComponent("TMP_Text"));
                    Assert.Less(text.FindProperty("m_fontColor").colorValue.r, 0.3f, $"{name}: white label on a white button");
                    Assert.AreEqual(4281479730u, (uint)text.FindProperty("m_fontColor32.rgba").longValue, $"{name}: m_fontColor32");
                }
            });
        }

        [Test]
        public void TheDialogueBoxOfTheTutorial_LeavesTheLifeLabelOfPlayerTwoFree()
        {
            InScene("Assets/Scenes/TutoPlayerGame.unity", behaviours =>
            {
                var box = (RectTransform)System.Array.Find(behaviours, each => each.name == "DialogueBox").transform;
                // 700 wide on each side of its centre: further right, it covers the "P" of "Points de vie J2"
                Assert.LessOrEqual(box.anchoredPosition.x + box.sizeDelta.x / 2, 630f, "the dialogue box covers the life label");
            });
        }

        [Test]
        public void TheButtonsOfTheMenus_HaveTheirLabelInTheirMiddle()
        {
            InScene("Assets/Scenes/MainScreen.unity", behaviours =>
            {
                var labels = System.Linq.Enumerable.ToArray(System.Linq.Enumerable.Where(System.Linq.Enumerable.OfType<UnityEngine.UI.Text>(behaviours),
                    text => text.GetComponentInParent<UnityEngine.UI.Button>(true) != null));
                Assert.Greater(labels.Length, 15, "the labels of the menus were not found");
                foreach (var label in labels)
                {
                    Assert.AreEqual(Vector2.zero, label.rectTransform.anchoredPosition, $"« {label.text} » is beside the middle of its button");
                    Assert.AreEqual(TextAnchor.MiddleCenter, label.alignment, $"« {label.text} »");
                }
            });
        }

        /// <summary>
        /// A corner of the paper around the card shows on the black panel of the detail and in the hand.
        /// </summary>
        [Test]
        public void TheScansOfTheCards_HaveNoWhiteCorner()
        {
            var white = new System.Collections.Generic.List<string>();
            var cards = Resources.LoadAll<global::Cards.Card>("Cards");
            Assert.Greater(cards.Length, 160, "the cards were not found");
            foreach (var card in cards)
            {
                var scan = new Texture2D(2, 2);
                scan.LoadImage(System.IO.File.ReadAllBytes(AssetDatabase.GetAssetPath(card.MaterialCard.mainTexture)));
                foreach (var x in new[] { 0, 2, scan.width - 3, scan.width - 1 })
                foreach (var y in new[] { 0, 2, scan.height - 3, scan.height - 1 })
                    if (scan.GetPixel(x, y).grayscale > 0.3f && !white.Contains(card.name)) white.Add(card.name);
                Object.DestroyImmediate(scan);
            }

            Assert.IsEmpty(white);
        }

        // The check runs while the scene is open: closing it destroys what the field points to
        private static void WithFieldOfTheLoop(string scenePath, string loop, string field, System.Action<Object> check)
        {
            InScene(scenePath, behaviours =>
            {
                var behaviour = System.Array.Find(behaviours, each => each.GetType().Name == loop);
                Assert.IsNotNull(behaviour, $"no {loop} in {scenePath}");
                check(new SerializedObject(behaviour).FindProperty(field).objectReferenceValue);
            });
        }

        private static void InScene(string scenePath, System.Action<MonoBehaviour[]> check)
        {
            LogAssert.ignoreFailingMessages = true; // opening a scene logs for what it holds
            var scene = EditorSceneManager.OpenScene(scenePath, OpenSceneMode.Additive);
            try
            {
                var behaviours = new System.Collections.Generic.List<MonoBehaviour>();
                foreach (var root in scene.GetRootGameObjects())
                {
                    behaviours.AddRange(root.GetComponentsInChildren<MonoBehaviour>(true));
                }

                behaviours.RemoveAll(each => each == null); // a script the project no longer has
                check(behaviours.ToArray());
            }
            finally
            {
                EditorSceneManager.CloseScene(scene, true);
                LogAssert.ignoreFailingMessages = false;
            }
        }
    }
}
