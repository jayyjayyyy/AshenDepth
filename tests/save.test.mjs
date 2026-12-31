// Damaged or truncated saves must not crash load, the title screen, or stat math.
import assert from "node:assert/strict";

const mk = (init = {}) => {
  const m = new Map(Object.entries(init));
  return {
    get length() { return m.size; },
    key: (i) => [...m.keys()][i] ?? null,
    getItem: (k) => (m.has(k) ? m.get(k) : null),
    setItem: (k, v) => m.set(k, String(v)),
    removeItem: (k) => m.delete(k),
  };
};

globalThis.localStorage = mk();
const { loadSave, saveGame, saveFloor, loadFloorSave, saveLostEmbers, clearSave } = await import("../src/game/save.js");
const { normalizeCharacter, computeStats, newCharacter } = await import("../src/game/progression.js");

assert.equal(loadSave(), null, "empty storage");

localStorage.setItem("ashen-depths-save-v1", "{not json");
assert.equal(loadSave(), null, "truncated JSON is ignored");

localStorage.setItem("ashen-depths-save-v1", JSON.stringify({ version: 1, char: { classId: "wizard", level: 4 } }));
assert.equal(loadSave(), null, "unknown classId is refused");

localStorage.setItem("ashen-depths-save-v1", JSON.stringify({ version: 1, char: { level: 4, floor: 5 } }));
assert.equal(loadSave(), null, "missing classId is refused");

const partial = { classId: "knight", level: 3, floor: 5 };
localStorage.setItem("ashen-depths-save-v1", JSON.stringify({ version: 1, char: partial }));
const loaded = loadSave();
assert.ok(loaded?.char, "partial save still loads");
assert.equal(loaded.char.classId, "knight");
assert.deepEqual(loaded.char.ranks, {});
assert.equal(loaded.char.equipment.weapon, null);
assert.equal(loaded.char.equipment.armor, null);
assert.equal(loaded.char.equipment.accessory, null);
assert.equal(loaded.char.slots.length, 3);
assert.ok(Number.isFinite(loaded.char.hp));

const stats = computeStats({ classId: "mage" });
assert.ok(stats.hp > 0, "computeStats fills missing ranks and equipment");

assert.equal(normalizeCharacter(null), null);
assert.equal(normalizeCharacter({ classId: "nope" }), null);

const hero = newCharacter("samurai");
assert.equal(saveGame(hero), true);
assert.equal(loadSave().char.classId, "samurai");

// Closing the app mid-run: the floor save is separate from the bonfire save, and resting or a new game clears it.
saveLostEmbers({ floor: 7, amount: 12 });
saveFloor({ ...hero, floor: 7 });
assert.equal(loadFloorSave().char.floor, 7);
assert.deepEqual(loadFloorSave().lost, { floor: 7, amount: 12 }, "embers waiting on the floor come back too");
assert.equal(loadSave().char.floor, 1, "the bonfire save is untouched");
saveGame({ ...hero, floor: 10 });
assert.equal(loadFloorSave(), null, "resting replaces it");
saveFloor(hero); clearSave();
assert.equal(loadFloorSave(), null, "a new game removes it");

console.log("save tests passed");
