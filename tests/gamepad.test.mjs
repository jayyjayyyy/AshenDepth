import assert from "node:assert/strict";
import { stick, nextBox } from "../src/ui/gamepad.js";
assert.deepEqual(stick(0.1, 0.1), { x: 0, z: 0 }, "a worn stick at rest doesn't drift");
assert.ok(Math.abs(stick(1, 0).x - 1) < 1e-9);
const d = stick(1, 1); assert.ok(Math.hypot(d.x, d.z) <= 1 + 1e-9, "diagonals aren't faster");
assert.ok(stick(0.4, 0).x > 0 && stick(0.4, 0).x < 0.5, "a light push walks slowly");
// A title screen: a wide button, two small ones side by side below it, a small ✕ at the top right.
const b = [{ x: 100, y: 100, w: 200, h: 40 }, { x: 100, y: 160, w: 95, h: 40 }, { x: 205, y: 160, w: 95, h: 40 }, { x: 360, y: 20, w: 30, h: 30 }];
assert.ok([1, 2].includes(nextBox(b[0], b, 0, 1)));
assert.equal(nextBox(b[1], b, 1, 0), 2);
assert.equal(nextBox(b[2], b, -1, 0), 1);
assert.equal(nextBox(b[1], b, 0, -1), 0);
assert.equal(nextBox(b[0], b, -1, 0), -1, "nothing that way: stay put");
assert.equal(nextBox(b[0], b, 0, -1), 3, "the ✕ can be reached");
console.log("gamepad: stick and menu movement ok");
