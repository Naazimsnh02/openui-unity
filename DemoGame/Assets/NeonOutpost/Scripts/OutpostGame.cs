using OpenUI.Components;
using OpenUI.Lang;
using OpenUI.UIToolkit;
using UnityEngine;
using UnityEngine.Rendering.Universal;
using UnityEngine.UIElements;

namespace NeonOutpost
{
    /// <summary>
    /// Entry point of the Neon Outpost demo. Builds the world, the drone, the holo-terminal and the HUD,
    /// connects the AI quartermaster's tools to gameplay, and either hands control to the player or runs
    /// the scripted <see cref="Director"/> (optionally capturing frames for the video).
    /// </summary>
    [AddComponentMenu("Neon Outpost/Outpost Game")]
    public sealed class OutpostGame : MonoBehaviour
    {
        [Tooltip("Use the live model when ANTHROPIC_API_KEY is set. Off: always replay the recorded answers.")]
        [SerializeField] private bool preferLive = true;

        [Tooltip("Play the scripted demo instead of free play (also -neonDirector on the command line).")]
        [SerializeField] private bool scriptedDemo;

        public Outpost Outpost { get; private set; }
        public Atmosphere Atmosphere { get; private set; }
        public DroneRig Drone { get; private set; }
        public HoloTerminal Terminal { get; private set; }
        public QuartermasterHud Hud { get; private set; }
        public Quartermaster Quartermaster { get; private set; }
        public CameraRig CameraRig { get; private set; }
        public PilotController Pilot { get; private set; }
        public FrameCapture Capture { get; private set; }
        public LaunchOptions Options { get; private set; }
        public bool AlertActive { get; private set; }

        /// <summary>The scripted demo replays answers faster than recorded (same chunks, every gap scaled) to fit the video.</summary>
        public const float DirectorReplaySpeed = 2f;

        private readonly GameClockScheduler _scheduler = new GameClockScheduler();
        private PanelSettings _hudPanel;
        private Director _director;
        private ThemeMode _theme = ThemeMode.Dark;
        private float _alertEndsAt = -1f;
        private float _alertAutoAt = -1f;
        private int _galleryPage = -1;
        private float _galleryNext;

        private void Awake()
        {
            Options = LaunchOptions.FromCommandLine();
            if (scriptedDemo) Options.Director = true;
            if (Options.Capture)
            {
                Time.captureFramerate = 60;
                UiClock.Install(() => (long)(Time.timeAsDouble * 1000.0));
            }
            Application.targetFrameRate = 60;
        }

        private void Start()
        {
            Outpost = OutpostBuilder.Build(transform);
            Drone = DroneRig.Create(transform, Outpost.PadCenter, Outpost.PadTop);
            Atmosphere = Atmosphere.Create(transform, Outpost);
            var camera = CreateCamera();
            CameraRig = CameraRig.Create(camera);
            Pilot = PilotController.Create(transform, camera);

            var components = StandardLibrary.CreateRegistry();
            Terminal = HoloTerminal.Create(Outpost.TerminalScreen, Outpost.TerminalScreenSize, components);
            CreateHud(components, camera);

            Quartermaster = new Quartermaster(Hud.View, Terminal.View, _scheduler, preferLive && !Options.Director);
            RegisterTools();
            Quartermaster.Started += OnAnswerStarted;
            Quartermaster.Completed += OnAnswerCompleted;
            Quartermaster.Failed += OnAnswerFailed;
            Quartermaster.ActionTriggered += OnAction;
            if (Options.Director) Quartermaster.ReplaySpeed = DirectorReplaySpeed;
            Hud.SetMode(Quartermaster.IsLive ? "LIVE" : "REPLAY", Quartermaster.IsLive);
            Hud.SetFooter(Quartermaster.IsLive
                ? "LIVE  ·  Anthropic  ·  " + Quartermaster.ModelLabel
                : "OFFLINE REPLAY  ·  recorded claude-opus-5-5 streams  ·  recorded chunk timing" +
                  (Quartermaster.ReplaySpeed != 1f ? " at " + Quartermaster.ReplaySpeed.ToString("0.0#") + "×" : ""));
            Hud.CommsField.RegisterCallback<KeyDownEvent>(OnCommsKey, TrickleDown.TrickleDown);

            if (Options.Director)
            {
                Pilot.InputEnabled = false;
                _director = Director.Create(this);
            }
            else
            {
                Pilot.PlaceCamera();
            }
        }

