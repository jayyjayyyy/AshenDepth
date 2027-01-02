import * as THREE from "three";

// Additional poses for creatures whose clips share the same generic attack.
// Angles are in the creature's body space and are layered over the imported clip.
const KINDS = {
  wolf: "hound", bonehound: "hound", cerberus: "hound", miretoad: "toad",
  spider: "spider", boss_spiderqueen: "spider", kingcobra: "cobra",
  imp: "winged", gravemoth: "winged", dragon: "winged", boss_drake: "winged", miniboss_matriarch: "winged",
  emberwisp: "wisp", frostsprite: "caster", ghoul: "mauler", zombie: "mauler",
};
const clamp = x => Math.max(0, Math.min(1, x));
const ease = x => { x = clamp(x); return x * x * (3 - 2 * x); };

export function creatureAttackPhase(t, strike, end) {
  strike = Math.max(0.05, Number.isFinite(strike) ? strike : 0.15);
  if (!Number.isFinite(t) || t <= 0) return { wind: 0, hit: 0 };
  const prep = strike * 0.52;
  if (t < prep) return { wind: ease(t / prep), hit: 0 };
  if (t < strike) { const k = ease((t - prep) / (strike - prep)); return { wind: 1 - k, hit: k }; }
  const recover = Math.max(0.18, Math.min(0.65, (Number.isFinite(end) ? end : strike + 0.3) - strike + 0.12));
  return { wind: 0, hit: 1 - ease((t - strike) / recover) };
}

function roleFor(kind, name) {
  const n = name.toLowerCase().replace(/^mixamorig[:_]?/, ""), side = /(?:\.l(?:_|$)|left|^l\d|wingl|leg[fb]l)/.test(n) ? 1 :
    /(?:\.r(?:_|$)|right|^r\d|wingr|leg[fb]r)/.test(n) ? -1 : 0;
  const role = r => ({ role: r, side, index: +(n.match(/\d+/)?.[0] || 0) });
  if (kind === "spider") {
    if (n === "abdomen") return role("body");
    if (/^[lr][1-4]$/.test(n)) return role("leg");
  } else if (kind === "hound" || kind === "toad") {
    if (/^(head|head_01)$/.test(n)) return role("head");
    if (/^(neck|neck1|neck_01)$/.test(n)) return role("neck");
    if (/^(chest|spine_01)$/.test(n)) return role("body");
    if (/^(frontupr\.[lr]|frontleg\.[lr]_01)$/.test(n)) return role("front");
    if (/^(rearupr\.[lr]|rearleg\.[lr]_01)$/.test(n)) return role("rear");
    if (/^tail(1|_01|2)$/.test(n)) return role("tail");
  } else if (kind === "winged") {
    if (/^wing[lr]$/.test(n)) return role("wing");
    if (n === "head") return role("head");
    if (n === "neck") return role("neck");
    if (n === "tail") return role("tail");
    if (/^leg[fb][lr]$/.test(n)) return role("leg");
  } else if (kind === "cobra") {
    if (n === "head") return role("head");
    if (/^neck[0-2]$/.test(n)) return role("neck");
  } else if (kind === "wisp") {
    if (n === "flame") return role("flame");
  } else if (kind === "caster" || kind === "mauler") {
    if (/^(left|right)arm$/.test(n)) return role("arm");
    if (/^(left|right)forearm$/.test(n)) return role("forearm");
    if (n === "head" || n === "neck") return role("head");
  }
  return null;
}

const POSES = {
  hound: { head: [[-0.13,0,0],[0.24,0,0]], neck: [[-0.10,0,0],[0.15,0,0]], body: [[-0.08,0,0],[0.12,0,0]],
    front: [[0.12,0,0],[-0.12,0,0]], rear: [[-0.14,0,0],[0.10,0,0]], tail: [[0,0.1,0],[0,-0.1,0]] },
  toad: { head: [[-0.08,0,0],[0.22,0,0]], body: [[-0.13,0,0],[0.19,0,0]],
    front: [[0.16,0,0],[-0.13,0,0]], rear: [[-0.24,0,0],[0.16,0,0]] },
  spider: { body: [[-0.10,0,0],[0.15,0,0]], leg: [[0,0,-0.19],[0,0,0.14]] },
  winged: { wing: [[0,0,-0.23],[0,0,0.29]], head: [[-0.15,0,0],[0.25,0,0]],
    neck: [[-0.08,0,0],[0.13,0,0]], tail: [[0,0.13,0],[0,-0.16,0]], leg: [[-0.1,0,0],[0.1,0,0]] },
  cobra: { head: [[-0.13,0,0],[0.25,0,0]], neck: [[-0.09,0.04,0],[0.17,0,0]] },
  wisp: { flame: [[-0.12,0,-0.12],[0.25,0,0.16]] },
  caster: { arm: [[-0.18,0,0.08],[-0.38,0,-0.08]], forearm: [[-0.13,0,0],[0.12,0,0]],
    head: [[-0.05,0,0],[0.09,0,0]] },
  mauler: { arm: [[0.10,0,0.08],[-0.20,0,-0.06]], forearm: [[-0.10,0,0],[0.10,0,0]],
    head: [[-0.09,0,0],[0.17,0,0]] },
};

