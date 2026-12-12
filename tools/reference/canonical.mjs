// Canonical summary of an OpenUI Lang program, computed by the real @openuidev/lang-core.
//
// A port of the reference conformance runner
// (upstream packages/lang-core/src/__tests__/conformance.test.ts), using the published
// package instead of the sources. The canonical format is spec/fixtures/1.0/README.md:
//
//   root        the evaluated tree: { type, props }, null/absent props dropped,
//               actions as { actions: [{ action, args }] }, bindings as { "$binding": "$name" }
//   errors      [{ code, statementId }]          (compare as a multiset)
//   unresolved  [name]                            (compare as a set)
//   orphans     [name]                            (compare as a set)
//   incomplete  boolean
//   state       { "$name": default }
//
// Usage as a module:
//   import { createReference } from "./canonical.mjs";
//   const ref = createReference(librarySpec, { Upper: ({ text }) => ... });
//   ref.summarizeProgram(text)                  // batch
//   ref.summarizeProgram(text, { chunks: 7 })   // streamed in 7-char chunks
//   ref.summarizeProgram(null, { chunks: ["a", "b"] })
//
// Self-check against the conformance fixtures:
//   node canonical.mjs --check-fixtures [fixturesDir]
import fs from "node:fs";
import path from "node:path";
import { isDeepStrictEqual } from "node:util";
import { fileURLToPath } from "node:url";
import * as z from "zod/v4";
import {
  createLibrary,
  createParser,
  createStore,
  createStreamingParser,
  defineComponent,
  evaluate,
  evaluateRoot,
  jsonToOpenUI,
  markReactive,
  mergeStatements,
  parseStructuredRules,
  validate,
} from "@openuidev/lang-core";

const here = path.dirname(fileURLToPath(import.meta.url));
export const REPO = path.resolve(here, "../..");
export const FIXTURES_DIR = path.join(REPO, "spec/fixtures/1.0");
export const STANDARD_SPEC_PATH = path.join(
  REPO,
  "Packages/com.naazimsnh02.openui/Runtime/Components/Resources/OpenUI/openui-library.spec.json",
);

/** JSON round trip: drops undefined, turns -0 into 0, NaN/Infinity into null. */
export const json = (v) => (v === undefined ? v : JSON.parse(JSON.stringify(v)));
export const same = (a, b) => isDeepStrictEqual(json(a), json(b));

/** Splits text into chunks of n characters (the last may be shorter). */
export function chunkText(text, n) {
  const out = [];
  for (let i = 0; i < text.length; i += n) out.push(text.slice(i, i + n));
  if (out.length === 0) out.push("");
  return out;
}

/**
 * Builds the parse/evaluate/summarize pipeline for a LibrarySpec
 * ({ root, components: { Name: { signature, description } }, schema }), exactly as the
 * reference conformance runner does: parsing uses the spec's JSON schema as it is,
 * evaluation only needs each component's prop keys with the reactive mark on bindable
 * props (signature `name: $binding<`).
 *
 * functionImpls: { Name: (argsObject) => value } for the spec's schema.functions.
 * options.library: evaluate with this lang-core Library instead (e.g. the real react-ui one).
 */
