# OpenUI for Unity

`com.naazimsnh02.openui` renders [OpenUI Lang](https://www.openui.com/docs/openui-lang/syntax)
as native UI Toolkit elements while a model's answer streams in. No WebView, no JavaScript.

Requires Unity 6 (`6000.0` or newer). Developed and tested on 6000.6.5f1. Dependencies are
built-in modules only (UI Elements, UnityWebRequest, UnityWebRequestTexture, Image Conversion).

## Install

### From git (Package Manager)

1. **Window > Package Manager**, then **+ > Install package from git URL...**
2. Paste:

   ```
   https://github.com/Naazimsnh02/openui-unity.git?path=/Packages/com.naazimsnh02.openui
   ```

   Append `#<tag or commit>` to pin a version, for example `...openui#v0.1.0`.

Or add it to `Packages/manifest.json`:

```json
{
  "dependencies": {
    "com.naazimsnh02.openui": "https://github.com/Naazimsnh02/openui-unity.git?path=/Packages/com.naazimsnh02.openui"
  }
}
```

### From a local clone

Clone the repository, then **+ > Install package from disk...** and pick
`Packages/com.naazimsnh02.openui/package.json`, or in `manifest.json`:

```json
"com.naazimsnh02.openui": "file:../path/to/openui-unity/Packages/com.naazimsnh02.openui"
```

The repository root is also a ready-to-open Unity project that embeds the package.

### Running the package tests

Add the package to `testables` in `Packages/manifest.json` and open **Window > General > Test
Runner** (EditMode). Tests that need repository-only data (`tests-data/`, `spec/`) report
*Ignored* in an installed copy; the conformance fixtures ship with the package.

```json
"testables": ["com.naazimsnh02.openui"]
```

## Quick start

1. Create a UI Document: **GameObject > UI Toolkit > UI Document** (this also creates Panel
   Settings with the default runtime theme).
2. Add this script to the same GameObject and assign a recorded answer (any OpenUI Lang text in
   a `.txt` TextAsset) to `answer`. It plays with no API key.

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

        // Buttons and forms raise actions; continue the conversation from here.
        view.ActionTriggered += e => Debug.Log($"{e.Type}: {e.HumanFriendlyMessage}");

        await view.Play(new ReplayStream(answer.text));      // streams, rendering in place
    }
}
```

`OpenUIView` is also a UXML element (`<OpenUI.UIToolkit.OpenUIView />`), so it can be placed in UI
Builder and fetched with `rootVisualElement.Q<OpenUIView>()`.

### Live answers from a model

```csharp
var systemPrompt = StandardLibrary.SystemPrompt();    // same prompt as the React renderer
var messages = new[] { ChatMessage.User("Show 2025 revenue by month as a dashboard") };
await view.Play(ChatStreamClient.Gateway("<model id>", systemPrompt, messages));
```

Presets: `ProviderPreset.OpenUIGateway()` (`THESYS_API_KEY`), `OpenAI()` (`OPENAI_API_KEY`),
`Anthropic()` (`ANTHROPIC_API_KEY`), `Nebius()` (`NEBIUS_API_KEY`), `Ollama()` (local, no key),
or `Custom(...)`. Keys are read from the environment or from `UserSettings/` (Project Settings >
OpenUI), never from files inside `Assets/`. Do not ship a provider key inside a game build: call
your own backend from players.

## Assemblies

| Assembly | Contents |
|---|---|
| `OpenUI.Lang` | Parser, evaluator, state, actions, queries, prompt generator. No engine references. |
| `OpenUI.UIToolkit` | `OpenUIView`, reconciler, component base and registry, themes, typed components. |
| `OpenUI.Components` | The 82-component standard library, charts, markdown. |
| `OpenUI.Net` | SSE streaming client, provider presets, replay and recording. |
| `OpenUI.Editor` | Playground window, settings, spec export, coverage report, IL2CPP link.xml hook. |

## IL2CPP and code stripping

The package's `Runtime/link.xml` is applied automatically in player builds (an editor hook feeds
it to the linker, since `link.xml` files inside packages are not picked up otherwise). Your own
`TypedComponent` argument classes live in your assembly: mark them `[UnityEngine.Scripting.Preserve]`,
or register components without reflection via `Library.Extend().Add(...)`.

## More

Repository, samples and the full README: https://github.com/Naazimsnh02/openui-unity
