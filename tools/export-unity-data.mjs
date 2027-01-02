// Turns the game's data tables into C# for the Unity version, so both share one source:
//   node tools/export-unity-data.mjs   → unity/Assets/Scripts/Core/Data.g.cs
// The fields of each C# class are worked out from the tables themselves. A missing number is 0.
import { writeFileSync } from "node:fs";
globalThis.window = { addEventListener() {} }; globalThis.document = { addEventListener() {} };
const warn = console.warn; console.warn = () => {}; // models.js grumbles about having no canvas
const [A, C, I, F, D, R, S, RM, AS, EL, AC, TR, G, SFX, CX, LO, MD, DU] = await Promise.all(["data/abilities", "data/classes", "data/items", "data/enemies", "data/difficulty", "data/relics", "data/shrines", "game/runmods", "data/ascension", "data/elites", "data/achievements", "data/trader", "game/game", "game/sfx", "data/codex", "data/lore", "data/merchant-demon", "world/dungeon"].map((f) => import(`../src/${f}.js`)));
console.warn = warn;

const MAPS = new Set(["mods", "stats", "base", "foes"]); // stat name → number
const RESERVED = new Set(["default", "float", "base", "event", "lock", "volatile"]);
const id = (k) => (RESERVED.has(k) ? `@${k}` : k);
const classes = new Map(), out = [];

// What C# type holds every value seen for a field.
function typeOf(name, vals) {
  const v = vals.find((x) => x !== undefined && x !== null), key = name.split("/").pop();
  const raw = name; name = name.replace("/", "");
  if (MAPS.has(key) && typeof v === "object") return "Dictionary<string, double>";
  if (typeof v === "number") return "double";
  if (typeof v === "boolean") return "bool";
  if (typeof v === "string") return "string";
  if (Array.isArray(v)) return `${typeOf(raw, vals.filter(Boolean).flat())}[]`;
  name = name.replace(key, key[0].toUpperCase() + key.slice(1)).replace(/s$/, "");
  define(name, vals.filter(Boolean)); return name;
}
function define(name, rows) {
  const fields = classes.get(name) || new Map(); classes.set(name, fields);
  const seen = new Map();
  for (const r of rows) for (const [k, v] of Object.entries(r)) if (v !== undefined && typeof v !== "function") (seen.get(k) || seen.set(k, []).get(k)).push(v);
  for (const [k, v] of seen) if (!fields.has(k)) fields.set(k, typeOf(`${name}/${k}`, v));
}
const num = (v) => (v === Infinity ? "double.PositiveInfinity" : `${v}`);
function lit(v, type) {
  if (type === "double") return num(+v);
  if (type === "bool") return `${v}`;
  if (type === "string") return JSON.stringify(v);
  if (type.startsWith("Dictionary")) return `new() { ${Object.entries(v).map(([k, x]) => `["${k}"] = ${type.includes("double") ? num(+x) : lit(x, "string")}`).join(", ")} }`;
  if (type.endsWith("[]")) { const t = type.slice(0, -2); return `new ${t}[] { ${v.map((x) => lit(x, t)).join(", ")} }`; }
  const fields = classes.get(type);
  return `new ${type} { ${Object.entries(v).filter(([k, x]) => fields.has(k) && x !== undefined && x !== null).map(([k, x]) => `${id(k)} = ${lit(x, fields.get(k))}`).join(", ")} }`;
}
const withId = (t) => Object.fromEntries(Object.entries(t).map(([k, v]) => [k, { id: k, ...v }]));
function table(type, tables) {
  const ready = Object.entries(tables).map(([n, t]) => [n, Array.isArray(t) ? t : withId(t)]);
  define(type, ready.flatMap(([, t]) => Object.values(t)));
  for (const [n, t] of ready) out.push(Array.isArray(t)
    ? `  public static readonly ${type}[] ${n} = { ${t.map((v) => `\n    ${lit(v, type)}`).join(",")}\n  };`
    : `  public static readonly Dictionary<string, ${type}> ${n} = new() {${Object.entries(t).map(([k, v]) => `\n    ["${k}"] = ${lit(v, type)}`).join(",")}\n  };`);
}
const strings = (n, t) => out.push(Array.isArray(t) ? `  public static readonly string[] ${n} = ${lit(t, "string[]")};` : `  public static readonly Dictionary<string, string> ${n} = ${lit(t, "Dictionary<string, string>")};`);

