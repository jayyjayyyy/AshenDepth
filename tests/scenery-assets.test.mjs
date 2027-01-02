import assert from "node:assert/strict";
import fs from "node:fs";
import * as THREE from "three";
import { capstoneGeometry, createPropBatches, rubbleGeometry, RUBBLE_KINDS } from "../src/game/props.js";
import { disposeObject, SHARED } from "../src/game/dispose.js";
import { Level } from "../src/game/world.js";

for (const [name, height] of Object.entries({ cave_fungi: 0.48, mineral_outcrop: 1.15, carved_pillar: 3.25, bone_scatter: 0.32 })) {
  const glb = fs.readFileSync(new URL(`../public/models/props/${name}.glb`, import.meta.url));
  assert.equal(glb.readUInt32LE(0), 0x46546c67, name);
  assert.equal(glb.readUInt32LE(4), 2, name);
  assert.equal(glb.readUInt32LE(8), glb.length, name);
  assert.ok(glb.length < 300000, name);
  const json = JSON.parse(glb.subarray(20, 20 + glb.readUInt32LE(12)).toString());
  const primitive = json.meshes[0].primitives[0], pos = json.accessors[primitive.attributes.POSITION];
  const matrix = json.nodes[0].matrix;
  assert.ok(Math.abs((pos.max[1] - pos.min[1]) * matrix[5] - height) < 1e-5, name);
  assert.ok(Math.abs(pos.min[1] * matrix[5] + matrix[13]) < 1e-5, name);
  assert.ok(json.images?.length && json.images[0].bufferView != null, name);
  if (name === "carved_pillar") assert.ok(Math.max(pos.max[0]-pos.min[0], pos.max[2]-pos.min[2]) * matrix[0] <= 0.821);
}

const source = new THREE.Group();
const model = new THREE.Mesh(new THREE.BoxGeometry(), new THREE.MeshStandardMaterial());
model.position.set(1, 2, 3); source.add(model);
const batches = createPropBatches(source, [{ x: 2, z: 4, s: 2 }, { x: 25, z: 4, s: 1 }], true, true);
assert.equal(batches.length, 2, "distant regions are culled separately");
assert.deepEqual(batches.map(b => b.propSpotIndices), [[0], [1]]);
const matrix = new THREE.Matrix4(); batches[0].getMatrixAt(0, matrix);
const at = new THREE.Vector3().setFromMatrixPosition(matrix);
assert.deepEqual(at.toArray(), [4, 4, 10], "nested model transforms are preserved");
assert.notEqual(batches[0].material, model.material, "glow does not alter the shared material");

// The slab covers the whole pillar head, faces outwards and has a texture laid across it.
const slab = capstoneGeometry();
slab.computeBoundingBox();
const box = slab.boundingBox;
assert.ok(box.max.x - box.min.x > 0.82 && box.max.z - box.min.z > 0.82 && box.min.y === 0);
const sp = slab.getAttribute("position"), sn = slab.getAttribute("normal");
for (let i = 0; i < sp.count; i++) assert.ok(sp.getX(i) * sn.getX(i) + sp.getZ(i) * sn.getZ(i) > 0 || sn.getY(i) > 0.99, "slab faces outwards");
assert.ok([...slab.getAttribute("uv").array].every(v => v >= 0 && v <= 1));

// Rubble heaps stand on the floor, have real height, stay cheap and are each built once.
const shapes = new Set();
for (let kind = 0; kind < RUBBLE_KINDS; kind++) {
  const g = rubbleGeometry(kind);
  assert.equal(g, rubbleGeometry(kind));
  assert.ok(SHARED.has(g));
  for (const a of Object.values(g.attributes)) assert.ok([...a.array].every(Number.isFinite));
  g.computeBoundingBox();
  const { min, max } = g.boundingBox;
  assert.ok(min.y > -0.05 && min.y < 0.01 && max.y > 0.35 && max.y < 0.9, "height " + max.y);
  assert.ok(max.x < 1.4 && min.x > -1.4 && max.z < 1.4 && min.z > -1.4);
  assert.ok(g.getAttribute("position").count / 3 <= 200);
  shapes.add([...g.getAttribute("position").array].join());
}
assert.equal(shapes.size, RUBBLE_KINDS, "every kind looks different");

// A pillar removed for a passage stays hidden even if its model loads later.
const plain = new THREE.InstancedMesh(new THREE.BoxGeometry(), new THREE.MeshBasicMaterial(), 1);
const caps = new THREE.InstancedMesh(plain.geometry, plain.material, 2);
const state = { spots: [[0, 0]], pillars: plain, plinth: caps, cleared: new Set(), modelSlots: [[{ batch: batches[0], index: 0 }]] };
Level.prototype.clearPillar.call({ pillars: state }, 0, 0);
assert.ok(state.cleared.has(0));
batches[0].getMatrixAt(0, matrix);
assert.equal(matrix.elements[0], 0);

// Leaving a floor frees each batch's own buffers, even though its shape is shared.
let freed = 0;
batches[1].addEventListener("dispose", () => freed++);
disposeObject(new THREE.Group().add(batches[1]));
assert.equal(freed, 1);
console.log("Scenery assets passed");
