using System.Collections.Generic;
using System.Linq;
using UnityEngine;
using UnityEngine.UIElements;

// Everything on top of the game while you play: bars, touch controls, map, numbers and messages.
public class Hud : VisualElement {
  class Pad : VisualElement { public readonly VisualElement icon = new(), cool = new(); public readonly Label count = new(); public string shown; }
  readonly Boot boot; readonly VisualElement stick = new(), knob = new(), hp, mp, xp, bossBar, banner = new(), says = new(), map = new(), world = new(), hurt = new(); readonly Label bossName, level, streak = new();
  readonly Pad attack, legend, card, health, mana; readonly Pad[] skills = new Pad[3]; readonly Button act; readonly Label title = new(), under = new();
  readonly List<(Label l, Vector3 at, float t)> floats = new(); readonly Dictionary<Enemy, VisualElement> foeBars = new(); readonly HashSet<KeyCode> keys = new();
  Texture2D picture; Vector2 from, drag; int finger = -1; float mapT, bannerT; bool held; System.Action doing;
  Game G => boot.game;

  static VisualElement Box(string css, VisualElement parent) { var e = new VisualElement(); foreach (var c in css.Split(' ')) e.AddToClassList(c); parent.Add(e); return e; }
  public static void Pic(VisualElement e, string file) => e.style.backgroundImage = new StyleBackground(Resources.Load<Texture2D>("web/" + file));

