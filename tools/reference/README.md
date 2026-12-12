# tools/reference

Dev-only Node scripts that run the real OpenUI packages and write the reference files the C#
port is tested against. Nothing here ships in the Unity package.

## Regenerate everything

```sh
cd tools/reference
npm install
node gen-spec.mjs     # library spec + prompts into Packages/.../Resources/OpenUI/
node gen-prompt-options.mjs  # openui-prompt-options.json + tests-data/golden/prompts/**
node gen-golden.mjs   # tests-data/golden/**, tests-data/gallery/index.json
```

Or `npm run generate`. To check that the committed files are up to date without touching them
(what CI does), add `--check` to any generator, or run `npm run check`: each script writes into a
temp dir and byte-compares every output with the committed file, reporting differences and stale
files, and exits 1 on drift. Set `OPENUI_TELEMETRY_DISABLED=1` when running these.

`gen-golden.mjs` first runs the fixture self-check and stops if it is not 59/59. It also stops
if a gallery program is not clean. It is deterministic: running it twice leaves `git diff` empty.

Other entry points:

```sh
node canonical.mjs --check-fixtures [dir]   # canonicalizer vs spec/fixtures/1.0: prints 59/59
node canonical.mjs some.oui [--chunks 7]    # canonical JSON of a program (standard library)
node gallery.mjs [Forms/Chips.oui ...]      # check gallery programs: errors, unresolved,
                                            # orphans, missing props and enum values
```

## Pinned versions

| Package | Version |
| --- | --- |
| `@openuidev/lang-core` | 1.3.0 |
| `@openuidev/react-ui` | 0.20.3 |
| `zod` | 4.6.7 (same as lang-core's) |
| Node | 22.14.0 (ICU 76.1) was used to generate the committed files (`.nvmrc`, `engines`) |

`package-lock.json` pins the rest. Under another Node or ICU version, `--check` skips the
locale-sensitive outputs (`ecma/locale-*.json`, `programs/builtins/sort-locale*`) with a message
instead of failing, because they depend on ICU's collation data; the versions are asserted in
`output.mjs`. The collation tables need a runtime whose default locale
collates like the CLDR root (any `en-*` does); the generator checks this.

## Files

| File | What |
| --- | --- |
| `gen-spec.mjs` | `openui-library.spec.json`, `standard.prompt.txt`, `gateway.prompt.txt` from react-ui |
| `gen-prompt-options.mjs` | `openui-prompt-options.json` (react-ui's openuiPromptOptions) and the prompt goldens: 15 `generateSystemPrompt` cases (tools, toolCalls/bindings combos, edit and inline mode, cloud) on the standard library and on an `openuiLibrary.extend(...)` with a custom component, function, action and removal (`extended.spec.json`) |
| `canonical.mjs` | `createReference(spec, functions)`: parse, stream, evaluate and summarize with the real lang-core. A port of upstream `packages/lang-core/src/__tests__/conformance.test.ts` (summary, evaluation context and comparison rules), plus `--check-fixtures` |
| `ecma.mjs` | The ECMAScript tables and the expression list |
| `edge-programs.mjs` | The ~75 generated edge programs |
| `gallery.mjs` | Gallery layout (`tests-data/gallery/<Group>/<Component>.oui`), usage and coverage analysis |
| `gen-golden.mjs` | Writes all goldens |
| `output.mjs` | Shared output writer and the `--check` drift comparison |

## Canonical format

The format of `spec/fixtures/1.0/README.md`: `root` as `{ type, props }` with null and absent
props dropped, actions as `{ actions: [{ action, args }] }`, bindings as `{ "$binding": "$name" }`,
`errors` as `{ code, statementId }` (multiset), `unresolved` and `orphans` (sets), `incomplete`,
`state`. Our goldens add `errorObjects` (structural fields only). Full details, the number
encodings and the list of upstream oddities are in `tests-data/golden/README.md` and
`tests-data/golden/ecma/README.md`.

## Gallery

`tests-data/gallery/<Group>/<Component>.oui`: one program per component of the standard library
(82), root `Stack`, every prop and enum value of the component exercised at least once, zero
errors, unresolved names and orphans. `ALL.oui` is one large showcase. `index.json` maps each
component to its file and group, and lists the props exercised (read from the evaluated tree, so
a prop filled by a schema default counts) and the other components the program uses.
