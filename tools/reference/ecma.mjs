// ECMAScript golden tables: the JS semantics lang-core relies on, as Node computes them.
// The C# side (Ecma.cs) must reproduce every row. See tests-data/golden/ecma/README.md.
import { tokenize } from "@openuidev/lang-core";

// ─── Encoding (README "Number encoding") ───

/** A number field: JSON number, or "NaN" / "Infinity" / "-Infinity" / "-0". */
export function encNum(n) {
  if (Number.isNaN(n)) return "NaN";
  if (n === Infinity) return "Infinity";
  if (n === -Infinity) return "-Infinity";
  if (Object.is(n, -0)) return "-0";
  return n;
}

/** A field of any type: numbers that JSON cannot hold become { "$number": "NaN" } etc. */
export function encAny(v) {
  if (typeof v === "number") {
    const e = encNum(v);
    return typeof e === "string" ? { $number: e } : e;
  }
  if (v === undefined) return { $undefined: true };
  if (Array.isArray(v)) return v.map(encAny);
  if (v && typeof v === "object") return Object.fromEntries(Object.entries(v).map(([k, x]) => [k, encAny(x)]));
  return v;
}

/** IEEE 754 bits of a double, 16 hex digits, big-endian. */
export function bits(n) {
  const b = Buffer.alloc(8);
  b.writeDoubleBE(n);
  return b.toString("hex");
}
const fromBits = (hex) => Buffer.from(hex, "hex").readDoubleBE();

// ─── Deterministic PRNG (mulberry32) ───

export function rng(seed) {
  let a = seed >>> 0;
  return () => {
    a = (a + 0x6d2b79f5) >>> 0;
    let t = a;
    t = Math.imul(t ^ (t >>> 15), t | 1);
    t ^= t + Math.imul(t ^ (t >>> 7), t | 61);
    return ((t ^ (t >>> 14)) >>> 0) / 4294967296;
  };
}
const u32 = (r) => Math.floor(r() * 4294967296) >>> 0;

// ─── Number -> String ───

function numberToStringInputs() {
  const xs = [
    0, -0, 1, -1, 0.1, 0.2, 0.1 + 0.2, 0.3, 1 / 3, 2 / 3, 10 / 3, 0.5, 1.5, -1.5, 100, 1000, 12345.6789,
    1e21, 1e21 - 65536, 999999999999999900000, 1e20, 123456789012345680000, 1.5e21, 1e22, 1e100, 1e300, 1e308,
    1.7976931348623157e308, -1.7976931348623157e308, 5e-324, -5e-324, 2.2250738585072014e-308, 2.225073858507201e-308,
    1e-6, 1e-7, 1.5e-7, 0.000001, 0.0000001, 0.00001234, 123e-20, 1.23e-5, 1.23e-6, 1.23e-7, 4.35e-10,
    2 ** 53, 2 ** 53 - 1, 2 ** 53 + 2, -(2 ** 53), -(2 ** 53 - 1), 2 ** 31, 2 ** 31 - 1, -(2 ** 31), 2 ** 32, 2 ** 32 + 1,
    2 ** 63, 2 ** 64, 2 ** 70, 2 ** -1, 2 ** -10, 2 ** -20, 2 ** -1074, 2 ** -1022,
    NaN, Infinity, -Infinity, 42, -42, 3.14159, Math.PI, Math.E, Math.SQRT2, Math.LN2, 1.0000000000000002, 0.9999999999999999,
    9007199254740993, 4.0e15, 1e15, 1e16, 1e17, 123456789, 1234567890123, 0.1 * 3, 1.1 * 1.1, 100 * 1.1, 0.07 * 100,
    1.005 * 100, 4.35 * 100, 19.99, 49.95, 1234.5, 12480, 48200.75, 99.99, 0.01, 0.001, 0.0001, 0.00001,
    25e-8, 5e-7, 7e-7, 9.999999e-7, 1e-323, 3e-323, 1.25e-7, 123.456e10, 6.02214076e23, 6.62607015e-34,
    -0.000001, -1e-7, -1e21, -123.456, 12, 120, 1200, 12000, 120000, 1.2, 0.12, 0.012,
  ];
  const r = rng(20241220);
  // Random bit patterns: covers the whole exponent range.
  for (let i = 0; i < 70; i++) {
    const hex = u32(r).toString(16).padStart(8, "0") + u32(r).toString(16).padStart(8, "0");
    const n = fromBits(hex);
    if (Number.isFinite(n)) xs.push(n);
  }
  // Random "business" numbers: few significant digits, typical magnitudes.
  for (let i = 0; i < 50; i++) {
    const digits = 1 + Math.floor(r() * 9);
    const exp = Math.floor(r() * 16) - 8;
    xs.push((Math.floor(r() * 10 ** digits) * 10 ** exp) * (r() < 0.3 ? -1 : 1));
  }
  // Random arithmetic results (the kind `+ - * /` produce).
  for (let i = 0; i < 40; i++) {
    const a = Math.round(r() * 100000) / 100;
    const b = Math.round(r() * 1000) / 10 + 0.1;
    xs.push([a + b, a - b, a * b, a / b][i % 4]);
  }
  return xs;
}

