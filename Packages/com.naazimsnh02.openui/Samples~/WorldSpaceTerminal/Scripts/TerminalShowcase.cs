using System;
using System.Collections.Generic;
using System.Threading;
using System.Threading.Tasks;
using OpenUI.Components;
using OpenUI.Lang;
using OpenUI.Net;
using UnityEngine;
using UnityEngine.UIElements;

namespace OpenUI.Samples.WorldSpaceTerminal
{
    /// <summary>
    /// The showcase scene: a terminal in a small hangar bay whose screen is a world-space UI Toolkit
    /// panel (Unity 6.2+) rendering OpenUI answers while they stream. An autopilot types a request,
    /// streams the answer, and drives the UI: in the outfitter answer a Query reads live game data,
    /// a Slider bound to <c>$hue</c> recolors the hologram, and Buy runs a Mutation that spends credits.
    /// Recorded answers replay with their real timing; with <c>ANTHROPIC_API_KEY</c> set, the HUD can
    /// ask claude-opus-5-5 live.
    /// </summary>
    [AddComponentMenu("OpenUI/Samples/World Space Terminal")]
    public sealed class TerminalShowcase : MonoBehaviour
    {
        public const string ThemeResource = "OpenUISamples/WorldSpaceTerminal/WorldSpaceTerminalTheme";
        public const string RecordingFolder = "OpenUISamples/WorldSpaceTerminal/Recordings/";

        [Tooltip("Slow camera drift around the terminal.")]
        [SerializeField] private bool cameraMotion = true;

        [Tooltip("Plays the sequence automatically, looping.")]
        [SerializeField] private bool autopilot = true;

        [Tooltip("Replay speed of the recorded answers (1 = original timing).")]
        [SerializeField, Range(0.25f, 4f)] private float replaySpeed = 1f;

        [Tooltip("Seconds an answer stays on screen before the next request.")]
        [SerializeField] private float holdSeconds = 7f;

        /// <summary>The outfitter answer: Query, Mutation, Table, a bound Slider and action buttons.</summary>
        public const string OutfitterProgram =
            "root = Stack([header, kpis, stock, tint, buy])\n" +
            "$hue = [190]\n" +
            "header = CardHeader(\"Outfitter terminal\", \"Stock is read live from the game with Query(); Buy runs a Mutation\")\n" +
            "inventory = Query(\"get_inventory\", {}, {items: [], credits: 0})\n" +
            "purchase = Mutation(\"buy_item\", {item: \"Plasma cutter\"})\n" +
            "kpis = OverviewCardBlock([k1, k2])\n" +
            "k1 = OverviewCardItem(\"credits\", IconText(Icon(\"coins\", \"finance\"), \"warning\", \"s\", \"Credits\"), MetricIndicatorInline(\"\" + inventory.credits, \"available\"))\n" +
            "k2 = OverviewCardItem(\"items\", IconText(Icon(\"package\", \"commerce\"), \"info\", \"s\", \"Items in stock\"), MetricIndicatorInline(\"\" + @Sum(inventory.items.stock), \"units\"))\n" +
            "stock = Table([Col(\"Item\", inventory.items.name), Col(\"Class\", inventory.items.kind), Col(\"Stock\", inventory.items.stock, \"number\"), Col(\"Price\", inventory.items.price, \"number\")])\n" +
            "tint = Card([InlineHeader(\"Hologram tint\", \"A Slider bound to $hue recolors the 3D object. No model round trip.\"), Slider(\"hue\", \"continuous\", 0, 360, 1, [190], \"Hue\", null, $hue)])\n" +
            "buy = Buttons([Button(\"Buy plasma cutter\", Action([@Run(purchase), @Run(inventory)]), \"primary\"), Button(\"Ask for a loadout\", @ToAssistant(\"Suggest a loadout for a salvage run\"), \"secondary\")])\n";

        public sealed class Item
        {
            public string Prompt;
            public string Title;
            public string Slug;      // recording, or null for a built-in program
            public string Program;
        }

        public static readonly IReadOnlyList<Item> Playlist = new[]
        {
            new Item { Title = "Outfitter", Prompt = "What can I buy for the salvage run?", Program = OutfitterProgram },
            new Item { Title = "Revenue", Prompt = "Show me a dashboard of our monthly revenue for 2025 with a chart and key stats", Slug = "revenue-dashboard" },
            new Item { Title = "Laptops", Prompt = "Compare three laptops for a game developer in a table with a recommendation", Slug = "laptop-compare" },
            new Item { Title = "Tokyo", Prompt = "Plan a 3-day trip to Tokyo with a day-by-day itinerary", Slug = "tokyo-trip" },
            new Item { Title = "Signup", Prompt = "Create a signup form with name, email, password, a plan choice and terms checkbox", Slug = "signup-form" },
        };

