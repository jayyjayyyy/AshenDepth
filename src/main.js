import "@fontsource/cinzel/600.css";
import "@fontsource/cinzel/800.css";
import "@fontsource/inter/400.css";
import "@fontsource/inter/600.css";
import "@fontsource/inter/700.css";
import { Game } from "./game/game.js";
import { Hud } from "./ui/hud.js";
import { Menus } from "./ui/menus.js";
import { GamepadInput } from "./ui/gamepad.js";
import { loadModels, ensureModels, Avatar } from "./game/models.js";
import { heroPreload } from "./game/hero-preload.js";
import { CLOTH } from "./game/cloth.js";
import { learn, equipItem } from "./game/progression.js";
import { unlockAll } from "./game/feats.js";

const hud = new Hud();
const game = new Game(document.getElementById("view"), hud);
const menus = new Menus(game, hud);
hud.bind(game, menus);
new GamepadInput(game, hud, menus);

// Pause when the app goes to the background.
document.addEventListener("visibilitychange", () => {
  if (document.hidden && game.char && !menus.open && !game.player?.dead) menus.openPause();
});
document.addEventListener("contextmenu", (e) => e.preventDefault());

// Show the title quickly while character models load in the background.
const splashShownAt = performance.now();
menus.openLoading();
loadModels((done, total) => menus.setLoading(done, total)).finally(() => {
  menus.openTitle();
  heroPreload.start().catch(() => {});
  const wait = Math.max(0, 300 - (performance.now() - splashShownAt));
  setTimeout(() => window.__dismissAnimatedSplash?.(), wait);
});

// Android Back button: MainActivity calls this. Close the open menu, or pause the game.
window.__onBack = () => menus.back();

// Handy for testing from the browser console.
window.__game = game;
window.__menus = menus;
window.__learn = learn;
window.__equip = equipItem;
window.__unlockAll = unlockAll; // testing: unlock every hero
window.__cloth = { keys: Object.keys(CLOTH), make: async (k) => { await ensureModels([k]); const a = new Avatar(k, 1.8), n = a.cloth?.panels.length || 0; a.dispose(); return n; } };

// Web version: cache the game so it works offline and can be installed to the home screen.
// (The Android app already has everything built in, so it skips this.)
if ("serviceWorker" in navigator && location.protocol === "https:" && !window.Capacitor?.isNativePlatform?.()) {
  window.addEventListener("load", () => navigator.serviceWorker.register("./sw.js").catch(() => {}));
}
