// Output handling shared by the generators, with a drift check for CI.
//
//   node gen-golden.mjs            writes into the repo (as before)
//   node gen-golden.mjs --check    writes into a temp dir, byte-compares every generated file
//                                  with the committed one, reports stale extras, exits 1 on drift
//
// The committed files were generated under the Node/ICU versions in GENERATED_WITH. If the
// running Node or ICU differs, --check skips the locale-sensitive outputs (collation tables) with
// a message instead of failing: they depend on ICU's collation data, not on our code.
import fs from "node:fs";
import os from "node:os";
import path from "node:path";
import { fileURLToPath } from "node:url";

const here = path.dirname(fileURLToPath(import.meta.url));
export const REPO = path.resolve(here, "../..");
export const CHECK = process.argv.includes("--check");

export const GENERATED_WITH = { node: "22.14.0", icu: "76.1" };
const RUNTIME = { node: process.versions.node, icu: process.versions.icu ?? "(none)" };
const runtimeMatches = RUNTIME.node === GENERATED_WITH.node && RUNTIME.icu === GENERATED_WITH.icu;

// Repo-relative paths (forward slashes) whose content depends on ICU collation data.
const LOCALE_SENSITIVE = [
  /^tests-data\/golden\/ecma\/locale-(compare|sort)\.json$/,
  /^tests-data\/golden\/programs\/builtins\/sort-locale[^/]*$/,
];

const TEMP = CHECK ? fs.mkdtempSync(path.join(os.tmpdir(), "openui-golden-check-")) : null;
const written = new Set(); // repo-relative paths
const ownedDirs = []; // { rel, filter } directories whose matching files are all generated

const rel = (file) => path.relative(REPO, path.resolve(file)).split(path.sep).join("/");

/** Where a repo output path is actually written: itself, or its mirror in the temp dir. */
export function outPath(file) {
  return CHECK ? path.join(TEMP, rel(file)) : file;
}

/** Writes a generated file (string or Buffer) and records it for --check. */
export function writeOutput(file, data) {
  const target = outPath(file);
  fs.mkdirSync(path.dirname(target), { recursive: true });
  fs.writeFileSync(target, data);
  written.add(rel(file));
}

/** Reads back a file this run generated (from the temp dir under --check). */
export function readOutput(file, encoding = "utf8") {
  return fs.readFileSync(outPath(file), encoding);
}

/**
 * Declares that every file under `dir` matching `filter` is generated. Normal mode deletes them
 * first (as the generators always did); --check leaves the repo alone and reports committed files
 * the run did not produce.
 */
export function ownDirectory(dir, { recursive = false, filter = () => true } = {}) {
  ownedDirs.push({ rel: rel(dir), recursive, filter });
  if (CHECK || !fs.existsSync(dir)) return;
  if (recursive) fs.rmSync(dir, { recursive: true, force: true });
  else for (const f of fs.readdirSync(dir)) if (filter(f)) fs.rmSync(path.join(dir, f));
}

function listFiles(dirRel, recursive, filter) {
  const abs = path.join(REPO, dirRel);
  if (!fs.existsSync(abs)) return [];
  const out = [];
  for (const e of fs.readdirSync(abs, { withFileTypes: true })) {
    const r = `${dirRel}/${e.name}`;
    if (e.isDirectory()) {
      if (recursive) out.push(...listFiles(r, true, filter));
    } else if (filter(e.name)) out.push(r);
  }
  return out;
}

/** Under --check: compares and exits (0 = no drift, 1 = drift). Normal mode: does nothing. */
export function finishCheck(label) {
  if (!CHECK) return;
  const skip = (r) => !runtimeMatches && LOCALE_SENSITIVE.some((re) => re.test(r));
  if (!runtimeMatches) {
    console.log(
      `${label} --check: running Node ${RUNTIME.node} / ICU ${RUNTIME.icu}, but the goldens were generated with ` +
        `Node ${GENERATED_WITH.node} / ICU ${GENERATED_WITH.icu}. Skipping locale-sensitive files ` +
        `(collation tables). Use the Node version in tools/reference/.nvmrc for a full check.`,
    );
  }
  const problems = [];
  let compared = 0;
  let skipped = 0;
  for (const r of [...written].sort()) {
    if (skip(r)) {
      skipped++;
      continue;
    }
    const committed = path.join(REPO, r);
    if (!fs.existsSync(committed)) {
      problems.push(`missing in repo (generator produced it): ${r}`);
      continue;
    }
    compared++;
    if (!fs.readFileSync(committed).equals(fs.readFileSync(path.join(TEMP, r)))) problems.push(`differs: ${r}`);
  }
  for (const d of ownedDirs) {
    for (const r of listFiles(d.rel, d.recursive, d.filter)) {
      if (!written.has(r) && !skip(r)) problems.push(`stale (committed but no longer generated): ${r}`);
    }
  }
  if (problems.length) {
    for (const p of problems) console.log(`DRIFT ${p}`);
    console.log(`${label} --check: ${problems.length} problem(s); regenerated files are in ${TEMP}`);
    console.log(`Regenerate with: cd tools/reference && node ${label}  (then commit the changes)`);
    process.exit(1);
  }
  fs.rmSync(TEMP, { recursive: true, force: true });
  console.log(`${label} --check: ok (${compared} files identical${skipped ? `, ${skipped} locale-sensitive skipped` : ""})`);
}