        private TerminalEnvironment _env;
        private GameObject _screenGo;
        private GameObject _hudGo;
        private TerminalScreen _screen;
        private TerminalHud _hud;
        private PanelSettings _worldPanel;
        private PanelSettings _hudPanel;
        private CancellationTokenSource _run;
        private float _time;
        private float _hue = 190f;
        private bool _hasKey;
        private readonly List<(string Name, string Kind, double Stock, double Price)> _inventory = new List<(string, string, double, double)>
        {
            ("Plasma cutter", "Tool", 4, 320),
            ("Grav boots", "Suit", 7, 180),
            ("Shield cell", "Power", 12, 95),
            ("Salvage drone", "Drone", 2, 640),
        };
        private double _credits = 1250;

        public TerminalEnvironment Environment => _env;
        public TerminalScreen Screen => _screen;
        public TerminalHud Hud => _hud;
        public bool IsBuilt => _env != null;

        private void Start()
        {
            Build();
            if (autopilot) _ = RunPlaylist(0);
        }

        private void Update()
        {
            if (_env == null) return;
            _time += Time.deltaTime;
            if (cameraMotion) PlaceCamera(_time);
            _env.Hologram.Rotate(new Vector3(0.3f, 1f, 0.15f), 40f * Time.deltaTime, Space.World);
            var p = _env.Hologram.localPosition;
            _env.Hologram.localPosition = new Vector3(p.x, 1.75f + Mathf.Sin(_time * 1.3f) * 0.06f, p.z);
        }

        /// <summary>Builds the set, the world-space screen and the HUD. Safe to call once, also in edit mode.</summary>
        public void Build()
        {
            if (_env != null) return;
            _hasKey = !string.IsNullOrEmpty(OpenUISecrets.Resolve("ANTHROPIC_API_KEY"));
            _env = TerminalEnvironment.Build(transform);
            var library = StandardLibrary.Create();
            var registry = StandardLibrary.CreateRegistry();

            // World-space panel on the monitor (Unity 6.2+), else a RenderTexture on a quad.
            _screenGo = new GameObject("Terminal Screen (UIDocument)");
            _screenGo.transform.SetParent(_env.ScreenAnchor, false);
            _worldPanel = CreatePanel("Terminal world panel");
            var document = _screenGo.AddComponent<UIDocument>();
#if UNITY_6000_2_OR_NEWER
            _worldPanel.renderMode = PanelRenderMode.WorldSpace;
            // Fixed size. The enum moved from UIDocument.WorldSpaceSizeMode to WorldSpaceSizeMode
            // during Unity 6; setting it by name compiles on every 6.2+ editor.
            var sizeMode = typeof(UIDocument).GetProperty("worldSpaceSizeMode");
            sizeMode?.SetValue(document, Enum.Parse(sizeMode.PropertyType, "Fixed"));
            document.worldSpaceSize = TerminalEnvironment.ScreenPixels;
            // 100 panel pixels per world unit by default: scale the panel to the monitor's width.
            float scale = TerminalEnvironment.ScreenWidth / (TerminalEnvironment.ScreenPixels.x / 100f);
            _screenGo.transform.localScale = Vector3.one * scale;
            document.panelSettings = _worldPanel;
#else
            document.panelSettings = RenderTexturePanel(_worldPanel);
#endif
            _screen = new TerminalScreen(library, registry);
            _screen.style.width = TerminalEnvironment.ScreenPixels.x;
            _screen.style.height = TerminalEnvironment.ScreenPixels.y;
            document.rootVisualElement.Add(_screen);
            _screen.View.RegisterTool("get_inventory", _ => Task.FromResult<object>(InventoryResult()));
            _screen.View.RegisterTool("buy_item", args => Task.FromResult<object>(Buy(args)));
            _screen.View.ActionTriggered += OnAction;

            // Screen-space HUD with captions and controls.
            _hudGo = new GameObject("HUD (UIDocument)");
            _hudGo.transform.SetParent(transform, false);
            _hudPanel = CreatePanel("Terminal HUD panel");
            _hudPanel.scaleMode = PanelScaleMode.ScaleWithScreenSize;
            _hudPanel.referenceResolution = new Vector2Int(1600, 900);
            _hudPanel.screenMatchMode = PanelScreenMatchMode.MatchWidthOrHeight;
            _hudPanel.match = 0.5f;
            _hudPanel.sortingOrder = 10;
            var hudDoc = _hudGo.AddComponent<UIDocument>();
            hudDoc.panelSettings = _hudPanel;
            _hud = new TerminalHud(Playlist, _hasKey);
            _hud.style.position = Position.Absolute;
            _hud.style.left = _hud.style.top = _hud.style.right = _hud.style.bottom = 0;
            hudDoc.rootVisualElement.Add(_hud);
            _hud.ItemRequested += i => _ = RunPlaylist(i, loop: autopilot);
            _hud.LiveRequested += q => _ = RunLive(q);
            _hud.CameraToggled += () => cameraMotion = !cameraMotion;
            _hud.SetCredits(_credits);

            _env.SetHologramHue(_hue);
            PlaceCamera(0f);
        }