        private Camera CreateCamera()
        {
            var go = new GameObject("Main Camera") { tag = "MainCamera" };
            go.transform.SetParent(transform, false);
            var camera = go.AddComponent<Camera>();
            camera.nearClipPlane = 0.1f;
            camera.farClipPlane = 900f;
            camera.fieldOfView = 48f;
            camera.allowHDR = true;
            camera.allowMSAA = true;
            var data = go.AddComponent<UniversalAdditionalCameraData>();
            data.renderPostProcessing = true;
            data.antialiasing = AntialiasingMode.SubpixelMorphologicalAntiAliasing;
            data.antialiasingQuality = AntialiasingQuality.High;
            go.AddComponent<AudioListener>();
            return camera;
        }

        private void CreateHud(ComponentRegistry components, Camera camera)
        {
            _hudPanel = UiKit.Panel("HUD panel");
            _hudPanel.scaleMode = PanelScaleMode.ScaleWithScreenSize;
            _hudPanel.referenceResolution = new Vector2Int(1600, 900);
            _hudPanel.screenMatchMode = PanelScreenMatchMode.MatchWidthOrHeight;
            _hudPanel.match = 0.5f;
            _hudPanel.sortingOrder = 10;
            if (Options.Capture)
            {
                Capture = FrameCapture.Create(gameObject, camera, Options.CaptureDirectory, Options.Width, Options.Height, Options.Every);
                Capture.Attach(_hudPanel);
            }
            var go = new GameObject("HUD");
            go.transform.SetParent(transform, false);
            var doc = go.AddComponent<UIDocument>();
            doc.panelSettings = _hudPanel;
            Hud = new QuartermasterHud(components, interactive: !Options.Director);
            UiKit.Fill(Hud);
            doc.rootVisualElement.Add(Hud);
        }

        // ── Tools: how generated UI reaches the game ───────────────────────────────────

        private void RegisterTools()
        {
            Quartermaster.RegisterTool("get_drone_telemetry", _ => Drone.Telemetry.ToResult());
            Quartermaster.RegisterTool("apply_loadout", args =>
            {
                var loadout = DroneLoadout.FromArgs(args);
                Drone.Apply(loadout);
                Drone.Launch();
                Hud.Toast("apply_loadout", "RAVEN-1 repainted " + loadout.Paint + ", thrust " + Mathf.RoundToInt(loadout.ThrustPct) + "%  ·  launching", Time.time, 3.5f);
                Debug.Log("NeonOutpost: apply_loadout " + loadout);
                return new OuiObject { ["ok"] = true, ["message"] = "Loadout applied. RAVEN-1 is launching." };
            });
            Quartermaster.RegisterTool("raise_shield", _ =>
            {
                Outpost.Shield.Raise();
                _alertEndsAt = Time.time + 2.2f;
                Hud.Toast("raise_shield", "Hex shield dome rising over the outpost", Time.time, 3.5f);
                return new OuiObject { ["ok"] = true, ["message"] = "Shield dome raised." };
            });
            Quartermaster.RegisterTool("recall_drone", _ =>
            {
                Drone.Recall();
                Hud.Toast("recall_drone", "RAVEN-1 returning to Pad 1", Time.time, 3f);
                return new OuiObject { ["ok"] = true, ["eta_s"] = 14 };
            });
        }

        // ── Game events ────────────────────────────────────────────────────────────────

        /// <summary>The red alert: the base goes red and the quartermaster is prompted by the game.</summary>
        public void TriggerAlert()
        {
            if (AlertActive) return;
            AlertActive = true;
            Outpost.Shield.Lower();
            Atmosphere.AlertTarget = 1f;
            Hud.SetAlert(true);
            Terminal.SetAlert(true, 0.6f);
            Quartermaster.Ask(QuartermasterRequest.Alert, Time.timeAsDouble);
        }

        public void EndAlert()
        {
            AlertActive = false;
            Atmosphere.AlertTarget = 0f;
            Hud.SetAlert(false);
            Terminal.SetAlert(false, 0f);
        }

        public void SetTheme(ThemeMode mode)
        {
            _theme = mode;
            Hud.SetTheme(mode);
            Terminal.SetTheme(mode);
        }

        public ThemeMode Theme => _theme;

        public void Ask(QuartermasterRequest request) => Quartermaster.Ask(request, Time.timeAsDouble);

        private void OnAnswerStarted(QuartermasterRequest r)
        {
            Hud.SetRequest(r.IsSystemEvent ? r.Display : r.Prompt, r.IsSystemEvent);
            Hud.SetStreaming(true);
            Terminal.SetRequest(r.IsSystemEvent ? r.Display : r.Prompt);
            Terminal.ResetScroll();
            Terminal.SetStatus("STREAMING", true, "");
            if (Outpost.Hologram != null) Outpost.Hologram.GetComponent<QuartermasterHologram>().TargetActivity = 1f;
        }

        private void OnAnswerCompleted(QuartermasterRequest r)
        {
            Hud.SetStreaming(false);
            Terminal.SetStatus("READY", false);
            if (Outpost.Hologram != null) Outpost.Hologram.GetComponent<QuartermasterHologram>().TargetActivity = 0f;
        }

