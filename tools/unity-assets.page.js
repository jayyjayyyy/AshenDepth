// Runs in the browser for tools/unity-assets.mjs. Models come back as glTF, everything else as base64.
import * as THREE from "three";
import { GLTFExporter } from "three/examples/jsm/exporters/GLTFExporter.js";
import { Avatar, ensureModels } from "../src/game/models.js";
import { loadProp } from "../src/game/props.js";
import { textures } from "../src/game/textures.js";
import { sfx, SOUND_NAMES } from "../src/game/sfx.js";
import { Music } from "../src/game/music.js";
import moves from "./unity-moves.json";

const base64 = (buf) => new Promise((done) => { const r = new FileReader(); r.onload = () => done(r.result.split(",")[1]); r.readAsDataURL(new Blob([buf])); });
const gltf = async (root, animations = []) => {
  root.traverse((o) => { if (o.isMesh) for (const k in o.material) if (o.material[k]?.isTexture) o.material[k].userData.mimeType = o.material.transparent || o.material.alphaTest ? "image/png" : "image/jpeg"; });
  return new GLTFExporter().parseAsync(root, { animations, maxTextureSize: 1024 });
};

// The motions a model borrows from others: [name, clip, strike]. Every bone keeps its own rest pose and turns away from it as
// the other one does, and the hips travel in proportion, the way merge-clips.mjs --retarget does it.
const spot = (n) => ({ spine02: "spine", spine01: "spine1", spine: "spine2" })[n] ?? n; // Meshy's spine names, and everyone else's
const bones = (a) => { const all = {}; a.body.traverse((o) => { if (o.isBone) all[o.name.toLowerCase()] ??= o; }); const low = !!all.spine02; return Object.fromEntries(Object.entries(all).map(([n, o]) => [low ? spot(n) : n, o])); };
export async function borrowed(key, a) {
  const out = [], mine = bones(a);
  for (const [name, from] of Object.entries(moves[key] ?? {})) {
    if (a.anim.attacks[name]) continue;
    const [who, which] = from.split("."); await ensureModels([who]); const b = who === key ? a : new Avatar(who, 1); b.mixer.stopAllAction();
    const theirs = bones(b), home = new Map(Object.entries(theirs).map(([n, o]) => [o.name, n])), move = b.anim.attacks[which], tracks = [];
    if (!move) throw new Error(`${key}.${name}: there is no ${from}`);
    const grow = Math.abs(mine.hips.position.y || 1) / Math.abs(theirs.hips.position.y || 1), q = new THREE.Quaternion();
    for (const t of move.full.tracks) {
      const [bone, what] = [t.name.slice(0, t.name.lastIndexOf(".")), t.name.slice(t.name.lastIndexOf(".") + 1)], id = home.get(bone), to = mine[id]; if (!to) continue;
      const v = Float32Array.from(t.values);
      if (what === "quaternion") { const turn = to.quaternion.clone().multiply(theirs[id].quaternion.clone().invert()); for (let i = 0; i < v.length; i += 4) q.fromArray(v, i).premultiply(turn).toArray(v, i); tracks.push(new THREE.QuaternionKeyframeTrack(`${to.name}.quaternion`, t.times, v)); }
      else if (what === "position" && id === "hips") { for (let i = 0; i < v.length; i += 3) for (const [k, x] of ["x", "y", "z"].entries()) v[i + k] = to.position[x] + (v[i + k] - theirs.hips.position[x]) * grow; tracks.push(new THREE.VectorKeyframeTrack(`${to.name}.position`, t.times, v)); }
    }
    out.push([name, new THREE.AnimationClip(name, move.full.duration, tracks), move.strike]);
  }
  return out;
}

