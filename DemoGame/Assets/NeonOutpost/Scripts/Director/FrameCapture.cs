using System.Collections.Generic;
using System.IO;
using System.Threading;
using System.Threading.Tasks;
using UnityEngine;
using UnityEngine.Experimental.Rendering;
using UnityEngine.UIElements;

namespace NeonOutpost
{
    /// <summary>
    /// Writes numbered PNG frames for the video. The camera renders into a RenderTexture and the HUD panel
    /// into another; at the start of the next frame both are composited (premultiplied alpha), read back
    /// and encoded on worker threads. With <c>Time.captureFramerate = 60</c> every frame is exactly 1/60 s
    /// of game time, however long it takes to render.
    /// </summary>
    [DefaultExecutionOrder(-1000)]
    public sealed class FrameCapture : MonoBehaviour
    {
        private Camera _camera;
        private RenderTexture _scene;
        private RenderTexture _hud;
        private RenderTexture _final;
        private Texture2D _readback;
        private Material _composite;
        private string _directory;
        private int _every = 1;
        private int _frame = -1;
        private int _written;
        private readonly List<Task> _pending = new List<Task>();
        private readonly SemaphoreSlim _slots = new SemaphoreSlim(10);

        public int Width { get; private set; }
        public int Height { get; private set; }
        public int Written => _written;
        public bool Recording { get; set; }

        /// <summary>The texture the HUD panel should render into.</summary>
        public RenderTexture HudTexture => _hud;

        public static FrameCapture Create(GameObject host, Camera camera, string directory, int width, int height, int every)
        {
            var c = host.AddComponent<FrameCapture>();
            c._camera = camera;
            c._directory = directory;
            c._every = Mathf.Max(1, every);
            c.Width = width;
            c.Height = height;
            Directory.CreateDirectory(directory);
            foreach (var old in Directory.GetFiles(directory, "frame_*.png")) File.Delete(old);
            c._scene = new RenderTexture(width, height, 24, RenderTextureFormat.ARGB32, RenderTextureReadWrite.sRGB) { name = "Capture scene" };
            c._hud = new RenderTexture(width, height, 24, RenderTextureFormat.ARGB32, RenderTextureReadWrite.sRGB) { name = "Capture HUD" };
            c._final = new RenderTexture(width, height, 0, RenderTextureFormat.ARGB32, RenderTextureReadWrite.sRGB) { name = "Capture final" };
            c._readback = new Texture2D(width, height, TextureFormat.RGB24, false, false);
            c._composite = new Material(Mat.Shader("Composite"));
            camera.targetTexture = c._scene;
            return c;
        }

        private void Update()
        {
            _frame++;
            if (!Recording || _frame == 0 || (_frame - 1) % _every != 0) return;
            SaveLastFrame((_frame - 1) / _every);
        }

        private void SaveLastFrame(int index)
        {
            Graphics.Blit(_scene, _final);
            Graphics.Blit(_hud, _final, _composite);
            var prev = RenderTexture.active;
            RenderTexture.active = _final;
            _readback.ReadPixels(new Rect(0, 0, Width, Height), 0, 0, false);
            RenderTexture.active = prev;
            var raw = _readback.GetRawTextureData<byte>().ToArray();
            var path = Path.Combine(_directory, $"frame_{index:D5}.png");
            int w = Width, h = Height;
            _slots.Wait();
            _pending.Add(Task.Run(() =>
            {
                try
                {
                    var png = ImageConversion.EncodeArrayToPNG(raw, GraphicsFormat.R8G8B8_SRGB, (uint)w, (uint)h);
                    File.WriteAllBytes(path, png);
                }
                finally { _slots.Release(); }
            }));
            _written++;
            if (_pending.Count > 64) _pending.RemoveAll(t => t.IsCompleted);
        }

        /// <summary>Blocks until every queued frame is on disk.</summary>
        public void Flush()
        {
            Task.WaitAll(_pending.ToArray());
            _pending.Clear();
        }

        /// <summary>Points a screen-space panel at the capture's HUD texture.</summary>
        public void Attach(PanelSettings hudPanel)
        {
            hudPanel.targetTexture = _hud;
            hudPanel.clearColor = true;
            hudPanel.colorClearValue = new Color(0f, 0f, 0f, 0f);
        }
    }
}