        private void OnAnswerFailed(string message)
        {
            Hud.SetStreaming(false);
            Hud.Toast("error", message, Time.time, 6f);
            Terminal.SetStatus("ERROR", false);
        }

        private void OnAction(ActionEvent e)
        {
            if (e.Type == BuiltinActionType.ContinueConversation)
            {
                var text = e.HumanFriendlyMessage;
                if (Quartermaster.IsLive) Quartermaster.AskText(text, Time.timeAsDouble);
                else Hud.Toast("to quartermaster", text, Time.time, 3f);
            }
        }

        // ── Per-frame ──────────────────────────────────────────────────────────────────

        private void Update()
        {
            double now = Time.timeAsDouble;
            _scheduler.Tick(now);
            Quartermaster?.Update(now);
            Hud.Tick(Time.time, Time.deltaTime);
            UpdateStatusChips();
            if (Quartermaster.IsStreaming)
                Terminal.SetStatus("STREAMING", true, Quartermaster.StreamedChars.ToString("N0") + " chars  ·  " + Quartermaster.StreamSeconds.ToString("0.0") + " s");

            if (_alertEndsAt > 0f && Time.time >= _alertEndsAt)
            {
                _alertEndsAt = -1f;
                EndAlert();
            }
            if (_director == null) FreePlay();
        }

        private void UpdateStatusChips()
        {
            var t = Drone.Telemetry;
            var color = Drone.Airborne ? Palette.Named(Drone.Loadout.Paint) : Palette.Lime;
            Hud.SetDroneStatus($"{t.Callsign} · {t.Status}" + (Drone.Airborne ? $" · ALT {t.AltitudeM:0} M" : ""), AlertActive ? Palette.Alert : color);
        }

        /// <summary>Hotkeys for free play. Ignored while typing in the comms box.</summary>
        private void FreePlay()
        {
            bool typing = Hud.CommsField.panel?.focusController?.focusedElement == Hud.CommsField;
            Pilot.InputEnabled = !typing;
            if (typing) return;
            if (Input.GetKeyDown(KeyCode.Alpha1)) Ask(QuartermasterRequest.Briefing);
            if (Input.GetKeyDown(KeyCode.Alpha2)) Ask(QuartermasterRequest.Loadout);
            if (Input.GetKeyDown(KeyCode.Alpha3)) Ask(QuartermasterRequest.Telemetry);
            if (Input.GetKeyDown(KeyCode.Alpha4)) TriggerAlert();
            if (Input.GetKeyDown(KeyCode.T)) SetTheme(_theme == ThemeMode.Dark ? ThemeMode.Light : ThemeMode.Dark);
            if (Input.GetKeyDown(KeyCode.Return)) Hud.CommsField.Focus();
            if (Input.GetKeyDown(KeyCode.G)) ToggleGallery();
            if (_galleryPage >= 0 && Time.time >= _galleryNext)
            {
                _galleryPage = (_galleryPage + 1) % Hud.Montage.PageCount;
                Hud.Montage.ShowPage(_galleryPage, _theme);
                _galleryNext = Time.time + 2.5f;
            }
            // Free play: the alert fires by itself once the drone has patrolled for a while.
            if (Drone.State == DroneRig.FlightState.Patrol && _alertAutoAt < 0f) _alertAutoAt = Time.time + 25f;
            if (_alertAutoAt > 0f && Time.time > _alertAutoAt && !AlertActive && !Outpost.Shield.IsUp)
            {
                _alertAutoAt = float.MaxValue;
                TriggerAlert();
            }
        }

        private void ToggleGallery()
        {
            bool on = _galleryPage < 0;
            Hud.Montage.SetVisible(on);
            _galleryPage = on ? 0 : -1;
            if (on)
            {
                Hud.Montage.ShowPage(0, _theme);
                _galleryNext = Time.time + 2.5f;
            }
        }

        private void OnCommsKey(KeyDownEvent e)
        {
            if (e.keyCode == KeyCode.Return || e.keyCode == KeyCode.KeypadEnter)
            {
                var text = Hud.CommsField.value;
                Hud.CommsField.SetValueWithoutNotify(string.Empty);
                Hud.CommsField.Blur();
                if (!string.IsNullOrWhiteSpace(text)) Quartermaster.AskText(text, Time.timeAsDouble);
                e.StopPropagation();
            }
            else if (e.keyCode == KeyCode.Escape)
            {
                Hud.CommsField.Blur();
                e.StopPropagation();
            }
        }

        private void OnDestroy()
        {
            Quartermaster?.Dispose();
            if (_hudPanel != null) Destroy(_hudPanel);
        }
    }
}
