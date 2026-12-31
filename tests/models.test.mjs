// Startup must not pull every GLB; floor loads stay scoped to the hero and that floor.
import assert from "node:assert/strict";
import { existsSync, readFileSync, readdirSync } from "node:fs";
import { keysForFloor, keysForHero } from "../src/game/models.js";
import { ABILITIES } from "../src/data/abilities.js";
import { CLASSES } from "../src/data/classes.js";

const manifest = JSON.parse(readFileSync(new URL("../public/models/manifest.json", import.meta.url), "utf8"));
const all = Object.keys(manifest.models || {});
assert.ok(all.length >= 40, "manifest lists the full model set");

assert.deepEqual(keysForHero("samurai"), ["player_samurai"]);

const floor1 = keysForFloor(1, "samurai");
assert.ok(floor1.includes("player_samurai"));
assert.ok(floor1.includes("skeleton"));
assert.ok(floor1.includes("trader"));
assert.ok(floor1.includes("boss_warden"));
assert.ok(!floor1.includes("spider"), "spiders start on floor 3");
assert.ok(!floor1.includes("player_mage"), "other heroes stay unloaded");
assert.ok(!floor1.includes("boss_emberking"), "later bosses stay unloaded");
assert.ok(floor1.length < all.length, `floor 1 loads ${floor1.length} of ${all.length} models`);

assert.ok(!floor1.some((k) => k.startsWith("miniboss_") || k.startsWith("summon_") || k === "bonehound"), "minibosses and unused summons wait until they appear");
assert.ok(keysForFloor(1, "samurai", { weapon: { summon: "bonehound" }, armor: null }).includes("bonehound"), "summons on your gear are ready");

const floor4 = keysForFloor(4, "ranger");
assert.ok(floor4.includes("player_ranger"));
assert.ok(floor4.includes("wolf"));
assert.ok(floor4.includes("spider"));
assert.ok(floor4.includes("stalker"));

const main = readFileSync(new URL("../src/main.js", import.meta.url), "utf8");
const models = readFileSync(new URL("../src/game/models.js", import.meta.url), "utf8");
assert.match(models, /Startup only needs the manifest/);
assert.doesNotMatch(models, /for \(const \[key, file\] of Object\.entries\(manifest\.models/);
assert.match(main, /keysForHero/);

// Every ability, weapon type and potion has its picture; every piece of scenery the code asks for exists.
const has = (f) => existsSync(new URL(`../public/${f}`, import.meta.url));
for (const n of [...Object.keys(ABILITIES), ...Object.keys(CLASSES).map((c) => `gear_${c}`), "gear_armor", "gear_accessory", "potion_hp", "potion_mp"]) assert.ok(has(`icons/${n}.webp`), `icon for ${n}`);
const src = readdirSync(new URL("../src/game/", import.meta.url)).map((f) => readFileSync(new URL(`../src/game/${f}`, import.meta.url), "utf8")).join("\n");
const props = [...src.matchAll(/dress\([\w.]+, "(\w+)"/g)].map((m) => m[1]);
assert.ok(props.length >= 14, "found the scenery the code uses");
for (const n of props) assert.ok(has(`models/props/${n}.glb`), `scenery ${n}`);
// Nobody borrows somebody else's weapon.
const owner = {};
for (const [who, list] of Object.entries(manifest.held)) for (const { weapon } of list) { assert.ok(!owner[weapon] || owner[weapon] === who, `${who} and ${owner[weapon]} share ${weapon}`); owner[weapon] = who; }

console.log("models tests passed");
