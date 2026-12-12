// Generates the differential goldens from the real @openuidev/lang-core.
//
//   cd tools/reference && npm install && node gen-spec.mjs && node gen-golden.mjs
//
// Writes (all LF, deterministic):
//   tests-data/golden/ecma/*.json            JS semantics tables (README.md there)
//   tests-data/golden/eval/expressions.json  expressions evaluated by the real evaluator
//   tests-data/golden/programs/<area>/<name>.oui + <name>.expected.json
//   tests-data/golden/programs/index.json    every program, with its streaming check
//   tests-data/gallery/index.json            component -> file, group, props exercised
//
// Fails (exit 1) when the fixture self-check is not 100%, or a gallery program is not clean.
// --check: write into a temp dir and byte-compare with the committed files instead (CI drift check).
import fs from "node:fs";
import path from "node:path";
import { openuiLibrary } from "@openuidev/react-ui/genui-lib";
import { REPO, STANDARD_SPEC_PATH, checkFixtures, createReference, canonical, loadJson, same } from "./canonical.mjs";
import { ecmaTables, encAny, EXPRESSIONS, EXPRESSIONS_WITH_PRELUDE } from "./ecma.mjs";
import { EDGE_PROGRAMS } from "./edge-programs.mjs";
import { GALLERY_DIR, galleryEntries, checkGalleryFile } from "./gallery.mjs";
import { finishCheck, ownDirectory, writeOutput } from "./output.mjs";

const GOLDEN = path.join(REPO, "tests-data/golden");
const CHUNK = 7;
// Extra chunk sizes checked too (1 = every split point).
const EXTRA_CHUNKS = [1, 3, 13];

const write = (file, text, raw = false) => writeOutput(file, raw ? text : text.replace(/\r\n/g, "\n"));
const writeJson = (file, v) => write(file, JSON.stringify(v, null, 2) + "\n");
const rmJson = (dir) => ownDirectory(dir, { filter: (f) => f.endsWith(".json") });

// lang-core logs warnings (e.g. "[openui] Unexpected unmapped Comp node: Query"); collect them
// per program instead of printing them.
let warnings = [];
const realWarn = console.warn;
console.warn = (...a) => warnings.push(a.join(" "));

// ─── 0. The canonicalizer must reproduce the conformance fixtures ───
const fixtureResults = checkFixtures();
const fixtureFails = fixtureResults.filter((r) => r.diffs.length);
console.log(`fixtures: ${fixtureResults.length - fixtureFails.length}/${fixtureResults.length} pass`);
if (fixtureFails.length) {
  for (const f of fixtureFails) console.log(`FAIL ${f.id}\n  ${f.diffs.join("\n  ")}`);
  process.exit(1);
}

const spec = loadJson(STANDARD_SPEC_PATH);
const ref = createReference(spec);
// The same pipeline with the real react-ui library (its zod schemas carry the reactive
// marks) instead of the one rebuilt from the spec: both must agree.
const realRef = createReference(spec, {}, { library: openuiLibrary });

// ─── 1. ECMAScript tables ───
const ecmaDir = path.join(GOLDEN, "ecma");
rmJson(ecmaDir);
const tables = ecmaTables();
let ecmaRows = 0;
for (const [name, rows] of Object.entries(tables)) {
  writeJson(path.join(ecmaDir, `${name}.json`), rows);
  ecmaRows += rows.length;
}
console.log(`ecma: ${Object.keys(tables).length} tables, ${ecmaRows} rows`);

// ─── 2. Expressions through the real evaluator ───
// Each expression is placed in an object value (a computed position) of a Col's `any` data:
//   root = Stack([Table([Col("v", {v: EXPR})])])
// and the raw evaluated value is read from the tree before any JSON conversion.
function evalExpression(expr, prelude = "") {
  const text = `${prelude ? prelude + "\n" : ""}root = Stack([Table([Col("v", {v: ${expr}})])])\n`;
  warnings = [];
  const r = ref.evaluateResult(ref.parse(text));
  const data = r.tree?.props?.children?.[0]?.props?.columns?.[0]?.props?.data;
  const has = data && typeof data === "object" && "v" in data;
  const row = { input: expr };
  if (prelude) row.prelude = prelude;
  row.output = has ? encAny(summarizeRaw(data.v)) : { $absent: true };
  const c = canonical(r);
  if (c.errors.length) row.errors = c.errors.map((e) => e.code);
  if (c.unresolved.length) row.unresolved = c.unresolved;
  if (warnings.length) row.warnings = warnings;
  return row;
}
/** Like the canonical summary (components, actions, bindings), but keeps NaN/Infinity/-0. */
function summarizeRaw(v) {
  if (v == null || typeof v !== "object") return v ?? null;
  if (Array.isArray(v)) return v.map(summarizeRaw);
  if (v.type === "element" || Array.isArray(v.steps) || v.__reactive === "assign")
    return json(ref.summarize(v, () => null));
  return Object.fromEntries(Object.entries(v).map(([k, x]) => [k, summarizeRaw(x)]));
}
const json = (v) => JSON.parse(JSON.stringify(v));
const exprRows = [
  ...EXPRESSIONS.map((e) => evalExpression(e)),
  ...EXPRESSIONS_WITH_PRELUDE.map(({ prelude, expr }) => evalExpression(expr, prelude)),
];
rmJson(path.join(GOLDEN, "eval"));
writeJson(path.join(GOLDEN, "eval/expressions.json"), exprRows);
console.log(`eval: ${exprRows.length} expressions`);