export function createReference(spec, functionImpls = {}, options = {}) {
  const schema = spec.schema;
  const root = spec.root;

  const library = options.library ?? {
    ...createLibrary({
      components: Object.entries(spec.components).map(([name, { signature, description }]) => {
        const bindable = new Set([...signature.matchAll(/(\w+)\??: \$binding</g)].map((m) => m[1]));
        const props = Object.keys(schema.$defs[name].properties ?? {}).map((key) => {
          const s = z.any();
          if (bindable.has(key)) markReactive(s);
          return [key, s];
        });
        return defineComponent({
          name,
          description,
          props: z.object(Object.fromEntries(props)),
          component: null,
        });
      }),
      root,
    }),
    toJSONSchema: () => schema,
  };

  const functions = Object.fromEntries(
    Object.entries(schema.functions ?? {}).map(([name, f]) => [name, { ...f, fn: functionImpls[name] }]),
  );
  const actionParams = Object.fromEntries(
    Object.entries(schema.actions ?? {}).map(([name, a]) => [name, Object.keys(a.params.properties ?? {})]),
  );

  function summarizeAction(s, ev) {
    switch (s.type) {
      case "continue_conversation":
        return { action: "ToAssistant", args: s.context == null ? [s.message] : [s.message, s.context] };
      case "open_url":
        return { action: "OpenUrl", args: [s.url] };
      case "set":
        return { action: "Set", args: [s.target, ev(s.valueAST) ?? null] };
      case "reset":
        return { action: "Reset", args: s.targets };
      case "run":
        return { action: "Run", args: [s.statementId] };
      default: {
        const params = s.params ?? {};
        const keys = actionParams[s.name] ?? Object.keys(params);
        return { action: s.name, args: keys.map((k) => summarize(params[k], ev)) };
      }
    }
  }

  function summarize(v, ev) {
    if (v == null || typeof v !== "object") return v ?? null;
    if (Array.isArray(v)) return v.map((x) => summarize(x, ev));
    const o = v;
    if (o.type === "element") {
      const props = Object.entries(o.props)
        .map(([k, pv]) => [k, summarize(pv, ev)])
        .filter(([, s]) => s !== null);
      return { type: o.typeName, props: Object.fromEntries(props) };
    }
    if (Array.isArray(o.steps)) return { actions: o.steps.map((s) => summarizeAction(s, ev)) };
    if (o.__reactive === "assign") return { $binding: o.target };
    return Object.fromEntries(Object.entries(o).map(([k, pv]) => [k, summarize(pv, ev)]));
  }

  /** The canonical result at stream end, plus the evaluated tree (for roundtrips). */
  function evaluateResult(result) {
    const store = createStore();
    store.initialize(result.stateDeclarations ?? {}, {});
    // At stream end no fetch has returned: a query reads its defaults, a mutation is idle.
    const ctx = {
      getState: (name) => store.get(name) ?? null,
      resolveRef: (name) => {
        const q = result.queryStatements.find((s) => s.statementId === name);
        if (q) return q.defaultsAST ? evaluate(q.defaultsAST, ctx) : null;
        const m = result.mutationStatements.some((s) => s.statementId === name);
        return m ? { status: "idle", data: null, error: null } : null;
      },
      functions,
      actions: schema.actions,
    };
    const runtimeErrors = [];
    const tree = evaluateRoot(result, { ctx, library, store, errors: runtimeErrors });
    // The error objects of language.md, section 8.3.
    const errorObjects = [
      ...result.meta.errors.map((e) => ({ source: "parser", ...e, path: e.path || undefined })),
      ...runtimeErrors,
    ];
    return {
      tree,
      root: summarize(tree, (ast) => evaluate(ast, ctx)),
      errors: errorObjects.map(({ code, statementId }) => ({ code, statementId })),
      errorObjects,
      unresolved: result.meta.unresolved,
      orphans: result.meta.orphaned,
      incomplete: result.meta.incomplete,
      state: json(result.stateDeclarations ?? {}),
    };
  }

  const parse = (text) => createParser(schema, root).parse(text);
  function stream(chunks) {
    const parser = createStreamingParser(schema, root);
    chunks.forEach((chunk, i) => parser.push(chunk, i === chunks.length - 1));
    return parser.getResult(true);
  }

  /**
   * The canonical JSON object for a program: { root, errors, errorObjects, unresolved,
   * orphans, incomplete, state }. errorObjects keep only the structural fields of
   * language.md 8.3 (source, code, statementId, component, path), never message/hint.
   * opts.chunks: a chunk size (number) or an explicit list of chunks to stream instead of
   * a batch parse.
   */
  function summarizeProgram(text, opts = {}) {
    let result;
    if (opts.chunks != null) {
      const chunks = typeof opts.chunks === "number" ? chunkText(text, opts.chunks) : opts.chunks;
      result = stream(chunks);
    } else result = parse(text);
    return canonical(evaluateResult(result));
  }

  return { spec, schema, root, library, functions, parse, stream, evaluateResult, summarize, summarizeProgram };
}

const STRUCTURAL = ["source", "code", "statementId", "component", "path"];

/** Picks the canonical keys, in a fixed order, from an evaluateResult output. */
export function canonical(r) {
  const errorObjects = r.errorObjects.map((e) => {
    const o = {};
    for (const k of STRUCTURAL) if (e[k] !== undefined && e[k] !== null && e[k] !== "") o[k] = e[k];
    return o;
  });
  return json({
    root: r.root,
    errors: r.errors.map(({ code, statementId }) => (statementId == null ? { code } : { code, statementId })),
    errorObjects,
    unresolved: r.unresolved,
    orphans: r.orphans,
    incomplete: r.incomplete,
    state: r.state,
  });
}

/** Single-argument convenience form: summarizeProgram(text, { spec, functions, chunks }). */
export function summarizeProgram(text, { spec, schema, root, components, functions, chunks } = {}) {
  const s = spec ?? { schema, root, components };
  return createReference(s, functions).summarizeProgram(text, { chunks });
}

export const loadJson = (p) => JSON.parse(fs.readFileSync(p, "utf8"));

// ─── Comparison (README, "Comparison") ───

/**
 * Each expected entry claims its own actual entry that agrees on the keys it lists, so an
 * `errors` entry without `statementId` matches any statement. Entries listing more keys go first.
 */
export function claims(expected, actual) {
  const pool = [...actual];
  return [...expected]
    .sort((a, b) => Object.keys(b).length - Object.keys(a).length)
    .every((e) => {
      const i = pool.findIndex((a) => Object.entries(e).every(([k, v]) => same(v, a[k] ?? null)));
      return i !== -1 && pool.splice(i, 1).length === 1;
    });
}
const asSet = (xs) => (Array.isArray(xs) ? [...new Set(xs)].sort() : xs);
export const COMPARE = {
  root: same,
  errors: (w, g) => w.length === g.length && claims(w, g),
  unresolved: (w, g) => same(asSet(w), asSet(g)),
  orphans: (w, g) => same(asSet(w), asSet(g)),
  incomplete: same,
  state: same,
  statements: same,
  errorObjects: (w, g) => claims(w, g),
};
const OPTIONAL = ["state", "statements", "errorObjects"];

