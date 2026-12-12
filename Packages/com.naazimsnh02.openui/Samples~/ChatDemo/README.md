# Chat Demo

A chat app whose answers are OpenUI Lang programs, rendered as native UI Toolkit while they stream.

Open `ChatDemo.unity` and press Play (or add the **OpenUI/Samples/Chat Demo** component to any scene).

- **Live** when an `ANTHROPIC_API_KEY` is found (environment variable, `UserSettings/OpenUISecrets.json`,
  or `.env` in the project root in the Editor). Requests go to `claude-opus-5-5` through `ChatStreamClient`
  with `StandardLibrary.SystemPrompt()`; the conversation is sent as multi-turn history. The key is never shown or logged.
- **Offline replay** otherwise: the four suggested prompts replay real recorded `claude-opus-5-5` streams with
  their original chunk timing (`Resources/OpenUISamples/ChatDemo/Recordings`). The status pill says which mode is on;
  click it to switch when a key is present.
- Buttons and form submits inside an answer (`@ToAssistant`, `continue_conversation`) become the next user turn,
  stored in the OpenUI message format (`]]>openui:content` / `]]>openui:context`). `open_url` opens http(s) links.
- Errors (no key, 401, rate limits, refusals, network) appear inline with a way back to offline replay.

## The API key in a player build

`.env` is read only in the Editor. A built player looks for `ANTHROPIC_API_KEY` in:

1. the environment of the player process (for example `set ANTHROPIC_API_KEY=...` in the shell that starts the game), or
2. `UserSettings/OpenUISecrets.json` next to the player: `<build folder>/UserSettings/OpenUISecrets.json` on Windows
   and Linux (the folder that holds the `.exe` and `_Data`), `<Game>.app/UserSettings/OpenUISecrets.json` on macOS.
   The file is JSON: `{ "ANTHROPIC_API_KEY": "sk-ant-..." }`. (`OpenUISecrets.UserSettingsPath` gives the exact path.)

Without either, the player starts in offline replay.

> **Warning:** this is for demos and your own machine only. A key that ships with a build, inside it or in a file
> next to it, can be extracted by anyone who has the build, and then used on your account. A real game must not
> call the provider directly: send the request to your own backend (which holds the key, authenticates players and
> rate-limits them) with `ProviderPreset.Custom(...)` and `ChatStreamClient`, and let the backend call the model.

Code: `ChatController` (conversation, streaming, actions), `ChatDemoView` (layout), `ChatBackends` (live / replay).
