using System.Collections;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using NUnit.Framework;
using UnityEngine;
using UnityEngine.Events;
using UnityEngine.SceneManagement;
using UnityEngine.TestTools;

namespace JDG.Acceptance.PlayMode
{
    /// <summary>
    /// F53.5: the screenshot of each of the four enabled scenes matches its reference (the folder named by JDG_UI_REFERENCE).
    /// One test covers the four scenes together. The pictures are saved as .reports/screenshots/&lt;scene&gt;.png
    /// (relative to the Unity project folder) whether or not the variable is set.
    /// </summary>
    [TestFixture]
    public class SceneScreenshotAcceptanceTests
    {
        private const string ReferenceVariable = "JDG_UI_REFERENCE";
        private const int ChannelTolerance = 24;          // of 255: a pixel differs when R, G or B differs by more
        private const double MaxDifferingPercent = 2.0;   // a scene matches when at most this share of its pixels differ
        private const int CaptureWidth = 2340;            // the reference resolution of the Game scene's CanvasScaler
        private const int CaptureHeight = 1080;

        private const int SettleFrames = 10;
        private const float BootHopTimeoutSeconds = 30f;
        private const float SceneSettleSeconds = 3f;
        private const int RandomSeed = 20261216;
        private const string IgnoreReason = "JDG_UI_REFERENCE is not set: the screenshots are saved but not compared";

        // The enabled scenes of ProjectSettings/EditorBuildSettings.asset, in build order.
        private static readonly string[] SceneNames = { "_preload", "MainScreen", "Game", "TutoPlayerGame" };

        private readonly List<string> _failures = new List<string>();
        private readonly HashSet<string> _failedScenes = new HashSet<string>();
        private readonly List<string> _loaded = new List<string>();
        private UnityAction<Scene, LoadSceneMode> _onLoaded;

        private static string ScreenshotFolder => Path.GetFullPath(
            Path.Combine(UnityEngine.Application.dataPath, "..", ".reports", "screenshots"));

        private static string PicturePath(string sceneName) => Path.Combine(ScreenshotFolder, sceneName + ".png");

        [SetUp]
        public void SetUp()
        {
            // The game logs errors at start-up when a scene is played without its decks; the loads are checked by the
            // owner (F53.1), the criterion here is the picture.
            LogAssert.ignoreFailingMessages = true;
            _failures.Clear();
            _failedScenes.Clear();
            _loaded.Clear();
            _onLoaded = (scene, _) => _loaded.Add(scene.name);
            SceneManager.sceneLoaded += _onLoaded;
        }

        [TearDown]
        public void TearDown()
        {
            Time.captureDeltaTime = 0f;  // a set-up that failed may have left the fast time on
            SceneManager.sceneLoaded -= _onLoaded;
            LogAssert.ignoreFailingMessages = false;
        }

        [UnityTest, NUnit.Framework.Timeout(600000)]
        public IEnumerator test_f53_5_EnabledScenes_MatchTheirReferenceScreenshots()
        {
            // 1. _preload is captured as soon as it is loaded, then it hops to MainScreen by itself.
            yield return LoadAndCapture("_preload", 0);
            var start = Time.realtimeSinceStartup;
            while (!_loaded.Contains("MainScreen") && Time.realtimeSinceStartup - start < BootHopTimeoutSeconds)
            {
                yield return null;
            }
            for (var i = 0; i < SettleFrames; i++) yield return null;

            // 2. MainScreen.
            yield return LoadAndCapture("MainScreen", SettleFrames);

            // 3. Game and TutoPlayerGame are entered from MainScreen through the methods its buttons call.
            yield return EnterFromMainScreenAndCapture("CardChoice", "RandomDeck", "Game");
            yield return EnterFromMainScreenAndCapture("SceneLoader", "GoToTutorial", "TutoPlayerGame");

            // 5. Only now is the variable read.
            var referenceFolder = System.Environment.GetEnvironmentVariable(ReferenceVariable);
            if (string.IsNullOrWhiteSpace(referenceFolder))
            {
                FailIfAny();
                Assert.Ignore(IgnoreReason);
            }

            foreach (var sceneName in SceneNames)
            {
                if (_failedScenes.Contains(sceneName)) continue;
                CompareWithReference(sceneName, referenceFolder);
            }
            FailIfAny();
        }

        private void Fail(string sceneName, string message)
        {
            _failedScenes.Add(sceneName);
            _failures.Add(message);
        }

        private void FailIfAny()
        {
            if (_failures.Count > 0) Assert.Fail(string.Join("\n", _failures));
        }