/** Diffs of an actual canonical result against an expected.json, by the README rules. */
export function compare(expected, actual) {
  return Object.entries(COMPARE)
    .filter(([k, ok]) => (k in expected || !OPTIONAL.includes(k)) && !ok(expected[k], actual[k]))
    .map(([k]) => `${k}: expected ${JSON.stringify(expected[k])}, got ${JSON.stringify(actual[k])}`);
}

// ─── Fixture self-check ───

/** Implementations of the fixture library's functions, which a client supplies. */
export const FIXTURE_FUNCTIONS = { Upper: ({ text }) => String(text ?? "").toUpperCase() };

export function checkFixtures(dir = FIXTURES_DIR) {
  const read = (...p) => fs.readFileSync(path.join(dir, ...p), "utf8");
  const dirs = (...p) =>
    fs
      .readdirSync(path.join(dir, ...p), { withFileTypes: true })
      .filter((d) => d.isDirectory())
      .map((d) => d.name)
      .sort();
  const ref = createReference(JSON.parse(read("library.json")), FIXTURE_FUNCTIONS);

  function check(id, expected, result, statements) {
    const r = ref.evaluateResult(result);
    const actual = { ...r, statements };
    const diffs = compare(expected, actual);
    if (id.includes("-roundtrip-") && r.tree) {
      const text = jsonToOpenUI(r.tree, ref.library);
      const again = ref.evaluateResult(ref.parse(text)).root;
      if (!same(again, expected.root)) diffs.push(`roundtrip: ${JSON.stringify(text)} parses to ${JSON.stringify(again)}`);
    }
    // The canonical() projection must agree with the raw one on the compared keys.
    const c = canonical(r);
    for (const k of ["root", "errors", "unresolved", "orphans", "incomplete", "state"])
      if (k in expected && !COMPARE[k](expected[k], c[k])) diffs.push(`canonical() ${k} differs`);
    return diffs;
  }

  function runProgram(id, files) {
    const expected = JSON.parse(files["expected.json"]);
    if (files["chunks.json"]) {
      const chunks = JSON.parse(files["chunks.json"]);
      return [
        ...check(id, expected, ref.stream(chunks)).map((d) => `streamed ${d}`),
        ...check(id, expected, ref.parse(chunks.join(""))).map((d) => `batch ${d}`),
      ];
    }
    const patch = files["patch.oui"];
    if (patch === undefined) return check(id, expected, ref.parse(files["input.oui"]));
    const merged = mergeStatements(files["input.oui"], patch);
    const statements = merged.split("\n").flatMap((l) => /^(\$?\w+)\s*=(?!=)/.exec(l)?.[1] ?? []);
    return check(id, expected, ref.parse(merged), statements);
  }

  function runValidation(files) {
    const { cases } = JSON.parse(files["validation.json"]);
    return cases.flatMap(({ rules, value, valid }, i) => {
      const error = validate(value, parseStructuredRules(rules));
      if ((error === undefined) === valid) return [];
      return [`case ${i} ${JSON.stringify(rules)} ${JSON.stringify(value)}: got ${JSON.stringify(error)}`];
    });
  }

  const results = [];
  for (const area of dirs()) {
    for (const name of dirs(area)) {
      const id = `${area}/${name}`;
      const files = Object.fromEntries(fs.readdirSync(path.join(dir, id)).map((f) => [f, read(id, f)]));
      let diffs;
      try {
        diffs = files["validation.json"] ? runValidation(files) : runProgram(id, files);
      } catch (e) {
        diffs = [`threw ${e?.stack ?? e}`];
      }
      results.push({ id, diffs });
    }
  }
  return results;
}

if (process.argv[1] && path.resolve(process.argv[1]) === fileURLToPath(import.meta.url)) {
  if (process.argv.includes("--check-fixtures")) {
    const i = process.argv.indexOf("--check-fixtures");
    const dir = process.argv[i + 1] && !process.argv[i + 1].startsWith("-") ? path.resolve(process.argv[i + 1]) : FIXTURES_DIR;
    const results = checkFixtures(dir);
    const failed = results.filter((r) => r.diffs.length);
    for (const f of failed) console.log(`FAIL ${f.id}\n  ${f.diffs.join("\n  ")}`);
    console.log(`fixtures: ${results.length - failed.length}/${results.length} pass`);
    process.exit(failed.length ? 1 : 0);
  } else if (process.argv[2]) {
    // node canonical.mjs <file.oui> [--chunks N] : print the canonical JSON (standard library)
    const text = fs.readFileSync(process.argv[2], "utf8");
    const ci = process.argv.indexOf("--chunks");
    const ref = createReference(loadJson(STANDARD_SPEC_PATH));
    const out = ref.summarizeProgram(text, ci > 0 ? { chunks: Number(process.argv[ci + 1]) } : {});
    console.log(JSON.stringify(out, null, 2));
  } else {
    console.log("usage: node canonical.mjs --check-fixtures [dir] | node canonical.mjs <file.oui> [--chunks N]");
  }
}
