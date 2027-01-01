// Controller support (Xbox, PlayStation, Backbone and similar pads with the browser's "standard" layout).
//
// In a fight                                   In menus
//   Left stick      move                         D-pad / left stick   move the highlight
//   X or RT         attack (hold)                A                    choose
//   Y / B / RB      abilities 1, 2, 3            B                    back
//   LT              legendary skill              LB / RB              previous / next tab
//   LB              Jester: play a card          Right stick          scroll
//   A               interact
//   D-pad ← / →     health / MP potion
//   D-pad ↑ or View big map
//   Menu            pause
import { legendarySkill } from "../game/progression.js";

export const BTN = { A: 0, B: 1, X: 2, Y: 3, LB: 4, RB: 5, LT: 6, RT: 7, VIEW: 8, MENU: 9, UP: 12, DOWN: 13, LEFT: 14, RIGHT: 15 };
const DEAD = 0.18, REPEAT_FIRST = 0.38, REPEAT = 0.13;

// Stick to movement: nothing inside the dead zone, then a smooth ramp so slow walking still works.
export function stick(x = 0, y = 0) {
  const l = Math.hypot(x, y);
  if (l < DEAD) return { x: 0, z: 0 };
  const m = Math.min(1, (l - DEAD) / (0.95 - DEAD));
  return { x: (x / l) * m, z: (y / l) * m };
}

// The best box to move to from `from` in a direction: near along that direction, and not far off to the side.
export function nextBox(from, boxes, dx, dy) {
  const cx = (b) => b.x + b.w / 2, cy = (b) => b.y + b.h / 2;
  let best = -1, score = Infinity;
  boxes.forEach((b, i) => {
    if (b === from) return;
    const ox = cx(b) - cx(from), oy = cy(b) - cy(from);
    const along = ox * dx + oy * dy;
    if (along <= 4) return;
    // Sideways distance counts from the edges, so a wide button below a small one is "straight down".
    const side = dx ? Math.max(0, Math.abs(oy) - (b.h + from.h) / 2) : Math.max(0, Math.abs(ox) - (b.w + from.w) / 2);
    const centre = dx ? Math.abs(oy) : Math.abs(ox);
    if (dx && side > 0 && centre > along) return; // left/right shouldn't jump to a row above or below
    const s = along + side * 3 + centre * 0.15;
    if (s < score) { score = s; best = i; }
  });
  return best;
}

export class GamepadInput {
  constructor(game, hud, menus) {
    this.game = game; this.hud = hud; this.menus = menus;
    this.prev = []; this.holdDir = null; this.holdT = 0; this.last = 0; this.running = false;
    this.layoutVersion = 0;
    window.addEventListener("resize", () => { this.layoutVersion++; });
    window.addEventListener("gamepadconnected", () => { this.hud.toast("Controller connected"); this.start(); });
    window.addEventListener("gamepaddisconnected", () => {
      if (this.pad()) return;
      this.hud.padMove = null; this.hud.padAttack = false; this.prev = [];
      this.clearFocus();
      if (this.game.char && !this.menus.open && !this.game.player?.dead) this.menus.openPause(); // batteries died mid-fight
    });
    if (this.pad()) this.start();
  }

  pad() { try { return [...(navigator.getGamepads?.() || [])].find((p) => p?.connected && p.mapping === "standard") || null; } catch { return null; } }

  start() {
    if (this.running) return;
    this.running = true;
    const loop = (t) => {
      const p = this.pad();
      if (!p) { this.running = false; return; }
      const dt = Math.min(0.1, (t - this.last) / 1000 || 0); this.last = t;
      this.step(p, dt);
      requestAnimationFrame(loop);
    };
    requestAnimationFrame(loop);
  }

  step(p, dt) {
    const down = p.buttons.map((b) => b.pressed || b.value > 0.5);
    const hit = (i) => down[i] && !this.prev[i];
    const inMenu = this.menus.open;
    if (inMenu) { this.hud.padMove = null; this.hud.padAttack = false; this.menu(p, down, hit, dt); }
    else if (this.game.char) {
      this.clearFocus();
      // A button still held from the menu must not swing the moment the menu closes.
      if (this.wasMenu) this.ignore = down.slice();
      this.ignore = this.ignore?.map((on, i) => on && down[i]);
      this.fight(p, down.map((on, i) => on && !this.ignore?.[i]), hit);
    }
    this.wasMenu = inMenu;
    this.prev = down;
  }

  fight(p, down, hit) {
    const g = this.game, s = stick(p.axes[0], p.axes[1]);
    this.hud.padMove = s.x || s.z ? s : null;
    this.hud.padAttack = !!(down[BTN.X] || down[BTN.RT]);
    if (hit(BTN.X) || hit(BTN.RT)) g.queueBasic();
    const cast = (id) => { if (id) g.queueAbility(id); };
    if (hit(BTN.Y)) cast(g.char.slots[0]);
    if (hit(BTN.B)) cast(g.char.slots[1]);
    if (hit(BTN.RB)) cast(g.char.slots[2]);
    if (hit(BTN.LT)) cast(legendarySkill(g.char));
    if (hit(BTN.LB)) g.playCard();
    if (hit(BTN.LEFT)) g.usePotion("hp");
    if (hit(BTN.RIGHT)) g.usePotion("mp");
    if (hit(BTN.UP) || hit(BTN.VIEW)) this.hud.toggleBigMap();
    if (hit(BTN.MENU)) { if (!g.player?.dead) this.menus.openPause(); }
    else if (hit(BTN.A)) g.interact();
  }

