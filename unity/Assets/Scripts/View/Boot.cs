using System.Linq;
using UnityEngine;
using UnityEngine.UIElements;

// Starts the game, runs the simulation every frame and points the camera.
public class Boot : MonoBehaviour {
  public Game game; public Camera eye; public Menus menus; public Sounds sounds; public Stage stage; Hud hud; Actors actors; Fx fx; VisualElement root; Rect safe; Vector3 look;

  [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.AfterSceneLoad)] static void Go() => new GameObject("Ashen Depths").AddComponent<Boot>();

  void Start() {
    Application.targetFrameRate = 60; Screen.sleepTimeout = SleepTimeout.NeverSleep;
    eye = Camera.main; eye.transform.rotation = Quaternion.LookRotation(new Vector3(0, -13, 9.5f)); actors = new Actors(); fx = new Fx(); stage = new Stage(); sounds = new Sounds(transform);
    var doc = gameObject.AddComponent<UIDocument>(); doc.panelSettings = Resources.Load<PanelSettings>("Panel"); root = doc.rootVisualElement; root.styleSheets.Add(Resources.Load<StyleSheet>("style")); root.AddToClassList("root");
    hud = new Hud(this); menus = new Menus(this); root.Add(hud); root.Add(menus); hud.style.display = DisplayStyle.None; menus.Title();
  }

  public void Play(Hero h) {
    Leave(); game = new Game(); game.show = Cue; game.save = hero => Saves.Save(hero, game.rested); game.feat = (stat, n, best) => { foreach (var news in Saves.Feat(stat, n, best)) if (news.StartsWith("New Codex")) game.Say(news); else game.Banner(news, ""); }; game.read = Saves.Kept.notes; game.grudge = Saves.Count("grudge") > 0;
    hud.style.display = DisplayStyle.Flex; menus.Close(); game.Start(h); hud.Focus();
  }
  public void Leave() { if (game != null) { Clean(); sounds.Mood("calm"); } game = null; hud.style.display = DisplayStyle.None; }
  void Clean() { actors.Clear(); fx.Clear(); hud.Wipe(); }

  void Cue(Cue c) {
    switch (c.kind) {
      case "floor": Clean(); stage.Build(game); look = Space3.At(game.p.pos); break;
      case "sound": sounds.Play(c.text, c.a); break;
      case "mood": sounds.Mood(c.text); break;
      case "relics": menus.Relics(c.list); break;
      case "died": menus.Fell(); break; // kept now, so closing the app during the fall doesn't undo it
      case "dead": menus.Death(); break;
      case "note": Saves.Keep(); menus.Note(c.text); break;
      default: hud.Say(c); fx.Cue(c); break;
    }
  }

  void Update() {
    if (Screen.safeArea != safe) { safe = Screen.safeArea; float k = 720f / Screen.height; foreach (var e in new VisualElement[] { hud, menus }) { e.style.left = safe.x * k; e.style.right = (Screen.width - safe.xMax) * k; e.style.top = (Screen.height - safe.yMax) * k; e.style.bottom = safe.y * k; } } // keep clear of the camera notch
    if (menus.Open) menus.Pad();
    if (game == null) return; float dt = Mathf.Min(Time.deltaTime, 0.05f);
    if (!menus.Open) { hud.Steer(); game.Update(dt); if (game == null) return; }
    else dt = 0;
    stage.Update(dt); fx.Update(game, dt, stage.fires); float live = game.hitStop > 0 ? 0 : game.slowMo > 0 ? dt * 0.35f : dt; /* bodies hold still with the simulation */ actors.Show(new Body[] { game.p }.Where(p => !game.p.dead).Concat(game.foes).Concat(game.allies.Where(a => a.Alive)), live, eye);
    look = Vector3.Lerp(look, Space3.At(game.p.pos), 1 - Mathf.Exp(-9 * dt)); eye.transform.position = look + new Vector3(0, 14, -9.5f) + (dt > 0 ? Random.insideUnitSphere * (fx.shake * 0.6f) : Vector3.zero); sounds.Hear(game.p.pos); hud.Refresh(dt);
  }
  // Phones close apps without warning, so the floor is saved as it starts; here we only open the menu.
  void OnApplicationPause(bool away) { if (away) Saves.Flush(); if (away && game != null && !menus.Open && !game.p.dead) menus.Pause(); }
}
