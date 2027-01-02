import assert from "node:assert/strict";

globalThis.window = { addEventListener() {} };
let observer, reads = 0;
globalThis.ResizeObserver = class {
  constructor(callback) { this.callback = callback; observer = this; }
  observe() {}
};
const { dialSize } = await import("../src/ui/dials.js");
const canvas = { get clientWidth() { reads++; return 42; } };
assert.equal(dialSize(canvas), 42);
for (let i = 0; i < 100; i++) assert.equal(dialSize(canvas), 42);
assert.equal(reads, 1, "repeated frames do not measure layout");
observer.callback([{ target: canvas, contentRect: { width: 56 } }]);
assert.equal(dialSize(canvas), 56);

const { Hud } = await import("../src/ui/hud.js");
const hud = Object.create(Hud.prototype), a = {}, b = {};
let writes = 0;
for (const el of [a, b, a, b]) hud.put(el, "ready", true, () => writes++);
assert.equal(writes, 2, "independent buttons retain independent state");

const { GamepadInput } = await import("../src/ui/gamepad.js");
let queries = 0;
const pad = Object.assign(Object.create(GamepadInput.prototype), { layoutVersion: 0, menus: { revision: 1, root: {
  querySelector: () => null,
  querySelectorAll: () => { queries++; return [{ getBoundingClientRect: () => ({ width: 20, height: 20 }) }]; },
} } });
assert.equal(pad.items(), pad.items());
assert.equal(queries, 1);
pad.menus.revision++;
assert.equal(pad.items().length, 1);
assert.equal(queries, 2, "menu redraw invalidates the controller cache");
pad.layoutVersion++;
pad.items();
assert.equal(queries, 3, "viewport changes invalidate the controller cache");
console.log("UI performance tests passed");