        /// <summary>Shows an answer at once (no streaming): for captures and tests.</summary>
        public void ShowNow(Item item, bool streaming = false, float fraction = 1f)
        {
            Build();
            var text = item.Program ?? ((LoadRecording(item.Slug, 1f) as SseRecordingStream)?.FullText ?? string.Empty);
            if (fraction < 1f) text = text.Substring(0, Mathf.Clamp(Mathf.RoundToInt(text.Length * fraction), 0, text.Length));
            _screen.SetPrompt(item.Prompt);
            _screen.View.ClearAnswer();
            _screen.View.SetResponse(text, streaming);
            _screen.SetStatus(streaming ? "STREAMING" : "DONE", text.Length.ToString("N0") + " chars");
            _hud.SetCaption(item.Title, streaming ? "Streaming the answer onto a world-space UI Toolkit panel" : "Rendered natively on a world-space UI Toolkit panel");
        }

        /// <summary>Places the camera on its slow orbit at time <paramref name="t"/> seconds.</summary>
        public void PlaceCamera(float t)
        {
            var cam = _env.Camera;
            float yaw = Mathf.Sin(t * 0.11f) * 17f - 6f;
            float height = 0.25f + Mathf.Sin(t * 0.17f) * 0.18f;
            float distance = 5.0f + Mathf.Sin(t * 0.07f) * 0.35f;
            var offset = Quaternion.Euler(4f, yaw, 0f) * new Vector3(0f, height, -distance);
            cam.transform.position = _env.Focus + offset;
            cam.transform.LookAt(_env.Focus + new Vector3(0.35f, 0f, 0f));
        }

        private async Task RunPlaylist(int start, bool loop = true)
        {
            var cts = Restart();
            try
            {
                int i = start;
                do
                {
                    await PlayItem(Playlist[i], cts.Token);
                    await Delay(holdSeconds, cts.Token);
                    i = (i + 1) % Playlist.Count;
                } while (loop && !cts.IsCancellationRequested);
            }
            catch (OperationCanceledException) { }
            catch (Exception e) { Debug.LogException(e); }
        }

        private async Task PlayItem(Item item, CancellationToken ct)
        {
            _hud.SetActive(item);
            _hud.SetCaption(item.Title, "A request is typed into the terminal…");
            _screen.View.ClearAnswer();
            _screen.ResetScroll();
            _screen.SetStatus("INPUT", string.Empty);
            await _screen.TypePrompt(item.Prompt, 38f, ct);
            await Delay(0.35f, ct);

            IChunkSource source = item.Program != null
                ? new ReplayStream(item.Program, charsPerChunk: 12, delayMs: 45) { Speed = replaySpeed }
                : LoadRecording(item.Slug, replaySpeed);
            await Stream(source, item.Title, ct);

            if (item.Program == OutfitterProgram) await OutfitterAutopilot(ct);
            else
            {
                await Delay(2.5f, ct);
                _screen.ScrollTo(1f);
                await Delay(3.5f, ct);
                _screen.ScrollTo(0f);
            }
        }

        private async Task Stream(IChunkSource source, string title, CancellationToken ct)
        {
            int chars = 0;
            var tap = new TapSource(source, chunk =>
            {
                chars += chunk.Length;
                _screen.SetStatus("STREAMING", chars.ToString("N0") + " chars");
            });
            _screen.SetStatus("STREAMING", "0 chars");
            _hud.SetCaption(title, "Streaming: every partial program renders as native UI Toolkit");
            _screen.FollowStream = true;
            await _screen.View.Play(tap, ct);
            _screen.FollowStream = false;
            _screen.SetStatus("DONE", chars.ToString("N0") + " chars");
            _hud.SetCaption(title, "Rendered on a world-space UI Toolkit panel. No WebView, no JavaScript.");
        }

