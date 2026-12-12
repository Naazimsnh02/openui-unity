# Changelog

All notable changes to this package are documented here. The format follows
[Keep a Changelog](https://keepachangelog.com/en/1.1.0/) and the package uses
[Semantic Versioning](https://semver.org/).

## [0.1.0] - 2026-12-19

First release, built for the Burn The Chat OpenUI Buildathon (Renderer track).

### Added

- **Language core** (`OpenUI.Lang`, no engine references): a C# 9 port of `@openuidev/lang-core`
  1.3.0. Lexer, streaming parser, materializer, schema validation, evaluator with JS semantics
  (number formatting, coercion, collation), built-ins, state store, forms and validation rules,
  actions, queries and mutations, edit patches, message protocol, and the system prompt
  generator. Passes the OpenUI conformance suite (Level 1 59/59, Level 2 12/12) and matches the
  reference implementation on 158 differential program goldens and the prompt byte for byte.
- **Renderer** (`OpenUI.UIToolkit`): `OpenUIView`, a UI Toolkit element that renders an answer
  while it streams, with keyed in-place reconciliation (identity and focus survive new chunks),
  one parse per frame, error boundaries, dark and light themes from design tokens, and typed
  custom components (`[OpenUIComponent]`, `[Prop]`, `TypedComponent<T>`).
- **Standard library** (`OpenUI.Components`): all 82 components of the OpenUI standard library,
  including 9 charts drawn with Painter2D, streaming markdown with code highlighting, forms with
  validation, tables, cards and Lucide icons. Spec and prompts generated from
  `@openuidev/react-ui` 0.20.3.
- **Transport** (`OpenUI.Net`): SSE streaming client over `UnityWebRequest` with provider presets
  (OpenUI Gateway, OpenAI, Anthropic, Nebius, Ollama, custom endpoints), secrets from environment or user
  settings, deterministic replay and recording.
- **Editor**: Playground window, project settings page, spec export, coverage report, and a
  linker processor that applies the package's `link.xml` in IL2CPP builds.
- Documentation in `Documentation~/index.md`.
