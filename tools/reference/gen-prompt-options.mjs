// Generates the prompt options and the prompt goldens the C# prompt generator is tested against.
//
//   cd tools/reference && npm install && node gen-spec.mjs && node gen-prompt-options.mjs
//   node gen-prompt-options.mjs --check   compare with the committed files instead of writing (CI)
//
// Writes (all LF, deterministic):
//   Packages/.../Resources/OpenUI/openui-prompt-options.json   react-ui's openuiPromptOptions
//   tests-data/golden/prompts/index.json                        every case: library, options, file
//   tests-data/golden/prompts/<case>.prompt.txt                 generateSystemPrompt output
//   tests-data/golden/prompts/extended.spec.json                the extended library's LibrarySpec
//
// The extended library is openuiLibrary.extend(...) with a custom component (ModelViewer, the
// example from the README), a function, an action and a removal. The C# side
// builds the same library with Library.Extend() and asserts the same prompt.
import fs from "node:fs";
import path from "node:path";
import { fileURLToPath } from "node:url";
import { z } from "zod/v4";
import {
  action,
  defineAction,
  defineComponent,
  defineFunction,
  generateSystemPrompt,
  steps,
} from "@openuidev/lang-core";
import { reactive } from "@openuidev/lang-core/runtime";
import { openuiLibrary, openuiPromptOptions } from "@openuidev/react-ui/genui-lib";
import { finishCheck, readOutput, writeOutput } from "./output.mjs";

const here = path.dirname(fileURLToPath(import.meta.url));
const REPO = path.join(here, "../..");
const RES = path.join(REPO, "Packages/com.naazimsnh02.openui/Runtime/Components/Resources/OpenUI");
const OUT = path.join(REPO, "tests-data/golden/prompts");

const lf = (s) => s.replace(/\r\n/g, "\n");
const write = (file, text) => writeOutput(file, lf(text));
const writeJson = (file, v) => write(file, JSON.stringify(v, null, 2) + "\n");

// ─── Prompt options ─────────────────────────────────────────────────────────

writeJson(path.join(RES, "openui-prompt-options.json"), openuiPromptOptions);

// ─── Libraries ──────────────────────────────────────────────────────────────

const specOf = (lib) => ({ ...lib.toSpec(), schema: lib.toJSONSchema() });
const standard = specOf(openuiLibrary);

const ModelViewer = defineComponent({
  name: "ModelViewer",
  description: "Shows a spinning 3D model from the game's catalog",
  props: z.object({
    model: z.string().describe("Catalog id of the prefab"),
    spin: z.number().optional(),
    onSelect: action().optional(),
    size: z.enum(["small", "large", "extra-large"]).optional(),
    selected: reactive(z.boolean().optional()),
    tags: z.array(z.string()).optional(),
    autoRotate: z.boolean().optional(),
    caption: z
      .array(z.union([openuiLibrary.components.TextContent.ref, openuiLibrary.components.Image.ref]))
      .optional(),
    payload: z.any().optional(),
  }),
  component: null,
});

const CopyToClipboard = defineAction({
  name: "CopyToClipboard",
  description: "Copy text to the clipboard",
  params: z.object({ text: z.string() }),
});

const ShareButton = defineComponent({
  name: "ShareButton",
  description: "A button that copies or opens a link",
  props: z.object({
    label: z.string(),
    share: z.union([CopyToClipboard.ref, steps.OpenUrl.ref]).optional(),
  }),
  component: null,
});

const Percent = defineFunction({
  name: "Percent",
  description: "Format part / total as a percentage",
  params: z.object({ part: z.number(), total: z.number() }),
  returns: z.string(),
  fn: ({ part, total }) => `${Math.round((part / total) * 100)}%`,
});

const extendedLib = openuiLibrary.extend({
  components: {
    add: [{ component: ModelViewer, slots: ["Card"] }, ShareButton],
    remove: ["ImageGallery"],
  },
  functions: { add: [Percent] },
  actions: { add: [CopyToClipboard] },
});
const extended = specOf(extendedLib);
writeJson(path.join(OUT, "extended.spec.json"), extended);