        /// <summary>Drives the outfitter answer like a player would: tint the hologram, then buy.</summary>
        private async Task OutfitterAutopilot(CancellationToken ct)
        {
            await Delay(1.2f, ct);
            _hud.SetCaption("Outfitter", "Slider bound to $hue: OpenUI state recolors the 3D hologram");
            var session = _screen.View.Session;
            float from = _hue;
            foreach (var target in new[] { 300f, 35f, 150f })
            {
                float t = 0f;
                while (t < 1f)
                {
                    ct.ThrowIfCancellationRequested();
                    await Task.Yield();
                    t += Time.unscaledDeltaTime / 1.6f;
                    float h = Mathf.Lerp(from, target, Mathf.SmoothStep(0f, 1f, Mathf.Clamp01(t)));
                    session?.Store.Set("$hue", new OuiList { (double)Mathf.Round(h) });
                }
                from = target;
                await Delay(0.4f, ct);
            }

            await Delay(0.6f, ct);
            _hud.SetCaption("Outfitter", "Buy runs Mutation(\"buy_item\"), then re-runs the inventory Query");
            Button buy = null;
            foreach (var b in _screen.View.Content.Query<Button>().ToList())
                if (b.text != null && b.text.StartsWith("Buy", StringComparison.Ordinal)) { buy = b; break; }
            if (buy != null)
            {
                using (var e = NavigationSubmitEvent.GetPooled())
                {
                    e.target = buy;
                    buy.SendEvent(e);
                }
            }
            await Delay(2.5f, ct);
        }

        private async Task RunLive(string question)
        {
            if (string.IsNullOrWhiteSpace(question)) return;
            var cts = Restart();
            var item = new Item { Title = "Live", Prompt = question.Trim() };
            try
            {
                _hud.SetActive(null);
                _screen.View.ClearAnswer();
                _screen.ResetScroll();
                await _screen.TypePrompt(item.Prompt, 0f, cts.Token);
                var client = ChatStreamClient.Anthropic(StandardLibrary.SystemPrompt(),
                    new[] { ChatMessage.User(item.Prompt) }, new ChatRequestOptions { IdleTimeoutSeconds = 60, TimeoutSeconds = 600 });
                _hud.SetCaption("Live", "Streaming from claude-opus-5-5");
                await Stream(client, "Live · claude-opus-5-5", cts.Token);
            }
            catch (OperationCanceledException) { }
            catch (ChatStreamException e)
            {
                _screen.SetStatus("ERROR", e.StatusCode > 0 ? "HTTP " + e.StatusCode : "network");
                _hud.SetCaption("Live request failed", e.Message);
            }
        }

        private CancellationTokenSource Restart()
        {
            _run?.Cancel();
            _run = new CancellationTokenSource();
            return _run;
        }

        private static async Task Delay(float seconds, CancellationToken ct)
        {
            float end = Time.realtimeSinceStartup + seconds;
            while (Time.realtimeSinceStartup < end)
            {
                ct.ThrowIfCancellationRequested();
                await Task.Yield();
            }
        }

        private void OnAction(ActionEvent e)
        {
            if (e.Type == BuiltinActionType.ContinueConversation)
                _hud.SetCaption("Action event", "continue_conversation → “" + e.HumanFriendlyMessage + "” (sent to the model in the ChatDemo)");
            else if (e.Type == BuiltinActionType.OpenUrl && e.Params?["url"] is string url)
                Application.OpenURL(url);
        }

        private OuiObject InventoryResult()
        {
            var items = new OuiList();
            foreach (var it in _inventory)
                items.Add(new OuiObject { ["name"] = it.Name, ["kind"] = it.Kind, ["stock"] = it.Stock, ["price"] = it.Price });
            return new OuiObject { ["items"] = items, ["credits"] = _credits };
        }

        private OuiObject Buy(OuiObject args)
        {
            var name = args?["item"] as string;
            for (int i = 0; i < _inventory.Count; i++)
            {
                var it = _inventory[i];
                if (it.Name != name || it.Stock <= 0 || _credits < it.Price) continue;
                _inventory[i] = (it.Name, it.Kind, it.Stock - 1, it.Price);
                _credits -= it.Price;
                _hud.SetCredits(_credits);
                _hud.Flash("Purchased " + it.Name + "  −" + it.Price + " cr");
                return new OuiObject { ["ok"] = true, ["credits"] = _credits };
            }
            return new OuiObject { ["ok"] = false };
        }

