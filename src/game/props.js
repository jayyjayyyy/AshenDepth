// Scenery made in Meshy (public/models/props, prepared with tools/prep-prop.mjs). Each piece is
// built from plain shapes first; the real model takes their place once its file is in.
import * as THREE from "three";
import { GLTFLoader } from "three/examples/jsm/loaders/GLTFLoader.js";
import { MeshoptDecoder } from "three/examples/jsm/libs/meshopt_decoder.module.js";
import { mergeGeometries } from "three/addons/utils/BufferGeometryUtils.js";
import { share } from "./dispose.js";
import { applyMetalEnv } from "./models.js";

const BRIGHT = /scroll|gold|loot/; // light enough already
const jobs = {}, ready = {};
let loader;

export function loadProp(name) {
  loader ||= new GLTFLoader().setMeshoptDecoder(MeshoptDecoder);
  return jobs[name] ||= loader.loadAsync(`models/props/${name}.glb`).then(({ scene }) => {
    scene.traverse((o) => {
      if (!o.isMesh) return;
      o.castShadow = o.receiveShadow = true;
      // Iron this dark vanishes in a dungeon: let the light catch it.
      o.material.metalness = Math.min(o.material.metalness, 0.45);
      if (!BRIGHT.test(name)) o.material.color.multiplyScalar(1.7);
      if (o.material.emissiveMap) o.material.emissiveIntensity = 1.6;
      share(o.geometry, o.material);
    });
    return (ready[name] = scene);
  }).catch((e) => { delete jobs[name]; console.warn(`Scenery ${name} failed to load, keeping the plain one`, e); return null; });
}

// Put the model in `group` and hide the plain shapes it replaces. `then(model)` runs once it is in.
export function dress(group, name, plain = [], then) {
  const put = (src) => {
    if (!src) return;
    const m = src.clone();
    m.traverse((o) => { if (o.isMesh) applyMetalEnv(o.material); });
    for (const p of plain) p.visible = false;
    group.add(m);
    then?.(m);
  };
  if (ready[name]) put(ready[name]); else loadProp(name).then(put);
}

// Draw repeated scenery in batches. The original shapes stay visible until the model loads.
export function scatterProp(group, name, spots, plain = [], glow = false) {
  if (!spots.length) return;
  loadProp(name).then((src) => {
    if (!src) return;
    const batches = createPropBatches(src, spots, glow);
    if (!batches.length) return;
    for (const b of batches) group.add(b);
    for (const p of plain) if (p) p.visible = false;
  });
}

// Heaps of broken masonry, built in code: a few big blocks leaning together, smaller ones around them
// and chips at the edge. Made to read from the game's high camera, so every block has its own shade,
// light on top and dark where it meets the floor. The bottom sits at y = 0.
export const RUBBLE_KINDS = 3;
const heaps = [];
export function rubbleGeometry(kind = 0) {
  if (heaps[kind]) return heaps[kind];
  let seed = 11 + kind * 97;
  const rnd = () => { seed = (seed * 16807) % 2147483647; return seed / 2147483647; }, span = (a, b) => a + rnd() * (b - a);
  const parts = [], at = new THREE.Matrix4(), turn = new THREE.Euler(), v = new THREE.Vector3();
  const block = (x, y, z, size, tilt) => {
    const box = new THREE.BoxGeometry(size * span(0.95, 1.5), size * span(0.6, 0.85), size * span(0.75, 1.05));
    // Knock every corner out of true. The three vertices that share a corner have to move together.
    const pos = box.getAttribute("position"), moved = new Map();
    for (let i = 0; i < pos.count; i++) {
      const key = [pos.getX(i) > 0, pos.getY(i) > 0, pos.getZ(i) > 0].join();
      if (!moved.has(key)) moved.set(key, [span(0.62, 1.05), span(0.7, 1.05), span(0.62, 1.05)]);
      const [a, b, c] = moved.get(key);
      pos.setXYZ(i, pos.getX(i) * a, pos.getY(i) * b, pos.getZ(i) * c);
    }
    const g = box.toNonIndexed(); box.dispose();
    const uv = g.getAttribute("uv"), u0 = rnd(), v0 = rnd();
    for (let i = 0; i < uv.count; i++) uv.setXY(i, u0 + uv.getX(i) * size * 0.5, v0 + uv.getY(i) * size * 0.5);
    g.applyMatrix4(at.makeRotationFromEuler(turn.set(span(-tilt, tilt), span(0, Math.PI), span(-tilt, tilt))));
    g.computeBoundingBox();
    g.translate(x, y - g.boundingBox.min.y - size * 0.06, z);
    g.computeVertexNormals();
    const p = g.getAttribute("position"), n = g.getAttribute("normal"), shade = span(0.72, 1.12), warm = span(-0.05, 0.05), color = new Float32Array(p.count * 3);
    for (let i = 0; i < p.count; i++) {
      v.fromBufferAttribute(p, i);
      const k = 1.35 * shade * (0.45 + 0.55 * Math.min(1, Math.max(0, v.y) / 0.25)) * (0.7 + 0.45 * Math.max(0, n.getY(i)));
      color.set([k * (1 + warm), k, k * (1 - warm)], i * 3);
    }
    g.setAttribute("color", new THREE.BufferAttribute(color, 3));
    parts.push(g);
  };
  const a0 = span(0, 6.28);
  for (let i = 0; i < 3; i++) { const a = a0 + i * 2.1 + span(-0.3, 0.3), r = span(0.2, 0.3); block(Math.cos(a) * r, 0, Math.sin(a) * r, span(0.42, 0.54), 0.25); }
  block(span(-0.08, 0.08), 0.22, span(-0.08, 0.08), span(0.38, 0.46), 0.4);
  for (let i = 0; i < 6; i++) { const a = a0 + i * 1.05 + span(-0.35, 0.35), r = span(0.52, 0.7); block(Math.cos(a) * r, 0, Math.sin(a) * r, span(0.22, 0.32), 0.4); }
  for (let i = 0; i < 4; i++) { const a = span(0, 6.28), r = span(0.8, 1); block(Math.cos(a) * r, 0, Math.sin(a) * r, span(0.12, 0.17), 0.5); }
  const heap = mergeGeometries(parts);
  for (const p of parts) p.dispose();
  return (heaps[kind] = share(heap));
}