        private IEnumerator LoadAndCapture(string sceneName, int settleFrames)
        {
            _loaded.Clear();
            var operation = SceneManager.LoadSceneAsync(sceneName, LoadSceneMode.Single);
            if (operation == null)
            {
                Fail(sceneName, $"{sceneName}: scene did not load");
                yield break;
            }
            yield return operation;
            if (!_loaded.Contains(sceneName))
            {
                Fail(sceneName, $"{sceneName}: scene did not load");
                yield break;
            }
            for (var i = 0; i < settleFrames; i++) yield return null;
            yield return CaptureIfStillActive(sceneName);
        }

        // Loads MainScreen, calls the public method the menu's button calls (found by name: this assembly references no
        // assembly of the game), waits for the scene it opens and saves its picture.
        private IEnumerator EnterFromMainScreenAndCapture(string componentTypeName, string methodName, string sceneName)
        {
            var previousDelta = Time.captureDeltaTime;
            Time.captureDeltaTime = 1f / 30f;  // experiment: the waits of the set-up count frames, not real seconds
            try
            {
                _loaded.Clear();
                var menu = SceneManager.LoadSceneAsync("MainScreen", LoadSceneMode.Single);
                if (menu == null)
                {
                    Fail(sceneName, $"{sceneName}: scene did not load");
                    yield break;
                }
                yield return menu;
                for (var i = 0; i < SettleFrames; i++) yield return null;

                MonoBehaviour entry = null;
                foreach (var behaviour in Object.FindObjectsByType<MonoBehaviour>(FindObjectsInactive.Include, FindObjectsSortMode.None))
                {
                    if (behaviour == null || behaviour.GetType().Name != componentTypeName) continue;
                    entry = behaviour;
                    break;
                }
                System.Reflection.MethodInfo method = null;
                if (entry != null)
                {
                    method = entry.GetType().GetMethod(methodName,
                        System.Reflection.BindingFlags.Instance | System.Reflection.BindingFlags.Public, null, System.Type.EmptyTypes, null);
                }
                if (method == null)
                {
                    TestContext.Progress.WriteLine($"{componentTypeName}.{methodName}() was not found on MainScreen.");
                    Fail(sceneName, $"{sceneName}: scene did not load");
                    yield break;
                }

                _loaded.Clear();
                UnityEngine.Random.InitState(RandomSeed);  // the same random decks at each run
                var invoked = true;
                try
                {
                    method.Invoke(entry, null);
                }
                catch (System.Exception exception)
                {
                    invoked = false;
                    TestContext.Progress.WriteLine($"{componentTypeName}.{methodName}() threw: {exception}");
                }
                if (!invoked)
                {
                    Fail(sceneName, $"{sceneName}: scene did not load");
                    yield break;
                }

                var start = Time.realtimeSinceStartup;
                while (!_loaded.Contains(sceneName) && Time.realtimeSinceStartup - start < BootHopTimeoutSeconds)
                {
                    yield return null;
                }
                if (!_loaded.Contains(sceneName))
                {
                    Fail(sceneName, $"{sceneName}: scene did not load");
                    yield break;
                }
                yield return new WaitForSeconds(SceneSettleSeconds);  // the cards are dealt and the first messages are shown
            }
            finally { Time.captureDeltaTime = previousDelta; }
            yield return CaptureIfStillActive(sceneName);
        }

        private IEnumerator CaptureIfStillActive(string sceneName)
        {
            // Game over or an empty deck can send Game/TutoPlayerGame back to MainScreen: never save that as their picture.
            var active = SceneManager.GetActiveScene().name;
            if (active != sceneName)
            {
                Fail(sceneName, $"{sceneName}: replaced by {active} before the screenshot");
                yield break;
            }

            Directory.CreateDirectory(ScreenshotFolder);
            var path = PicturePath(sceneName);
            if (File.Exists(path)) File.Delete(path);  // a picture of an earlier run must never stand for this one
            yield return CaptureTo(path);
            if (!File.Exists(path) || new FileInfo(path).Length == 0)
            {
                Fail(sceneName, $"{sceneName}: screenshot not written ({path})");
            }
        }