        private void OnStateChanged(OuiObject snapshot)
        {
            if (snapshot != null && snapshot.TryGetValue("$hue", out var v) && v is OuiList list && list.Count > 0 && list[0] is double h)
            {
                _hue = (float)h;
                _env.SetHologramHue(_hue);
            }
        }

        private void LateUpdate()
        {
            // Subscribe to the session the view creates on its first answer (and after a library change).
            var session = _screen?.View.Session;
            if (session != _subscribed)
            {
                if (_subscribed != null) _subscribed.StateChanged -= OnStateChanged;
                _subscribed = session;
                if (session != null) session.StateChanged += OnStateChanged;
            }
        }

        private OpenUISession _subscribed;

        /// <summary>A bundled claude-opus-5-5 recording, replayed with its original chunk timing.</summary>
        private static IChunkSource LoadRecording(string slug, float speed)
        {
            var asset = Resources.Load<TextAsset>(RecordingFolder + slug);
            if (asset != null) return new SseRecordingStream(asset.text, speed);
            return new ReplayStream("root = Callout(\"warning\", \"Recording missing\", \"" + slug + "\")\n");
        }

        private PanelSettings CreatePanel(string name)
        {
            var settings = ScriptableObject.CreateInstance<PanelSettings>();
            settings.name = name;
            settings.themeStyleSheet = Resources.Load<ThemeStyleSheet>(ThemeResource);
            if (settings.themeStyleSheet == null) settings.themeStyleSheet = ScriptableObject.CreateInstance<ThemeStyleSheet>();
            settings.scaleMode = PanelScaleMode.ConstantPixelSize;
            return settings;
        }

#if !UNITY_6000_2_OR_NEWER
        private RenderTexture _screenTexture;

        /// <summary>Before Unity 6.2: render the panel into a texture shown on a quad over the monitor.</summary>
        private PanelSettings RenderTexturePanel(PanelSettings settings)
        {
            _screenTexture = new RenderTexture((int)TerminalEnvironment.ScreenPixels.x, (int)TerminalEnvironment.ScreenPixels.y, 24);
            settings.targetTexture = _screenTexture;
            var quad = GameObject.CreatePrimitive(PrimitiveType.Quad);
            TerminalEnvironment.Release(quad.GetComponent<Collider>());
            quad.transform.SetParent(_env.ScreenAnchor, false);
            quad.transform.localScale = new Vector3(TerminalEnvironment.ScreenWidth, TerminalEnvironment.ScreenWidth * TerminalEnvironment.ScreenPixels.y / TerminalEnvironment.ScreenPixels.x, 1f);
            // Shader.Find returns null in a player when no included material uses the shader (it is stripped);
            // then use the primitive's default material, which the render pipeline always includes.
            var unlit = Shader.Find("Unlit/Texture");
            var material = unlit != null ? new Material(unlit) : new Material(quad.GetComponent<Renderer>().sharedMaterial);
            material.mainTexture = _screenTexture;
            quad.GetComponent<Renderer>().sharedMaterial = material;
            return settings;
        }
#endif

        private void OnDestroy() => Teardown();

        /// <summary>Releases the set, panels and materials (OnDestroy; call it yourself in edit mode).</summary>
        public void Teardown()
        {
            _run?.Cancel();
            if (_subscribed != null) _subscribed.StateChanged -= OnStateChanged;
            _screen?.View.ClearAnswer();
            if (_screenGo != null) TerminalEnvironment.Release(_screenGo);
            if (_hudGo != null) TerminalEnvironment.Release(_hudGo);
            _env?.Destroy();
            if (_worldPanel != null) TerminalEnvironment.Release(_worldPanel);
            if (_hudPanel != null) TerminalEnvironment.Release(_hudPanel);
            _env = null;
            _screenGo = _hudGo = null;
        }

        /// <summary>Reports each chunk as it passes through.</summary>
        private sealed class TapSource : IChunkSource, IChunkSourceStatus, IDisposable
        {
            private readonly IChunkSource _inner;
            private readonly Action<string> _onChunk;

            public TapSource(IChunkSource inner, Action<string> onChunk)
            {
                _inner = inner;
                _onChunk = onChunk;
            }

            public bool IsRefusal => (_inner as IChunkSourceStatus)?.IsRefusal ?? false;
            public string StopReason => (_inner as IChunkSourceStatus)?.StopReason;

            public async Task<string> NextAsync(CancellationToken ct)
            {
                var chunk = await _inner.NextAsync(ct);
                if (chunk != null) _onChunk(chunk);
                return chunk;
            }

            public void Dispose() => (_inner as IDisposable)?.Dispose();
        }
    }
}
