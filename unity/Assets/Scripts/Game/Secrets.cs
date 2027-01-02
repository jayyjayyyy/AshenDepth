using System;
using System.Collections.Generic;
using System.Linq;

// Hidden chambers. A vault: set four dials from four clue tablets, then fight the echo of another boss.
// A Mythic Sanctum: light four pillars in order, survive a swarm, repeat a rune sequence, then three mini-bosses and the Keeper.
// Ported from src/game/secret.js and sanctum.js.
public partial class Game {
  static readonly uint[] Hue = { 0xff4a3a, 0x5aff7a, 0x4aa8ff, 0xffc83a };
  public string stage; // the sanctum: outer, enterA, swarm, inner, enterB, minis, wait, keeper, done
  readonly List<Prop> dials = new(), tablets = new(), pillars = new(), plates = new(), portals = new(); int[] dial; readonly List<int> lit = new(), touched = new(); int wave; double waveT; bool playing, shown, hinted;

  void Seal(Annex a, bool shut, uint color = 0) {
    level.Shut(a.seal, shut); if (!shut) a.open = true;
    foreach (var t in a.seal) { var c = Level.Center(t); var x = props.FirstOrDefault(q => q.kind == "seal" && q.pos.To(c) < 0.1) ?? Put("seal", c, color); x.on = !shut; }
    if (!shut || color == 0) { Shake(0.5); Sound("quake", Level.Center(a.seal[1])); }
  }
  void SetUpSecrets() {
    foreach (var l in new[] { dials, tablets, pillars, plates, portals }) l.Clear(); lit.Clear(); touched.Clear(); stage = null; playing = shown = hinted = false; wave = 0;
    if (map.vault is { } v) {
      Seal(v.way, true, 0xb070ff); dial = v.code.Select((c, i) => (c + 1 + i) % Data.SecretSymbols.Length).ToArray(); // never right to begin with
      for (int i = 0; i < 4; i++) { dials.Add(Put("dial", Level.Center(v.dials[i]), Hue[i])); tablets.Add(Put("tablet", Level.Center(v.clues[i].at), Hue[v.clues[i].dial])); }
      Later(4.5, () => Say("You feel a faint draft... something on this floor is hidden behind a wall."));
    }
    if (map.sanctum is not { } s) return;
    stage = "outer"; Seal(s.outer, true, 0xff3d6e); Seal(s.inner, true, 0xb070ff);
    for (int i = 0; i < 4; i++) { pillars.Add(Put("pillar", Level.Center(s.pillars[i]), Hue[i])); plates.Add(Put("rune", Level.Center(s.plates[i]), Hue[i])); }
    var r = s.outer.room; double far = (Math.Min(r.w, r.h) / 2.0 - 1.2) * Level.Size, away = Math.Atan2(s.outer.side.y, s.outer.side.x);
    for (int k = -1; k <= 1; k++) portals.Add(Put("portal", Level.Center(r) + V.At(away + k * 2 * Math.PI / 3) * far, 0xff3d6e));
    Later(4.5, () => Say("Mythic power pulses somewhere on this floor. Find the sealed wall marked with four gems."));
  }
  bool Inside(Room r) { var t = Level.TileAt(p.pos); return t.x > r.x && t.x < r.x + r.w - 1 && t.y > r.y && t.y < r.y + r.h - 1; }
  static V Front(Annex a) => Level.Center(a.seal[1]) - new V(a.side.x, a.side.y) * (Level.Size * 1.2);
  string Echo() => luck.Pick(Data.BossOrder.Where(id => id != boss?.def.id).ToList());