table("Ability", { Abilities: A.ABILITIES });
table("ClassDef", { Classes: Object.fromEntries(C.CLASS_ORDER.map((k) => [k, { ...C.CLASSES[k], passive: C.PASSIVES[k], weapons: I.CLASS_GEAR[k].weapon, armors: I.CLASS_GEAR[k].armor, strengths: I.CLASS_STRENGTHS[k], main: I.MAIN_STAT[k], tree: C.skillTree(k) }])) });
const { windup, rest, leap, ward, orbDamage, ...demon } = MD.MERCHANT_DEMON;
Object.assign(demon, { claws: windup.claws, novaWind: windup.nova, orbs: orbDamage, clawsRest: rest.claws, novaRest: rest.nova, leapFar: leap.far, leapPatience: leap.patience, leapR: leap.radius, leapDmg: leap.damage, wardFar: ward.far, wardShare: ward.share, secret: true });
table("Foe", { Mobs: F.MOBS, Minis: F.MINIBOSSES, Bosses: { ...F.BOSSES, merchant_demon: demon } });
table("Note", { Codex: CX.LORE, Notes: LO.LORE });
strings("SecretSymbols", DU.SECRET_SYMBOLS); strings("SecretColors", DU.DIAL_COLORS);
TR.LINES.forEach((l, i) => strings(`TraderLine${i}`, l.say));
table("AllyDef", { Allies: G.ALLIES });
table("Difficulty", { Difficulties: D.DIFFICULTIES });
table("Perk", { Relics: R.RELICS, Shrines: S.SHRINES, Offerings: S.OFFERINGS, Curses: RM.CURSES, Themes: RM.THEMES, Kindlings: RM.KINDLINGS, Rules: RM.RUN_RULES, Boons: RM.SOUL_BOONS, SoulWeapons: RM.SOUL_WEAPONS, Cards: C.JESTER_CARDS, Summons: I.SUMMONS, Affixes: EL.ELITE_AFFIXES, Ascensions: AS.ASCENSION_RULES });
table("Rarity", { Rarities: I.RARITY });
table("GearSet", { Sets: Object.fromEntries(Object.entries(I.SETS).map(([k, s]) => [k, { ...s, two: s.bonus[2], three: s.bonus[3], weapon: s.pieces.weapon, armor: s.pieces.armor, accessory: s.pieces.accessory, bonus: undefined, pieces: undefined }])) });
table("Feat", { Achievements: AC.ACHIEVEMENTS });
strings("GearTypes", I.GEAR_TYPES); strings("StatLabel", C.STAT_LABEL);
strings("BossOrder", F.BOSS_ORDER); strings("CardOrder", C.CARD_ORDER); strings("ClassOrder", C.CLASS_ORDER); strings("PokeLines", TR.POKE_LINES);

// The sound each ability and monster makes: its recorded clip if it has one, otherwise the synthesized one.
const has = new Set(SFX.SOUND_NAMES), sounds = {};
for (const c of C.CLASS_ORDER) for (const a of [C.CLASSES[c].basic, ...C.CLASSES[c].abilities, C.CLASSES[c].legendary, ...C.skillTree(c).flatMap((n) => [n.unlock, n.unlock2])].filter(Boolean)) {
  const type = A.ABILITIES[a].effects[0].type; sounds[a] = SFX.clipFor(c, a, type)?.type ?? SFX.ABILITY_SFX[a] ?? SFX.DEFAULT_SFX[type]; sounds[`${a}_hit`] = SFX.IMPACT_SFX[a] ?? "hit";
}
for (const m of Object.keys(F.MOBS)) for (const [what, other] of [["attack", SFX.clipFor(m)?.type ?? "swing"], ["aggro", "growl"], ["die", "enemy_die"]]) if (!has.has(`${m}_${what}`)) sounds[`${m}_${what}`] = other;
strings("SoundFor", sounds);

const decl = [...classes].map(([n, f]) => `public class ${n} { ${[...f].map(([k, t]) => `public ${t} ${id(k)};`).join(" ")} }`).join("\n");
writeFileSync(new URL("../unity/Assets/Scripts/Core/Data.g.cs", import.meta.url), `// Made by tools/export-unity-data.mjs from src/data. Don't edit: change the tables there and run it again.\nusing System.Collections.Generic;\n\n${decl}\n\npublic static class Data {\n${out.join("\n")}\n}\n`);
console.log(`${classes.size} classes, ${out.length} tables`);