// One metre tall, feet on the floor, weapons in hand. An attack's name ends in the moment its blow lands: "attack@0.53".
export async function model(key) {
  await ensureModels([key]);
  const a = new Avatar(key, 1 / 1.25), body = a.body, clips = [];
  if (!a.mixer) throw new Error(`${key} did not load`);
  a.mixer.stopAllAction();
  const add = (clip, name) => { if (clip) { const c = clip.clone(); c.name = name; clips.push(c); } };
  const gait = (k) => { const g = a.motion.info?.[k]; return g ? `${k}~${(g.speed * a.motion.scale()).toFixed(3)}~${g.feet[0].strike.toFixed(3)}` : k; }; // the speed a stride was made for, one metre tall
  add(a.anim.idle, "idle"); add(a.anim.run, gait("run")); if (a.anim.walk !== a.anim.run) add(a.anim.walk, gait("walk"));
  for (const [k, m] of Object.entries(a.anim.attacks)) add(m.full, `${k}@${m.strike.toFixed(3)}`); // every ability with a motion of its own too
  for (const [k, clip, strike] of await borrowed(key, a)) add(clip, `${k}@${strike.toFixed(3)}`);
  body.traverse((o) => { if (o.isMesh) o.material.emissiveIntensity = Math.min(1, o.material.emissiveIntensity); });
  // A wrapper keeps every clip's path the same however many things sit beside the body.
  const root = new THREE.Scene(); body.name ||= "body"; root.add(body); const mark = new THREE.Object3D(); mark.name = "mark"; root.add(mark);
  return gltf(root, clips);
}
export async function prop(key) { const s = new THREE.Scene(), m = (await loadProp(key)).clone(); m.name = "body"; s.add(m); return gltf(s); }

export async function stone() {
  const t = textures(), all = {};
  for (const k of ["floor", "wall", "cap"]) for (const [as, map] of [["", t[k].map], ["_n", t[k].normalMap]]) all[k + as] = map.image.toDataURL("image/png").split(",")[1];
  return all;
}

// ---------- sound: the same recipes, played into a file ----------
const RATE = 44100;
function offline(seconds, channels) {
  const c = new OfflineAudioContext(channels, Math.ceil(seconds * RATE), RATE); let now = 0;
  Object.defineProperty(c, "state", { value: "running" }); Object.defineProperty(c, "currentTime", { get: () => now });
  return [c, (t) => { now = t; }];
}
function wav(chans, from, to) {
  const n = to - from, d = new DataView(new ArrayBuffer(44 + n * 2 * chans.length)), str = (at, s) => [...s].forEach((ch, i) => d.setUint8(at + i, ch.charCodeAt(0)));
  str(0, "RIFF"); d.setUint32(4, d.byteLength - 8, true); str(8, "WAVEfmt "); d.setUint32(16, 16, true); d.setUint16(20, 1, true); d.setUint16(22, chans.length, true);
  d.setUint32(24, RATE, true); d.setUint32(28, RATE * 2 * chans.length, true); d.setUint16(32, 2 * chans.length, true); d.setUint16(34, 16, true); str(36, "data"); d.setUint32(40, n * 2 * chans.length, true);
  for (let i = 0; i < n; i++) chans.forEach((ch, k) => d.setInt16(44 + (i * chans.length + k) * 2, Math.max(-1, Math.min(1, ch[from + i])) * 32767, true));
  return base64(d.buffer);
}
export const soundNames = () => SOUND_NAMES;
export async function sound(name) {
  const [c] = offline(6, 1), s = Object.create(sfx);
  Object.assign(s, { ctx: c, vol: 1, last: new Map(), voices: 0, plucks: new Map(), pendingSamples: [], debug: true }); s.setup(c); s.play(name, null, { pitch: 1 });
  const d = (await c.startRendering()).getChannelData(0); let end = d.length; while (end > 2000 && Math.abs(d[end - 1]) < 0.002) end--;
  return wav([d], 0, end);
}
// The drone never stops; the boss drums play over it. Both loop without a click.
export async function music(mood) {
  const calm = mood === "calm", step = 60 / (mood === "enraged" ? 132 : 104), length = calm ? 40 : step * 32, fade = calm ? 4 : 0, [c, at] = offline(length + fade, 2);
  const AC = window.AudioContext, every = window.setInterval; window.AudioContext = function () { return c; }; window.setInterval = () => 0;
  const m = new Music(); m.settings.music = true; m.start(); window.AudioContext = AC; window.setInterval = every;
  m.bus.gain.cancelScheduledValues(0); m.bus.gain.value = 0.6;
  if (!calm) { m.tone(1, 0, 0.01, 0.0001, 0); const drums = c.createGain(); m.bus.disconnect(); m.bus = drums; drums.gain.value = 0.6; drums.connect(c.destination); m.mood = mood; m.nextBeat = 0.0001; for (let t = 0; t < length - 0.3; t += 0.1) { at(t); m.tickDrums(); } }
  const b = await c.startRendering(), chans = [0, 1].map((k) => b.getChannelData(k)), n = Math.floor(length * RATE), f = fade * RATE;
  for (const d of chans) for (let i = 0; i < f; i++) { const k = i / f; d[i] = d[i] * Math.sqrt(k) + d[n + i] * Math.sqrt(1 - k); }
  return wav(chans, 0, n);
}