  public Hud(Boot boot) {
    this.boot = boot; AddToClassList("fill"); focusable = true;
    world.AddToClassList("fill"); world.pickingMode = PickingMode.Ignore; Add(world); hurt.AddToClassList("fill"); hurt.AddToClassList("hurt"); hurt.pickingMode = PickingMode.Ignore; Add(hurt);
    // Left half of the screen: put a thumb down anywhere and drag.
    var zone = Box("fill", this); zone.style.right = Length.Percent(50);
    zone.RegisterCallback<PointerDownEvent>(e => { if (finger >= 0) return; finger = e.pointerId; from = e.localPosition; drag = Vector2.zero; zone.CapturePointer(finger); stick.style.left = from.x - 75; stick.style.top = from.y - 75; stick.visible = true; });
    zone.RegisterCallback<PointerMoveEvent>(e => { if (e.pointerId == finger) drag = Vector2.ClampMagnitude(((Vector2)e.localPosition - from) / 60, 1); });
    void Lift(int id) { if (id != finger) return; finger = -1; drag = Vector2.zero; stick.visible = false; }
    zone.RegisterCallback<PointerUpEvent>(e => { Lift(e.pointerId); zone.ReleasePointer(e.pointerId); }); zone.RegisterCallback<PointerCancelEvent>(e => Lift(e.pointerId)); zone.RegisterCallback<PointerCaptureOutEvent>(e => Lift(e.pointerId));
    stick.AddToClassList("stick"); knob.AddToClassList("knob"); stick.Add(knob); stick.visible = false; stick.pickingMode = knob.pickingMode = PickingMode.Ignore; zone.Add(stick);

    var me = Box("", this); me.style.position = Position.Absolute; me.style.left = 14; me.style.top = 10; level = new Label(); level.AddToClassList("name"); me.Add(level);
    VisualElement Bar(Color c, VisualElement to) { var b = Box("bar", to); var f = Box("level", b); f.style.backgroundColor = c; b.Add(new Label()); return b; }
    hp = Bar(new Color(.78f, .16f, .14f), me); mp = Bar(new Color(.2f, .42f, .85f), me); xp = Bar(new Color(.85f, .6f, .2f), me); xp.style.height = 10; me.RegisterCallback<ClickEvent>(_ => boot.menus.Pause("Skills"));
    var top = Box("", this); top.style.position = Position.Absolute; top.style.left = Length.Percent(30); top.style.right = Length.Percent(30); top.style.top = 10; top.style.alignItems = Align.Center; top.pickingMode = PickingMode.Ignore;
    bossName = new Label(); bossName.AddToClassList("name"); top.Add(bossName); bossBar = Bar(new Color(.72f, .1f, .24f), top); bossBar.style.width = Length.Percent(100); streak.AddToClassList("sub"); top.Add(streak);

    Pad Round(float right, float bottom, float size, System.Action tap, string css = "") {
      var p = new Pad(); p.AddToClassList("pad"); if (css != "") p.AddToClassList(css); p.style.right = right; p.style.bottom = bottom; p.style.width = p.style.height = size; p.icon.style.width = p.icon.style.height = Length.Percent(78); p.icon.pickingMode = p.cool.pickingMode = p.count.pickingMode = PickingMode.Ignore;
      p.Add(p.icon); p.cool.AddToClassList("cool"); p.Add(p.cool); p.count.AddToClassList("count"); p.Add(p.count); p.RegisterCallback<PointerDownEvent>(e => { tap(); e.StopPropagation(); }); Add(p); return p;
    }
    attack = Round(34, 30, 148, () => { held = true; G.Press(G.hero.Class.basic); });
    attack.RegisterCallback<PointerDownEvent>(e => attack.CapturePointer(e.pointerId), TrickleDown.TrickleDown); attack.RegisterCallback<PointerUpEvent>(e => { held = false; attack.ReleasePointer(e.pointerId); }); attack.RegisterCallback<PointerCaptureOutEvent>(_ => held = false);
    var spots = new[] { (200, 22), (186, 136), (84, 196) }; for (int i = 0; i < 3; i++) { int k = i; skills[i] = Round(spots[i].Item1, spots[i].Item2, 100, () => G.Press(G.hero.slots[k])); }
    legend = Round(200, 250, 92, () => { if (Rules.Legendary(G.hero) is { } l) G.Press(l); }, "gold"); card = Round(310, 76, 84, () => G.PlayCard(), "gold");
    health = Round(420, 16, 74, () => G.Drink(true)); mana = Round(504, 16, 74, () => G.Drink(false)); health.style.backgroundColor = new Color(.5f, .08f, .08f, .85f); mana.style.backgroundColor = new Color(.08f, .2f, .5f, .85f);
    act = new Button(() => doing?.Invoke()); act.AddToClassList("btn"); act.AddToClassList("main"); act.style.position = Position.Absolute; act.style.right = 330; act.style.bottom = 180; Add(act);
    map.AddToClassList("map"); map.RegisterCallback<ClickEvent>(_ => BigMap()); Add(map); var menu = new Button(() => boot.menus.Pause()) { text = "Menu" }; menu.AddToClassList("btn"); menu.style.position = Position.Absolute; menu.style.right = 190; menu.style.top = 8; Add(menu);
    banner.AddToClassList("banner"); title.AddToClassList("title"); under.AddToClassList("text"); banner.Add(title); banner.Add(under); says.AddToClassList("says"); Add(banner); Add(says); foreach (var e in new[] { banner, says, title, under }) e.pickingMode = PickingMode.Ignore;
    RegisterCallback<KeyDownEvent>(e => Key(e.keyCode)); RegisterCallback<KeyUpEvent>(e => keys.Remove(e.keyCode));
    RegisterCallback<NavigationMoveEvent>(e => e.StopPropagation(), TrickleDown.TrickleDown); // the arrow keys walk, they don't pick buttons
  }

  void Key(KeyCode k) {
    if (k == KeyCode.None || !keys.Add(k) || G == null) return;
    switch (k) {
      case KeyCode.Alpha1: case KeyCode.Alpha2: case KeyCode.Alpha3: G.Press(G.hero.slots[k - KeyCode.Alpha1]); break;
      case KeyCode.Alpha4: case KeyCode.G: if (Rules.Legendary(G.hero) is { } l) G.Press(l); break;
      case KeyCode.Space: case KeyCode.J: G.Press(G.hero.Class.basic); break;
      case KeyCode.Q: G.Drink(true); break; case KeyCode.E: G.Drink(false); break; case KeyCode.R: G.PlayCard(); break; case KeyCode.F: doing?.Invoke(); break; case KeyCode.N: BigMap(); break;
      case KeyCode.Escape: case KeyCode.M: boot.menus.Pause(); break;
    }
  }
  public void LetGo() { keys.Clear(); held = false; drag = Vector2.zero; finger = -1; stick.visible = false; }
  void BigMap() { map.ToggleInClassList("bigmap"); mapT = 0; }

