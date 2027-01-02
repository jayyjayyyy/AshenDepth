using System;
using System.IO;
using System.Linq;
using UnityEditor;
using UnityEngine;
using UnityEngine.UIElements;

// Plays the real game for a moment and photographs it, buttons and menus included, to Build/photo-*.jpg, so a build nobody
// could see is noticed here and not on a phone. Called by .github/workflows/unity.yml, without -quit and -nographics.
public static class Photo {
  public static void Take() { Setup.Prepare(); SessionState.SetBool("photo", true); Resume(); EditorApplication.EnterPlaymode(); }

  // Entering play mode only reloads the code, and runs this again, if the project asks for it. Unity 6.7 doesn't by default.
  [InitializeOnLoadMethod] static void Resume() { if (!SessionState.GetBool("photo", false)) return; ShaderUtil.allowAsyncCompilation = false; EditorApplication.update -= Safely; EditorApplication.update += Safely; }
  static void Safely() { try { Step(); } catch (Exception e) { Debug.LogException(e); EditorApplication.Exit(1); } }

  // hero: who to start a game with, or null to stay on the title screen. then: what to set up once the floor is there.
  static readonly (string name, string hero, Action<Boot> then)[] Shots = {
    ("title", null, null), ("necromancer", "necromancer", b => { Fight(b); b.game.hero.mp = 999; b.game.Use("raise_skeletons"); }), ("knight", "knight", Fight), ("boss", "mage", b => b.game.p.pos = Level.Center(b.game.map.boss) + new V(0, 5)), ("bolts", "necromancer", b => { var g = b.game; g.foes.Clear(); g.p.pos = Level.Center(g.map.boss) + new V(0, 4); }), ("slam", "knight", b => b.game.p.pos = Level.Center(b.game.map.boss) + new V(0, 5)), ("camp", "samurai", b => { b.game.Enter(5); b.game.p.pos = b.game.fire.pos + new V(1.5, 2); }), ("skills", "samurai", b => b.menus.Pause("Skills")),
    ("gear", "archer", b => { var luck = new Rng(4); foreach (var slot in Rules.Slots) foreach (var rarity in new[] { "rare", "epic", "legendary" }) b.game.hero.bag.Add(Rules.MakeItem(luck, slot, rarity, 6, "archer")); Rules.Equip(b.game.hero, b.game.hero.bag[2]); b.menus.Pause("Gear"); }) };
  static void Fight(Boot b) { var g = b.game; int i = 0; foreach (var e in g.foes.GroupBy(e => e.model).Select(k => k.First()).Take(4)) e.pos = g.p.pos + new V(i++ * 1.6 - 2.4, -2.4); }

  const int Wide = 1600, High = 720; static int shot, frames; static bool playing; static RenderTexture world, ui;
  static void Step() {
    var boot = EditorApplication.isPlaying ? UnityEngine.Object.FindAnyObjectByType<Boot>() : null; if (!boot || boot.menus == null) return;
    if (!world) { Time.captureFramerate = 30; /* the build machine draws slowly; the game should not notice */ boot.eye.targetTexture = world = new RenderTexture(Wide, High, 24); var panel = Resources.Load<PanelSettings>("Panel"); panel.targetTexture = ui = new RenderTexture(Wide, High, 24); panel.clearColor = true; panel.colorClearValue = Color.clear; }
    var (name, hero, then) = Shots[shot];
    if (!playing) { playing = true; frames = 0; if (hero != null) boot.Play(Rules.NewHero(hero)); return; }
    frames++; if (boot.game != null) boot.game.p.invuln = 9;
    if (frames == 5) then?.Invoke(boot);
    if (name == "bolts" && frames > 100) { var g = boot.game; if (g.shots.Count == 0 && frames < 118) { string[] all = { "soul_bolt", "bone_spear", "life_siphon", "wailing_spirits", "fireball", "ice_lance", "wind_blade", "knife_fan", "arrow_shot", "frost_arrow", "arcane_orb" }; for (int i = 0; i < all.Length; i++) { var e = Data.Abilities[all[i]].effects.First(x => x.type == "proj"); g.shots.Add(new Shot { mine = true, look = all[i], r = e.size, color = (uint)e.color, fx = e, dir = new V(.35, -.94), pos = g.p.pos + new V(i * 1.5 - 7.5, i % 2 * 2 - 1), speed = 2, left = 9, far = 10 }); } } }
    if (frames < 120 || name == "slam" && frames < 700 && !boot.game.shots.Any(s => s.look == "rock" && s.left < s.far * 0.8)) return; // pictures take a moment to load
    boot.eye.Render(); Color[] Read(RenderTexture from) { RenderTexture.active = from; var t = new Texture2D(Wide, High, TextureFormat.RGBA32, false); t.ReadPixels(new Rect(0, 0, Wide, High), 0, 0); RenderTexture.active = null; return t.GetPixels(); }
    var under = Read(world); var over = Read(ui); var pic = new Texture2D(Wide, High, TextureFormat.RGB24, false); pic.SetPixels(under.Select((c, i) => over[i] + c * (1 - over[i].a)).ToArray());
    Directory.CreateDirectory("Build"); File.WriteAllBytes($"Build/photo-{name}.jpg", pic.EncodeToJPG(70)); playing = false;
    Debug.Log($"Photographed {name}"); if (++shot < Shots.Length) return;
    Sheets(boot); Resources.Load<PanelSettings>("Panel").targetTexture = null; EditorApplication.Exit(0);
  }

