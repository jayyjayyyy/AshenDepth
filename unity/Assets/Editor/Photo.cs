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
    ("title", null, null), ("necromancer", "necromancer", Fight), ("knight", "knight", Fight), ("boss", "mage", b => b.game.p.pos = Level.Center(b.game.map.boss) + new V(0, 5)), ("skills", "samurai", b => b.menus.Pause("Skills")),
    ("gear", "archer", b => { var luck = new Rng(4); foreach (var slot in Rules.Slots) foreach (var rarity in new[] { "rare", "epic", "legendary" }) b.game.hero.bag.Add(Rules.MakeItem(luck, slot, rarity, 6, "archer")); Rules.Equip(b.game.hero, b.game.hero.bag[2]); b.menus.Pause("Gear"); }) };
  static void Fight(Boot b) { var g = b.game; int i = 0; foreach (var e in g.foes.GroupBy(e => e.model).Select(k => k.First()).Take(4)) e.pos = g.p.pos + new V(i++ * 1.6 - 2.4, -2.4); }

  const int Wide = 1600, High = 720; static int shot, frames; static bool playing; static RenderTexture world, ui;
  static void Step() {
    var boot = EditorApplication.isPlaying ? UnityEngine.Object.FindAnyObjectByType<Boot>() : null; if (!boot || boot.menus == null) return;
    if (!world) { boot.eye.targetTexture = world = new RenderTexture(Wide, High, 24); var panel = Resources.Load<PanelSettings>("Panel"); panel.targetTexture = ui = new RenderTexture(Wide, High, 24); panel.clearColor = true; panel.colorClearValue = Color.clear; }
    var (name, hero, then) = Shots[shot];
    if (!playing) { playing = true; frames = 0; if (hero != null) boot.Play(Rules.NewHero(hero)); return; }
    frames++; if (boot.game != null) boot.game.p.invuln = 9;
    if (frames == 5) then?.Invoke(boot);
    if (frames < 120) return; // pictures take a moment to load
    boot.eye.Render(); Color[] Read(RenderTexture from) { RenderTexture.active = from; var t = new Texture2D(Wide, High, TextureFormat.RGBA32, false); t.ReadPixels(new Rect(0, 0, Wide, High), 0, 0); RenderTexture.active = null; return t.GetPixels(); }
    var under = Read(world); var over = Read(ui); var pic = new Texture2D(Wide, High, TextureFormat.RGB24, false); pic.SetPixels(under.Select((c, i) => over[i] + c * (1 - over[i].a)).ToArray());
    Directory.CreateDirectory("Build"); File.WriteAllBytes($"Build/photo-{name}.jpg", pic.EncodeToJPG(70)); playing = false;
    Debug.Log($"Photographed {name}"); if (++shot < Shots.Length) return;
    Resources.Load<PanelSettings>("Panel").targetTexture = null; EditorApplication.Exit(0);
  }
}
