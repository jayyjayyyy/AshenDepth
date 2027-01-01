// Scenery made in Meshy (public/models/props, prepared with tools/prep-prop.mjs). Each piece is
// built from plain shapes first; the real model takes their place once its file is in.
import * as THREE from "three";
import { GLTFLoader } from "three/examples/jsm/loaders/GLTFLoader.js";
import { MeshoptDecoder } from "three/examples/jsm/libs/meshopt_decoder.module.js";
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