  // Every model in the middle of its moves, a row each: standing, running twice, walking, both attacks, a slam, swinging on the run, hit, falling, down, charging, summoning.
  static void Sheets(Boot boot) {
    const int Cell = 150, Rows = 16; const float Dt = 1 / 30f; boot.Leave(); var cam = new GameObject("Sheet").AddComponent<Camera>(); cam.orthographic = true; cam.orthographicSize = 1.5f; cam.clearFlags = CameraClearFlags.SolidColor; cam.backgroundColor = new Color(.2f, .2f, .24f); cam.nearClipPlane = 0.1f; cam.farClipPlane = 15; RenderSettings.fog = false; RenderSettings.ambientLight = new Color(.5f, .5f, .55f);
    var sun = new GameObject("Sun").AddComponent<Light>(); sun.type = LightType.Directional; sun.intensity = 1.6f; sun.transform.rotation = Quaternion.Euler(35, 30, 0);
    string[] acts = { "stand", "run", "run", "walk", "attack", "attack_alt", "slam", "both", "hit", "fall", "dead", "charge", "call" }; var names = Directory.GetFiles("Assets/Resources/web/models", "*.gltf").Select(Path.GetFileNameWithoutExtension).OrderBy(n => n).ToArray(); var strip = new RenderTexture(Cell * acts.Length, Cell, 24); cam.targetTexture = strip; cam.aspect = acts.Length;
    for (int page = 0; page * Rows < names.Length; page++) {
      var rows = names.Skip(page * Rows).Take(Rows).ToArray(); var sheet = new Texture2D(strip.width, rows.Length * Cell, TextureFormat.RGB24, false); Debug.Log($"Sheet {page}: {string.Join(", ", rows)}");
      for (int r = 0; r < rows.Length; r++) {
        double far = (page * Rows + r + 1) * 60; cam.transform.SetPositionAndRotation(Space3.At(new V(0, far + 6), 2.2), Quaternion.Euler(12, 0, 0));
        for (int c = 0; c < acts.Length; c++) {
          string does = c >= acts.Length - 2 && rows[r].StartsWith("player_") ? Data.Classes[rows[r][7..]].abilities[c - acts.Length + 2] : acts[c]; // a hero shows two of its own abilities there
          var spot = new V((c - (acts.Length - 1) / 2.0) * 3, far); string act = acts[c]; bool moves = act is "run" or "walk" or "both"; double v = act == "walk" ? 1.6 : 4.6; int n = act is "attack" or "attack_alt" or "slam" or "charge" or "call" ? 10 : 24 + c * 2;
          var b = new Enemy { model = rows[r], height = 1.6, r = 0.5, yaw = 0.6, moving = moves, blow = new V(1, 0), pos = spot }; var way = new V(Math.Sin(0.6), Math.Cos(0.6)); var a = new Actor(b);
          for (int i = 0; i < n; i++) { if (moves) b.pos = spot - way * (v * Dt * (n - 1 - i)); if (i == 0 && act is ("attack" or "attack_alt" or "slam" or "charge" or "call")) b.Swing(does, 0.3); if (act == "both" && i == n - 10) b.Swing("attack", 0.3); if (act == "hit" && i == n - 4 || act is ("fall" or "dead") && i == n - 1) b.Flash(0xffffff); a.Show(b, Dt); }
          for (int i = 0; i < (act == "fall" ? 9 : act == "dead" ? 30 : 0); i++) a.Die(Dt);
        }
        cam.Render(); RenderTexture.active = strip; sheet.ReadPixels(new Rect(0, 0, strip.width, Cell), 0, (rows.Length - 1 - r) * Cell); RenderTexture.active = null;
      }
      File.WriteAllBytes($"Build/photo-moves{page}.jpg", sheet.EncodeToJPG(75));
    }
  }
}
