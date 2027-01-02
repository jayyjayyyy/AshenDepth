using System.IO;
using System.Linq;
using UnityEditor;
using UnityEngine;

// Plays the real game for a moment and photographs it to Build/photo-*.jpg, so a build nobody could see is noticed here
// and not on a phone. Called by .github/workflows/unity.yml, without -quit and -nographics.
public static class Photo {
  public static void Take() { Setup.Prepare(); SessionState.SetBool("photo", true); Resume(); EditorApplication.EnterPlaymode(); } // Resume runs again by itself if playing reloads the code

  [InitializeOnLoadMethod] static void Resume() { if (!SessionState.GetBool("photo", false)) return; ShaderUtil.allowAsyncCompilation = false; EditorApplication.update += () => { try { Step(); } catch (System.Exception e) { Debug.LogException(e); EditorApplication.Exit(1); } }; }

  static readonly string[] Heroes = { "necromancer", "knight" }; static int shot, frames; static bool playing;
  static void Step() {
    var boot = EditorApplication.isPlaying ? Object.FindAnyObjectByType<Boot>() : null; if (!boot || boot.menus == null) return;
    if (!playing) { playing = true; frames = 0; boot.Play(Rules.NewHero(Heroes[shot])); return; }
    if (boot.game == null) return; var g = boot.game; frames++; g.p.invuln = 9;
    if (frames == 5) { g.hero.mp = 999; g.Use("raise_skeletons"); int i = 0; foreach (var e in g.foes.GroupBy(e => e.model).Select(k => k.First()).Take(4)) e.pos = g.p.pos + new V(i++ * 1.6 - 2.4, -2.4); }
    if (frames != 60 && frames < 120) return; // the first look only makes the editor load the pictures
    var to = new RenderTexture(1280, 592, 24); boot.eye.targetTexture = to; boot.eye.Render(); boot.eye.targetTexture = null; if (frames < 120) return; RenderTexture.active = to; var pic = new Texture2D(1280, 592, TextureFormat.RGB24, false); pic.ReadPixels(new Rect(0, 0, 1280, 592), 0, 0);
    Directory.CreateDirectory("Build"); File.WriteAllBytes($"Build/photo-{Heroes[shot]}.jpg", pic.EncodeToJPG(70)); RenderTexture.active = null; playing = false;
    Debug.Log($"Photographed {Heroes[shot]}: {string.Join(", ", g.foes.Select(e => e.model).Distinct())}"); if (++shot == Heroes.Length) EditorApplication.Exit(0);
  }
}
