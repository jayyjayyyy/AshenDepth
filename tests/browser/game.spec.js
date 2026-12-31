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
  if (hero !== (await page.locator("#hero-pick").inputValue())) await page.locator("#hero-pick").selectOption(hero);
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
  const bad = await page.evaluate(async () => {
    const m = await (await fetch("models/manifest.json")).json(), out = [];
    for (const f of new Set([...Object.values(m.models), ...Object.values(m.weapons)])) {
      const r = await fetch(`models/${f}`);
      const head = new Uint8Array((await r.arrayBuffer()).slice(0, 4));
      if (!r.ok || String.fromCharCode(...head) !== "glTF") out.push(f);
    }
    return out;
  });
  expect(bad).toEqual([]);
});