  // ---------------- menus ----------------
  items() {
    // Anything that adds or removes buttons without a full redraw must raise menus.revision.
    const key = `${this.menus.revision}|${this.layoutVersion}`;
    if (this.itemKey === key) return this.cachedItems;
    this.itemKey = key;
    this.menuBody = this.menus.root.querySelector(".panel-body");
    return this.cachedItems = [...this.menus.root.querySelectorAll("[data-pad], select")].filter((el) => {
      if (el.disabled) return false;
      const r = el.getBoundingClientRect();
      return r.width > 0 && r.height > 0;
    });
  }
  // Menus redraw themselves after every tap, so remember what was highlighted by its data, not the element.
  sign(el) { return `${el.id}|${JSON.stringify({ ...el.dataset })}`; }
  box(el) { const r = el.getBoundingClientRect(); return { x: r.left, y: r.top, w: r.width, h: r.height }; }
  clearFocus() { if (this.el) { this.el.classList.remove("pad-focus"); this.el = null; this.key = null; this.at = null; } }

  focus(el, scroll = true) {
    this.el?.classList.remove("pad-focus");
    this.el = el; this.key = this.sign(el);
    el.classList.add("pad-focus");
    if (scroll) el.scrollIntoView({ block: "nearest", inline: "nearest" });
    this.at = this.box(el);
  }

  // The highlighted element, found again after a redraw. A new screen starts on its main button.
  current(items) {
    if (this.el && items.includes(this.el)) return this.el;
    if (!items.length) { this.el = null; return null; }
    const screen = this.menus.screenKey;
    const same = this.key && items.find((el) => this.sign(el) === this.key);
    let el = same;
    if (!el && this.at && screen && screen === this.screen) {
      const d = (e) => { const b = this.box(e); return Math.hypot(b.x + b.w / 2 - this.at.x - this.at.w / 2, b.y + b.h / 2 - this.at.y - this.at.h / 2); };
      el = items.reduce((a, b) => (d(b) < d(a) ? b : a));
    }
    // In a "sure?" box start on the safe answer, and never start on Quit.
    el ||= items.find((e) => e.dataset.act === "no") || items.find((e) => e.matches(".btn.primary"))
      || items.find((e) => !e.matches(".x, .tab, [data-act=quit]")) || items[0];
    this.screen = screen;
    this.focus(el, false);
    return el;
  }

  menu(p, down, hit, dt) {
    const items = this.items(), cur = this.current(items);
    const body = this.menuBody;
    const ry = p.axes[3] || 0;
    if (body && Math.abs(ry) > DEAD) body.scrollTop += ry * 900 * dt;
    if (!cur) return;

    const s = stick(p.axes[0], p.axes[1]);
    let dir = down[BTN.UP] ? "u" : down[BTN.DOWN] ? "d" : down[BTN.LEFT] ? "l" : down[BTN.RIGHT] ? "r" : null;
    if (!dir && Math.hypot(s.x, s.z) > 0.5) dir = Math.abs(s.x) > Math.abs(s.z) ? (s.x < 0 ? "l" : "r") : s.z < 0 ? "u" : "d";
    let move = false;
    if (dir !== this.holdDir) { this.holdDir = dir; this.holdT = REPEAT_FIRST; move = !!dir; }
    else if (dir && (this.holdT -= dt) <= 0) { this.holdT = REPEAT; move = true; }
    if (move) this.go(items, cur, dir);

    if (hit(BTN.A)) { if (cur.tagName === "SELECT") this.pick(cur, 1); else cur.dispatchEvent(new MouseEvent("click", { bubbles: true, cancelable: true })); }
    else if (hit(BTN.B)) this.menus.back();
    else if (hit(BTN.MENU)) { if (this.menus.closable) this.menus.close(); }
    else if (hit(BTN.LB) || hit(BTN.RB)) {
      const tabs = items.filter((e) => e.matches(".tab")), on = tabs.findIndex((e) => e.matches(".on"));
      if (tabs.length) tabs[(on + (hit(BTN.RB) ? 1 : -1) + tabs.length) % tabs.length].click();
    }
  }

  go(items, cur, dir) {
    if (cur.tagName === "SELECT" && (dir === "l" || dir === "r")) { this.pick(cur, dir === "r" ? 1 : -1); return; }
    const [dx, dy] = { u: [0, -1], d: [0, 1], l: [-1, 0], r: [1, 0] }[dir];
    const boxes = items.map((e) => this.box(e)), i = nextBox(boxes[items.indexOf(cur)], boxes, dx, dy);
    if (i >= 0) this.focus(items[i]);
    // Nothing that way: up and down carry on to the next item in reading order, so everything can be reached.
    else if (dy) this.focus(items[(items.indexOf(cur) + dy + items.length) % items.length]);
  }

  // Drop-down lists can't be opened from a pad, so step through the choices.
  pick(sel, by) {
    const opts = [...sel.options], n = opts.length;
    for (let k = 1; k <= n; k++) {
      const j = (((sel.selectedIndex + by * k) % n) + n) % n;
      if (!opts[j].disabled) { sel.selectedIndex = j; sel.dispatchEvent(new Event("change", { bubbles: true })); return; }
    }
  }
}
