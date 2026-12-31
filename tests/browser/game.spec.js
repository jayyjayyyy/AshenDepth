import { readdirSync } from "node:fs";
import { test, expect } from "@playwright/test";
import { CLASS_ORDER } from "../../src/data/classes.js";

// Everything the game complains about: script errors, console errors, files that didn't load,
// and models that fell back to a stand-in.
let problems;
test.beforeEach(async ({ page }) => {
  problems = [];
  page.on("pageerror", (e) => problems.push(`script error: ${e.message}`));
  page.on("console", (m) => {
    if (m.type() === "error" || /failed to load|preview failed/i.test(m.text())) problems.push(m.text());
  });
  page.on("response", (r) => { if (r.status() >= 400) problems.push(`${r.status()} ${r.url()}`); });
  await page.addInitScript(() => {
    // Same dungeon every time. Low graphics, because these machines have no graphics card.
    let s = 12345;
    Math.random = () => { s = (s * 16807) % 2147483647; return s / 2147483647; };
    localStorage.setItem("ashen-depths-guide-v1", "1");
    localStorage.setItem("ashen-depths-gfx", "low");
  });
});
test.afterEach(() => { expect(problems).toEqual([]); });

async function openGame(page) {
  await page.goto("/");
  await expect(page.locator("[data-act=new]")).toBeVisible();
  await expect(page.locator("#animated-splash")).toHaveCount(0);
}

async function start(page, hero, floor = 1) {
  await page.evaluate(() => window.__unlockAll());
  await page.locator("[data-act=new]").click();
  await page.locator(`[data-hero=${hero}]`).click();
  await page.locator("[data-act=go]").click();
  await page.waitForFunction(() => window.__game.level && !window.__game.paused);
  if (floor !== 1) await page.evaluate((n) => window.__game.enterFloor(n), floor);
}

// How much is drawn in the 3D view: average brightness and how much it varies. A black or blank
// screen has almost no variation. Drawn and read in one go, before the browser clears it.
const look = (page) => page.evaluate(() => {
  const g = window.__game, c = document.createElement("canvas");
  c.width = 160; c.height = 80;
  g.renderer.render(g.scene, g.camera);
  const x = c.getContext("2d");
  x.drawImage(g.renderer.domElement, 0, 0, 160, 80);
  const d = x.getImageData(0, 0, 160, 80).data, v = [];
  for (let i = 0; i < d.length; i += 4) v.push((d[i] + d[i + 1] + d[i + 2]) / 3);
  const mean = v.reduce((a, b) => a + b, 0) / v.length;
  return { mean, spread: Math.sqrt(v.reduce((a, b) => a + (b - mean) ** 2, 0) / v.length) };
});

test("title screen", async ({ page }) => {
  await openGame(page);
  await expect(page.locator("#screen")).toHaveScreenshot("title.png");
});

test("hero select", async ({ page }) => {
  await openGame(page);
  await page.locator("[data-act=new]").click();
  await expect(page.locator(".hero-panel")).toBeVisible();
  // The turning 3D hero is covered up; everything around it is compared.
  await expect(page.locator("#screen")).toHaveScreenshot("hero-select.png", { mask: [page.locator("#hero-view")] });
});

test("pause menu", async ({ page }) => {
  await openGame(page);
  await start(page, "samurai");
  await page.evaluate(() => { window.__menus.openPause("skills"); });
  await expect(page.locator("#screen .panel")).toHaveScreenshot("pause-skills.png");
  for (const tab of ["gear", "char", "codex"]) {
    await page.locator(`[data-tab=${tab}]`).click();
    await expect(page.locator("#screen .panel-body")).not.toBeEmpty();
  }
});