// ─── String -> Number ───

const NUMERIC_STRINGS = [
  "", " ", "\t\n ", "0", "-0", "+0", "1", "-1", "+1", "01", "007", "1.5", ".5", "5.", "-.5", "+.5", ".", "-", "+",
  "1e3", "1E3", "1e+3", "1e-3", "1e", "1e+", "e3", "1.5e3", ".5e1", "1e309", "-1e309", "1e-400",
  "0x10", "0X1f", "0xg", "-0x10", "0b101", "0o17", "0b2", "0x", "Infinity", "-Infinity", "+Infinity", "infinity",
  "INFINITY", "Inf", "NaN", "nan", " 42 ", "\t42\n", " 42 ", "﻿42", "​42", "4 2", "42abc", "abc42",
  "12px", "3.14abc", "1,000", "1_000", "1 000", "$5", "5%", "true", "false", "null", "undefined", "[]", "{}",
  "9007199254740993", "123456789012345678901234567890", "0.1", "0.30000000000000004", "1.7976931348623157e308",
  "1.7976931348623159e308", "5e-324", "2e-324", "1.0000000000000001", "00.5", "0.0.1", "1..2", "--1", "-+1",
  "١٢", "１２", "1 ", "\r\n12\r\n", "\v12\f", "12e", "12e-", ".e1", "0.", "-0.0", "+.e1",
  "١", "1.e5", "1.5E-3", "0e0", "000", "-000.000", "  -12.5e-1  ",
];

// ─── Value matrix (loose equality, truthiness, String()) ───

function valueMatrix() {
  return [
    null, true, false, 0, -0, 1, -1, 2, 0.5, NaN, Infinity, -Infinity, 1000, 16,
    "", " ", "0", "1", "-1", " 1 ", "1.0", "01", "0x10", "1e3", "true", "false", "null", "NaN", "Infinity", "abc", "a",
    [], [0], [1], ["1"], [1, 2], [null], [[]], ["a"], {}, { a: 1 },
  ];
}

// ─── Tables ───

