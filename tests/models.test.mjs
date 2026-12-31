// Startup must not pull every GLB; floor loads stay scoped to the hero and that floor.
import assert from "node:assert/strict";
import { readFileSync } from "node:fs";
import { keysForFloor, keysForHero } from "../src/game/models.js";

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

console.log("models tests passed");
