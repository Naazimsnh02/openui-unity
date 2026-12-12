// Generates the standard library spec and system prompts from the real
// @openuidev/react-ui package, so the Unity renderer validates and prompts
// exactly like the React renderer.
//
//   cd tools/reference && npm install && node gen-spec.mjs
//   node gen-spec.mjs --check   compare with the committed files instead of writing (CI)
//
// Writes into Packages/com.naazimsnh02.openui/Runtime/Components/Resources/OpenUI/:
//   openui-library.spec.json   LibrarySpec (prompt.md section 2) with schema
//   standard.prompt.txt        generateSystemPrompt({ library, promptOptions })
//   gateway.prompt.txt         generateSystemPrompt({ cloud: true, library, ... })
import { dirname, join } from "node:path";
import { fileURLToPath } from "node:url";
import { generateSystemPrompt } from "@openuidev/lang-core";
import { openuiLibrary, openuiPromptOptions } from "@openuidev/react-ui/genui-lib";
import { finishCheck, writeOutput } from "./output.mjs";

const here = dirname(fileURLToPath(import.meta.url));
const out = join(here, "../../Packages/com.naazimsnh02.openui/Runtime/Components/Resources/OpenUI");

const spec = openuiLibrary.toSpec();
const librarySpec = { ...spec, schema: openuiLibrary.toJSONSchema() };

const names = Object.keys(openuiLibrary.components);
if (names.length !== 82) throw new Error(`expected 82 components, got ${names.length}`);
if (openuiLibrary.root !== "Stack") throw new Error(`expected root Stack, got ${openuiLibrary.root}`);

// Normalize to LF so the files are byte-identical on every OS.
const lf = (s) => s.replace(/\r\n/g, "\n");
writeOutput(join(out, "openui-library.spec.json"), lf(JSON.stringify(librarySpec, null, 2)) + "\n");
writeOutput(
  join(out, "standard.prompt.txt"),
  lf(generateSystemPrompt({ library: librarySpec, promptOptions: openuiPromptOptions })),
);
writeOutput(
  join(out, "gateway.prompt.txt"),
  lf(
    generateSystemPrompt({
      cloud: true,
      library: librarySpec,
      promptOptions: {
        examples: openuiPromptOptions.examples,
        preamble: openuiPromptOptions.preamble,
        additionalRules: openuiPromptOptions.additionalRules,
      },
    }),
  ),
);

console.log(`root=${openuiLibrary.root} components=${names.length}`);
for (const g of openuiLibrary.componentGroups ?? []) console.log(`  ${g.name}: ${g.components.length}`);
finishCheck("gen-spec.mjs");