  // Controllers, as an Xbox pad reports itself on Android: X or RT attack, Y, B and RB abilities, LT legendary, LB card, A interact, D-pad potions and map.
  static float padT; static bool padHere; readonly HashSet<string> padHeld = new();
  public static bool PadHere { get { if (Time.unscaledTime > padT) { padT = Time.unscaledTime + 1; padHere = Input.GetJoystickNames().Any(n => n != ""); } return padHere; } }
  public static bool PadHit(int button) => Input.GetKeyDown(KeyCode.JoystickButton0 + button);
  bool Tipped(string axis, int way) { string id = axis + way; if (Input.GetAxisRaw(axis) * way < 0.5f) { padHeld.Remove(id); return false; } return padHeld.Add(id); }
  Vector2 PadSteer(out bool attack) {
    attack = false; if (!PadHere || Time.unscaledTime - boot.menus.closed < 0.2f) return Vector2.zero; /* the press that closed a menu isn't for the fight */ attack = Input.GetKey(KeyCode.JoystickButton2) || Input.GetAxisRaw("PadR") > 0.5f; if (PadHit(2) || Tipped("PadR", 1)) G.Press(G.hero.Class.basic);
    if (PadHit(3)) G.Press(G.hero.slots[0]); if (PadHit(1)) G.Press(G.hero.slots[1]); if (PadHit(5)) G.Press(G.hero.slots[2]); if (Tipped("PadL", 1) && Rules.Legendary(G.hero) is { } l) G.Press(l); if (PadHit(4)) G.PlayCard();
    if (Tipped("PadDX", -1)) G.Drink(true); if (Tipped("PadDX", 1)) G.Drink(false); if (Tipped("PadDY", -1) || PadHit(11)) BigMap(); if (PadHit(0)) doing?.Invoke(); if (PadHit(10)) boot.menus.Pause();
    var s = new Vector2(Input.GetAxisRaw("PadX"), Input.GetAxisRaw("PadY")); float m = s.magnitude; return m < 0.18f ? Vector2.zero : s / m * Mathf.Min(1, (m - 0.18f) / 0.77f);
  }

  public void Steer() {
    bool D(KeyCode a, KeyCode b) => keys.Contains(a) || keys.Contains(b);
    var way = drag + PadSteer(out bool padAttack) + new Vector2((D(KeyCode.D, KeyCode.RightArrow) ? 1 : 0) - (D(KeyCode.A, KeyCode.LeftArrow) ? 1 : 0), (D(KeyCode.S, KeyCode.DownArrow) ? 1 : 0) - (D(KeyCode.W, KeyCode.UpArrow) ? 1 : 0));
    G.moveX = way.x; G.moveZ = way.y; G.attacking = held || padAttack || D(KeyCode.Space, KeyCode.J); knob.style.left = 45 + drag.x * 60; knob.style.top = 45 + drag.y * 60;
  }