for (const hero of CLASS_ORDER) {
  test(`${hero} can start a run`, async ({ page }) => {
    await openGame(page);
    await start(page, hero);
    await expect(page.locator("#hud")).toBeVisible();
    await page.waitForLoadState("networkidle");
    await page.evaluate(() => { window.__game.player.invuln = 1e9; });
    const before = await page.evaluate(() => window.__game.time);
    await page.keyboard.down("Space");
    await page.waitForFunction((t) => window.__game.time > t + 1, before);   // the game keeps running
    await page.keyboard.up("Space");
    const seen = await look(page);
    expect(seen.spread, "the 3D view is blank").toBeGreaterThan(3);
    expect(await page.evaluate(() => !!window.__game.char)).toBe(true);
  });
}

// A few floors on: the first rest area, and floors with later bosses and hazards.
for (const floor of [5, 9, 16]) {
  test(`floor ${floor} loads and draws`, async ({ page }) => {
    await openGame(page);
    await start(page, "samurai", floor);
    await page.waitForLoadState("networkidle");
    await page.evaluate(() => { window.__game.player.invuln = 1e9; });
    const before = await page.evaluate(() => window.__game.time);
    await page.waitForFunction((t) => window.__game.time > t + 1, before);
    expect((await look(page)).spread, "the 3D view is blank").toBeGreaterThan(3);
    expect(await page.evaluate(() => window.__game.floor)).toBe(floor);
  });
}

test("every model file loads", async ({ page }) => {
  await openGame(page);
  const bad = await page.evaluate(async (props) => {
    const m = await (await fetch("models/manifest.json")).json(), out = [];
    for (const f of new Set([...Object.values(m.models), ...Object.values(m.weapons), ...props.map((n) => `props/${n}`)])) {
      const r = await fetch(`models/${f}`);
      const head = new Uint8Array((await r.arrayBuffer()).slice(0, 4));
      if (!r.ok || String.fromCharCode(...head) !== "glTF") out.push(f);
    }
    return out;
  }, readdirSync("public/models/props"));
  expect(bad).toEqual([]);
});

// Screens that once ran off a sideways phone or covered their own list.
test("death screen fits without scrolling", async ({ page }) => {
  await openGame(page);
  await start(page, "mage");
  await page.evaluate(() => {
    Object.assign(window.__game.char.run, { killer: "Skeleton Knight", time: 3725, kills: 212, minis: 4, bosses: 3, bestStreak: 41, dmgDealt: 48210, dmgTaken: 3120, biggestHit: 812, gold: 2210, embers: 388, potions: 9, secrets: 2, shrines: 3, trials: 1 });
    window.__menus.openDeath(window.__game);
  });
  await expect(page.locator(".killer")).toContainText("Skeleton Knight");
  for (const part of [".death h1", "[data-act=title]", ".run-summary"]) await expect(page.locator(part)).toBeInViewport({ ratio: 1 });
});

test("gear: compare, go back, equip", async ({ page }) => {
  await openGame(page);
  await start(page, "mage");
  await page.evaluate(() => {
    const c = window.__game.char, ring = (id, stats, more) => ({ id, slot: "accessory", rarity: "rare", name: id, stats, value: 50, floor: 1, ...more });
    c.equipment.accessory = ring("old", { atk: 3 });
    c.inventory = [ring("up", { atk: 5 }), ring("down", { atk: 1 }), ring("trade", { atk: 1, hp: 20 })];
    window.__menus.openPause("gear");
  });
  const item = (id) => page.locator(`[data-item="${id}"]`);
  await expect(item("up").locator(".arrow")).toHaveText("▲");
  await expect(item("down").locator(".arrow")).toHaveText("▼");
  await expect(item("trade").locator(".arrow")).toHaveCount(0);
  await item("up").click();
  await expect(page.locator(".side")).toContainText("old");
  await expect(page.locator(".side .better")).toContainText("+2 ATK");
  await item("up").click();                                   // tap again: back to the overview
  await expect(page.locator(".stat-chips")).toBeVisible();
  await item("up").click();
  await page.locator("[data-act=equip]").click();
  expect(await page.evaluate(() => window.__game.char.equipment.accessory.id)).toBe("up");
  // Losing a summon isn't "better", whatever the numbers say.
  await page.evaluate(() => { const c = window.__game.char; c.equipment.accessory.summon = "bonehound"; c.inventory[0].stats = { atk: 99 }; window.__menus.openPause("gear"); });
  await expect(page.locator("[data-item]").first().locator(".arrow")).toHaveCount(0);
});

