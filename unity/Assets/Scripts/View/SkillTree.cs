using System;
using System.Collections.Generic;
using System.Linq;
using UnityEngine;
using UnityEngine.UIElements;

// The skill tree: it grows up from your portrait in six branches, and any branch's mastery leads to the legendary at the top.
// Lines and rings are drawn; icons and taps are buttons on top. Screens are always 720 tall (Setup.cs), so heights are fixed and only the width stretches.
public class SkillTree : VisualElement {
  const float High = 590; static readonly Vector2 Root = new(.5f, High * .93f);
  static readonly Color Gold = new(1, .8f, .35f), Ready = new(.79f, .64f, .44f), Locked = new(.29f, .23f, .21f), Faint = new(.48f, .41f, .36f);
  static readonly Color[] Tints = { new(1, .48f, .24f), new(.35f, .78f, .91f), new(.5f, .82f, .42f), new(.94f, .76f, .29f), new(.88f, .32f, .42f), new(.71f, .55f, .94f) };
  static readonly Dictionary<string, string> Short = new() { ["crit"] = "CRIT", ["speed"] = "SPD", ["hp"] = "HP", ["mp"] = "MP", ["atk"] = "ATK", ["def"] = "DEF", ["lifesteal"] = "LIFE", ["cdr"] = "CD" };
  readonly Hero h; readonly string chosen; readonly ClassDefTree[] all; readonly ClassDefTree top;
  public static Color Tint(ClassDefTree n) => n.legendary ? Gold : Tints[(int)n.branch % Tints.Length];

  // chosen: a step's id, or the ability it teaches, or "" for the portrait.
  public SkillTree(Hero h, string chosen, Action<string> choose) {
    this.h = h; this.chosen = chosen; all = h.Class.tree.ToArray(); top = all.First(n => n.legendary); AddToClassList("tree"); generateVisualContent += Draw;
    for (int i = 0; i < h.Class.branches.Length; i++) { var l = new Label(h.Class.branches[i].name); l.AddToClassList("branch"); l.style.color = Tints[i % Tints.Length]; Place(l, At(i, 7) - new Vector2(0, 37)); }
    Node(Root, "heroes/" + h.classId, 62, 1, () => choose(""));
    foreach (var n in all) {
      bool on = Rank(n) > 0, open = on || Open(n); string icon = n.unlock ?? n.upgrade;
      var b = Node(At(n), icon != null ? "icons/" + icon : null, Size(n) * 2 - 6, on ? 1 : open ? .8f : .35f, () => choose(n.id));
      if (icon == null && n.tier < 5) { b.text = Short[n.stats.Keys.First()]; b.style.color = on ? Color.white : open ? Ready : Faint; }
    }
  }
  int Rank(ClassDefTree n) => h.ranks.TryGetValue(n.id, out int v) ? v : 0;
  bool Open(ClassDefTree n) => Rules.WhyNot(h, n) is null or "No skill points";
  void Place(VisualElement e, Vector2 at) { e.style.left = Length.Percent(at.x * 100); e.style.top = at.y; Add(e); }
  Button Node(Vector2 at, string icon, float size, float see, Action act) {
    var b = new Button(act); b.RemoveFromClassList(Button.ussClassName); b.AddToClassList("node"); Place(b, at); if (icon == null) return b;
    var pic = new VisualElement { pickingMode = PickingMode.Ignore }; pic.AddToClassList("round"); pic.style.width = pic.style.height = size; pic.style.opacity = see; Hud.Pic(pic, icon); b.Add(pic); return b;
  }

  // Where a step stands: across as a part of the width, down in units. Branches fan out from the portrait, sway a little, and lean away from the legendary's lines.
  static Vector2 At(int branch, double tier) {
    float k = (float)tier, side = (branch + .5f) / 6 - .5f;
    return new(.5f + side * (.76f + .24f * Mathf.Min(1, (k - 1) / 2.5f)) + Mathf.Sin(k * 1.7f + branch * 2.1f) * .011f + Mathf.Sign(side) * Mathf.Max(0, k - 5) * .013f, (.93f - k * .109f) * High);
  }
  static Vector2 At(ClassDefTree n) => n.legendary ? new(.5f, High * .075f) : At((int)n.branch, n.tier);
  static float Size(ClassDefTree n) => n.legendary ? 36 : n.unlock != null ? 27 : n.tier == 5 ? 25 : n.upgrade != null ? 23 : 20;

