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

        [TestCase("Assets/Scenes/Game.unity", "GameLoop")]
        [TestCase("Assets/Scenes/TutoPlayerGame.unity", "TutoPlayerGameLoop")]
        public void TheLoopOfAScene_HoldsTheLargeCardImage(string scenePath, string loop)
        {
            WithFieldOfTheLoop(scenePath, loop, "bigImageCard", value =>
            {
                var image = value as GameObject;
                Assert.IsNotNull(image, $"{loop}.bigImageCard is not assigned in {scenePath}: a long press shows nothing");
                Assert.IsNotNull(image.GetComponent<UnityEngine.UI.Image>(), "the large card has no Image to draw the card on");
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
                Assert.GreaterOrEqual(background.color.a, 0.6f, "the board shows through the panel");
            });
        }

        /// <summary>The atlas of the font is filled while the game runs: a character is drawn when the font file has it.</summary>
        [TestCase("Assets/Scenes/Game.unity")]
        [TestCase("Assets/Scenes/TutoPlayerGame.unity")]
        public void TheDetailOfACard_CanDrawTheLigatureAndTheNonBreakingSpace(string scenePath)
        {
            InScene(scenePath, behaviours =>
            {
                var panel = System.Array.Find(behaviours, each => each.name == "DetailCardPanel").transform;
                var fonts = new System.Collections.Generic.HashSet<Object>();
                foreach (var text in panel.GetComponentsInChildren<UnityEngine.UI.MaskableGraphic>(true))
                {
                    var font = new SerializedObject(text).FindProperty("m_fontAsset");
                    if (font != null) fonts.Add(font.objectReferenceValue);
                }

                Assert.IsNotEmpty(fonts, "no text on DetailCardPanel");
                foreach (var font in fonts)
                {
                    Assert.IsTrue(CanDraw(font, 0x153), $"{font.name} has no « œ »: a phone shows a square");
                    Assert.IsTrue(CanDraw(font, 0xa0), $"{font.name} has no non-breaking space: a phone shows a square");
                    Assert.IsFalse(CanDraw(font, 0x4e2d), "the check finds a Chinese character, which the font does not have");
                }
            });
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
                // 700 wide on each side of its centre: further right, it covers the "P" of "Point de vie J2"
                Assert.LessOrEqual(box.anchoredPosition.x + box.sizeDelta.x / 2, 630f, "the dialogue box covers the life label");
            });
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
