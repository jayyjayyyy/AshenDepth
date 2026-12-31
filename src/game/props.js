// Scenery made in Meshy (public/models/props, prepared with tools/prep-prop.mjs). Each piece is
// built from plain shapes first; the real model takes their place once its file is in.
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
