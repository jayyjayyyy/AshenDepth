import * as THREE from "three";

// Meshy hands have no finger bones: they are stiff and open. Bend the fingers round the handle, once per file.
// Hand-bone space on these rigs: +Y runs to the fingertips, the handle lies along Z, the palm faces -X (right) or +X (left).
export const KNUCKLE = 0.085, CURL_R = 0.032; // metres: how far up the hand the handle sits, and the bend round it
const MAX_BEND = 4.2; // radians: fingertips stop before they come back through the knuckles
export const palmSide = (bone) => (bone === "RightHand" ? -1 : 1);

export function closeHands(scene, held) {
  scene.updateMatrixWorld(true);
  const p = new THREE.Vector3(), n = new THREE.Vector3(), Z = new THREE.Vector3(0, 0, 1);
  scene.traverse((mesh) => {
    if (!mesh.isSkinnedMesh) return;
    const { position: P, normal: N, skinIndex: SI, skinWeight: SW } = mesh.geometry.attributes, { bones, boneInverses } = mesh.skeleton;
    for (const item of held) {
      const hand = bones.findIndex((b) => b.name === item.bone);
      if (hand < 0 || /shield/.test(item.weapon)) continue;
      const toHand = boneInverses[hand].clone().multiply(mesh.bindMatrix), back = toHand.clone().invert();
      const unit = toHand.getMaxScaleOnAxis() / scene.scale.x; // hand space is in centimetres on these rigs
      const nTo = new THREE.Matrix3().getNormalMatrix(toHand), nBack = new THREE.Matrix3().getNormalMatrix(back);
      const y0 = KNUCKLE * unit, r = CURL_R * unit, side = palmSide(item.bone), fingers = [], rows = [];
      for (let i = 0; i < P.count; i++) {
        let w = 0;
        for (let j = 0; j < 4; j++) if (SI.getComponent(i, j) === hand) w += SW.getComponent(i, j);
        if (w < 0.5) continue;
        const v = new THREE.Vector3().fromBufferAttribute(P, i).applyMatrix4(toHand);
        if (v.y <= y0) continue;
        const row = Math.floor((v.y - y0) / (unit * 0.015));
        (rows[row] ||= []).push(v.x); fingers.push([i, v]);
      }
      if (rows.length < 5) continue; // already a fist
      // The middle of the fingers along their length, so a natural curl is straightened before bending.
      const mid = []; let last = 0;
      for (let k = 0; k < rows.length; k++) mid.push(last = rows[k] ? (Math.min(...rows[k]) + Math.max(...rows[k])) / 2 : last);
      for (const [i, v] of fingers) {
        const s = v.y - y0, at = Math.min(mid.length - 1, s / (unit * 0.015)), a = Math.floor(at), m = mid[a] + ((mid[a + 1] ?? mid[a]) - mid[a]) * (at - a);
        const bend = Math.min(MAX_BEND, s / r), x = v.x - m + mid[0], cx = side * r;
        // Turn about the handle, from the back of the hand over the top and in toward the palm.
        p.set(x - cx, s - bend * r, v.z).applyAxisAngle(Z, side * -bend);
        p.x += cx; p.y += y0;
        p.applyMatrix4(back); P.setXYZ(i, p.x, p.y, p.z);
        if (N) { n.fromBufferAttribute(N, i).applyMatrix3(nTo).applyAxisAngle(Z, side * -bend).applyMatrix3(nBack).normalize(); N.setXYZ(i, n.x, n.y, n.z); }
      }
      P.needsUpdate = true; if (N) N.needsUpdate = true;
    }
  });
}