// ─── Cases ──────────────────────────────────────────────────────────────────

const tools = [
  "list_orders",
  {
    name: "create_order",
    description: "Create an order and return it",
    inputSchema: {
      type: "object",
      properties: {
        title: { type: "string" },
        priority: { type: "string", enum: ["low", "medium", "high"] },
        qty: { type: "integer" },
        tags: { type: "array", items: { type: "string" } },
      },
      required: ["title"],
    },
    outputSchema: {
      type: "object",
      properties: { id: { type: "string" }, ok: { type: "boolean" }, lines: { type: "array" } },
    },
    annotations: { destructiveHint: false },
  },
  {
    name: "get_stats",
    inputSchema: {},
    outputSchema: {
      type: "object",
      properties: {
        total: { type: "number" },
        rows: {
          type: "array",
          items: { type: "object", properties: { day: { type: "string" }, n: { type: "number" } } },
        },
        meta: { type: "object" },
        any: {},
      },
    },
  },
  { name: "ping", inputSchema: { type: "object", properties: {} } },
];

const base = openuiPromptOptions;
const cases = [
  { name: "standard", library: "standard", options: base },
  { name: "default", library: "standard", options: undefined },
  { name: "tools", library: "standard", options: { ...base, tools } },
  {
    name: "tool-calls-no-bindings",
    library: "standard",
    options: { ...base, toolCalls: true, bindings: false, toolExamples: ["Example — tools:\n\nroot = Stack([t])\nt = TextContent(\"x\")"] },
  },
  { name: "bindings-only", library: "standard", options: { ...base, bindings: true } },
  { name: "builtin-functions", library: "standard", options: { builtinFunctions: true } },
  { name: "edit-mode", library: "standard", options: { ...base, editMode: true } },
  { name: "inline-mode", library: "standard", options: { ...base, inlineMode: true } },
  {
    name: "edit-inline-tools-preamble",
    library: "standard",
    options: { preamble: "You are a game UI assistant.", editMode: true, inlineMode: true, tools: ["get_inventory"], additionalRules: ["Keep it short"] },
  },
  { name: "extended", library: "extended", options: base },
  { name: "extended-default", library: "extended", options: undefined },
  { name: "extended-tools", library: "extended", options: { tools: ["get_inventory"] } },
  {
    name: "gateway",
    library: "standard",
    cloud: true,
    options: { examples: base.examples, preamble: base.preamble, additionalRules: base.additionalRules },
  },
  { name: "cloud-extended", library: "extended", cloud: true, options: { preamble: "Hi", examples: [] }, instructions: "Be brief." },
  { name: "cloud-builtin", library: null, cloud: true, options: undefined },
];

const libs = { standard, extended };
const index = [];
for (const c of cases) {
  const library = c.library ? libs[c.library] : undefined;
  const text = c.cloud
    ? generateSystemPrompt({ cloud: true, library, promptOptions: c.options, instructions: c.instructions })
    : generateSystemPrompt({ library, promptOptions: c.options });
  const file = `${c.name}.prompt.txt`;
  write(path.join(OUT, file), text);
  index.push({
    name: c.name,
    library: c.library,
    cloud: !!c.cloud,
    ...(c.instructions ? { instructions: c.instructions } : {}),
    ...(c.options ? { options: c.options } : {}),
    file,
  });
}
writeJson(path.join(OUT, "index.json"), index);

// The two goldens that gen-spec.mjs also writes must agree.
for (const [name, res] of [["standard", "standard.prompt.txt"], ["gateway", "gateway.prompt.txt"]]) {
  const a = readOutput(path.join(OUT, `${name}.prompt.txt`));
  const b = fs.readFileSync(path.join(RES, res), "utf8");
  if (a !== b) throw new Error(`${name}.prompt.txt differs from ${res}: rerun gen-spec.mjs`);
}

console.log(`prompt options: ${Object.keys(openuiPromptOptions).join(", ")}`);
console.log(`${index.length} prompt goldens, extended library: ${Object.keys(extended.components).length} components`);
finishCheck("gen-prompt-options.mjs");