  (string, Action, string)? SecretNearby() {
    bool Near(V at, double r) => at.To(p.pos) < r;
    if (map.vault is { way: { open: false } } v) {
      for (int i = 0; i < 4; i++) { int k = i; if (Near(tablets[i].pos, 2.2)) return ("Read the tablet", () => Read(v.clues[k], tablets[k]), null); }
      for (int i = 0; i < 4; i++) { int k = i; if (Near(dials[i].pos, 1.9)) return ($"Turn the {Data.SecretColors[i]} dial (now {Data.SecretSymbols[dial[i]]})", () => Turn(v, k), null); }
    }
    if (stage == "outer") {
      for (int i = 0; i < 4; i++) { int k = i; if (!lit.Contains(i) && Near(pillars[i].pos, 2)) return ($"Light the {Data.SecretColors[i]} pillar", () => Light(k), null); }
      if (Near(Front(map.sanctum.outer), 3.2)) return ("Study the sealed wall", () => { Sound("chime"); Say($"Mythic power hums behind the stone. Four gems, numbered: {string.Join(", ", map.sanctum.order.Select(c => Data.SecretColors[c]))}. Somewhere on this floor stand four soul pillars."); }, null);
    }
    if (stage == "inner" && !playing) {
      if (Near(Front(map.sanctum.inner), 3.2)) return ("Watch the inner seal", Watch, null);
      if (shown) for (int i = 0; i < 4; i++) { int k = i; if (Near(plates[i].pos, 1.4)) return ($"Touch the {Data.SecretColors[i]} rune", () => Touch(k), null); }
    }
    return null;
  }

  // ---------- vault ----------
  void Read(Clue c, Prop tablet) {
    if (c.chained && foes.Any(e => e.kind == "mini" && e.role == null)) { Sound("fail"); Say("Chains bind this tablet. They'll break when this floor's mini-boss falls."); return; }
    tablet.on = true; Sound("chime"); string me = Data.SecretColors[c.dial], other = c.of >= 0 ? Data.SecretColors[c.of] : null;
    Say("An old carving: \"" + (c.kind == "is" ? $"The {me} dial must show the {Data.SecretSymbols[map.vault.code[c.dial]]}." : c.kind == "same" ? $"The {me} dial shows the same symbol as the {other} dial." : $"The {me} dial shows the symbol that comes after the {other} dial's. ({string.Join(", ", Data.SecretSymbols)}, then back to the start)") + "\"");
    if (!hinted) { hinted = true; Later(3.2, () => Say("Find the other tablets and the dials they speak of.")); }
  }
  void Turn(Vault v, int i) {
    dial[i] = (dial[i] + 1) % Data.SecretSymbols.Length; Sound("plate", dials[i].pos); Float(dials[i].pos, Data.SecretSymbols[dial[i]], "info", 1.9);
    if (!dial.SequenceEqual(v.code)) return;
    Sound("solved"); Banner("A hidden passage opens!", "Something stirs in the dark beyond"); Seal(v.way, false); feat("vaults", 1, false);
    var r = v.way.room; foreach (var t in new[] { new Tile(r.x + 1, r.y + 1), new(r.x + r.w - 2, r.y + 1), new(r.x + 1, r.y + r.h - 2), new(r.x + r.w - 2, r.y + r.h - 2) }) Put("brazier", Level.Center(t), 0xb070ff).on = true;
    var d = Data.Bosses[Echo()]; SpawnBig("mini", d.id, Level.Center(r), d, 1.15, $"Echo of {d.name}", "vault"); Say($"The Echo of {d.name} guards the vault.");
  }

