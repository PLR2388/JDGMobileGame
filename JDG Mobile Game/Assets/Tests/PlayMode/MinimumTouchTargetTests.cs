using NUnit.Framework;
using UnityEngine;
using UnityEngine.UI;

namespace JDG.PlayMode.Tests
{
    /// <summary>
    /// A button with a label is at least MinimumTouchTarget.MinimumPoints high and wide. On the 2340 px wide reference
    /// canvas of the Game scenes (a phone of 780 pt held in landscape, 3 px per pt) that is 3 canvas units per pt.
    /// </summary>
    [TestFixture]
    public class MinimumTouchTargetTests
    {
        private GameObject _canvasObject;

        [TearDown]
        public void TearDown()
        {
            if (_canvasObject != null) Object.DestroyImmediate(_canvasObject);
        }

        [Test]
        public void Enlarge_LabelledButtonLowerThanMinimum_GrowsToMinimumHeight()
        {
            var button = MakeButton(2340f, size: new Vector2(400f, 87f), labelled: true);

            var changed = MinimumTouchTarget.Enlarge(button);

            var rect = (RectTransform)button.transform;
            Assert.IsTrue(changed);
            Assert.AreEqual(MinimumTouchTarget.MinimumCanvasUnits(2340f), rect.rect.height, 0.01f);
            Assert.AreEqual(3f * MinimumTouchTarget.MinimumPoints, rect.rect.height, 0.01f, "3 canvas units per pt on the game canvas");
            Assert.AreEqual(400f, rect.rect.width, 0.01f, "the width was enough and stays");
        }

        [Test]
        public void Enlarge_OnTheSmallerReferenceCanvas_UsesTheSameShareOfTheScreen()
        {
            var button = MakeButton(1280f, size: new Vector2(200f, 50f), labelled: true);

            MinimumTouchTarget.Enlarge(button);

            Assert.AreEqual(MinimumTouchTarget.MinimumCanvasUnits(1280f), ((RectTransform)button.transform).rect.height, 0.01f);
        }

        [Test]
        public void Enlarge_OnACanvasThatExpands_GrowsToo()
        {
            var button = MakeButton(1280f, size: new Vector2(200f, 50f), labelled: true);
            _canvasObject.GetComponent<CanvasScaler>().screenMatchMode = CanvasScaler.ScreenMatchMode.Expand;

            Assert.IsTrue(MinimumTouchTarget.Enlarge(button), "the buttons of the menus lose their minimum size");
            Assert.AreEqual(MinimumTouchTarget.MinimumCanvasUnits(1280f), ((RectTransform)button.transform).rect.height, 0.01f);
        }

        [Test]
        public void Enlarge_ButtonInAScaledParent_MeasuresInCanvasUnits()
        {
            var button = MakeButton(2340f, size: new Vector2(200f, 50f), labelled: true, parentScale: 1.74f);

            MinimumTouchTarget.Enlarge(button);

            // The button needs the minimum in canvas units: that is 1 / 1.74 of it in the local units of the parent.
            Assert.AreEqual(MinimumTouchTarget.MinimumCanvasUnits(2340f) / 1.74f, ((RectTransform)button.transform).rect.height, 0.01f);
        }

        [Test]
        public void Enlarge_NarrowLabelledButton_GrowsToMinimumWidthToo()
        {
            var button = MakeButton(2340f, size: new Vector2(100f, 400f), labelled: true);

            MinimumTouchTarget.Enlarge(button);

            Assert.AreEqual(MinimumTouchTarget.MinimumCanvasUnits(2340f), ((RectTransform)button.transform).rect.width, 0.01f);
            Assert.AreEqual(400f, ((RectTransform)button.transform).rect.height, 0.01f);
        }

        [Test]
        public void Enlarge_ButtonBigEnough_IsLeftAlone()
        {
            var button = MakeButton(2340f, size: new Vector2(400f, 175f), labelled: true);

            Assert.IsFalse(MinimumTouchTarget.Enlarge(button));
            Assert.AreEqual(175f, ((RectTransform)button.transform).rect.height, 0.01f);
        }

