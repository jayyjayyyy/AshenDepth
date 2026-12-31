// The look of the dungeon: damp uneven stone, living flames, dust in the light, an edge of light
// on characters, and the final color. All small shader changes on what three.js already draws.
import * as THREE from "three";
import { share } from "./dispose.js";
import { dress } from "./props.js";

export const NOISE = `
  float lkH(vec2 p) { p = fract(p * vec2(123.34, 456.21)); p += dot(p, p + 45.32); return fract(p.x * p.y); }
  float lkN(vec2 p) { vec2 i = floor(p), f = fract(p); f = f * f * (3.0 - 2.0 * f);
    return mix(mix(lkH(i), lkH(i + vec2(1, 0)), f.x), mix(lkH(i + vec2(0, 1)), lkH(i + vec2(1, 1)), f.x), f.y); }
`;

// Stone in world space, so no two tiles look alike. Floors get damp patches that catch the light;
// walls are darkest where they meet the floor.
export function weather(mat, kind) {
  mat.onBeforeCompile = (s) => {
    s.vertexShader = "varying vec3 vLook;\n" + s.vertexShader.replace("#include <project_vertex>", `#include <project_vertex>
      vec4 lookPos = vec4(transformed, 1.0);
      #ifdef USE_INSTANCING
        lookPos = instanceMatrix * lookPos;
      #endif
      vLook = (modelMatrix * lookPos).xyz;`);
    s.fragmentShader = `varying vec3 vLook;\n${NOISE}` + s.fragmentShader
      .replace("#include <color_fragment>", `#include <color_fragment>
        vec2 lkP = vLook.xz + vLook.y * vec2(0.7, 0.4);
        float lkBig = lkN(lkP * 0.17) * 0.65 + lkN(lkP * 0.55 + 9.0) * 0.35;
        diffuseColor.rgb *= mix(vec3(0.66, 0.72, 0.84), vec3(1.2, 1.12, 1.0), smoothstep(0.25, 0.75, lkBig));
        ${kind === "wall" ? "diffuseColor.rgb *= mix(0.42, 1.0, smoothstep(0.0, 1.5, vLook.y));" : ""}
        ${kind === "floor" ? "float lkWet = smoothstep(0.54, 0.7, lkN(vLook.xz * 0.31 + 31.0) * 0.7 + lkN(vLook.xz * 1.3) * 0.3); diffuseColor.rgb *= 1.0 - lkWet * 0.28;" : ""}`)
      .replace("#include <roughnessmap_fragment>", `#include <roughnessmap_fragment>
        ${kind === "floor" ? "roughnessFactor = mix(roughnessFactor, 0.22, lkWet);" : ""}`);
  };
  mat.customProgramCacheKey = () => `weather-${kind}`;
  return mat;
}

// A soft edge of light from above and behind, so nobody melts into the floor.
const RIM = { hero: new THREE.Color(0x8fb4ff).multiplyScalar(0.55), foe: new THREE.Color(0xff9a6a).multiplyScalar(0.4) };
export function rimLight(mat, who) {
  if (!mat.isMeshStandardMaterial) return;
  mat.onBeforeCompile = (s) => {
    s.uniforms.uRim = { value: RIM[who] };
    s.fragmentShader = "uniform vec3 uRim;\n" + s.fragmentShader.replace("#include <opaque_fragment>", `
      float rimK = pow(1.0 - clamp(dot(normalize(vViewPosition), normalize(vNormal)), 0.0, 1.0), 3.2);
      float rimUp = 0.3 + 0.7 * max(dot(normalize(vNormal), normalize((viewMatrix * vec4(0.0, 0.8, -0.6, 0.0)).xyz)), 0.0);
      outgoingLight = outgoingLight * 1.2 + uRim * rimK * rimUp * (0.12 + diffuseColor.rgb * 1.5);
      #include <opaque_fragment>`);
  };
  mat.customProgramCacheKey = () => `rim-${who}`;
}

// ---------- fire ----------
export const lookTime = { value: 0 };
let flameGeo;
const flameMats = {};
// A flame that always faces the camera. Its base sits at the mesh's origin.
export function flame(width, height, violet = false) {
  flameGeo ||= share(new THREE.PlaneGeometry(1, 1).translate(0, 0.42, 0));
  const flameMat = flameMats[violet] ||= share(new THREE.ShaderMaterial({
    uniforms: { uTime: lookTime }, transparent: true, depthWrite: false, blending: THREE.AdditiveBlending,
    vertexShader: `varying vec2 vUv; varying float vSeed;
      void main() {
        vUv = uv;
        vec4 at = modelMatrix * vec4(0.0, 0.0, 0.0, 1.0);
        vSeed = fract(at.x * 0.37 + at.z * 0.73) * 40.0;
        vec4 mv = viewMatrix * at;
        mv.xy += position.xy * vec2(length(modelMatrix[0].xyz), length(modelMatrix[1].xyz));
        mv.z += 0.35; // in front of its own bracket
        gl_Position = projectionMatrix * mv;
      }`,
    fragmentShader: `varying vec2 vUv; varying float vSeed; uniform float uTime; ${NOISE}
      void main() {
        float y = vUv.y, t = uTime * 2.1 + vSeed;
        float sway = (lkN(vec2(vSeed, t * 0.8)) - 0.5) * 0.35 * y;
        float x = (vUv.x - 0.5 + sway) * 2.0;
        float n = lkN(vec2(vUv.x * 4.0 + vSeed, y * 3.2 - t * 1.6)) * 0.62 + lkN(vec2(vUv.x * 9.0, y * 7.0 - t * 2.7)) * 0.38;
        float body = 1.0 - abs(x) / (0.62 * (1.0 - y * 0.82) * smoothstep(-0.12, 0.16, y) + 0.001);
        float f = body + (n - 0.62) * (0.7 + y * 1.5) - y * 0.35;
        float a = smoothstep(0.0, 0.28, f) * (1.0 - smoothstep(0.7, 1.0, y));
        vec3 c = mix(vec3(1.0, 0.16, 0.02), vec3(1.0, 0.52, 0.09), smoothstep(0.08, 0.42, f));
        c = mix(c, vec3(1.0, 0.9, 0.55), smoothstep(0.45, 0.95, f));
        gl_FragColor = vec4(${violet ? "c.gbr" : "c"} * 2.1 * a, a);
        #include <colorspace_fragment>
      }`,
  }));
  const m = new THREE.Mesh(flameGeo, flameMat);
  m.scale.set(width, height, 1);
  m.frustumCulled = false; m.renderOrder = 3;
  return m;
}