  // ---------- sanctum ----------
  void Light(int c) {
    if (c != map.sanctum.order[lit.Count]) { Sound("fail"); Say("The flames gutter out. The pillars must be lit in the order shown on the sealed wall."); foreach (var x in pillars) x.on = false; lit.Clear(); return; }
    lit.Add(c); pillars[c].on = true; Sound("rune"); Ring(pillars[c].pos, 1.6, Hue[c], 0.5); if (lit.Count < 4) { Say($"Pillar lit ({lit.Count}/4)."); return; }
    Sound("solved"); Banner("The Mythic Sanctum opens!", "Something waits in the antechamber..."); Seal(map.sanctum.outer, false); stage = "enterA";
  }
  void UpdateSecrets(double dt) {
    if (stage == null) return; var s = map.sanctum;
    if (stage == "enterA" && Inside(s.outer.room)) { stage = "swarm"; Seal(s.outer, true); foreach (var x in portals) x.on = true; Banner("Sealed in!", "Three portals tear open. Survive the swarm."); NextWave(); }
    else if (stage == "swarm") {
      int left = foes.Count(e => e.role == "wave"); if ((waveT += dt) < 2) return;
      if (wave < 3 && (left <= 2 || waveT > 25)) NextWave();
      else if (wave >= 3 && left == 0) { stage = "inner"; Seal(s.outer, false); foreach (var x in portals) x.on = false; Sound("solved"); Banner("The swarm is broken", "Rune plates rise. Watch the inner seal, then repeat its sequence."); }
    } else if (stage == "enterB" && Inside(s.inner.room)) {
      stage = "minis"; Seal(s.inner, true); Banner("The Inner Sanctum", "Three guardians rise. The Keeper waits beyond them."); var ids = luck.Shuffle(Data.Minis.Keys.ToList()); double away = Math.Atan2(s.inner.side.y, s.inner.side.x);
      for (int i = 0; i < 3; i++) { var at = Level.Center(s.inner.room) + V.At(away + (i - 1) * 1.1) * 5.2; var e = SpawnBig("mini", ids[i % ids.Count], at, hpMul: 0.85, role: "guard"); e.aggro = true; e.cd = 1.5 + i * 0.6; Ring(at, 2, 0xff3d6e, 0.6); }
    } else if (stage == "minis" && !foes.Any(e => e.role == "guard")) { stage = "wait"; Say("The last guardian falls. The air goes cold..."); Later(2.5, Keeper); }
  }
  void NextWave() {
    wave++; waveT = 0; Say($"Wave {wave} of 3");
    foreach (var x in portals) { Ring(x.pos, 1.6, 0xff3d6e, 0.6); for (int i = 0; i < Math.Min(2 + floor / 6, 5); i++) Later(i * 0.35, () => { var at = x.pos + new V(Rand(-0.6, 0.6), Rand(-0.6, 0.6)); var e = Spawn(Rules.PickMob(luck, floor), level.Fits(at, 0.6) ? at : x.pos); e.aggro = true; e.role = "wave"; }); }
  }
  void Watch() {
    playing = true; touched.Clear(); Say("Watch closely..."); var q = map.sanctum.sequence;
    for (int k = 0; k < q.Length; k++) { var x = plates[q[k]]; Later(0.8 + k * 0.75, () => { x.on = true; Sound("rune", x.pos); Ring(x.pos, 1.1, x.color, 0.4); }); Later(1.3 + k * 0.75, () => x.on = false); }
    Later(1 + q.Length * 0.75, () => { playing = false; shown = true; Say($"Now touch the runes in the same order ({q.Length} steps)."); });
  }
  void Touch(int c) {
    plates[c].on = true; Later(0.4, () => plates[c].on = false); var q = map.sanctum.sequence;
    if (c != q[touched.Count]) { Sound("fail"); Hurt(stats.hp * 0.08); Ring(Level.Center(map.sanctum.outer.room), 4, 0xff3d6e); Say("Wrong rune! The sanctum lashes out. Watch the inner seal again."); touched.Clear(); shown = false; return; }
    Sound("rune"); touched.Add(c); if (touched.Count < q.Length) return;
    Sound("solved"); Banner("The inner seal breaks!", "Enter the Inner Sanctum, if you dare."); Seal(map.sanctum.inner, false); stage = "enterB";
  }
  void Keeper() {
    stage = "keeper"; var d = Data.Bosses[Echo()]; var at = Level.Center(map.sanctum.inner.room); var e = SpawnBig("mini", d.id, at, d, 1.9, $"Mythic Keeper: {d.name}", "keeper"); e.aggro = true; e.atk *= 1.15;
    Ring(at, 5, 0xff3d6e, 1); Shake(0.6); Sound("boss_roar", at); Banner(e.name, "Defeat it to claim a Mythic weapon");
  }
  void GuardianDown(Enemy e) {
    Sound("solved"); Ring(e.pos, 5, 0xb070ff, 1);
    if (e.role == "vault") { hero.skillPoints += 3; DropItem(e.pos, Rules.MakeItem(luck, luck.Pick(Rules.Slots), "legendary", floor, hero.classId)); Banner("Vault Guardian defeated!", "+3 skill points and a legendary item"); return; }
    stage = "done"; hero.skillPoints += 2; Seal(map.sanctum.inner, false); var it = Rules.MakeMythic(luck, floor, hero.classId); DropItem(e.pos, it); Banner("The Mythic Sanctum is conquered!", $"{it.name}, attuned to your class. +2 skill points");
  }

