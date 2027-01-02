import * as THREE from "three";
import { Avatar, ensureModels, keysForHero } from "../game/models.js";
import { textures } from "../game/textures.js";
import { CLASSES } from "../data/classes.js";
import { emitClassCast } from "../game/class-vfx.js";
import { disposeObject } from "../game/dispose.js";

// Small turning 3D view of one hero, used on the hero select screen.
// One renderer is reused for the whole session (phones only allow a few WebGL contexts).
export class HeroPreview {
  constructor() {
    this.canvas = document.createElement("canvas");
    this.canvas.className = "hero-preview";
    this.renderer = new THREE.WebGLRenderer({ canvas: this.canvas, antialias: true, alpha: true });
    this.renderer.setPixelRatio(Math.min(devicePixelRatio || 1, 1.5));
    this.renderer.outputColorSpace = THREE.SRGBColorSpace;
    this.renderer.toneMapping = THREE.ACESFilmicToneMapping;
    this.renderer.toneMappingExposure = 1.1;
    this.scene = new THREE.Scene();
    this.scene.add(new THREE.HemisphereLight(0xa8bce3, 0x493027, 1.2));
    const key = new THREE.DirectionalLight(0xffe0c0, 2.1); key.position.set(2, 4, 4); this.scene.add(key);
    const rim = new THREE.PointLight(0x91b6ff, 24, 10, 1.4); rim.position.set(-2, 2.5, -2); this.scene.add(rim);
    const disc = new THREE.Mesh(new THREE.CylinderGeometry(1.3, 1.4, 0.12, 40), new THREE.MeshStandardMaterial({ map: textures().floor.map, normalMap: textures().floor.normalMap, color: 0x8a827a, roughness: 0.9 }));
    disc.position.y = -0.06; this.scene.add(disc);
    this.camera = new THREE.PerspectiveCamera(32, 1, 0.1, 50);
    this.spin = 0.4; this.drag = null;
    this.effects = [];
    this.castFx = { magic: { scale: 1 }, add: (mesh, life, update) => {
      this.scene.add(mesh); this.effects.push({ mesh, life, max: life, update });
    } };
    this.canvas.addEventListener("pointerdown", (e) => { this.drag = e.clientX; this.canvas.setPointerCapture(e.pointerId); });
    this.canvas.addEventListener("pointermove", (e) => { if (this.drag !== null) { this.spin += (e.clientX - this.drag) * 0.012; this.drag = e.clientX; this.lastDrag = performance.now(); } });
    const up = () => { this.drag = null; };
    this.canvas.addEventListener("pointerup", up); this.canvas.addEventListener("pointercancel", up);
  }

  // Put the canvas into `host` and show a hero.
  show(host, classId) {
    host.appendChild(this.canvas);
    if (this.classId !== classId) {
      this.clearEffects();
      this.avatar?.dispose();
      this.avatar = new Avatar(`player_${classId}`, 1.85);
      this.scene.add(this.avatar.root);
      this.classId = classId;
      this.attackT = 1.2;
      ensureModels(keysForHero(classId)).catch(() => {});
    }
    const h = this.avatar.height;
    this.camera.position.set(0, h * 0.62, h * 2.15);
    this.camera.lookAt(0, h * 0.5, 0);
    if (!this.running) { this.running = true; this.lastDraw = 0; this.loop(); }
  }

  loop() {
    if (!this.canvas.isConnected) { this.running = false; this.clearEffects(); return; } // screen closed
    const now = performance.now();
    // The slowly rotating selection view needs fewer frames. Dragging stays responsive.
    if (this.lastDraw && now - this.lastDraw < (this.drag === null ? 32 : 15)) {
      requestAnimationFrame(() => this.loop()); return;
    }
    const dt = Math.min(this.lastDraw ? (now - this.lastDraw) / 1000 : 0, 0.05);
    this.lastDraw = now;
    const w = this.canvas.clientWidth, h = this.canvas.clientHeight;
    const pr = Math.min(devicePixelRatio || 1, 1.5, Math.sqrt(1_200_000 / Math.max(1, w * h)));
    const sizeKey = [w, h, pr].join("/");
    if (w && h && this.sizeKey !== sizeKey) {
      this.sizeKey = sizeKey;
      this.renderer.setPixelRatio(pr);
      this.renderer.setSize(w, h, false);
      this.camera.aspect = w / h; this.camera.updateProjectionMatrix();
    }
    if (this.drag === null && performance.now() - (this.lastDrag || 0) > 1500) this.spin += dt * 0.5;
    this.avatar.root.rotation.y = this.spin;
    if ((this.attackT -= dt) <= 0) {
      const swing = this.avatar.attack("attack", 0.35);
      emitClassCast(this.castFx, { classId: this.classId, abilityId: CLASSES[this.classId].basic,
        origin: this.avatar.root.position, direction: { x: Math.sin(this.spin), z: Math.cos(this.spin) }, wind: swing?.strikeIn });
      this.attackT = 3;
    }
    for (let i = this.effects.length - 1; i >= 0; i--) {
      const e = this.effects[i]; e.life -= dt;
      if (e.life <= 0) { disposeObject(e.mesh); this.effects.splice(i, 1); }
      else e.update(e, e.life / e.max);
    }
    this.avatar.update(dt, false);
    this.renderer.render(this.scene, this.camera);
    requestAnimationFrame(() => this.loop());
  }

  clearEffects() { for (const e of this.effects) disposeObject(e.mesh); this.effects = []; }
}