        [Test]
        public void Enlarge_ButtonThatWouldRunIntoASiblingButton_IsLeftAlone()
        {
            var button = MakeButton(2340f, size: new Vector2(400f, 87f), labelled: true);
            AddSiblingButton(button, new Vector2(0f, 100f));   // 13 units above the top of the button: no room to grow

            Assert.IsFalse(MinimumTouchTarget.Enlarge(button));
            Assert.AreEqual(87f, ((RectTransform)button.transform).rect.height, 0.01f);
        }

        [Test]
        public void Enlarge_ButtonWithRoomAroundIt_GrowsNextToASiblingButton()
        {
            var button = MakeButton(2340f, size: new Vector2(400f, 87f), labelled: true);
            AddSiblingButton(button, new Vector2(0f, 400f));

            Assert.IsTrue(MinimumTouchTarget.Enlarge(button));
        }

        [Test]
        public void Enlarge_ButtonWithoutLabel_IsLeftAlone()
        {
            var button = MakeButton(2340f, size: new Vector2(60f, 60f), labelled: false);

            Assert.IsFalse(MinimumTouchTarget.Enlarge(button));
            Assert.AreEqual(60f, ((RectTransform)button.transform).rect.height, 0.01f);
        }

        [Test]
        public void Enlarge_ButtonSizedByALayoutGroup_IsLeftAlone()
        {
            var button = MakeButton(2340f, size: new Vector2(400f, 87f), labelled: true);
            button.transform.parent.gameObject.AddComponent<VerticalLayoutGroup>();

            Assert.IsFalse(MinimumTouchTarget.Enlarge(button));
        }

        [Test]
        public void Enlarge_CanvasNotScaledWithTheScreen_IsLeftAlone()
        {
            var button = MakeButton(2340f, size: new Vector2(400f, 87f), labelled: true);
            _canvasObject.GetComponent<CanvasScaler>().uiScaleMode = CanvasScaler.ScaleMode.ConstantPixelSize;

            Assert.IsFalse(MinimumTouchTarget.Enlarge(button));
        }

        private static void AddSiblingButton(Button button, Vector2 position)
        {
            var other = new GameObject("Other", typeof(RectTransform), typeof(Image), typeof(Button));
            other.transform.SetParent(button.transform.parent, false);
            var rect = (RectTransform)other.transform;
            rect.anchorMin = rect.anchorMax = new Vector2(0.5f, 0.5f);
            rect.pivot = new Vector2(0.5f, 0.5f);
            rect.sizeDelta = new Vector2(400f, 87f);
            rect.anchoredPosition = position;
        }

        /// <summary>A canvas scaled with the screen (match width), a parent, and a button in the middle of it.</summary>
        private Button MakeButton(float referenceWidth, Vector2 size, bool labelled, float parentScale = 1f)
        {
            _canvasObject = new GameObject("Canvas", typeof(RectTransform), typeof(Canvas), typeof(CanvasScaler));
            _canvasObject.GetComponent<Canvas>().renderMode = RenderMode.ScreenSpaceOverlay;
            var scaler = _canvasObject.GetComponent<CanvasScaler>();
            scaler.uiScaleMode = CanvasScaler.ScaleMode.ScaleWithScreenSize;
            scaler.referenceResolution = new Vector2(referenceWidth, referenceWidth / 2f);
            scaler.screenMatchMode = CanvasScaler.ScreenMatchMode.MatchWidthOrHeight;
            scaler.matchWidthOrHeight = 0f;

            var parent = new GameObject("Parent", typeof(RectTransform));
            parent.transform.SetParent(_canvasObject.transform, false);
            parent.transform.localScale = new Vector3(parentScale, parentScale, 1f);

            var buttonObject = new GameObject("Button", typeof(RectTransform), typeof(Image), typeof(Button));
            buttonObject.transform.SetParent(parent.transform, false);
            var rect = (RectTransform)buttonObject.transform;
            rect.anchorMin = rect.anchorMax = new Vector2(0.5f, 0.5f);
            rect.pivot = new Vector2(0.5f, 0.5f);
            rect.sizeDelta = size;

            if (labelled)
            {
                var label = new GameObject("Text", typeof(RectTransform), typeof(Text));
                label.transform.SetParent(buttonObject.transform, false);
            }

            return buttonObject.GetComponent<Button>();
        }
    }
}
