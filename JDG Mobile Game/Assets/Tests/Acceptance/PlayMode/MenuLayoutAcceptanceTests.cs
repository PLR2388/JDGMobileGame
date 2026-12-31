using System.Collections;
using System.Collections.Generic;
using System.Linq;
using NUnit.Framework;
using UnityEngine;
using UnityEngine.SceneManagement;
using UnityEngine.TestTools;
using UnityEngine.UI;

namespace JDG.Acceptance.PlayMode
{
    /// <summary>The photo behind the menus and the column of each menu, on the shapes of screen of the phones.</summary>
    [TestFixture]
    public class MenuLayoutAcceptanceTests
    {
        private const float Pixel = 1f;

        private static readonly (int width, int height)[] Screens =
            { (1280, 720), (1920, 1080), (2340, 1080), (2400, 1080), (2520, 1080) };

        // each menu with its title
        private static readonly (string menu, string title)[] Menus =
        {
            ("StartScreen", "Title"), ("OptionScreen", "Header"), ("GameModeScreen", "Title"),
            ("TwoPlayerScreen", "Title"), ("OnePlayerScreen", "Title"), ("CreditScreen", "Header"),
        };

        [SetUp]
        public void SetUp() => LogAssert.ignoreFailingMessages = true;

        [TearDown]
        public void TearDown()
        {
            Time.captureDeltaTime = 0f;  // a set-up that failed may have left the fast time on
            LogAssert.ignoreFailingMessages = false;
        }

        [UnityTest, Timeout(180000)]
        public IEnumerator test_Photo_KeepsItsProportions_AndCoversTheScreen()
        {
            yield return EnterMainScreen();
            var photo = Background().GetComponent<Image>();
            var source = photo.sprite.rect;
            var wrong = new List<string>();
            foreach (var (width, height) in Screens)
            {
                using var screen = new ScreenPicture(width, height);
                yield return null;
                yield return null;  // the canvas has the scale of this screen
                var drawn = OnScreen(photo.transform);
                if (Mathf.Abs(drawn.width / drawn.height - source.width / source.height) > 0.005f)
                    wrong.Add($"{width}x{height}: the photo is drawn {drawn.width / drawn.height:0.00} wide for 1 high, its source {source.width / source.height:0.00}");
                if (drawn.xMin > Pixel || drawn.yMin > Pixel || drawn.xMax < width - Pixel || drawn.yMax < height - Pixel)
                    wrong.Add($"{width}x{height}: the photo does not cover the screen, {drawn}");
                if (Vector2.Distance(drawn.center, new Vector2(width, height) / 2f) > Pixel)
                    wrong.Add($"{width}x{height}: the photo is not centred, {drawn}");
            }
            CollectionAssert.IsEmpty(wrong);
        }

        [UnityTest, Timeout(180000)]
        public IEnumerator test_TitleAndButtonsOfAMenu_ShareOneAxis()
        {
            var wrong = new List<string>();
            yield return ForEachMenu((where, title, column) =>
            {
                foreach (var button in column.Where(each => Mathf.Abs(each.center.x - title.center.x) > Pixel))
                    wrong.Add($"{where}: the title is at x {title.center.x:0}, a button at {button.center.x:0}");
            });
            CollectionAssert.IsEmpty(wrong);
        }

        [UnityTest, Timeout(180000)]
        public IEnumerator test_ButtonsOfAMenu_HaveOneWidth()
        {
            var wrong = new List<string>();
            yield return ForEachMenu((where, title, column) =>
            {
                var widths = column.Select(each => each.width).ToArray();
                if (widths.Max() - widths.Min() > Pixel)
                    wrong.Add($"{where}: the buttons are {string.Join(", ", widths.Select(each => each.ToString("0")))} wide");
            });
            CollectionAssert.IsEmpty(wrong);
        }

        [UnityTest, Timeout(180000)]
        public IEnumerator test_SlidersOfTheOptions_ShareTheAxisOfTheTitle_AndTheirLabelsStartWithThem()
        {
            var wrong = new List<string>();
            yield return ForEachMenu((where, title, _) =>
            {
                if (!where.StartsWith("OptionScreen")) return;
                var options = Background().Find("OptionScreen");
                foreach (var volume in new[] { "VolumeMusic", "VolumeSoundEffect" })
                {
                    var slider = OnScreen(options.Find(volume + "Slider"));
                    var label = options.Find(volume + "Text").GetComponent<Text>();
                    var start = label.transform.TransformPoint(label.cachedTextGenerator.GetCharactersArray()[0].cursorPos / label.pixelsPerUnit).x;
                    Debug.Log($"[options] {where}: {volume} at x {slider.center.x:0.0}, its label from {start:0.0}, the slider from {slider.xMin:0.0}");
                    if (Mathf.Abs(slider.center.x - title.center.x) > Pixel)
                        wrong.Add($"{where}: the title is at x {title.center.x:0}, {volume} at {slider.center.x:0}");
                    if (Mathf.Abs(start - slider.xMin) > 0.05f * slider.width)
                        wrong.Add($"{where}: {volume} starts at x {slider.xMin:0}, its label at {start:0}");
                }
            });
            CollectionAssert.IsEmpty(wrong);
        }

        private static IEnumerator ForEachMenu(System.Action<string, Rect, Rect[]> look)
        {
            yield return EnterMainScreen();
            var background = Background();
            foreach (var (width, height) in Screens)
            {
                using var screen = new ScreenPicture(width, height);
                foreach (var (menu, titleName) in Menus)
                {
                    foreach (Transform each in background) each.gameObject.SetActive(each.name == menu);
                    yield return null;
                    yield return null;  // the canvas has the scale of this screen
                    var shown = background.Find(menu);
                    // the button of the credits is in the corner, outside the column
                    var column = shown.GetComponentsInChildren<Button>().Where(button => button.name != "CreditButton")
                        .Select(button => OnScreen(button.transform)).ToArray();
                    Assert.IsNotEmpty(column, "setup: no button in " + menu);
                    look($"{menu} at {width}x{height}", OnScreen(shown.Find(titleName)), column);
                }
            }
        }

        private static Transform Background() => GameObject.Find("Canvas/Background").transform;

        private static IEnumerator EnterMainScreen()
        {
            var previousDelta = Time.captureDeltaTime;
            Time.captureDeltaTime = 1f / 30f;  // experiment: the waits of the set-up count frames, not real seconds
            try
            {
                yield return SceneManager.LoadSceneAsync("_preload");  // it goes on to the menus by itself
                var limit = Time.realtimeSinceStartup + 30f;
                while (SceneManager.GetActiveScene().name != "MainScreen" && Time.realtimeSinceStartup < limit) yield return null;
                Assert.AreEqual("MainScreen", SceneManager.GetActiveScene().name, "setup: the menus did not open");
                yield return null;
            }
            finally { Time.captureDeltaTime = previousDelta; }
        }

        private static Rect OnScreen(Transform place)
        {
            var corners = new Vector3[4];
            ((RectTransform)place).GetWorldCorners(corners);
            return Rect.MinMaxRect(corners[0].x, corners[0].y, corners[2].x, corners[2].y);
        }
    }
}
