// Enemies of every size reach the player without catching on corners, and rubble settles on the floor.
import assert from "node:assert/strict";
import { generateFloor, reachable } from "../src/world/dungeon.js";
import { makeRng } from "../src/game/rng.js";
import { Fx } from "../src/game/fx.js";

// The game starts its sound as it loads, which needs these to exist.
globalThis.window = globalThis.document = { addEventListener() {} };
const { Level } = await import("../src/game/world.js");
const { Game } = await import("../src/game/game.js");

// Repeated exploration stays cheap, but opening a hidden area refreshes the map immediately.
const revealMap = { w: 5, h: 5, roomOf: new Int16Array(25).fill(-1).fill(-2, 12, 13), rooms: [], secret: { open: false, tiles: [12] } };
const revealLevel = Object.assign(Object.create(Level.prototype), { map: revealMap, seen: new Uint8Array(25), crackOpen: true });
revealLevel.reveal({ x: 5, z: 5 }, 1);
assert.equal(revealLevel.seen[12], 0);
const count = revealLevel.seenCount;
revealLevel.reveal({ x: 5.5, z: 5 }, 1);
assert.equal(revealLevel.seenCount, count);
revealMap.secret.open = true;
revealLevel.reveal({ x: 5, z: 5 }, 1);
assert.equal(revealLevel.seen[12], 1);

const dist = (a, b) => Math.hypot(a.x - b.x, a.z - b.z);
function level(seed) {
  const map = generateFloor(3, seed), l = Object.create(Level.prototype);
  return Object.assign(l, { map, blocked: new Set((map.crack?.plug || []).map((t) => t.y * map.w + t.x)), flow: new Int16Array(map.w * map.h), flowFrom: -1 });
}

const rng = makeRng(99);
for (const [r, allowed] of [[0.55, 0], [0.85, 0], [1, 0.02], [1.8, 0.03]]) {
  let trips = 0, stuck = 0;
  for (let s = 1; s <= 20; s++) {
    const l = level(s * 7919 + 3), m = l.map, open = [];
    reachable(m, m.start.cx, m.start.cy, l.blocked).forEach((v, i) => v && open.push(i));
    const spot = () => { const i = open[Math.floor(rng() * open.length)]; return l.tileCenter(i % m.w, (i / m.w) | 0); };
    for (let k = 0; k < 15; k++) {
      const pos = spot(), e = { pos: spot(), r }, d = dist(pos, e.pos);
      if (d < 5 || d > 25 || !l.fits(e.pos.x, e.pos.z, r)) continue;
      l.updateFlow(pos); trips++;
      let t = 0;
      for (; t < 90 && !(dist(e.pos, pos) < r + 1.5 && l.lineOfSight(e.pos, pos)); t += 1 / 30) Game.prototype.chase.call({ player: { pos }, level: l }, e, 1 / 30, 3.5, dist(e.pos, pos));
      if (t >= 90) stuck++;
    }
  }
  assert.ok(trips > 30 && stuck <= trips * allowed, `radius ${r}: stuck on ${stuck} of ${trips} chases`);
}

const fx = Object.assign(Object.create(Fx.prototype), { scene: { add() {} }, items: [] });
const bits = fx.rubble([{ x: 0, z: 0 }], 0xffffff, 30, (x) => x > 1);
for (let i = 0; i < 100; i++) fx.items[0].update(fx.items[0], 1, 1 / 30);
assert.ok(bits.every((b) => b.x <= 1 && b.y > 0 && b.y < 0.3 && Math.abs(b.vx) + Math.abs(b.vz) < 0.1), "every chunk is at rest on the floor, on this side of the wall");
console.log("navigation tests passed");