export function ecmaTables() {
  const tables = {};

  tables["number-to-string"] = numberToStringInputs().map((n) => ({ input: encNum(n), bits: bits(n), output: String(n) }));

  tables["string-to-number"] = NUMERIC_STRINGS.map((s) => ({ input: s, output: encNum(Number(s)) }));
  tables["parse-float"] = NUMERIC_STRINGS.map((s) => ({ input: s, output: encNum(parseFloat(s)) }));
  // lang-core's toNumber (parser/builtins.ts): number as is, string via Number() with NaN -> 0,
  // boolean -> 0/1, anything else -> 0.
  const toNumber = (v) =>
    typeof v === "number" ? v : typeof v === "string" ? (isNaN(Number(v)) ? 0 : Number(v)) : typeof v === "boolean" ? (v ? 1 : 0) : 0;
  tables["to-number"] = [...NUMERIC_STRINGS, ...valueMatrix()].map((v) => ({ input: encAny(v), output: encNum(toNumber(v)) }));

  const m = valueMatrix();
  const eq = [];
  for (const a of m)
    for (const b of m) {
      // Each operand is its own instance: arrays/objects compare by identity, so never equal.
      const A = Array.isArray(a) || (a && typeof a === "object") ? structuredClone(a) : a;
      const B = Array.isArray(b) || (b && typeof b === "object") ? structuredClone(b) : b;
      eq.push({ input: [encAny(a), encAny(b)], output: A == B });
    }
  tables["loose-equality"] = eq;
  tables["truthiness"] = m.map((v) => ({ input: encAny(v), output: !!v }));
  tables["to-string"] = [
    ...m,
    [1, [2, [3, null]]], [null, null], [true, "x", 1.5], [{ a: 1 }], [0.1 + 0.2, 1e21, -0],
  ].map((v) => ({ input: encAny(v), output: String(v) }));

  const halves = [
    0.5, 1.5, 2.5, 3.5, -0.5, -1.5, -2.5, -3.5, 0.49999999999999994, -0.49999999999999994, 0.4, -0.4, 0.6, -0.6,
    0, -0, 1, -1, 2 ** 52 + 0.5, 2 ** 52 - 0.5, -(2 ** 52) - 0.5, 2 ** 53, 4503599627370495.5, -4503599627370495.5,
    1e21, -1e21, 5e-324, -5e-324, NaN, Infinity, -Infinity, 1234.5, -1234.5, 100.49999999999999, 100.5, 1.005 * 100,
    4.35 * 100, 2.675 * 100, 1.45 * 10, -1.45 * 10, 0.5000000000000001, 1e15 + 0.5, -1e15 - 0.5, 123.456 * 1000,
  ];
  tables["math-round"] = halves.map((n) => ({ input: encNum(n), output: encNum(Math.round(n)) }));

  // Number literal tokens: the lexeme and the token value (`+lexeme`), read by the real lexer.
  const lexemes = [
    "0", "1", "-1", "42", "-0", "1.5", "-1.5", "0.1", "1e3", "1E3", "1e+3", "1e-3", "-1e-3", "1e", "1e+", "1E-",
    "1.5e", "12345678901234567890", "1e400", "-1e400", "1e-400", "0.30000000000000004", "007", "00.5", "9007199254740993",
    "5e-324", "1.7976931348623157e308",
  ];
  tables["number-literal"] = lexemes.map((s) => {
    const toks = tokenize(`x = ${s}`);
    const t = toks[2];
    // The lexer stores +lexeme; JSON turns NaN into null, so read the raw value.
    return { input: s, output: encNum(t.v ?? NaN), tokens: toks.length - 3 };
  });
  for (const row of tables["number-literal"]) {
    const raw = tokenize(`x = ${row.input}`)[2].v;
    row.output = encNum(typeof raw === "number" ? raw : NaN);
    if (raw !== +row.input && !(Number.isNaN(raw) && Number.isNaN(+row.input)))
      throw new Error(`lexer value for ${row.input} is not +lexeme`);
  }

  // localeCompare as @Sort uses it: String(a).localeCompare(String(b)), no locale argument.
  const words = [
    "a", "A", "b", "B", "z", "Z", "é", "e", "E", "ê", "ä", "ae", "æ", "ß", "ss", "ø", "o", "å", "",
    " ", "-", "_", "a-b", "ab", "a b", "a_b", "10", "9", "1", "01", "1a", "a1", "apple", "Apple", "APPLE", "apples",
    "banana", "Banana", "résumé", "resume", "Résumé", "naïve", "naive", "zebra", "Zoë", "zoe", "Ångström", "angstrom",
    "日本", "中文", "한국어", "Ελλάδα", "Россия", "emoji😀", "null", "true", "Δ", "δ", "#", "$", "@", "~", "!",
    "café", "cafe", "Cafe", "CAFÉ", "co-op", "coop", "O'Brien", "OBrien", "x", "X", "y",
  ];
  const sign = (c) => (c < 0 ? -1 : c > 0 ? 1 : 0);
  const collators = ["en-US", "en", "und"].map((l) => new Intl.Collator(l));
  const lc = [];
  for (let i = 0; i < words.length; i++)
    for (let j = i + 1; j < words.length; j++) {
      const a = words[i], b = words[j];
      const s = sign(a.localeCompare(b));
      for (const c of collators)
        if (sign(c.compare(a, b)) !== s)
          throw new Error(`localeCompare(${a}, ${b}) differs between the default locale and ${c.resolvedOptions().locale}`);
      if (sign(b.localeCompare(a)) !== -s) throw new Error(`localeCompare not antisymmetric for ${a}, ${b}`);
      lc.push({ input: [a, b], output: s });
    }
  tables["locale-compare"] = lc;
  tables["locale-sort"] = [{ input: words, output: [...words].sort((a, b) => a.localeCompare(b)) }];

  return tables;
}