  void Draw(MeshGenerationContext c) {
    var g = c.painter2D; float w = contentRect.width; Vector2 In(Vector2 p) => new(p.x * w, p.y); var crown = In(At(top)); g.lineCap = LineCap.Round;
    void Line(Action path, bool on, bool open, Color tint) { if (on) { g.strokeColor = new Color(tint.r, tint.g, tint.b, .28f); g.lineWidth = 11; path(); g.Stroke(); } g.strokeColor = on ? tint : open ? Ready * new Color(.7f, .7f, .7f) : Locked; g.lineWidth = on ? 4 : 3; path(); g.Stroke(); }
    void Dot(Vector2 p, float r, Color color) { g.fillColor = color; g.BeginPath(); g.Arc(p, r, 0, 360); g.Fill(); }
    foreach (var n in all.Where(n => n.tier == 5)) {
      var a = In(At(n)); float s = Mathf.Sign(.5f - At(n).x), x = a.x + s * .062f * w;
      Line(() => { g.BeginPath(); g.MoveTo(a); g.BezierCurveTo(new(x, a.y - 20), new(x, crown.y + 70), new(x + s * 20, crown.y + 34)); g.BezierCurveTo(new(x + s * 40, crown.y - 2), new(crown.x - s * 90, crown.y), crown); }, Rank(n) > 0 && Rank(top) > 0, Rank(n) > 0, Gold);
    }
    foreach (var n in all.Where(n => !n.legendary)) {
      var a = In(n.tier == 1 ? Root : At((int)n.branch, n.tier - 1)); var z = In(At(n)); float mid = (a.y + z.y) / 2;
      Line(() => { g.BeginPath(); g.MoveTo(a); g.BezierCurveTo(new(a.x, mid), new(z.x, mid), z); }, Rank(n) > 0, Open(n), Tint(n));
    }
    void Ring(Vector2 p, float r, bool diamond, Color line, Color? fill, float width) {
      g.BeginPath(); if (diamond) { r += 3; g.MoveTo(p - new Vector2(0, r)); g.LineTo(p + new Vector2(r, 0)); g.LineTo(p + new Vector2(0, r)); g.LineTo(p - new Vector2(r, 0)); } else g.Arc(p, r, 0, 360);
      g.ClosePath(); if (fill is { } f) { g.fillColor = f; g.Fill(); } g.strokeColor = line; g.lineWidth = width; g.Stroke();
    }
    var dark = new Color(.09f, .07f, .086f); Ring(In(Root), 34, false, chosen == "" ? Color.white : Tints[0], dark, 4);
    foreach (var n in all) {
      var p = In(At(n)); int rank = Rank(n); bool on = rank > 0, gem = n.tier >= 6 && n.unlock == null; float r = Size(n); Color tint = Tint(n), mark = on ? tint : Open(n) ? Ready : Locked;
      Ring(p, r, gem, mark, on ? new Color(.23f, .14f, .09f) : dark, n.legendary ? 4 : 3); if (chosen == n.id || n.unlock != null && chosen == n.unlock) Ring(p, r + 6, gem, Color.white, null, 2);
      if (gem) Dot(p, n.maxRank > 1 ? 5 : 8, mark);
      if (n.tier == 5) { g.fillColor = mark; g.BeginPath(); for (int i = 0; i < 10; i++) { float far = i % 2 == 0 ? 14 : 6, t = i * Mathf.PI / 5; var q = p + new Vector2(Mathf.Sin(t), -Mathf.Cos(t)) * far; if (i == 0) g.MoveTo(q); else g.LineTo(q); } g.ClosePath(); g.Fill(); } // a mastery's star
      if (n.maxRank > 1) for (int i = 0; i < n.maxRank; i++) Dot(p + new Vector2((i - ((float)n.maxRank - 1) / 2) * 10, r + (gem ? 11 : 8)), 3.2f, i < rank ? tint : Locked); // a dot for each rank
    }
  }
}
