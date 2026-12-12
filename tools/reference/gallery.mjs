// Gallery helpers: where the per-component programs live, and which props and enum values
// a program exercises (read from the canonical tree the real lang-core produces).
//
//   node gallery.mjs            check every gallery file (errors, unresolved, orphans, props)
//   node gallery.mjs Forms/Chips.oui ...   check some files only
import fs from "node:fs";
import path from "node:path";
import { fileURLToPath } from "node:url";
import { REPO, STANDARD_SPEC_PATH, createReference, loadJson } from "./canonical.mjs";

export const GALLERY_DIR = path.join(REPO, "tests-data/gallery");

/** Folder name for each component group of the spec. */
export const GROUP_DIRS = {
  Layout: "Layout",
  Content: "Content",
  Tables: "Tables",
  "Charts (2D)": "Charts2D",
  "Charts (1D)": "Charts1D",
  "Charts (Scatter)": "ChartsScatter",
  Forms: "Forms",
  Buttons: "Buttons",
  "Data Display": "DataDisplay",
  Cards: "Cards",
};

/** [{ component, group, dir, file }] for all components of the spec, in group order. */
export function galleryEntries(spec) {
  return spec.componentGroups.flatMap((g) =>
    g.components.map((c) => ({
      component: c,
      group: g.name,
      dir: GROUP_DIRS[g.name],
      file: `${GROUP_DIRS[g.name]}/${c}.oui`,
    })),
  );
}

/** Walks a canonical tree: { Type: { props: Set, enums: { prop: Set(values) }, count } }. */
export function collectUsage(root, spec) {
  const usage = {};
  const enumOf = (type, prop) => spec.schema.$defs[type]?.properties?.[prop]?.enum;
  const walk = (v) => {
    if (v == null || typeof v !== "object") return;
    if (Array.isArray(v)) return v.forEach(walk);
    if (typeof v.type === "string" && v.props && typeof v.props === "object" && spec.components[v.type]) {
      const u = (usage[v.type] ??= { props: new Set(), enums: {}, count: 0 });
      u.count++;
      for (const [k, pv] of Object.entries(v.props)) {
        u.props.add(k);
        if (enumOf(v.type, k) && typeof pv === "string") (u.enums[k] ??= new Set()).add(pv);
        walk(pv);
      }
      return;
    }
    Object.values(v).forEach(walk);
  };
  walk(root);
  return usage;
}

/** Props and enum values of a component that a usage map does not cover. */
export function missingCoverage(component, usage, spec) {
  const def = spec.schema.$defs[component];
  const u = usage[component] ?? { props: new Set(), enums: {} };
  const props = Object.keys(def.properties ?? {});
  const missingProps = props.filter((p) => !u.props.has(p));
  const missingEnums = {};
  for (const p of props) {
    const e = def.properties[p].enum;
    if (!e) continue;
    const miss = e.filter((x) => !u.enums[p]?.has(x));
    if (miss.length) missingEnums[p] = miss;
  }
  return { props, missingProps, missingEnums };
}

export function checkGalleryFile(ref, spec, rel) {
  const text = fs.readFileSync(path.join(GALLERY_DIR, rel), "utf8");
  const out = ref.summarizeProgram(text);
  const component = path.basename(rel, ".oui");
  const problems = [];
  if (out.errors.length) problems.push(`errors: ${JSON.stringify(out.errorObjects)}`);
  if (out.unresolved.length) problems.push(`unresolved: ${out.unresolved.join(", ")}`);
  if (out.orphans.length) problems.push(`orphans: ${out.orphans.join(", ")}`);
  if (out.incomplete) problems.push("incomplete");
  if (out.root?.type !== "Stack") problems.push(`root is ${out.root?.type ?? "null"}, not Stack`);
  if (/\r/.test(text)) problems.push("CRLF line endings");
  const usage = collectUsage(out.root, spec);
  const cov = spec.components[component] ? missingCoverage(component, usage, spec) : null;
  if (cov && !usage[component]) problems.push(`${component} does not appear in the tree`);
  return { rel, component, out, usage, cov, problems };
}

if (process.argv[1] && path.resolve(process.argv[1]) === fileURLToPath(import.meta.url)) {
  const spec = loadJson(STANDARD_SPEC_PATH);
  const ref = createReference(spec);
  const args = process.argv.slice(2);
  const files = args.length ? args : galleryEntries(spec).map((e) => e.file).filter((f) => fs.existsSync(path.join(GALLERY_DIR, f)));
  let bad = 0;
  for (const rel of files) {
    const r = checkGalleryFile(ref, spec, rel);
    const notes = [];
    if (r.cov?.missingProps.length) notes.push(`missing props: ${r.cov.missingProps.join(", ")}`);
    if (r.cov && Object.keys(r.cov.missingEnums).length) notes.push(`missing enum values: ${JSON.stringify(r.cov.missingEnums)}`);
    if (r.problems.length) bad++;
    console.log(`${r.problems.length ? "FAIL" : "ok  "} ${rel}${notes.length ? "  (" + notes.join("; ") + ")" : ""}`);
    for (const p of r.problems) console.log(`     ${p}`);
  }
  if (!args.length) {
    const missing = galleryEntries(spec).filter((e) => !fs.existsSync(path.join(GALLERY_DIR, e.file)));
    if (missing.length) console.log(`not written yet (${missing.length}): ${missing.map((e) => e.file).join(", ")}`);
  }
  console.log(`${files.length - bad}/${files.length} clean`);
  process.exit(bad ? 1 : 0);
}
