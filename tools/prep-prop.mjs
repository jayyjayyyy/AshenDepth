// Get a Meshy weapon or piece of scenery ready for the game: slims the mesh, shrinks the textures,
// scales it to its size in the game and puts its origin where the game expects it.
//
//   node tools/prep-prop.mjs IN.glb OUT.glb --size 1.3 --tris 3000 [--axis x|y|z] [--grip 0.2] [--px 1024] [--turn 90] [--seam 0.6]
//
// --size  how long it is, in metres, along --axis (default y)
// --grip  weapons: how far up the hand holds it (0 = bottom, 1 = tip). That point becomes the origin.
//         Without it the origin is the middle of the base.
// --turn  degrees to turn it around the upright axis
// --lay   tip it onto its back (for discs Meshy stood on edge)
// --seam  chests: how far up the lid starts. The mesh is cut there into a "body" and a "lid" that
//         hinges on its back edge.
import { NodeIO } from "@gltf-transform/core";
import { ALL_EXTENSIONS } from "@gltf-transform/extensions";
import { textureCompress, simplify, weld, prune, dedup, join, flatten, clearNodeTransform, transformMesh } from "@gltf-transform/functions";
import { MeshoptSimplifier } from "meshoptimizer";
import sharp from "sharp";
import { statSync } from "node:fs";

const args = process.argv.slice(2), [input, output] = args;
const opt = (k, d) => { const i = args.indexOf(`--${k}`); return i < 0 ? d : args[i + 1]; };
if (!output || output.startsWith("--")) { console.error("Usage: node tools/prep-prop.mjs IN.glb OUT.glb --size METRES --tris N [--axis x|y|z] [--grip 0..1] [--px 1024] [--turn DEG] [--seam 0..1]"); process.exit(2); }
const size = +opt("size", 1), want = +opt("tris", 3000), axis = "xyz".indexOf(opt("axis", "y")), grip = opt("grip"), px = +opt("px", 1024), turn = (+opt("turn", 0) * Math.PI) / 180, seam = opt("seam");

await MeshoptSimplifier.ready;
const io = new NodeIO().registerExtensions(ALL_EXTENSIONS), doc = await io.read(input), root = doc.getRoot();
const count = () => root.listMeshes().flatMap((m) => m.listPrimitives()).reduce((n, p) => n + p.getIndices().getCount() / 3, 0);
await doc.transform(flatten(), join(), weld());
for (const n of root.listNodes()) clearNodeTransform(n);
const before = count();
for (const error of [0.01, 0.03, 0.1, 0.3]) if (count() > want * 1.1) await doc.transform(simplify({ simplifier: MeshoptSimplifier, ratio: want / count(), error }));

const mesh = root.listMeshes()[0], prims = mesh.listPrimitives();
const bounds = () => { const lo = [1e9, 1e9, 1e9], hi = [-1e9, -1e9, -1e9]; for (const p of prims) { const a = p.getAttribute("POSITION"), l = a.getMin([]), h = a.getMax([]); for (let k = 0; k < 3; k++) { lo[k] = Math.min(lo[k], l[k]); hi[k] = Math.max(hi[k], h[k]); } } return [lo, hi]; };
const c = Math.cos(turn), s = Math.sin(turn);
transformMesh(mesh, [c, 0, -s, 0, 0, 1, 0, 0, s, 0, c, 0, 0, 0, 0, 1]);
if (args.includes("--lay")) transformMesh(mesh, [1, 0, 0, 0, 0, 0, -1, 0, 0, 1, 0, 0, 0, 0, 0, 1]);
let [lo, hi] = bounds();
const k = size / (hi[axis] - lo[axis]);
// Weapons: center on the handle itself, not on a lopsided guard or blade.
let cx = (lo[0] + hi[0]) / 2, cz = (lo[2] + hi[2]) / 2, y0 = lo[1];
if (grip !== undefined) {
  y0 = lo[1] + (hi[1] - lo[1]) * +grip;
  const near = [[], []], v = [];
  for (const p of prims) { const a = p.getAttribute("POSITION"); for (let i = 0; i < a.getCount(); i++) { a.getElement(i, v); if (Math.abs(v[1] - y0) < (hi[1] - lo[1]) * 0.06) { near[0].push(v[0]); near[1].push(v[2]); } } }
  [cx, cz] = near.map((l) => (Math.min(...l) + Math.max(...l)) / 2);
}
transformMesh(mesh, [k, 0, 0, 0, 0, k, 0, 0, 0, 0, k, 0, -cx * k, -y0 * k, -cz * k, 1]);
[lo, hi] = bounds();