  public void Say(Cue c) {
    switch (c.kind) {
      case "banner": title.text = c.text; under.text = c.sub; bannerT = 3.2f; break;
      case "say": case "loot": {
        var l = new Label(c.kind == "loot" ? "Found " + c.text : c.text) { pickingMode = PickingMode.Ignore }; l.AddToClassList("say"); if (c.kind == "loot" && ColorUtility.TryParseHtmlString(Data.Rarities[c.style].color, out var tone)) l.style.color = tone; else if (c.style == "gold") l.style.color = new Color(1, .82f, .3f);
        if (says.childCount > 2) says.RemoveAt(0); says.Add(l); l.schedule.Execute(l.RemoveFromHierarchy).StartingIn(3400); break;
      }
      case "float": {
        if (floats.Count > 40) return;
        var l = new Label(c.text) { pickingMode = PickingMode.Ignore, usageHints = UsageHints.DynamicTransform }; l.AddToClassList("float"); l.style.color = c.style switch { "crit" => new Color(1, .84f, .25f), "hurt" => new Color(1, .3f, .25f), "heal" => new Color(.4f, 1, .5f), "mana" => new Color(.5f, .7f, 1), "gold" => new Color(1, .8f, .3f), "ember" => new Color(1, .55f, .25f), "info" => new Color(.85f, .8f, 1), _ => Color.white };
        if (c.style == "crit") l.style.fontSize = 34; world.Add(l); floats.Add((l, Space3.At(c.a, c.r + 0.4) + Random.insideUnitSphere * 0.3f, 0)); break;
      }
    }
  }
  Vector2 OnScreen(Vector3 at) => world.WorldToLocal(RuntimePanelUtils.CameraTransformWorldToPanel(panel, at, boot.eye));
  static void Fill(VisualElement bar, double k, string text) { bar[0].style.width = Length.Percent(Mathf.Clamp01((float)k) * 100); ((Label)bar[1]).text = text; }

