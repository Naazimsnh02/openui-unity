# Neon Outpost: a generative-UI game demo

A small night-time sci-fi outpost built in Unity 6 (URP) where an AI quartermaster answers in
[OpenUI Lang](https://www.openui.com/docs/openui-lang/syntax), and the OpenUI for Unity package renders each answer as
native UI Toolkit while it streams. The same stream draws on the pilot's HUD and on a holo-terminal in the world,
and the generated UI is wired into the game: a form repaints and launches the drone, a live dashboard polls the
drone's telemetry, and an alert's buttons raise the base's shield.

Everything in the scene is built from code (primitives, procedural meshes, particles, a procedural sky), so the
project has no imported art. It references the package in this repository with a relative path.

![Neon Outpost: the loadout form streamed onto the HUD next to the drone on its pad](../docs/media/game-loadout.jpg)

## Play

1. Open the `DemoGame` folder in Unity **6000.6.5f1** (Unity Hub > **Add** > select `DemoGame`).
2. Open `Assets/Scenes/NeonOutpost.unity` and press **Play**.

It works offline: without an API key the quartermaster replays real recorded `claude-opus-5-5` answers chunk by
chunk with their recorded timing. The scripted demo replays them at 2× speed to keep the video short; the HUD footer
says so.

| Input | Action |
|---|---|
| `1` | Mission briefing (cards, a table, tags) |
| `2` | Drone loadout form. Submit runs `Mutation("apply_loadout")`: the drone is repainted and launches |
| `3` | Live telemetry dashboard: `Query("get_drone_telemetry")` refreshes every second |
| `4` | Red alert (also fires by itself after the drone has patrolled for a while); **Raise shield** raises the dome |
| `T` | Switch light and dark themes |
| `G` | Component montage: all 82 standard components |
| `Enter` | Type a question for the quartermaster (`Esc` to cancel) |
| `WASD`, `Shift`, hold right mouse | Walk, run, look around |
| Mouse | Use the generated UI on the HUD |

**Neon Outpost > Play scripted demo** runs the scripted sequence used for the video.

## Live mode

With `ANTHROPIC_API_KEY` set in the environment of the Unity process, questions go to Anthropic through the
package's `ProviderPreset.Anthropic()` and `ChatStreamClient` (its default model, effort and fallback settings), with
the conversation so far as history. The HUD pill shows **LIVE**. Typed questions and button follow-ups
(`@ToAssistant`) become new turns.

```powershell
$env:ANTHROPIC_API_KEY = "<your key>"   # only in this shell
& "C:\Program Files\Unity\Hub\Editor\6000.6.5f1\Editor\Unity.exe" -projectPath DemoGame
```

The key is never stored in the project. In a built player the key would ship with the game, so a real game calls
its own backend (`ProviderPreset.Custom`) instead.

The system prompt is the package's generated OpenUI prompt (`StandardLibrary.SystemPrompt`) with a game-specific
preamble, the game's tools (with input and output schemas) and a few extra rules: see `QuartermasterPrompt.cs`.

| Tool | Kind | What the game does |
|---|---|---|
| `get_drone_telemetry` | Query | Returns altitude, speed, battery, hull, signal, thruster temperature and a 12 s history |
| `apply_loadout` | Mutation | Repaints the drone, sets thrust, floodlights, shield bubble and cargo modules, then launches it |
| `raise_shield` | Mutation | Raises the hex shield dome and ends the alert |
| `recall_drone` | Mutation | Flies the drone back to the pad |

## How it fits together

- `OutpostGame` builds the world and connects everything. `Quartermaster` owns one `OpenUISession` shared by two
  `OpenUIView`s (HUD and terminal) through two `OpenUISessionAdapter`s, so one stream, with its state, forms,
  queries and actions, renders in both places.
- `HoloTerminal` renders a UI Toolkit panel into a RenderTexture shown on the monitor through an HDR screen shader,
  so the generated UI glows under bloom.
- Recorded answers replay on the game clock (`TimedChunkPump`) and `Query` refresh timers run on a game-clock
  scheduler (`GameClockScheduler`), so captured runs are deterministic.
- `Director` is the scripted demo. It types the requests, then clicks the generated controls through their real
  events (`UiDriver`).

## Re-recording the answers

The fixtures in `Assets/NeonOutpost/Resources/NeonOutpost/Recordings/` are real model streams. Each file has a
metadata line, then one `{"t": ms, "text": delta}` line per chunk. Each request is recorded with the conversation
before it, as the game sends it.

```powershell
$env:ANTHROPIC_API_KEY = "<your key>"
Unity.exe -batchmode -projectPath DemoGame -executeMethod NeonOutpost.Editor.FixtureRecorder.Record -logFile -
# only some of them (later ones use the earlier recordings as history):
Unity.exe -batchmode -projectPath DemoGame -executeMethod NeonOutpost.Editor.FixtureRecorder.Record -neonRecord telemetry,alert -logFile -
# check that every recording parses without errors:
Unity.exe -batchmode -projectPath DemoGame -executeMethod NeonOutpost.Editor.FixtureRecorder.Check -logFile -
```

## Recording the video

```powershell
powershell -File DemoGame/Tools/record-video.ps1              # all frames, then Recordings/demo.mp4
powershell -File DemoGame/Tools/record-video.ps1 -Every 30    # quick preview: one frame in 30
powershell -File DemoGame/Tools/record-video.ps1 -Every 5 -From 20 -To 30   # only that time range
```

The script runs the editor in batch mode with a graphics device (`-force-d3d11`) and
`NeonOutpost.Editor.DemoCapture.Run`, which enters Play mode with `Time.captureFramerate = 60`. The camera and the HUD
panel render into RenderTextures that are composited and written as 1920x1080 PNGs, so every frame is the same on
every run. ffmpeg then encodes H.264 (CRF 18, yuv420p, 60 fps). `Recordings/` is git-ignored.

On Windows, URP's package cache can push paths past 260 characters when the project sits deep in a folder tree
(a git worktree, for example), and the import fails with `DirectoryNotFoundException`. Record through a short
junction to the repository root instead, e.g. `mklink /J C:\ou <repo>` and run `C:\ou\DemoGame\Tools\record-video.ps1`.

`demo.mp4` is the silent cut. The director holds each beat long enough for one voiceover line and writes the times
it places them on (`title`, `briefing`, `validate`, `launch`, `shield`, `themes`, `end`, ...) to
`Recordings/markers.json`; the narrated `demo-final.mp4` is mixed from those markers outside the project.