let bowlGeo, bowlMat;
// An iron bowl on a bracket with fire in it. (nx, nz) points away from the wall.
export function torch(x, y, z, nx, nz) {
  bowlGeo ||= share(new THREE.CylinderGeometry(0.2, 0.09, 0.22, 8));
  bowlMat ||= share(new THREE.MeshStandardMaterial({ color: 0x3a3a40, metalness: 0.7, roughness: 0.45, emissive: 0x4a1804, emissiveIntensity: 0.6 }));
  const g = new THREE.Group();
  const bowl = new THREE.Mesh(bowlGeo, bowlMat), arm = new THREE.Mesh(bowlGeo, bowlMat);
  arm.scale.set(0.35, 2.2, 0.35); arm.position.set(-nx * 0.1, -0.28, -nz * 0.1);
  const f = flame(0.95, 1.5); f.position.set(nx * 0.1, 0.04, nz * 0.1);
  g.add(bowl, arm, f); g.position.set(x, y, z);
  dress(g, "torch", [bowl, arm], (m) => { m.position.y = -1.02; m.rotation.y = Math.atan2(nx, nz); });
  return g;
}

// ---------- dust and sparks hanging in the air ----------
export function motes(count = 130) {
  const box = new THREE.Vector3(26, 6, 22), p = new Float32Array(count * 3), s = new Float32Array(count);
  for (let i = 0; i < count; i++) { p.set([Math.random() * box.x, Math.random() * box.y, Math.random() * box.z], i * 3); s[i] = Math.random(); }
  const geo = new THREE.BufferGeometry();
  geo.setAttribute("position", new THREE.BufferAttribute(p, 3)); geo.setAttribute("seed", new THREE.BufferAttribute(s, 1));
  const mat = new THREE.ShaderMaterial({
    uniforms: { uTime: lookTime, uAt: { value: new THREE.Vector3() }, uBox: { value: box }, uPx: { value: 1 } },
    transparent: true, depthWrite: false, blending: THREE.AdditiveBlending,
    vertexShader: `attribute float seed; varying float vA; varying float vHot; uniform float uTime, uPx; uniform vec3 uAt, uBox;
      void main() {
        vec3 q = position + vec3(sin(uTime * 0.21 + seed * 40.0) * 1.4, uTime * (0.12 + seed * 0.25), cos(uTime * 0.17 + seed * 23.0) * 1.4);
        q = mod(q - uAt, uBox) + uAt - uBox * vec3(0.5, 0.0, 0.5);
        vHot = step(0.8, seed);
        vA = (0.35 + 0.65 * sin(uTime * (0.7 + seed) + seed * 50.0)) * smoothstep(0.0, 0.8, q.y) * (1.0 - smoothstep(3.5, 6.0, q.y));
        vec4 mv = viewMatrix * vec4(q, 1.0);
        gl_PointSize = uPx * mix(26.0, 44.0, fract(seed * 7.0)) / -mv.z;
        gl_Position = projectionMatrix * mv;
      }`,
    fragmentShader: `varying float vA; varying float vHot;
      void main() {
        float d = length(gl_PointCoord - 0.5) * 2.0, a = max(0.0, 1.0 - d); a *= a * max(vA, 0.0);
        gl_FragColor = vec4(mix(vec3(0.5, 0.47, 0.42) * 0.55, vec3(1.6, 0.55, 0.14), vHot) * a, a);
      }`,
  });
  const pts = new THREE.Points(geo, mat);
  pts.frustumCulled = false; pts.renderOrder = 4;
  return pts;
}

// ---------- the final picture ----------
// Added to the end of three's own output step, so it costs no extra pass: cool shadows, a little
// more contrast and color, and a fine grain that stops dark gradients from banding.
export function grade(outputPass) {
  const m = outputPass.material, end = m.fragmentShader.lastIndexOf("}");
  m.fragmentShader = `${m.fragmentShader.slice(0, end)}
    vec3 c = clamp(gl_FragColor.rgb, 0.0, 1.0);
    float l = dot(c, vec3(0.2126, 0.7152, 0.0722));
    c = mix(c, c * c * (3.0 - 2.0 * c), 0.16);
    c = mix(vec3(dot(c, vec3(0.2126, 0.7152, 0.0722))), c, 1.07);
    c += vec3(0.002, 0.006, 0.016) * (1.0 - smoothstep(0.0, 0.4, l));
    float edge = smoothstep(0.28, 0.75, length(vUv - 0.5));
    c *= 1.0 - 0.06 * edge;
    c += (fract(sin(dot(gl_FragCoord.xy, vec2(12.9898, 78.233))) * 43758.5453) - 0.5) / 255.0;
    gl_FragColor.rgb = clamp(c, 0.0, 1.0);
  }`;
}