// ─── 3. Gallery: validate, coverage, index ───
const entries = galleryEntries(spec);
const galleryProblems = [];
const index = { generatedBy: "tools/reference/gen-golden.mjs", components: {}, showcase: "ALL.oui" };
for (const e of entries) {
  const p = path.join(GALLERY_DIR, e.file);
  if (!fs.existsSync(p)) {
    galleryProblems.push(`${e.file}: missing`);
    continue;
  }
  const r = checkGalleryFile(ref, spec, e.file);
  for (const pr of r.problems) galleryProblems.push(`${e.file}: ${pr}`);
  const otherComponents = Object.keys(r.usage).filter((c) => c !== e.component).sort();
  index.components[e.component] = {
    file: e.file,
    group: e.group,
    propsExercised: r.cov.props.filter((x) => !r.cov.missingProps.includes(x)),
    propsMissing: r.cov.missingProps,
    enumValuesMissing: r.cov.missingEnums,
    instances: r.usage[e.component]?.count ?? 0,
    alsoUses: otherComponents,
  };
}
{
  const r = checkGalleryFile(ref, spec, "ALL.oui");
  for (const pr of r.problems) galleryProblems.push(`ALL.oui: ${pr}`);
  index.showcaseComponents = Object.keys(r.usage).sort();
}
writeJson(path.join(GALLERY_DIR, "index.json"), index);
const galleryCount = Object.keys(index.components).length;
console.log(`gallery: ${galleryCount}/${entries.length} components, showcase uses ${index.showcaseComponents.length}`);
if (galleryProblems.length) {
  for (const p of galleryProblems) console.log(`GALLERY ${p}`);
}

// ─── 4. Programs: canonical output, streaming check, real-library cross-check ───
const programs = [
  ...EDGE_PROGRAMS,
  ...entries
    .filter((e) => fs.existsSync(path.join(GALLERY_DIR, e.file)))
    .map((e) => ({ area: "gallery", name: e.component, text: fs.readFileSync(path.join(GALLERY_DIR, e.file), "utf8") })),
  { area: "gallery", name: "ALL", text: fs.readFileSync(path.join(GALLERY_DIR, "ALL.oui"), "utf8") },
];

const progDir = path.join(GOLDEN, "programs");
ownDirectory(progDir, { recursive: true });
const progIndex = [];
const streamingMismatches = [];
const libraryMismatches = [];
for (const p of programs) {
  warnings = [];
  const batchResult = ref.parse(p.text);
  const batch = canonical(ref.evaluateResult(batchResult));
  const batchWarnings = warnings;
  let streamOk = true;
  for (const n of [CHUNK, ...EXTRA_CHUNKS]) {
    const streamed = ref.summarizeProgram(p.text, { chunks: n });
    if (same(streamed, batch)) continue;
    streamOk = false;
    streamingMismatches.push({ program: `${p.area}/${p.name}`, chunkSize: n, batch, streamed });
  }

  // Same parse, evaluated with the real react-ui library.
  const real = canonical(realRef.evaluateResult(batchResult));
  const libOk = same(real, batch);
  if (!libOk) libraryMismatches.push({ program: `${p.area}/${p.name}`, specLibrary: batch, realLibrary: real });

  const base = path.join(progDir, p.area, p.name);
  // Programs are written byte for byte: grammar/crlf-line-endings.oui keeps its CRLFs
  // (tests-data/golden/.gitattributes marks it -text).
  write(base + ".oui", p.text, true);
  writeJson(base + ".expected.json", batch);
  progIndex.push({
    program: `${p.area}/${p.name}`,
    errors: batch.errors.length,
    unresolved: batch.unresolved.length,
    orphans: batch.orphans.length,
    incomplete: batch.incomplete,
    rendersRoot: batch.root != null,
    streamingEqualsBatch: streamOk,
    realLibraryAgrees: libOk,
    ...(batchWarnings.length ? { upstreamWarnings: [...new Set(batchWarnings)] } : {}),
  });
}

writeJson(path.join(progDir, "index.json"), {
  generatedBy: "tools/reference/gen-golden.mjs",
  library: "Packages/com.naazimsnh02.openui/Runtime/Components/Resources/OpenUI/openui-library.spec.json",
  streamingChunkSizes: [CHUNK, ...EXTRA_CHUNKS],
  programs: progIndex,
});
if (streamingMismatches.length) writeJson(path.join(progDir, "streaming-mismatches.json"), streamingMismatches);
if (libraryMismatches.length) writeJson(path.join(progDir, "library-mismatches.json"), libraryMismatches);
console.log(
  `programs: ${programs.length} (edge ${EDGE_PROGRAMS.length}, gallery ${programs.length - EDGE_PROGRAMS.length}); ` +
    `streaming(${[CHUNK, ...EXTRA_CHUNKS].join("/")}) == batch: ${programs.length - streamingMismatches.length}/${programs.length}; ` +
    `real library agrees: ${programs.length - libraryMismatches.length}/${programs.length}`,
);
console.warn = realWarn;
if (galleryProblems.length) process.exit(1);
finishCheck("gen-golden.mjs");