  public void Refresh(float dt) {
    var h = G.hero; var s = G.stats;
    Fill(hp, h.hp / s.hp, $"{System.Math.Ceiling(h.hp)} / {s.hp:0}"); Fill(mp, h.mp / s.mp, $"{System.Math.Floor(h.mp)} / {s.mp:0}"); Fill(xp, h.xp / Rules.XpToNext(h.level), "");
    level.text = $"Level {h.level} · Floor {G.floor} · {h.gold:0} gold · {h.embers:0} embers{(h.skillPoints > 0 ? $" · +{h.skillPoints} skill" : "")}"; hurt.style.opacity = Mathf.Max(0.4f - (float)G.p.hurtT, h.hp < s.hp * 0.25 ? 0.35f + Mathf.Sin(Time.time * 5) * 0.15f : 0);
    bool boss = G.boss is { asleep: false, dead: false }; bossName.parent.style.visibility = boss || G.streak >= 5 ? Visibility.Visible : Visibility.Hidden; bossBar.visible = bossName.visible = boss; if (boss) { bossName.text = G.boss.name; Fill(bossBar, G.boss.hp / G.boss.maxHp, $"{G.boss.hp:0}"); } streak.text = G.streak >= 5 ? $"{G.streak} streak · x{Rules.StreakMul(G.streak)}" : "";
    void Show(Pad p, string id) {
      p.style.display = id == null ? DisplayStyle.None : DisplayStyle.Flex; if (id == null) return; if (p.shown != id) { p.shown = id; Pic(p.icon, "icons/" + id); }
      double left = G.Left(id), cost = G.Cost(id); p.cool.style.height = Length.Percent(left > 0 ? (float)System.Math.Min(1, left / System.Math.Max(0.1, G.Cooldown(id))) * 100 : 0); p.count.text = left > 0.95 ? $"{System.Math.Ceiling(left)}" : ""; p.icon.style.opacity = h.mp < cost ? 0.35f : 1;
    }
    Show(attack, h.Class.basic); for (int i = 0; i < 3; i++) Show(skills[i], i < h.slots.Count ? h.slots[i] : null); Show(legend, Rules.Legendary(h));
    health.count.text = $"HP {h.hpPotions}"; mana.count.text = $"MP {h.mpPotions}"; health.cool.style.height = mana.cool.style.height = Length.Percent(Mathf.Clamp01((float)G.p.potionCd) * 100);
    card.style.display = h.classId == "jester" ? DisplayStyle.Flex : DisplayStyle.None; card.count.text = G.p.hand.Count > 0 ? Data.Cards[G.p.hand[0]].name : "..."; card.count.style.fontSize = 15;
    var near = G.Nearby(); act.style.display = near == null ? DisplayStyle.None : DisplayStyle.Flex; doing = null; if (near is { } n) { act.text = n.label; doing = n.open != null ? () => boot.menus.Place(n.open) : n.act; }
    bannerT -= dt; banner.style.opacity = Mathf.Clamp01(bannerT * 2);
    for (int i = floats.Count - 1; i >= 0; i--) { var (l, at, t) = floats[i]; t += dt; if (t > 1) { l.RemoveFromHierarchy(); floats.RemoveAt(i); continue; } floats[i] = (l, at, t); var q = OnScreen(at + Vector3.up * (t * 1.3f)); l.style.translate = new Translate(q.x - 20, q.y); l.style.opacity = 1 - t * t; }
    foreach (var e in foeBars.Keys.Where(e => e.dead || !G.foes.Contains(e)).ToList()) { foeBars[e].RemoveFromHierarchy(); foeBars.Remove(e); }
    foreach (var e in G.foes) {
      bool show = e != G.boss && e.hp < e.maxHp && e.down <= 0 && e.fade > 0.6; if (!foeBars.TryGetValue(e, out var b)) { if (!show) continue; b = foeBars[e] = Box("foebar", world); b.usageHints = UsageHints.DynamicTransform; b.pickingMode = PickingMode.Ignore; Box("level", b).style.backgroundColor = new Color(.85f, .2f, .15f); }
      b.visible = show; var q = OnScreen(Space3.At(e.pos, e.height * 1.35 + 0.3)); b.style.translate = new Translate(q.x - 30, q.y); b[0].style.width = Length.Percent(Mathf.Clamp01((float)(e.hp / e.maxHp)) * 100);
    }
    if ((mapT -= dt) <= 0) { mapT = 0.25f; DrawMap(); }
  }
  void DrawMap() {
    var m = G.map; if (!picture || picture.width != m.size) { if (picture) Object.Destroy(picture); picture = new Texture2D(m.size, m.size, TextureFormat.RGBA32, false) { filterMode = FilterMode.Point }; map.style.backgroundImage = new StyleBackground(picture); }
    var px = new Color32[m.size * m.size]; void Dot(V at, Color32 c, int r = 0) { var t = Level.TileAt(at); for (int y = -r; y <= r; y++) for (int x = -r; x <= r; x++) { int i = (m.size - 1 - t.y - y) * m.size + t.x + x; if (i >= 0 && i < px.Length) px[i] = c; } }
    for (int y = 0; y < m.size; y++) for (int x = 0; x < m.size; x++) { int i = y * m.size + x; if (m.open[i] && G.level.seen[i]) px[(m.size - 1 - y) * m.size + x] = m.roomOf[i] >= 0 && m.rooms[m.roomOf[i]] == m.boss ? new Color32(120, 50, 46, 255) : new Color32(96, 82, 72, 255); }
    bool Seen(V at) { var t = Level.TileAt(at); return m.Open(t.x, t.y) && G.level.seen[t.y * m.size + t.x]; }
    foreach (var p in G.props) if (p.kind is "stairs" or "bonfire" or "trader" or "shady" or "shrine" or "trial" or "chest" or "cursed" or "note" or "dial" or "tablet" or "pillar" && Seen(p.pos)) Dot(p.pos, p.kind == "stairs" ? new Color32(110, 200, 255, 255) : p.kind is "dial" or "tablet" or "pillar" ? (Color32)Space3.Rgb(p.color) : new Color32(255, 170, 80, 255));
    foreach (var e in G.foes) if (e.golden) Dot(e.pos, new Color32(255, 210, 60, 255), 1); else if (Seen(e.pos) && e.aggro) Dot(e.pos, new Color32(230, 60, 50, 255));
    Dot(G.p.pos, new Color32(255, 255, 255, 255), 1); picture.SetPixels32(px); picture.Apply(); map.MarkDirtyRepaint();
  }
  public void Wipe() { world.Clear(); floats.Clear(); foeBars.Clear(); says.Clear(); map.RemoveFromClassList("bigmap"); }
}