/** Expressions evaluated by the real lang-core: { input: source, output: value, errors }. */
export const EXPRESSIONS = [
  // + and string joining
  `1 + 2`, `"a" + 1`, `1 + "a"`, `"" + 0.1 + 0.2`, `"" + (0.1 + 0.2)`, `"v" + null`, `null + "v"`, `null + 1`,
  `true + 1`, `"" + true`, `"" + [1, 2]`, `"" + {a: 1}`, `"" + 1e21`, `"" + 1e-7`, `"" + 123e-20`, `"" + -0`,
  `"" + 2 / 3`, `"" + {toString: 1}`, `"" + {valueOf: 2}`, `"x" + [null, [1, [2]]]`, `"5" + 5`, `"5" - 2`, `"5" * "2"`, `"abc" * 2`, `[] + 1`, `{} + 1`,
  // arithmetic, division by zero
  `7 / 2`, `7 % 3`, `-7 % 3`, `7.5 % 2`, `1 / 0`, `1 % 0`, `0 / 0`, `-1 / 0`, `10 / "4"`, `"x" / 1`, `2 * -3`,
  `-"3"`, `-"abc"`, `-true`, `-null`, `--5`, `- -5`, `1 - -1`, `3 - 1 - 1`, `2 + 3 * 4`, `(2 + 3) * 4`, `100 * 1.1`,
  `0.1 * 3`, `1e308 * 10`, `-1e308 * 10`,
  // comparison and equality
  `5 == "5"`, `0 == ""`, `0 == "0"`, `"" == "0"`, `null == 0`, `null == null`, `null == false`, `true == 1`,
  `"1" == true`, `"true" == true`, `1 != "1"`, `[1] == 1`, `"b" > "a"`, `"10" > "9"`, `"abc" > 0`, `null >= 0`,
  `true > false`, `2 >= 2`, `2 <= 1`, `"2" < "10"`,
  // logic and truthiness
  `1 && 2`, `0 && 2`, `"" || "fallback"`, `null || 0`, `"a" && ""`, `!0`, `!""`, `!"0"`, `![]`, `!{}`, `!!null`,
  `!!"false"`, `0 || null`, `[] && "yes"`, `true ? "y" : "n"`, `0 ? "y" : "n"`, `"0" ? "y" : "n"`,
  `null ? 1 : 0 ? 2 : 3`, `1 > 2 ? "a" : 2 > 1 ? "b" : "c"`,
  // member access, pluck, index
  `{a: {b: 2}}.a.b`, `{a: 1}.missing`, `null.a`, `[1, 2, 3].length`, `[{n: 1}, {n: 2}, {m: 3}].n`, `[[1, 2], [3]].length`,
  `[10, 20, 30][1]`, `[10, 20, 30]["1"]`, `[10, 20, 30][5]`, `[10, 20][-1]`, `{a: 1}["a"]`, `{"0": "zero"}[0]`,
  `[10, 20, 30][1.5]`, `[10, 20, 30][true]`, `"abc".length`, `"abc"[1]`, `{a: [1, 2]}.a[1]`, `[{a: {b: 1}}, {a: null}].a.b`,
  `{n: 1}.0`, `[[1, 2], [3, 4]].0`, `[{"0.1": "x"}].0.1`,
  // builtins
  `@Count([1, 2, 3])`, `@Count("abc")`, `@Count(null)`, `@First([])`, `@First([4, 5])`, `@Last([4, 5])`, `@Last("x")`,
  `@Sum([1, "2", true, null, "x"])`, `@Sum("x")`, `@Avg([1, 2])`, `@Avg([])`, `@Min([3, "1", 2])`, `@Max([3, "10", 2])`,
  `@Min([])`, `@Max(["a", "b"])`, `@Round(2.5)`, `@Round(-2.5)`, `@Round(1.005, 2)`, `@Round(2.675, 2)`, `@Round(1234.5678, -2)`,
  `@Round([1.25, [2.35, null]], 1)`, `@Round("3.7")`, `@Round(1.45, 1)`, `@Abs(-3)`, `@Abs([-1, "-2", null])`,
  `@Floor(-1.5)`, `@Ceil(-1.5)`, `@Floor([1.9, -1.1])`, `@Ceil("2.1")`,
  `@Sort([3, 1, 2], "")`, `@Sort([3, 1, 2], "", "desc")`, `@Sort(["b", "a", "C"], "")`, `@Sort(["10", "9", "1e1", "x", ""], "")`,
  `@Sort([{p: 2}, {p: 1}, {p: null}, {}], "p")`, `@Sort([{a: {b: "z"}}, {a: {b: "y"}}], "a.b")`, `@Sort("nope", "")`,
  `@Sort([2, "b", 1, "a", 3], "")`, `@Sort(["é", "e", "f", "E"], "", "desc")`,
  `@Filter([1, 2, 3, 4], "", ">", 2)`, `@Filter([{s: "open"}, {s: "closed"}], "s", "==", "open")`,
  `@Filter([{n: "5"}, {n: 5}, {n: 6}], "n", "==", 5)`, `@Filter([{n: 1}, {n: 2}], "n", "!=", "1")`,
  `@Filter(["Apple", "banana", "pineapple"], "", "contains", "apple")`, `@Filter([1, 2], "", "~", 1)`,
  `@Filter([{a: {b: 1}}, {a: {b: 2}}], "a.b", ">=", 2)`, `@Filter("x", "", "==", "x")`, `@Filter([null, 0, ""], "", "==", null)`,
  `@Filter([1, null, 3], "", "<=", 1)`, `@Filter([{t: "Hello"}], "t", "contains", "")`,
  `@Each([1, 2, 3], "x", x * 2)`, `@Each([{n: "a"}, {n: "b"}], "r", r.n + "!")`, `@Each("x", "v", v)`, `@Each([[1, 2], [3]], "r", @Count(r))`,
  `@Each([1, 2], "x", @Each([10, 20], "y", x * y))`, `@Each([1, 2], "x", @Each([10], "x", x))`,
  `@Count(@Filter([{s: "a"}, {s: "b"}, {s: "a"}], "s", "==", "a"))`, `@Sum(@Each([1, 2, 3], "x", x * x))`,
  `@Unknown(1)`, `@count([1])`,
];