        private void CompareWithReference(string sceneName, string referenceFolder)
        {
            var referencePath = Path.GetFullPath(Path.Combine(referenceFolder, sceneName + ".png"));
            if (!File.Exists(referencePath))
            {
                Fail(sceneName, $"{sceneName}: reference not found ({referencePath})");
                return;
            }

            var picture = LoadPng(PicturePath(sceneName));
            var reference = LoadPng(referencePath);
            try
            {
                if (picture.width != reference.width || picture.height != reference.height)
                {
                    Fail(sceneName, $"{sceneName}: size {picture.width}x{picture.height}, reference {reference.width}x{reference.height}");
                    return;
                }

                var pixels = picture.GetPixels32();
                var expected = reference.GetPixels32();
                var differing = 0;
                for (var i = 0; i < pixels.Length; i++)
                {
                    var p = pixels[i];
                    var q = expected[i];
                    if (Mathf.Abs(p.r - q.r) > ChannelTolerance
                        || Mathf.Abs(p.g - q.g) > ChannelTolerance
                        || Mathf.Abs(p.b - q.b) > ChannelTolerance)
                    {
                        differing++;
                    }
                }

                var percent = differing * 100.0 / pixels.Length;
                if (percent > MaxDifferingPercent)
                {
                    Fail(sceneName, $"{sceneName}: {percent.ToString("0.0", CultureInfo.InvariantCulture)} % of pixels differ, "
                        + $"at most {MaxDifferingPercent.ToString("0.0", CultureInfo.InvariantCulture)} % allowed");
                }
            }
            finally
            {
                Object.Destroy(picture);
                Object.Destroy(reference);
            }
        }

        private static Texture2D LoadPng(string path)
        {
            var texture = new Texture2D(2, 2, TextureFormat.RGBA32, false);
            texture.LoadImage(File.ReadAllBytes(path), false);
            return texture;
        }

        // The checks run the editor with -batchmode: there is no Game view, so an overlay canvas is drawn nowhere,
        // WaitForEndOfFrame never comes back and ScreenCapture has nothing to read. So each overlay canvas is given a
        // camera for the time of the picture, and every camera is rendered by hand into one texture.
        private static IEnumerator CaptureTo(string path)
        {
            var target = new RenderTexture(CaptureWidth, CaptureHeight, 24, RenderTextureFormat.ARGB32);
            target.Create();
            var cameraObject = new GameObject("__AcceptanceScreenshotCamera");
            var uiCamera = cameraObject.AddComponent<Camera>();
            uiCamera.enabled = false;                      // rendered by hand only
            uiCamera.clearFlags = CameraClearFlags.Depth;  // keeps what the cameras of the scene drew
            uiCamera.orthographic = true;
            uiCamera.cullingMask = 0;
            uiCamera.targetTexture = target;

            var overlays = new List<Canvas>();
            foreach (var canvas in Object.FindObjectsByType<Canvas>(FindObjectsSortMode.None))
            {
                if (!canvas.isRootCanvas || !canvas.isActiveAndEnabled || canvas.renderMode != RenderMode.ScreenSpaceOverlay) continue;
                canvas.renderMode = RenderMode.ScreenSpaceCamera;
                canvas.worldCamera = uiCamera;
                canvas.planeDistance = 1f;
                uiCamera.cullingMask |= 1 << canvas.gameObject.layer;
                overlays.Add(canvas);
            }

            Texture2D picture = null;
            try
            {
                yield return null;                         // one frame: the canvases lay out for the size of the picture
                Canvas.ForceUpdateCanvases();

                var sceneCameras = new List<Camera>(Camera.allCameras);  // the enabled ones; uiCamera is not among them
                sceneCameras.Sort((a, b) => a.depth.CompareTo(b.depth));
                foreach (var sceneCamera in sceneCameras)
                {
                    var before = sceneCamera.targetTexture;
                    sceneCamera.targetTexture = target;
                    sceneCamera.Render();
                    sceneCamera.targetTexture = before;
                }
                if (overlays.Count > 0) uiCamera.Render();

                var active = RenderTexture.active;
                RenderTexture.active = target;
                picture = new Texture2D(CaptureWidth, CaptureHeight, TextureFormat.RGB24, false);
                picture.ReadPixels(new Rect(0, 0, CaptureWidth, CaptureHeight), 0, 0);
                picture.Apply();
                RenderTexture.active = active;
                File.WriteAllBytes(path, picture.EncodeToPNG());
            }
            finally
            {
                foreach (var canvas in overlays)
                {
                    if (canvas == null) continue;
                    canvas.renderMode = RenderMode.ScreenSpaceOverlay;
                    canvas.worldCamera = null;
                }
                uiCamera.targetTexture = null;
                Object.Destroy(cameraObject);
                target.Release();
                Object.Destroy(target);
                if (picture != null) Object.Destroy(picture);
            }
        }
    }
}