// A square slab with bevelled edges. Its bottom sits at y = 0. The texture is laid flat across the top.
export function capstoneGeometry(width = 0.92, height = 0.2, bevel = 0.07) {
  const half = width / 2, p = [], uv = [];
  const ring = (r, y, t = r) => [[-r, y, r, -t, t], [r, y, r, t, t], [r, y, -r, t, -t], [-r, y, -r, -t, -t]];
  const low = ring(half, 0, half * 0.9), edge = ring(half, height - bevel), top = ring(half - bevel, height);
  const quad = (...c) => { for (const k of [0, 1, 2, 0, 2, 3]) { const [x, y, z, u, v] = c[k]; p.push(x, y, z); uv.push(u / width + 0.5, v / width + 0.5); } };
  for (let i = 0; i < 4; i++) {
    const j = (i + 1) % 4;
    quad(low[i], low[j], edge[j], edge[i]); quad(edge[i], edge[j], top[j], top[i]);
  }
  quad(...top);
  const g = new THREE.BufferGeometry();
  g.setAttribute("position", new THREE.Float32BufferAttribute(p, 3));
  g.setAttribute("uv", new THREE.Float32BufferAttribute(uv, 2));
  g.computeVertexNormals();
  return g;
}

export function createPropBatches(src, spots, glow = false, trackSpots = false) {
  src.updateMatrixWorld(true);
  const dummy = new THREE.Object3D(), matrix = new THREE.Matrix4(), batches = [];
  // Separate nearby regions so the camera can skip scenery outside its view.
  const regions = new Map();
  for (const [index, p] of spots.entries()) {
    const key = `${Math.floor(p.x / 16)},${Math.floor(p.z / 16)}`;
    if (!regions.has(key)) regions.set(key, []);
    regions.get(key).push({ p, index });
  }
  src.traverse((o) => {
    if (!o.isMesh) return;
    let material = o.material;
    if (glow) {
      material = material.clone();
      material.emissive.set(0x50d9ae); material.emissiveMap = material.map;
      material.emissiveIntensity = 0.65;
    }
    for (const region of regions.values()) {
      const batch = new THREE.InstancedMesh(o.geometry, material, region.length);
      region.forEach(({ p }, i) => {
        dummy.position.set(p.x, p.y || 0, p.z); dummy.rotation.set(0, p.r || 0, 0);
        dummy.scale.setScalar(p.s ?? 1); dummy.updateMatrix();
        matrix.multiplyMatrices(dummy.matrix, o.matrixWorld); batch.setMatrixAt(i, matrix);
      });
      if (trackSpots) batch.propSpotIndices = region.map(({ index }) => index);
      batch.receiveShadow = true; batch.computeBoundingSphere(); batches.push(batch);
    }
  });
  return batches;
}