if (seam !== undefined) {
  const y = lo[1] + (hi[1] - lo[1]) * +seam, scene = root.listScenes()[0], buffer = root.listBuffers()[0];
  const src = prims[0], sems = src.listSemantics(), attrs = sems.map((n) => src.getAttribute(n)), idx = src.getIndices().getArray(), yAt = sems.indexOf("POSITION");
  const read = (i) => attrs.map((a) => a.getElement(i, []));
  const mix = (a, b) => { const t = (y - a[yAt][1]) / (b[yAt][1] - a[yAt][1]); return a.map((v, j) => v.map((x, n) => x + (b[j][n] - x) * t)); };
  const dark = doc.createMaterial("inside").setBaseColorFactor([0.02, 0.012, 0.008, 1]).setRoughnessFactor(1).setMetallicFactor(0).setDoubleSided(true);
  const hinge = [0, y, lo[2] * 0.96];
  for (const [name, side] of [["body", -1], ["lid", 1]]) {
    const verts = [], keep = (v) => (v[yAt][1] - y) * side >= 0;
    for (let i = 0; i < idx.length; i += 3) {
      const tri = [0, 1, 2].map((n) => read(idx[i + n])), poly = [];
      tri.forEach((a, n) => { const b = tri[(n + 1) % 3]; if (keep(a)) poly.push(a); if (keep(a) !== keep(b)) poly.push(mix(a, b)); });
      for (let n = 2; n < poly.length; n++) verts.push(poly[0], poly[n - 1], poly[n]);
    }
    const off = side > 0 ? hinge : [0, 0, 0], part = doc.createPrimitive().setMaterial(src.getMaterial());
    sems.forEach((n, j) => part.setAttribute(n, doc.createAccessor().setType(attrs[j].getType()).setBuffer(buffer).setArray(new Float32Array(verts.flatMap((v) => (j === yAt ? v[j].map((x, m) => x - off[m]) : v[j]))))));
    // A dark sheet across the cut, so you never see through it.
    const ys = y - 0.02 * -side * size * 0.3 - off[1], x0 = lo[0] * 0.9, x1 = hi[0] * 0.9, z0 = lo[2] * 0.9 - off[2], z1 = hi[2] * 0.86 - off[2];
    const sheet = doc.createPrimitive().setMaterial(dark).setAttribute("POSITION", doc.createAccessor().setType("VEC3").setBuffer(buffer).setArray(new Float32Array([x0, ys, z0, x0, ys, z1, x1, ys, z1, x0, ys, z0, x1, ys, z1, x1, ys, z0])))
      .setAttribute("NORMAL", doc.createAccessor().setType("VEC3").setBuffer(buffer).setArray(new Float32Array(Array(6).fill([0, -side, 0]).flat())));
    scene.addChild(doc.createNode(name).setTranslation(off).setMesh(doc.createMesh(name).addPrimitive(part).addPrimitive(sheet)));
  }
  for (const n of root.listNodes()) if (n.getMesh() === mesh) n.dispose();
  mesh.dispose();
}
await doc.transform(weld(), dedup(), prune(), textureCompress({ encoder: sharp, targetFormat: "webp", resize: [px, px], quality: 82 }));
await io.write(output, doc);
console.log(`${output}: ${Math.round(before)} -> ${Math.round(count())} triangles, ${[0, 1, 2].map((n) => (hi[n] - lo[n]).toFixed(2)).join(" x ")} m, ${(statSync(output).size / 1024).toFixed(0)} KB`);