export function bindCreatureMotion(body, key) {
  const kind = KINDS[key];
  if (!kind || !body) return null;
  body.updateWorldMatrix(true, true);
  const bodyQ = new THREE.Quaternion();
  body.matrixWorld.decompose(new THREE.Vector3(), bodyQ, new THREE.Vector3());
  const bones = [];
  const names = new Set();
  body.traverse(b => { if (b.isBone) names.add(b.name.toLowerCase()); });
  body.traverse(b => {
    if (!b.isBone) return;
    if ((kind === "hound" || kind === "toad") && b.name.toLowerCase() === "head_01" && names.has("head")) return;
    const part = roleFor(kind, b.name);
    if (!part || !POSES[kind][part.role]) return;
    const q = new THREE.Quaternion();
    b.matrixWorld.decompose(new THREE.Vector3(), q, new THREE.Vector3());
    const basis = q.invert().multiply(bodyQ).normalize();
    bones.push({ bone: b, ...part, basis, inverse: basis.clone().invert() });
  });
  return bones.length ? { key, kind, bones } : null;
}

const delta = new THREE.Quaternion(), local = new THREE.Quaternion(), angles = new THREE.Euler();
// The Ember Dragon's clips barely move its wings: a slow lift, then a quick downbeat. Its left wing mirrors the right.
function flap(rig, time) {
  const t = (time * 1.1) % 1, z = (t < 0.62 ? ease(t / 0.62) : 1 - ease((t - 0.62) / 0.38)) * 0.95 - 0.4;
  for (const p of rig.bones) if (p.role === "wing") {
    delta.setFromEuler(angles.set(0, 0, -z * p.side));
    p.bone.quaternion.multiply(local.copy(p.basis).multiply(delta).multiply(p.inverse));
  }
}

export function applyCreatureMotion(rig, swing, time = 0) {
  if (rig?.key === "dragon") flap(rig, time);
  if (!rig || !swing) return;
  const { wind, hit } = creatureAttackPhase(swing.t, swing.strikeIn, swing.end);
  const scale = swing.big ? 1.18 : 1;
  const move = (swing.move || "").toLowerCase();
  const ranged = /breath|spit|cast|nova|volley|web|meteor|pull/.test(move);
  const breath = /breath|spit/.test(move), burst = /nova|volley|web|cast/.test(move);
  const leap = /leap|lunge|charge/.test(move);
  for (const p of rig.bones) {
    const [a, b] = POSES[rig.kind][p.role];
    let x = (a[0] * wind + b[0] * hit) * scale;
    let y = (a[1] * wind + b[1] * hit) * scale;
    let z = (a[2] * wind + b[2] * hit) * scale;
    if (p.role === "wing" || p.role === "arm") z *= p.side;
    if (move === "claw" && p.role === "wing") {
      // Pull one wing back while the other drives the claw strike forward.
      z *= p.side > 0 ? 1.8 : 0.55;
      x += (p.side > 0 ? 0.18 : -0.08) * hit;
    }
    if (p.role === "leg" && rig.kind === "spider") { z *= p.side * (p.index % 2 ? 1 : 0.75); }
    if (p.role === "neck" && rig.kind === "cobra") x *= 0.55;
    if (ranged && ["front", "rear", "leg"].includes(p.role)) { x *= 0.45; z *= 0.65; }
    if (breath && ["head", "neck"].includes(p.role)) x *= 1.45;
    if (breath && p.role === "wing") z *= 0.55;
    if (burst && p.role === "wing") z *= 1.4;
    if (burst && rig.kind === "spider" && p.role === "leg") { z *= 1.5; y += p.side * hit * 0.08; }
    if (leap && ["front", "rear", "leg"].includes(p.role)) x *= 1.4;
    if (rig.kind === "mauler" && ["arm", "forearm"].includes(p.role) && p.side < 0) { x *= 0.7; z *= -1; }
    delta.setFromEuler(angles.set(x, y, z));
    local.copy(p.basis).multiply(delta).multiply(p.inverse);
    p.bone.quaternion.multiply(local);
  }
}