  // ---------- a note from someone who came before, and the embers you dropped when you died ----------
  public List<string> read = new(); public bool grudge; // grudge: he remembers that you attacked him, in any run
  Prop note, pile; string noteId;
  void SetUpFinds(Rng rng) {
    note = pile = null;
    if (hero.mode == null && rng.Next() <= 0.4 && Data.Notes.FirstOrDefault(n => !read.Contains(n.id)) is { } next && map.Normal().Where(r => r != map.shrine).ToList() is { Count: > 0 } rooms) { var r = rng.Pick(rooms); noteId = next.id; note = Put("note", Level.Center(r.x + 1, r.y + 1)); }
    if (hero.lost is not { amount: > 0 } lost || lost.floor != floor) return;
    var at = new[] { new V(2.5, 0), new V(-2.5, 0), new V(0, 2.5), new V(0, -2.5) }.Select(o => p.pos + o).FirstOrDefault(q => level.Fits(q, 0.6)); pile = Put("embers", at.Length > 0 ? at : p.pos, 0xff7a2a); pile.on = true;
    Later(1.2, () => Say($"Your lost embers ({lost.amount:0}) are here. Grab them!"));
  }
  void UpdateFinds() {
    if (pile == null || pile.pos.To(p.pos) > 1.6) return;
    hero.embers += hero.lost.amount; Sound("ember"); Banner("Embers recovered", $"+{hero.lost.amount:0} embers"); Sparks(pile.pos, 0xff8a3a, 16); hero.lost = null; props.Remove(pile); pile = null;
  }
  void ReadNote() { props.Remove(note); note = null; read.Add(noteId); feat("loreCount", read.Count, true); show(new Cue { kind = "note", text = noteId }); }

  // ---------- Mordecai: on floor 5 he turns into the Ash Demon, deeper down he fights as himself ----------
  void TurnDemon() {
    var at = trader.pos; var d = Data.Bosses["merchant_demon"]; if (!level.Fits(at, d.radius)) at = Enumerable.Range(0, 8).Select(i => at + V.At(i * Math.PI / 4) * 1.5).FirstOrDefault(q => level.Fits(q, d.radius)) is { Length: > 0 } q2 ? q2 : at;
    int lv = hero.level + 5; StartFight(SpawnBig("boss", d.id, at, scaleFloor: lv), $"Level {lv}. Claws and arcane magic."); Ring(at, 4, 0xb070ff, 0.8); Sparks(at, 0xff6733, 40);
  }
  void StartFight(Enemy e, string line) { boss = e; e.asleep = false; e.aggro = true; e.cd = 1.5; props.Remove(trader); trader = null; bossLocked = true; bossDead = bossHurtMe = false; grudge = true; feat("grudge", 1, true); Shake(0.5); show(new Cue { kind = "mood", text = "boss" }); Banner(e.name, line); }
  // His fire goes dark while he rests, so you can see it's safe to close in.
  bool Tire(Enemy e, double rest) { e.state = "tired"; e.t = rest; e.tick = 0; e.tint = "ash"; return false; }
  // While it burns, it eats part of every hit from someone who stays far away.
  double Ward(Enemy e) {
    if (e.def.wardFar == 0 || e.state == "tired" || e.pos.To(p.pos) <= e.def.wardFar) return 1;
    if (!e.told) { e.told = true; Say("His fire burns up shots from far away. Step closer, or wait until it goes out."); } return e.def.wardShare;
  }
  void DemonDown(Enemy e) {
    bossDead = true; bossLocked = false; boss = null; slowMo = 0.9; Sound("victory"); show(new Cue { kind = "mood", text = "calm" }); hero.bossKills++; hero.run.bosses++; hero.run.demonSlain = true; feat("bosses", 1, false); if (!bossHurtMe) feat("flawlessBoss", 1, false);
    foreach (double x in new[] { 1.5, -1.5 }) { var at = e.pos + new V(x, 0); DropItem(level.Fits(at, 0.5) ? at : e.pos, Rules.MakeMythic(luck, floor)); } Banner($"{e.name} defeated!", "Two Mythic weapons dropped.");
  }

  // What the trader says when you open his shop.
  public string TraderLine() => luck.Pick(grudge ? Data.TraderLine0 : hero.hp < stats.hp * 0.3 ? Data.TraderLine1 : hero.ascension > 0 ? Data.TraderLine2 : hero.embers > 400 ? Data.TraderLine3 : floor >= 15 ? Data.TraderLine4 : hero.relics.Count >= 4 ? Data.TraderLine5 : hero.gold < 20 ? Data.TraderLine6 : floor <= 5 ? Data.TraderLine7 : Data.TraderLine8);
}
