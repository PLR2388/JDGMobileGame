using System;
using System.Collections.Generic;
using UnityEngine;
using Object = UnityEngine.Object;

namespace JDG.Acceptance.PlayMode
{
    /// <summary>
    /// The screen as a phone of a given size draws it: in batch mode there is no Game view and an overlay canvas is drawn nowhere,
    /// so the canvases are given a camera. One unit of the world is one pixel, as on an overlay canvas. To be made before the
    /// objects to look at: the game gives some of them the scale of the canvas at that moment.
    /// </summary>
    internal sealed class ScreenPicture : IDisposable
    {
        private readonly RenderTexture _target;
        private readonly Camera _camera;
        private readonly List<Canvas> _canvases = new List<Canvas>();

        public ScreenPicture(int width, int height)
        {
            _target = new RenderTexture(width, height, 24, RenderTextureFormat.ARGB32);
            _target.Create();
            _camera = new GameObject("__ScreenPictureCamera").AddComponent<Camera>();
            _camera.enabled = false;                      // rendered by hand only
            _camera.clearFlags = CameraClearFlags.Depth;  // keeps what the cameras of the scene drew
            _camera.orthographic = true;
            _camera.orthographicSize = height / 2f;
            _camera.transform.position = new Vector3(width / 2f, height / 2f, -100f);
            _camera.cullingMask = 0;
            _camera.targetTexture = _target;

            foreach (var canvas in Object.FindObjectsByType<Canvas>(FindObjectsSortMode.None))
            {
                if (!canvas.isRootCanvas || canvas.renderMode != RenderMode.ScreenSpaceOverlay) continue;
                canvas.renderMode = RenderMode.ScreenSpaceCamera;
                canvas.worldCamera = _camera;
                canvas.planeDistance = 100f;
                _camera.cullingMask |= 1 << canvas.gameObject.layer;
                _canvases.Add(canvas);
            }
        }

        public Texture2D Take()
        {
            Canvas.ForceUpdateCanvases();
            var sceneCameras = new List<Camera>(Camera.allCameras);  // the enabled ones
            sceneCameras.Sort((a, b) => a.depth.CompareTo(b.depth));
            foreach (var each in sceneCameras)
            {
                var before = each.targetTexture;
                each.targetTexture = _target;
                each.Render();
                each.targetTexture = before;
            }
            _camera.Render();

            var active = RenderTexture.active;
            RenderTexture.active = _target;
            var picture = new Texture2D(_target.width, _target.height, TextureFormat.RGB24, false);
            picture.ReadPixels(new Rect(0, 0, _target.width, _target.height), 0, 0);
            picture.Apply();
            RenderTexture.active = active;
            return picture;
        }

        /// <summary>The lowest contrast (WCAG, 1 to 21) between a colour and the pixels of a part of the picture.</summary>
        public static float LowestContrast(Texture2D picture, Rect part, Color text)
        {
            var ink = Luminance(text);
            var lowest = 21f;
            for (var y = Mathf.Max(0, Mathf.CeilToInt(part.yMin)); y < Mathf.Min(picture.height, part.yMax); y++)
            {
                for (var x = Mathf.Max(0, Mathf.CeilToInt(part.xMin)); x < Mathf.Min(picture.width, part.xMax); x++)
                {
                    var behind = Luminance(picture.GetPixel(x, y));
                    lowest = Mathf.Min(lowest, (Mathf.Max(ink, behind) + 0.05f) / (Mathf.Min(ink, behind) + 0.05f));
                }
            }
            return lowest;
        }

        private static float Luminance(Color color)
        {
            var linear = color.linear;
            return 0.2126f * linear.r + 0.7152f * linear.g + 0.0722f * linear.b;
        }

        public void Dispose()
        {
            foreach (var canvas in _canvases)
            {
                if (canvas == null) continue;
                canvas.renderMode = RenderMode.ScreenSpaceOverlay;
                canvas.worldCamera = null;
            }
            _camera.targetTexture = null;
            Object.Destroy(_camera.gameObject);
            _target.Release();
            Object.Destroy(_target);
        }
    }
}
