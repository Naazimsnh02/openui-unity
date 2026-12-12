# Differential goldens

Generated from the real `@openuidev/lang-core` 1.3.0 by `tools/reference/gen-golden.mjs`.
Do not edit by hand: change the sources (`tools/reference/edge-programs.mjs`, `ecma.mjs`,
`tests-data/gallery/**`) and regenerate. The C# tests must match every file.

```text
golden/
  ecma/*.json                 JS semantics tables (see ecma/README.md)
  eval/expressions.json       expressions evaluated by the real evaluator
  programs/<area>/<name>.oui  program text, byte for byte (only grammar/crlf-line-endings.oui has CRLF)
  programs/<area>/<name>.expected.json
  programs/index.json         every program with its summary and checks
```

## Programs

Every program is parsed with the **standard library**
(`Packages/com.naazimsnh02.openui/Runtime/Components/Resources/OpenUI/openui-library.spec.json`,
root `Stack`, no custom functions or actions), evaluated at stream end, and summarized in the
canonical format of `spec/fixtures/1.0/README.md`, the same as the conformance runner:

```json
{
  "root": { "type": "Stack", "props": { "children": [ ... ] } },
  "errors": [{ "code": "type-mismatch", "statementId": "a" }],
  "errorObjects": [{ "source": "parser", "code": "type-mismatch", "statementId": "a", "component": "TextContent", "path": "/size" }],
  "unresolved": ["ghost"],
  "orphans": ["unused"],
  "incomplete": false,
  "state": { "$name": "Ada" }
}
```

- `root`: components are `{ type, props }`; a null or absent prop is left out; array elements are
  kept as they are, `null` included. Actions are `{ "actions": [{ "action", "args" }] }` with the
  `@` dropped (`ToAssistant` args: message, plus context when present; `Set`: target and value
  evaluated at stream end; `Reset`: targets; `Run`: statement id). A binding is
  `{ "$binding": "$name" }`. No query has returned: a query reads its defaults, a mutation reads
  `{ "status": "idle", "data": null, "error": null }`. Values pass through `JSON.stringify`, so
  NaN and the infinities are `null` and `-0` is `0` here.
- `errors`: `{ code, statementId }` (`statementId` omitted when the error has none). Compare as a
  **multiset**.
- `errorObjects`: the structural fields of language.md 8.3 only (`source`, `code`,
  `statementId`, `component`, `path`), never `message` or `hint`. Compare as a multiset on the
  listed keys.
- `unresolved`, `orphans`: compare as **sets**.
- `incomplete`, `state`, `root`: compare exactly (object key order does not matter).

`index.json` lists, per program, the counts above plus:

- `streamingEqualsBatch`: the canonical output after streaming the text in chunks of 7, and also
  1 (every split point), 3 and 13 characters, then ending the stream, equals the batch parse.
  A C# test should assert the same for its streaming parser. Any upstream mismatch would be
  written to `streaming-mismatches.json` (there is none).
- `realLibraryAgrees`: evaluating with the real react-ui `openuiLibrary` (its zod schemas) gives
  the same output as the library rebuilt from the spec JSON, which is what the C# side does.
- `upstreamWarnings`: console warnings lang-core printed for that program.

Areas: `expressions`, `references`, `entry`, `state`, `data` (Query/Mutation), `builtins`,
`validation`, `grammar`, `streaming` (truncated input), and `gallery` (the 82 component programs
of `tests-data/gallery` plus `ALL`).

## Expressions (`eval/expressions.json`)

Rows `{ input, prelude?, output, errors?, unresolved?, warnings? }`. Each expression is evaluated
by the real evaluator as an object value of a `Col` with `any` data:

```text
<prelude>
root = Stack([Table([Col("v", {v: <input>})])])
```

`output` is the raw value, before JSON conversion, with any-typed number encoding
(`{ "$number": "NaN" }` etc., see `ecma/README.md`); components and actions inside it are
summarized as in `root` above. `errors` lists error codes of the whole program.

## Known upstream oddities recorded here (lang-core 1.3.0)

These are what the reference does; the goldens record them as is. Decide per case whether the
C# port matches the reference (default) or the spec.

1. `builtins/runtime-error-to-string`, `eval` row `"" + {toString: 1}`: when evaluating a prop
   throws, the prop keeps the **unevaluated AST** (`{"k":"BinOp",...}`) instead of becoming null
   (language.md 8.2 says null), with a `runtime-error` that has no `statementId`.
2. `entry/prose-only`: text with no statements gives no error at all; language.md 8.2 lists
   `parse-failed` for this (the React renderer may add it, lang-core's parser does not).
3. `entry/empty-program`: a batch parse of `""` reports `incomplete: true`.
4. `grammar/dangling-exponent`: `1e` lexes as one number token with value NaN, so `"n=" + 1e`
   is `"n=NaN"`, although language.md 3.1 says NaN never appears (1.6 leaves the value
   implementation-defined).
5. `data/query-in-computed-expression` (and the conformance fixture
   `evaluation/001-kind-classify`): lang-core logs `[openui] Unexpected unmapped Comp node: Query`.
