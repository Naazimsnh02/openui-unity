# OpenUI for Unity

**A native Unity renderer for [OpenUI Lang](https://www.openui.com/docs/openui-lang/syntax).** The model writes
OpenUI Lang, and the answer is drawn as real UI Toolkit elements while it streams. There is no WebView and no
JavaScript, and it runs with no API key.

![The Chat Demo: a revenue dashboard streamed from a recorded claude-opus-5-5 answer, rendered as native UI Toolkit](docs/media/sample-chat-dashboard.jpg)

| | |
|---|---|
| ![Component Gallery showing an operations dashboard next to its OpenUI Lang source](docs/media/sample-gallery-showcase.jpg) | ![World Space Terminal: an outfitter answer on an in-game terminal next to a 3D hologram](docs/media/sample-terminal-outfitter.jpg) |
| **Component Gallery.** All 82 components, each with its source, a streaming replay and a theme switch. | **World Space Terminal.** Answers on a world-space panel. A `Query` reads game state and a `Mutation` spends credits. |
| ![Custom Component sample: a 3D ModelViewer and a Rating component added from C#](docs/media/sample-custom-component.jpg) | ![The standard charts in the dark theme](docs/media/charts-dark.png) |
| **Custom components.** C# components join the model's vocabulary and its system prompt. | **Charts.** Bar, line, area, radar, pie, radial, scatter and more, drawn with Painter2D. |
| ![A signup form with validation in the light theme](docs/media/signup-form-light.png) | ![A Tokyo trip plan in the dark theme](docs/media/tokyo-trip-dark.png) |
| **Forms.** Validation, form state and bindings, shown here in the light theme. | **Recorded answers.** Real model streams replayed with their original timing. |

## Demo game: Neon Outpost

[`DemoGame/`](DemoGame/README.md) is a small 3D game built on this package (Unity 6, URP, all art made in code). An
AI quartermaster answers in OpenUI Lang, and the same stream renders on the pilot's HUD and on a holo-terminal in
the world. The generated UI drives the game: a loadout form repaints and launches the drone, a `Query` charts its
live telemetry, and an alert's button raises the base's shield. It runs offline from recorded answers.

| | |
|---|---|
| ![Mission briefing streaming onto the HUD and the in-world holo-terminal](docs/media/game-briefing.jpg) | ![Loadout form with a select, a slider, switches and checkboxes next to the drone](docs/media/game-loadout.jpg) |
| ![Live telemetry dashboard with a chart while the drone flies](docs/media/game-telemetry.jpg) | ![Red alert: the base turns red and the shield dome rises](docs/media/game-alert.jpg) |
| ![The light theme on the HUD and the terminal](docs/media/game-themes.jpg) | ![Component montage: all 82 standard components](docs/media/game-components.jpg) |

## Contents

- [Demo game: Neon Outpost](#demo-game-neon-outpost)
- [Quick start (works offline)](#quick-start-works-offline)
- [Install into your own project](#install-into-your-own-project)
- [Minimal example](#minimal-example)
- [Features](#features)
- [Conformance and tests](#conformance-and-tests)
- [Architecture](#architecture)
- [Samples](#samples)
- [Requirements](#requirements)
- [Limitations](#limitations)
- [License](#license)
- [Development](#development)

## Quick start (works offline)

1. Clone the repository:

   ```
   git clone https://github.com/Naazimsnh02/openui-unity.git
   ```

2. Open the folder in Unity **6000.6.5f1** or newer (Unity Hub > **Add** > select the clone). The repository root
   is a Unity project that embeds the package.
3. Open `Assets/OpenUIDemo/ChatDemo.unity` and press **Play**.
4. Click a suggested prompt (**Revenue dashboard**, **Signup form**, **Compare laptops**, **Plan a trip**) and watch
   the answer build up as it streams.

The other demo scenes are in the same folder: `ComponentGallery.unity`, `CustomComponent.unity` and
`WorldSpaceTerminal.unity`.

### Offline replay and live answers

The Chat Demo has two backends. The status pill at the top shows which one is active. When a key is present,
click the pill to switch between them.

- **Offline replay** is the default when no key is found. The suggested prompts replay real recorded
  `claude-opus-5-5` streams with their original chunk timing, so streaming, reconciliation and actions all
  behave as they do live. No network access or account is needed.
- **Live** is used when an `ANTHROPIC_API_KEY` is found. Requests go to Anthropic (`claude-opus-5-5`) with the
  system prompt generated from the standard library, and the conversation is sent as multi-turn history.

The key is looked up in this order (`OpenUISecrets.Resolve`):

1. The `ANTHROPIC_API_KEY` environment variable of the Unity Editor or player process.
2. `UserSettings/OpenUISecrets.json` in the project, as `{ "ANTHROPIC_API_KEY": "..." }`. Unity's
   `UserSettings/` folder is git-ignored. **Edit > Project Settings > OpenUI** writes this file for you.
3. In the Editor only, a `.env` file at the project root (`ANTHROPIC_API_KEY=...`). It is git-ignored too.

The key is never logged or shown. Keep keys out of the repository and out of `Assets/`. A key placed in or next to
a game build can be extracted by anyone who has the build. A shipped game should send requests to your own
backend with `ProviderPreset.Custom(...)`, and the backend should call the model. See the
[Chat Demo README](Packages/com.naazimsnh02.openui/Samples~/ChatDemo/README.md) for where a built player looks
for the key.

## Install into your own project

**Window > Package Manager**, then **+ > Install package from git URL...**, and paste:

```
https://github.com/Naazimsnh02/openui-unity.git?path=/Packages/com.naazimsnh02.openui
```

Or add it to `Packages/manifest.json`:

```json
{
  "dependencies": {
    "com.naazimsnh02.openui": "https://github.com/Naazimsnh02/openui-unity.git?path=/Packages/com.naazimsnh02.openui"
  }
}
```

The package depends only on built-in modules (UI Elements, UnityWebRequest, UnityWebRequestTexture, Image
Conversion).

**Samples.** In Package Manager, select **OpenUI for Unity**, open the **Samples** tab and click **Import** next
to Chat Demo, Component Gallery, Custom Component or World Space Terminal. Each one is copied to
`Assets/Samples/OpenUI for Unity/<version>/<sample>/`. Open the scene in the sample folder and press Play.

The full package manual is [Documentation~/index.md](Packages/com.naazimsnh02.openui/Documentation~/index.md).

## Minimal example

Create a UI Document (**GameObject > UI Toolkit > UI Document**), add this script to the same GameObject and assign
any OpenUI Lang text (a `.txt` TextAsset) to `answer`. It streams the answer with no API key.

```csharp
using OpenUI.Components;   // StandardLibrary: the 82 standard components
using OpenUI.Net;          // ReplayStream, ChatStreamClient
using OpenUI.UIToolkit;    // OpenUIView
using UnityEngine;
using UnityEngine.UIElements;

public class OpenUIQuickStart : MonoBehaviour
{
    public TextAsset answer;

    async void Start()
    {
        var view = new OpenUIView
        {
            Library = StandardLibrary.Create(),               // what the model may use
            Components = StandardLibrary.CreateRegistry(),    // how each component renders
            ThemeMode = ThemeMode.Dark,
        };
        view.style.flexGrow = 1;
        GetComponent<UIDocument>().rootVisualElement.Add(view);

        // Buttons and form submits raise actions; continue the conversation from here.
        view.ActionTriggered += e => Debug.Log($"{e.Type}: {e.HumanFriendlyMessage}");

        await view.Play(new ReplayStream(answer.text));      // renders in place as chunks arrive
    }
}
```

To get answers from a model, give `Play` a `ChatStreamClient` instead:

```csharp
string systemPrompt = StandardLibrary.SystemPrompt();   // byte-identical to the upstream prompt
var messages = new[] { ChatMessage.User("Show 2025 revenue by month as a dashboard") };
await view.Play(ChatStreamClient.Anthropic(systemPrompt, messages));   // reads ANTHROPIC_API_KEY
```

You can also feed chunks yourself with `view.AppendChunk(delta)`. `OpenUIView` is a UXML element as well
(`<OpenUI.UIToolkit.OpenUIView />`), so you can place it in UI Builder.

## Features

- **All 82 standard components** from `@openuidev/react-ui` 0.20.3: layout, content, tables, 9 chart types
  drawn with Painter2D, forms, buttons, data display and cards, plus streaming markdown with code highlighting and
  Lucide icons. Per-component status is in [docs/COVERAGE.md](docs/COVERAGE.md) (82 / 82 registered).
- **Streaming with keyed reconciliation.** The answer is re-parsed at most once per frame and the element tree is
  updated in place, so element identity and focus survive new chunks. Error boundaries keep one bad component
  from breaking the rest of the answer.
- **Forms, validation and state.** `$state` variables, two-way bindings, form scopes, validation rules and
  `Set` / `Reset` actions, evaluated with JavaScript semantics (number formatting, coercion, collation).
- **Queries, mutations and tools.** `Query(...)` and `Mutation(...)` call C# tools that you register with
  `view.RegisterTool(name, ...)`. Queries can re-run on state changes or on a refresh timer.
  `@ToAssistant`, `continue_conversation` and `open_url` actions reach your code through `ActionTriggered`.
- **Light and dark themes** built from design tokens. Switch them at runtime with `view.ThemeMode`.
- **Custom components.** Declare a C# component with `[OpenUIComponent]`, `[Prop]` and `TypedComponent<TArgs>`,
  then add it with `StandardLibrary.Create().Extend().Add<MyComponent>(slot: "Card").Build()`. The component
  joins the schema, the renderer and the generated system prompt.
- **System prompt generation** with byte parity to upstream `@openuidev/lang-core`. Export it from
  **Tools > OpenUI > Export System Prompt...**.
- **Streaming client** over `UnityWebRequest` with provider presets: OpenUI Gateway, OpenAI, Anthropic, Nebius,
  Ollama and custom endpoints. Also included: deterministic replay (`ReplayStream`) and recorded SSE playback
  with real timing (`SseRecordingStream`).
- **Editor Playground** (**Window > OpenUI > Playground**). Type OpenUI Lang and see it render live. You can
  scrub through the text as if it were streaming, replay it in chunks, switch themes, and inspect errors and
  `$state`.
- **World-space UI.** The World Space Terminal sample renders answers on an in-game world-space panel
  (Unity 6.2+).
- **Engine-free language core.** `OpenUI.Lang` has no Unity references. It builds as netstandard2.1 and is tested
  under plain .NET.

## Conformance and tests

The language core is a C# port of `@openuidev/lang-core` 1.3.0, pinned to upstream `thesysdev/openui` at
`d347e54` (see [spec/UPSTREAM.md](spec/UPSTREAM.md)).

| Check | Result | Source |
|---|---|---|
| OpenUI conformance suite, Level 1 (parser and evaluator) | 59 / 59 | [`spec/fixtures/1.0`](spec/fixtures/1.0) |
| OpenUI conformance suite, Level 2 (interactions) | 12 / 12 | same fixtures, `interactions.json` |
| Differential program goldens from the real `@openuidev/lang-core` | 158 / 158 | [`tests-data/golden/programs`](tests-data/golden/programs) |
| System prompt byte parity with upstream | 15 prompt configurations, plus the shipped standard and gateway prompts | [`tests-data/golden/prompts`](tests-data/golden/prompts) |
| JavaScript semantics tables (coercion, number formatting, sorting) | all match | [`tests-data/golden/ecma`](tests-data/golden/ecma) |
| `dotnet test dotnet/OpenUI.Lang.Tests` (.NET 10) | **537 passed, 0 failed** | [`Tests/Lang`](Packages/com.naazimsnh02.openui/Tests/Lang) |
| Unity EditMode, all package tests (6000.6.5f1) | **1055 passed, 0 failed, 17 skipped** | [`Tests/`](Packages/com.naazimsnh02.openui/Tests) |

The goldens are regenerated from the real upstream packages by [`tools/reference`](tools/reference). CI fails if
any committed golden differs. The EditMode suite runs the same language tests on Mono, plus every component,
reconciliation, streaming split points, forms, charts and the network layer. See
[Development](#development) for how to run each suite.

## Architecture

| Assembly | Depends on | Contents |
|---|---|---|
| `OpenUI.Lang` | nothing (no engine references) | Lexer, streaming parser, materializer, schema validation, evaluator, state store, forms, actions, queries and mutations, edit patches, message protocol, system prompt generator. |
| `OpenUI.UIToolkit` | `OpenUI.Lang` | `OpenUIView`, the keyed reconciler, component base class and registry, typed components, themes, panel scheduler, image loading. |
| `OpenUI.Components` | `OpenUI.Lang`, `OpenUI.UIToolkit` | `StandardLibrary`: the 82 components, charts, markdown and icons. |
| `OpenUI.Net` | `OpenUI.Lang` | SSE streaming client, provider presets, secrets, replay and recording. |
| `OpenUI.Editor` | all of the above | Playground window, Project Settings page, spec and prompt export, coverage report, linker hook for `link.xml`. |

The data flow is: chunks (`IChunkSource`) go to `OpenUIView.AppendChunk`, then to the streaming parser and
evaluator in `OpenUI.Lang`, which produce an element tree. The reconciler then updates the UI Toolkit elements in
place. Actions and tool calls flow back out through `ActionTriggered` and registered tools.

```
Packages/com.naazimsnh02.openui/   the UPM package (Runtime, Editor, Tests, Samples~, Documentation~)
Assets/OpenUIDemo/                 demo scenes for this repository (they load the package samples)
dotnet/                            .NET build and test projects for the engine-free core
spec/                              unchanged copy of the upstream OpenUI spec and conformance fixtures
tests-data/                        differential goldens, gallery programs and recorded streams
tools/                             test, build, clean-install and golden-generation scripts
```

## Samples

| Sample | What it shows |
|---|---|
| [Chat Demo](Packages/com.naazimsnh02.openui/Samples~/ChatDemo/README.md) | A chat app whose answers render while they stream. It runs live with an Anthropic key and replays recorded answers without one. Buttons and form submits inside an answer become the next user turn. |
| [Component Gallery](Packages/com.naazimsnh02.openui/Samples~/ComponentGallery/README.md) | All 82 components in 10 groups, with their OpenUI Lang source, a streaming replay and a light/dark switch. |
| [Custom Component](Packages/com.naazimsnh02.openui/Samples~/CustomComponent/README.md) | A 3D `ModelViewer` and a `Rating` written in C#, added with `Library.Extend`, and shown in the generated prompt. |
| [World Space Terminal](Packages/com.naazimsnh02.openui/Samples~/WorldSpaceTerminal/README.md) | Answers on an in-game world-space panel. A `Query` reads game inventory, a `Mutation` spends credits, and a bound slider recolors a 3D hologram with no model round trip. |

## Requirements

- Unity 6 (`6000.0` or newer). Developed and tested on **6000.6.5f1**.
- The World Space Terminal sample uses world-space UI Toolkit panels (Unity 6.2+). Older editors fall back to a
  RenderTexture on a quad.
- Live answers need a provider API key. Offline replay needs nothing.
- To run the language tests outside Unity, you need the .NET 10 SDK.

## Limitations

- **IL2CPP is not yet verified.** The package ships a `link.xml` that an editor hook applies in player builds, and
  `tools/build-player.ps1` builds IL2CPP when the module is installed, but an IL2CPP player has not been verified
  yet. Mark your own `TypedComponent` argument classes `[UnityEngine.Scripting.Preserve]`, or register
  components without reflection.
- **WebGL is not tested.** The idle timeout (`ChatRequestOptions.IdleTimeoutSeconds`) is not applied on WebGL,
  where only the total `TimeoutSeconds` works. Whether live SSE responses arrive incrementally in a WebGL build has
  not been checked. Query refresh timers use the panel scheduler, so they need no threads.
- **Platforms.** The Unity Editor and player builds have been tested on Windows only.
- **World-space input.** The World Space Terminal panel is display-only. No world-space pointer input is
  configured.
- **API keys in builds.** Keys found in the environment or `UserSettings/` are for development and demos. Use your
  own backend in a shipped game.

## License

[MIT](LICENSE), copyright 2026 Naazimsnh02. Bundled fonts, icons and data are listed with their licenses in
[THIRD_PARTY_NOTICES.md](Packages/com.naazimsnh02.openui/THIRD_PARTY_NOTICES.md). The upstream OpenUI spec in
`spec/` is MIT licensed by its authors ([spec/LICENSE-openui](spec/LICENSE-openui)).

<!-- BEGIN DEVELOPMENT (maintained by release engineering; edit freely, keep the markers) -->
## Development

Everything below runs from the repository root on Windows (PowerShell) unless noted. The Unity
editor is expected at `C:\Program Files\Unity\Hub\Editor\6000.6.5f1\Editor\Unity.exe`; set
`UNITY_EDITOR` to use another path. `tools/unity.ps1` refuses to start if the project is already
open in Unity.

### Tests

| Command | What it proves | Needs |
|---|---|---|
| `dotnet test dotnet/OpenUI.Lang.Tests -c Release` | Language core: conformance L1 59/59 and L2 12/12, 158 differential program goldens from the real `@openuidev/lang-core`, Ecma tables, prompt byte parity, streaming split points, fuzz | .NET 10 SDK |
| `tools/test.ps1 -Level B` | Unity compile + `.meta` files complete (`tools/check-meta.ps1`) | Unity |
| `tools/test.ps1 -Level C` | Unity EditMode: the same core tests on Mono, plus every component, reconciliation, forms, charts, net | Unity |
| `tools/clean-install-test.ps1` | The package installs into a brand-new project and its tests pass there | Unity |
| `tools/build-player.ps1` | A Windows player (Mono; IL2CPP when installed) streams and renders with High stripping | Unity + Windows build support |

`dotnet/OpenUI.Lang` compiles the package's `Runtime/Lang` sources as netstandard2.1 with C# 9
(what Unity uses), warnings as errors; `dotnet/OpenUI.Lang.Tests` runs the package's `Tests/Lang`
NUnit files under .NET 10, so the core is tested in seconds without Unity.

### Clean install

`tools/clean-install-test.ps1` creates an empty project in a temp folder (`Unity -createProject`),
adds the package and `com.unity.test-framework`, lists the package in `testables`, copies every
sample from `Samples~` into `Assets/Samples/...` as Package Manager does, runs the EditMode tests
and prints a summary (totals, failures, ignored tests by reason, compiler errors and warnings).
Logs and results go to `Logs/clean-install/<source>/`.

```powershell
tools/clean-install-test.ps1                                # file: reference to this repo's package folder
tools/clean-install-test.ps1 -Source Tarball -MinimalManifest
                                                            # the package as committed at HEAD, as a .tgz:
                                                            # what a git-URL install sees, with only the
                                                            # package's own module dependencies
tools/clean-install-test.ps1 -Source Git [-GitRef main]     # the public git URL
tools/clean-install-test.ps1 -KeepProject                   # keep the temp project to inspect it
```

### Player build smoke test

`tools/build-player.ps1` runs `BuildScripts.BuildSmokeWindows` (`Assets/Editor/BuildScripts.cs`)
in batchmode: a generated scene with an `OpenUIView` that streams
`Assets/BuildSmoke/revenue-dashboard.oui.txt`, built for Windows x64 into
`Builds/Smoke/<mono|il2cpp>/` with High managed stripping (so the package's `link.xml` is
exercised). It then runs each player windowed; the player saves `build-smoke.png`, logs
`BUILD-SMOKE-OK elements=<n> errors=<m>` to `player.log` and quits. `-Backends mono`,
`-SkipBuild` (rerun only).

### Reference goldens

`tools/reference` (Node 22.14.0, see `.nvmrc`) regenerates the library spec, prompts and goldens
from the real OpenUI packages. `npm run check` there regenerates into a temp dir and fails if any
committed file differs. Set `OPENUI_TELEMETRY_DISABLED=1`. See `tools/reference/README.md`.

### CI

`.github/workflows/ci.yml`, on pushes to `main`, pull requests and manual runs:

| Job | Runs | Unity license |
|---|---|---|
| `core` (ubuntu-latest, windows-latest) | `dotnet build dotnet/OpenUI.Lang -warnaserror`, `dotnet test dotnet/OpenUI.Lang.Tests` | no |
| `meta-check` | `tools/check-meta.ps1` (pwsh) and a secret scan | no |
| `goldens` | `node gen-spec.mjs --check`, `gen-prompt-options.mjs --check`, `gen-golden.mjs --check` on the pinned Node | no |
| `unity` | EditMode tests through `game-ci/unity-test-runner` | only runs when the `UNITY_LICENSE` secret exists; skipped otherwise |

To enable the Unity job, add repository secrets `UNITY_LICENSE` (the contents of a `.ulf`
license file), `UNITY_EMAIL` and `UNITY_PASSWORD` (see the game-ci activation guide,
https://game.ci/docs/github/activation). Without them the job is skipped, never failed, and the
Unity results come from local runs (`tools/test.ps1 -Level C`).

### Package checklist

- Every file in the package needs a committed `.meta`: `git add` first, then `tools/check-meta.ps1`.
- Package-only metadata: `Packages/com.naazimsnh02.openui/package.json`, `CHANGELOG.md`,
  `LICENSE.md`, `THIRD_PARTY_NOTICES.md` (every bundled font, icon set and data file),
  `Documentation~/index.md`.
- No API keys in the repository: keys come from environment variables or `UserSettings/`.
<!-- END DEVELOPMENT -->
