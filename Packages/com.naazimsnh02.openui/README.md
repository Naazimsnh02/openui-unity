# OpenUI for Unity

Native Unity UI Toolkit renderer for [OpenUI Lang](https://www.openui.com/docs/openui-lang/syntax).
Model answers stream in and draw as native UI, with no WebView and no JavaScript.

- All 82 standard OpenUI components, including charts, forms and markdown.
- Rendering in place while the answer streams, with keyed reconciliation.
- State, forms, validation, actions, queries and mutations.
- Light and dark themes, and custom C# components through `Library.Extend()`.
- System prompt generation that is byte-identical to upstream.
- Deterministic replay, so every sample runs without an API key.

## Install

Package Manager > **+** > **Install package from git URL**:

```
https://github.com/Naazimsnh02/openui-unity.git?path=/Packages/com.naazimsnh02.openui
```

Requires Unity 6 (6000.0 or newer). Developed and tested on 6000.6.5f1. To import the samples (Chat Demo,
Component Gallery, Custom Component, World Space Terminal), open the package's **Samples** tab in Package Manager.

## Use

```csharp
var view = new OpenUIView
{
    Library = StandardLibrary.Create(),
    Components = StandardLibrary.CreateRegistry(),
};
uiDocument.rootVisualElement.Add(view);
await view.Play(new ReplayStream(openUiLangText));
```

To get live answers, pass a `ChatStreamClient` built with `StandardLibrary.SystemPrompt()`. API keys come from
environment variables or `UserSettings/OpenUISecrets.json`, never from assets.

## Assemblies

| Assembly | Contents |
|---|---|
| `OpenUI.Lang` | Parser, evaluator, state, actions, queries, prompt generator. No engine references. |
| `OpenUI.UIToolkit` | `OpenUIView`, reconciler, component base and registry, themes. |
| `OpenUI.Components` | The 82-component standard library, charts, markdown. |
| `OpenUI.Net` | Streaming LLM client, provider presets, replay. |
| `OpenUI.Editor` | Playground window, settings, spec and prompt export, coverage report. |

## Documentation

- Manual: [Documentation~/index.md](Documentation~/index.md)
- Changelog: [CHANGELOG.md](CHANGELOG.md)
- License: [MIT](LICENSE.md). Third-party notices: [THIRD_PARTY_NOTICES.md](THIRD_PARTY_NOTICES.md)
- Repository: https://github.com/Naazimsnh02/openui-unity