// Saved run on a sideways phone: everything on the title screen shows, and a new run asks before deleting it.
test("a new run can't delete the saved one by accident", async ({ page }) => {
  await openGame(page);
  await start(page, "mage", 7);
  await page.evaluate(() => { const g = window.__game; g.clearFloor(); g.char = null; window.__menus.openTitle(); });
  for (const size of [{ width: 844, height: 390 }, { width: 640, height: 340 }, { width: 390, height: 844 }]) {
    await page.setViewportSize(size);
    for (const part of [".logo", "[data-act=continue]", "[data-act=new]", "[data-act=backup]", ".empty-note"]) await expect(page.locator(part)).toBeInViewport({ ratio: 1 });
  }
  const saved = () => page.evaluate(() => JSON.parse(localStorage.getItem("ashen-depths-floor-save"))?.char);
  await page.locator("[data-act=new]").click();
  await page.locator("[data-act=go]").click();
  await expect(page.locator("#screen")).toContainText("Mage, level 1, floor 7");
  await page.locator("[data-act=no]").click();
  expect((await saved()).floor).toBe(7);
  await page.locator("[data-act=go]").click();
  await page.locator("[data-act=yes]").click();
  await page.waitForFunction(() => window.__game.level && !window.__game.paused);
  expect((await saved()).floor).toBe(1);
});

test("boss win: both banners show, clear of the health box and the pop-ups", async ({ page }) => {
  await openGame(page);
  await start(page, "samurai", 3);
  await page.evaluate(() => {
    const g = window.__game, seen = (window.__seen = []), show = g.ui.showBanner.bind(g.ui);
    g.ui.clearBanners();
    g.ui.showBanner = (t, s) => { seen.push(t); show(t, s); };
    g.player.invuln = 1e9;
    g.hitEnemy(g.boss, 1e7);
  });
  await expect(page.locator("#banner.show")).toContainText("defeated!");
  const box = (s) => page.locator(s).boundingBox();
  const banner = await box("#banner"), stats = await box(".stat-panel"), toasts = await box("#toasts");
  expect(banner.x).toBeGreaterThanOrEqual(stats.x + stats.width);
  expect(toasts.y).toBeGreaterThan(banner.y + banner.height);
  await page.locator("[data-relic]").first().click();
  await page.waitForFunction(() => window.__seen.some((t) => /^Level \d/.test(t)));
  expect(await page.evaluate(() => window.__seen[0])).toContain("defeated!");
});

test("upright phone: a boss fight's bars and buttons don't cover each other", async ({ page }) => {
  await page.setViewportSize({ width: 390, height: 844 });
  await openGame(page);
  await start(page, "deathknight", 3);
  await page.evaluate(() => {
    const g = window.__game;
    document.querySelector(".ability.legend").classList.remove("none");
    g.player.invuln = 1e9;
    g.ui.setBoss(g.boss); g.ui.setInteract("Descend to floor 4"); g.ui.toast("Achievement: Boss Slayer");
    g.paused = true;
    document.querySelector("#hud-streak").classList.remove("hidden");
  });
  const box = (s) => page.locator(s).boundingBox(), apart = (a, b) => a.x + a.width <= b.x || b.x + b.width <= a.x || a.y + a.height <= b.y || b.y + b.height <= a.y;
  const bar = await box("#boss-bar"), act = await box("#btn-interact"), pop = await box("#toasts");
  expect(apart(bar, await box(".stat-panel")) && apart(bar, await box("#minimap")), "boss bar covers something").toBe(true);
  for (const b of await page.locator("#controls button:visible").all()) {
    const c = await b.boundingBox(), name = await b.getAttribute("aria-label");
    expect(apart(act, c), `Descend overlaps ${name}`).toBe(true);
    expect(apart(pop, c), `pop-up overlaps ${name}`).toBe(true);
  }
  expect(apart(act, pop)).toBe(true);
});

