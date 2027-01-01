// Exercise the actual character assets without a browser or GPU.
import assert from "node:assert/strict";
import * as THREE from "three";
import { GLTFLoader } from "three/examples/jsm/loaders/GLTFLoader.js";
import { MeshoptDecoder } from "three/examples/jsm/libs/meshopt_decoder.module.js";
import { readFile, readdir } from "node:fs/promises";
import { Motion, readModel, Ragdoll } from "../src/game/motion.js";

globalThis.self = globalThis;
const loader = new GLTFLoader().setMeshoptDecoder(MeshoptDecoder);
// Geometry and animation can be tested without decoding image textures.
loader.register(parser => ({
  name: "HeadlessTextures",
  beforeRoot() {
    const removeTextures = object => {
      if (!object || typeof object !== "object") return;
      for (const key of Object.keys(object)) {
        if (key.endsWith("Texture")) delete object[key];
        else removeTextures(object[key]);
      }
    };
    for (const material of parser.json.materials || []) removeTextures(material);
    delete parser.json.images; delete parser.json.textures; delete parser.json.samplers;
  },
}));
const models = new URL("../public/models/", import.meta.url);
const files = (await readdir(models)).filter(name => name.endsWith(".glb"));
assert.ok(files.length > 0, "character assets are present");
for (const file of files) {
  try {
    const buf = await readFile(new URL(file, models));
    const gltf = await loader.parseAsync(buf.buffer.slice(buf.byteOffset, buf.byteOffset + buf.byteLength), "");
    const body = gltf.scene, root = new THREE.Group(), shadow = new THREE.Group();
    const bounds = new THREE.Box3().setFromObject(body, true);
    const scale = 1.85 / Math.max(0.5, bounds.max.y - bounds.min.y);
    body.scale.multiplyScalar(scale); body.position.y -= bounds.min.y * scale;
    root.add(body, shadow); root.updateMatrixWorld(true);
    const walk = gltf.animations.find(c => /walk/i.test(c.name));
    const run = gltf.animations.find(c => /run/i.test(c.name)) || walk;
    const info = readModel(gltf, body, { walk, run });
    const av = { root, body, shadow, height: 1.85, time: 0, detail: true, hover: 0, parts: null,
      bounds: () => new THREE.Box3().setFromObject(body, true) };
    const motion = new Motion(av); motion.bind(body, info);
    const mixer = new THREE.AnimationMixer(body);
    if (run) mixer.clipAction(run).play();
    for (let i = 0; i < 90; i++) {
      const dt = 1 / 60;
      av.time += dt; root.position.z += 0.045; root.rotation.y = Math.sin(i / 25) * 0.5;
      motion.restore(); motion.track(dt, true); if (run) motion.stride(dt); mixer.update(dt);
      if (i === 20) motion.attack({ strikeIn: 0.3, end: 0.6, big: true, ranged: false, aim: 0.1 });
      motion.apply(dt); root.updateMatrixWorld(true);
      for (const b of motion.rig?.bones || []) assert.ok(Number.isFinite(b.quaternion.lengthSq()), `bone ${b.name}`);
      assert.ok(Number.isFinite(body.position.lengthSq()), "body position");
    }
    const rag = new Ragdoll(av, motion, new THREE.Vector3(3, 2, 1), x => x > 1.5);
    for (let i = 0; i < 90; i++) {
      rag.step(1 / 60); root.updateMatrixWorld(true);
      for (const q of Object.values(rag.p || {})) assert.ok(Number.isFinite(q.x.lengthSq()), "ragdoll point");
      assert.ok(Number.isFinite(body.position.lengthSq()), "falling body");
    }
    mixer.stopAllAction();
  } catch (error) {
    throw new Error(`${file}: ${error.message}`, { cause: error });
  }
}
console.log(`rig physics: ${files.length} models passed`);