/** Expressions that need state or references: a prelude of statements plus the expression. */
export const EXPRESSIONS_WITH_PRELUDE = [
  { prelude: `$n = 5`, expr: `$n * 2` },
  { prelude: `$name = "Ada"`, expr: `"Hello, " + $name + "!"` },
  { prelude: `$unset = null`, expr: `$unset == null` },
  { prelude: ``, expr: `$undeclared` },
  { prelude: `$total = 1 + 2`, expr: `$total` },
  { prelude: `$price = 100\n$tax = $price * 0.18`, expr: `$tax` },
  { prelude: `$late = $early + 1\n$early = 1`, expr: `$late` },
  { prelude: `$list = [1, 2, 3]\n$sum = @Sum($list)`, expr: `$sum` },
  { prelude: `rows = [{n: 3}, {n: 1}]`, expr: `@Sort(rows, "n").n` },
  { prelude: `a = 1\nb = a + 1`, expr: `b * 10` },
  { prelude: `q = Query("getStats", {}, {total: 42, rows: [{v: 1}]})`, expr: `q.total + @Count(q.rows)` },
  { prelude: `m = Mutation("save", {})`, expr: `m.status + ":" + m.data` },
  { prelude: `q = Query("getStats", {})`, expr: `q` },
  { prelude: `c = d\nd = c`, expr: `c` },
  { prelude: `$flag = true`, expr: `$flag ? "on" : "off"` },
  { prelude: `$obj = {a: {b: [1, 2]}}`, expr: `$obj.a.b[1]` },
  { prelude: `x = 1\nx = 2`, expr: `x` },
];
