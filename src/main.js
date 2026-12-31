import "@fontsource/cinzel/600.css";
import "@fontsource/cinzel/800.css";
import "@fontsource/inter/400.css";
import "@fontsource/inter/600.css";
import "@fontsource/inter/700.css";
import { Game } from "./game/game.js";
import { Hud } from "./ui/hud.js";
import { Menus } from "./ui/menus.js";
import { GamepadInput } from "./ui/gamepad.js";
import { loadModels, ensureModels, keysForHero, Avatar } from "./game/models.js";
import { CLOTH } from "./game/cloth.js";
import { learn, equipItem } from "./game/progression.js";
import { unlockAll } from "./game/feats.js";
import { loadSave } from "./game/save.js";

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

// Only the model manifest is needed before the title screen. Heroes and floor enemies
// load on demand so startup does not fetch every GLB. Dismiss the splash once the
// title is ready, after a brief minimum show so a fast load doesn't flash it.
const splashShownAt = performance.now();
menus.openLoading();
loadModels((done, total) => menus.setLoading(done, total)).finally(() => {
  menus.openTitle();
  const save = loadSave();
  if (save?.char?.classId) ensureModels(keysForHero(save.char.classId)).catch(() => {});
  const wait = Math.max(0, 1200 - (performance.now() - splashShownAt));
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