test("cloth: capes swing, settle, and never stretch or break", async ({ page }) => {
  await openGame(page);
  await start(page, "deathknight");
  const r = await page.evaluate(() => {
    const g = window.__game, a = g.player.avatar, c = a.cloth, dt = 1 / 60;
    g.paused = true; // drive it by hand
    const look = () => {
      let drift = 0, stretch = 0, lag = 0, n = 0, ok = true;
      for (const S of c.panels) {
        for (let j = 0; j < S.n; j++) if (S.bone[j]) {
          const d = Math.hypot(S.x[j * 3] - S.goal[j * 3], S.x[j * 3 + 1] - S.goal[j * 3 + 1], S.x[j * 3 + 2] - S.goal[j * 3 + 2]);
          ok &&= Number.isFinite(d) && Number.isFinite(S.bone[j].quaternion.w); drift = Math.max(drift, d / a.height);
          if (j % S.p.rows === S.p.rows - 1) { lag += (a.root.position.z - S.x[j * 3 + 2]) / a.height; n++; } // how far the hem trails him
        }
        for (const [p, q, len] of S.links) stretch = Math.max(stretch, Math.hypot(S.x[p * 3] - S.x[q * 3], S.x[p * 3 + 1] - S.x[q * 3 + 1], S.x[p * 3 + 2] - S.x[q * 3 + 2]) / (len * c.size()));
      }
      return { drift, stretch, lag: lag / n, ok };
    };
    const go = (n, v, step = dt) => { for (let i = 0; i < n; i++) { a.root.position.z += v * step; a.update(step, v !== 0); } return look(); };
    a.root.rotation.y = 0; go(120, 0); const still = look(), run = go(40, 6), stop = go(6, 0), rest = go(240, 0);
    const slow = go(60, 6, 0.1);           // a very slow phone
    a.root.position.x += 9; go(1, 0); const blink = look(); // teleport
    return { still, run, stop, rest, slow, blink, panels: c.panels.length };
  });
  test.info().annotations.push({ type: "cloth", description: JSON.stringify(r) });
  for (const k of ["still", "run", "stop", "rest", "slow", "blink"]) expect(r[k].ok, k).toBe(true);
  expect(r.run.lag).toBeGreaterThan(r.still.lag + 0.05);  // it streams behind
  expect(r.stop.lag).toBeLessThan(r.run.lag - 0.1);       // swings on when he stops
  expect(r.rest.drift).toBeLessThan(0.35);                // and hangs near him again
  expect(r.run.stretch).toBeLessThan(2);
  expect(r.blink.drift).toBeLessThan(0.1);                // no streak across the room
});

test("every character with cloth gets it", async ({ page }) => {
  await openGame(page);
  const missing = await page.evaluate(async () => {
    const out = [], { keys, make } = window.__cloth;
    for (const k of keys) if (!(await make(k))) out.push(k);
    return out;
  });
  expect(missing).toEqual([]);
});

// A shader mistake only shows up when it is drawn (afterEach fails on any console error).
test("every danger zone draws, for foes and for the player", async ({ page }) => {
  await openGame(page);
  await page.evaluate(() => { window.__menus.openClassSelect("mage"); window.__menus.root.querySelector("[data-act=go]").click(); });
  await page.waitForFunction(() => window.__game.level && !window.__game.paused);
  const drawn = await page.evaluate(() => {
    const g = window.__game, p = g.player.pos, n = g.fx.items.length;
    g.fx.telegraph(p, 4, 5); g.fx.telegraph(p, 4, 5, 0x8fdcff, { foe: false });
    g.fx.lineTelegraph(p, 1, 0, 6, 2, 5); g.fx.coneTelegraph(p, 0, 6, 70, 5); g.fx.pool(p, 3, 5, 0x8aff3a);
    return g.fx.items.length - n;
  });
  expect(drawn).toBe(5);
  await page.waitForTimeout(1500);
});
