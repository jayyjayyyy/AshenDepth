using System;
using System.Collections.Generic;
using System.Linq;

// What you find on a floor: stairs, bonfire, trader, traps, puzzle rooms, shrine, trial, cracked wall, and the Ash Hunter. Secrets.cs has the hidden chambers.
public class Prop { public string kind; public V pos; public double yaw, t; public bool on, used; public uint color; } // on: lit, raised, open
public class Trapline { public Hazard h; public List<Prop> parts = new(); public double t; public int dir = 1; public readonly Dictionary<object, double> hit = new(); }
public class PuzzleRoom { public Puzzle p; public Prop chest, pedestal; public List<Prop> spots = new(); public string state = "idle"; public List<int> order; public int step, shown, on = -1, wave; public double t; }

public partial class Game {
  public readonly List<Prop> props = new(); public readonly List<Trapline> lines = new(); public readonly List<PuzzleRoom> puzzles = new();
  public Prop stairs, fire, trader, shady, shrine, trial; public List<Item> stock, shadyStock; public string shrineId; public double ash, ashLimit; public bool shadyDeal;
  public V StairsAt => stairs.pos;
  int trialWave, hunters, pokes; double trialT, pokeT = -99, crackT = -9, frostT, placeT; int crackHits; string trialState; bool skippedFire; V? frostAt;

  Prop Put(string kind, V at, uint color = 0) { var x = new Prop { kind = kind, pos = at, color = color }; props.Add(x); return x; }

  void SetUpPlaces() {
    props.Clear(); lines.Clear(); puzzles.Clear(); stairs = fire = trader = shady = shrine = trial = null; frostAt = null; frostT = 16; placeT = 0; trialState = null; trialWave = hunters = crackHits = 0; ash = 0; ashLimit = 0; stage = null; note = pile = null;
    var rng = new Rng(seed + floor * 7 + 3);
    if (map.rest) {
      p.pos = Level.Center(map.start); fire = Put("bonfire", Level.Center(map.bonfire)); stairs = Put("stairs", Level.Center(map.stairs)); stairs.on = true; if (floor != 5 || !hero.run.demonSlain) trader = Put("trader", Level.Center(map.trader)); // slain, he stays dead for the run
      stock = Rules.TraderStock(rng, floor, hero.classId); foreach (var it in stock) it.price = Rules.Round(it.price * asc["tradePrice"]);
      return;
    }
    stairs = Put("stairs", Level.Center(map.boss));
    boss = SpawnBig("boss", Rules.BossFor(floor), Level.Center(map.boss));
    if (rush) { // only the boss, plus the level and a piece of the gear the skipped floor would have given you
      p.pos = Level.Center(map.gates[map.gates.Count / 2]); int up = 0;
      while (hero.level < floor) up += Rules.GainXp(hero, Math.Max(1, Rules.XpToNext(hero.level) - hero.xp), floor);
      if (up > 0) LevelUp(up); DropItem(p.pos, Rules.MakeLoot(luck, floor, "mini", hero.classId)); return;
    }
    p.pos = Level.Center(map.start); FillFloor(rng); ashLimit = 150 + map.rooms.Count * 12;
    var plan = new HazardPlan(map, seed + floor * 389 + 11, theme);
    foreach (var h in plan.hazards) {
      var l = new Trapline { h = h }; string kind = h.type switch { "spikes" => "spikes", "vents" => "vent", "pool" => "pool", "saw" => "saw", _ => "plate" };
      foreach (var t in h.type == "saw" ? h.tiles.Take(1) : h.tiles) l.parts.Add(Put(kind, Level.Center(t)));
      if (h.type == "saw") l.t = h.phase * (h.tiles.Count - 1) * Level.Size; if (h.type == "pool") l.parts[0].t = h.r; if (h.type == "arrows") l.parts[0].yaw = h.alongX ? Math.PI / 2 * -h.side : h.side > 0 ? Math.PI : 0;
      lines.Add(l);
    }
    uint[] runes = { 0xff4a3a, 0x4aa8ff, 0x5aff7a, 0xffd04a };
    foreach (var z in plan.puzzles) {
      var r = new PuzzleRoom { p = z, chest = Put(z.type == "cursed" ? "cursed" : "chest", Level.Center(z.chest)) };
      if (z.type == "runes") r.pedestal = Put("pedestal", Level.Center(z.pedestal));
      for (int i = 0; i < z.spots.Count; i++) r.spots.Add(Put(z.type == "runes" ? "rune" : "brazier", Level.Center(z.spots[i]), z.type == "runes" ? runes[i] : 0xffa050));
      puzzles.Add(r);
    }
    if (map.shrine != null) { shrine = Put("shrine", Level.Center(map.shrine)); shrineId = rng.Pick(Data.Shrines.Keys.Concat(Data.Offerings.Keys).ToList()); }
    if (map.challenge != null) { trial = Put("trial", Level.Center(map.challenge)); trialState = "ready"; }
    SetUpSecrets(); SetUpFinds(rng);
    if (map.crack != null) foreach (var t in map.crack.plug) Put("crack", Level.Center(t));
    if (skippedFire && map.Normal().Where(r => r != map.shrine && r.puzzle == null).ToList() is { Count: > 0 } free) {
      shady = Put("shady", Level.Center(rng.Pick(free))); shadyStock = Rules.ShadyStock(rng, floor, hero.classId); shadyDeal = true; foes.RemoveAll(e => !e.big && e.pos.To(shady.pos) < 6);
      Later(4, () => Say("You skipped the fire... someone is waiting for you in the dark."));
    }
    skippedFire = false;
  }

  void UpdatePlaces(double dt) {
    placeT += dt; UpdateSecrets(dt); UpdateFinds();
    if (!map.rest && !bossLocked && boss != null) { var t = Level.TileAt(p.pos); var b = map.boss; if (t.x > b.x && t.x < b.x + b.w - 1 && t.y > b.y && t.y < b.y + b.h - 1) LockBoss(); }
    if (ashLimit > 0 && !bossLocked && !bossDead && (ash += dt) >= ashLimit) { ash = 0; ashLimit = 75; hunters++; Hunter(); }
    var all = foes.ToArray(); foreach (var l in lines) Trapped(l, all, dt); // one copy for every trap: they can kill
    if (theme == "frozen" && !(bossLocked && !bossDead) && !Has("pilgrims_boots") && (frostT -= dt) <= 0) {
      if (frostAt is not { } at) { frostAt = p.pos; frostT = 1.3; Warn(p.pos, 2.2, 1.3, 0x7ac8ff); }
      else { Ring(at, 2.2, 0xbfe8ff); if (p.pos.To(at) < 2.2 && p.invuln <= 0) { p.frozenT = 2; p.Flash(0x9ad8ff); Float(p.pos, "Frozen!", "info"); } frostAt = null; frostT = Rand(13, 21); }
    }
    foreach (var z in puzzles) Puzzling(z, dt);
    if (trialState == "fighting" && !foes.Any(e => e.trial) && (trialT -= dt) <= 0) TrialWave();
    foreach (var s in souls.ToList()) {
      if ((s.t -= dt) <= 0) { souls.Remove(s); continue; }
      if (s.pos.To(p.pos) >= 1.6) continue;
      var mine = allies.Where(a => a.raised && a.Alive).ToList(); if (mine.Count >= (hero.ranks.ContainsKey("1-4") ? 3 : 2)) mine.OrderBy(a => a.life).First().life = 0;
      var g = Summon("ghoul", 20, 0.9); g.raised = true; g.pos = s.pos; souls.Remove(s); Beam(s.pos, p.pos, 0x6ad8ff); Float(s.pos, "Risen!", "info");
    }
    foreach (var d in drops.ToList()) {
      if ((d.t -= dt) > 0 || d.pos.To(p.pos) > 1.5) continue;
      if (hero.bag.Count >= Rules.BagSize) { if (!d.told) Say("Bag is full. Sell or equip something."); d.told = true; continue; }
      hero.bag.Add(d.item); drops.Remove(d); show(new Cue { kind = "loot", text = d.item.Title, style = d.item.rarity }); Sound("loot");
    }
  }

  void LockBoss() {
    bossLocked = true; level.Shut(map.gates, true); var mid = Level.Center(map.boss);
    foreach (var e in foes) for (int i = 0; i < 20 && level.IsWall(e.pos); i++) e.pos += (mid - e.pos) * 0.15;
    boss.asleep = false; boss.aggro = true; boss.cd = 1.8; Sound("gate"); Shake(0.4); show(new Cue { kind = "mood", text = "boss" }); Banner(boss.name, "The doors slam shut behind you!");
  }
  void Hunter() {
    var at = map.rooms.Where(r => r != map.boss && r.kind != "crack").Select(Level.Center).OrderBy(c => Math.Abs(c.To(p.pos) - 26)).First();
    Spawn("ashhunter", at).aggro = true; Ring(at, 2.5, 0xff7a2a); Shake(0.25); Banner("An Ash Hunter has found you", "It won't stop chasing. Kill it, or reach the boss.");
  }

  // ---------- traps (they hurt enemies too) ----------
  void Trapped(Trapline l, Enemy[] all, double dt) {
    var h = l.h; double power = Rules.Scale(floor).atk;
    bool In(V q, V at, double more) => Math.Abs(q.x - at.x) < 1 + more && Math.Abs(q.z - at.z) < 1 + more;
    bool Bite(object who, double wait) { if (l.hit.TryGetValue(who, out double t) && t > placeT) return false; l.hit[who] = placeT + wait; return true; }
    for (int i = 0; i < l.parts.Count; i++) {
      var x = l.parts[i];
      switch (h.type) {
        case "spikes": {
          double at = (placeT + h.offset + h.phases[i]) % h.period; x.t = at < h.period - 1.4 ? 0 : at < h.period - 0.8 ? 0.3 : 1; x.on = x.t == 1; if (!x.on) break;
          if (In(p.pos, x.pos, p.r * 0.4) && Bite(p, 1)) Hurt(10 * power);
          foreach (var e in all) if (!e.asleep && In(e.pos, x.pos, 0) && Bite(e, 1)) Burn(e, 15 * power); break;
        }
        case "vents": {
          double at = (placeT + h.phases[i]) % h.period; bool was = x.on; x.on = at > h.period - 1.6; x.t = x.on ? 1 : Math.Max(0, (at - (h.period - 2.4)) / 0.8); if (!was && x.on) Ring(x.pos, 1.55, 0xff6a1a); if (!x.on) break;
          if (p.pos.To(x.pos) < 1.25 + p.r && !Has("pilgrims_boots") && Bite(p, 2.5)) { Hurt(6.5 * power); for (int k = 1; k <= 5; k++) Later(k * 0.5, () => Hurt(2 * power)); }
          foreach (var e in all) if (!e.asleep && e.pos.To(x.pos) < 1.25 + e.r && Bite(e, 0.9)) Burn(e, 20 * power); break;
        }
        case "pool":
          if (p.pos.To(x.pos) < h.r && !Has("pilgrims_boots")) p.slowT = Math.Max(p.slowT, 0.15);
          foreach (var e in foes) if (e.pos.To(x.pos) < h.r) e.slow = Math.Max(e.slow, 0.15); break;
        case "saw": {
          double len = (h.tiles.Count - 1) * Level.Size; l.t += l.dir * h.speed * dt; if (l.t > len) { l.t = len; l.dir = -1; } else if (l.t < 0) { l.t = 0; l.dir = 1; }
          V a = Level.Center(h.tiles[0]), way = (Level.Center(h.tiles[^1]) - a).Unit; x.pos = a + way * l.t;
          if (p.pos.To(x.pos) < 0.85 + p.r && Bite(p, 0.6)) { Hurt(9 * power); var side = new V(way.z, -way.x); level.Move(ref p.pos, side * ((p.pos - x.pos).Dot(side) >= 0 ? 1.2 : -1.2), p.r); }
          foreach (var e in all) if (!e.asleep && e.pos.To(x.pos) < 0.9 + e.r && Bite(e, 0.6)) Burn(e, 13.5 * power); break;
        }
        default: { // a plate in a corridor: step on it and arrows fly out of the wall
          x.on = l.t > 0; if ((l.t -= dt) > 0 || !In(p.pos, x.pos, -0.15)) break;
          l.t = 2.6; Sound("plate", x.pos); var dir = h.alongX ? new V(-h.side, 0) : new V(0, -h.side); var wall = x.pos - dir * 3; var side = new V(dir.z, -dir.x); WarnLine(wall, dir, 6, 2.4, 0.35, 0xffd070);
          Later(0.35, () => { foreach (double o in new[] { -0.8, 0, 0.8 }) Shoot(new Shot { pos = wall + side * o, dir = dir, speed = 19, left = 6.8, dmg = 7 * power, r = 0.2, color = 0xf0d890, look = "arrow" }); }); break;
        }
      }
    }
  }

  // ---------- puzzle rooms ----------
  void Puzzling(PuzzleRoom z, double dt) {
    if (z.state is "solved") return;
    switch (z.p.type) {
      case "runes":
        if (z.state == "showing") {
          z.t -= dt; if (z.t > 0.25) return; foreach (var s in z.spots) s.on = false; if (z.t > 0) return;
          if (z.shown < z.order.Count) { z.spots[z.order[z.shown++]].on = true; z.t = 0.75; Sound("rune"); } else { z.state = "input"; z.step = 0; Say("Now step on the runes in that order"); }
        } else if (z.state == "input") {
          int on = z.spots.FindIndex(s => Math.Abs(s.pos.x - p.pos.x) < 0.8 && Math.Abs(s.pos.z - p.pos.z) < 0.8); if (on == z.on) return; z.on = on; if (on < 0) return;
          if (on == z.order[z.step]) { z.spots[on].on = true; Sound("rune"); if (++z.step == z.order.Count) Solve(z); }
          else { Hurt(5 * Rules.Scale(floor).atk); Say("Wrong rune! Read the stone again."); z.state = "idle"; foreach (var s in z.spots) s.on = false; }
        }
        break;
      case "braziers": foreach (var s in z.spots) if (s.on && (s.t -= dt) <= 0) s.on = false; if (z.spots.All(s => s.on)) Solve(z); break;
      default: if (z.state == "fighting" && !foes.Any(e => e.puzzle == z.p)) { if (z.wave < z.p.waves) Ambush(z); else Solve(z); } break;
    }
  }
  void Ambush(PuzzleRoom z) {
    var r = z.p.room; z.wave++; Banner(z.wave == 1 ? "Ambush!" : "Another wave!", $"Wave {z.wave} of {z.p.waves}"); Sound("ambush");
    for (int i = 0; i < z.p.waveSize; i++) for (int tries = 0; tries < 10; tries++) { var at = Level.Center(luck.Int(r.x + 1, r.x + r.w - 2), luck.Int(r.y + 1, r.y + r.h - 2)); if (at.To(p.pos) < 3.5) continue; Spawn(Rules.PickMob(luck, floor), at, summoned: true).puzzle = z.p; Ring(at, 1.3, 0xb050ff); break; }
  }
  void Solve(PuzzleRoom z) { z.state = "solved"; Ring(z.chest.pos, 3, 0xffd04a, 0.8); Sound("solved"); if (z.p.type == "cursed") OpenChest(z); else Banner("Puzzle solved!", "The treasure chest is unlocked"); }
  void OpenChest(PuzzleRoom z) {
    bool cursed = z.p.type == "cursed"; z.chest.on = true; Sound("chest"); Sparks(z.chest.pos, 0xffd04a, 24);
    for (int i = cursed || Chance(0.35 + floor * 0.02) ? 2 : 1; i > 0; i--) { var at = z.chest.pos + new V(i == 2 ? -1.2 : 1.2, 1.2); DropItem(level.Fits(at, 0.4) ? at : z.chest.pos + new V(0, 1.2), Rules.MakeLoot(luck, floor, "chest", hero.classId)); }
    double k = cursed ? 1.5 : 1, gold = Rules.Round(Rand(40, 80) * Rules.Scale(floor).gold * k), embers = Rules.Round(Rand(6, 12) * (1 + floor * 0.12) * k); hero.gold += gold; hero.embers += embers; Float(z.chest.pos, $"+{gold}g  +{embers} embers", "gold");
    if (Chance(Math.Min(0.5, 0.1 + floor * 0.02))) { if (Chance(0.5)) hero.hpPotions++; else hero.mpPotions++; Say("Found a potion in the chest"); }
  }

  // ---------- trial ----------
  void TrialWave() {
    var r = map.challenge; trialWave++; trialT = 1.5; int n = 3 + floor / 3 + (int)hero.Diff.extraMobs + (trialWave == 3 ? 2 : 0), made = 0;
    for (int i = 0; i < n || made == 0; i++) { var at = Level.Center(luck.Int(r.x + 1, r.x + r.w - 2), luck.Int(r.y + 1, r.y + r.h - 2)); if (at.To(p.pos) < 3 && i < 40) continue; var e = Spawn(Rules.PickMob(luck, floor + 1), at); e.trial = e.aggro = true; made++; }
    Say($"Wave {trialWave} of 3");
  }
  void TrialKill() {
    if (trialState != "fighting" || trialWave < 3 || foes.Any(e => e.trial)) return;
    trialState = "done"; trial.used = true; level.Shut(map.challengeGates, false); DropRarity(trial.pos + new V(1.5, 0), Chance(0.15) ? "legendary" : "epic"); hero.embers += Rules.Round(luck.Int(25, 40) * Rules.Scale(floor).gold); hero.run.trials++; feat("trials", 1, false); Banner("Trial complete!", "The doors open. Your reward waits by the brazier.");
  }

  // ---------- cracked wall ----------
  void HitCrack(V at, double reach) {
    if (level.crackOpen || time - crackT < 0.25 || !map.crack.plug.Any(t => Level.Center(t).To(at) < reach + 1)) return;
    crackT = time; Shake(0.12); Sparks(Level.Center(map.crack.plug[1]), 0xffa060, 10); if (++crackHits < 3) return;
    level.crackOpen = true; level.Shut(map.crack.plug, false); props.RemoveAll(x => x.kind == "crack"); feat("cracks", 1, false); Sound("explosion"); Banner("The wall gives way!", "A hidden room"); DropItem(Level.Center(map.crack.room), Rules.MakeLoot(luck, floor, "chest", hero.classId));
  }

  // ---------- what the action button does here ----------
  // open: a screen the view should show (bonfire, trader, shady, shrine).
  public (string label, Action act, string open)? Nearby() {
    if (p.dead) return null; bool Near(Prop x, double r) => x != null && x.pos.To(p.pos) < r;
    if (bossLocked && !bossDead) return null;
    if (Near(stairs, 2.2) && stairs.on | bossDead) return (Floor.IsRest(floor + 1) ? $"To rest area (floor {floor + 1})" : $"Descend to floor {floor + 1}", Descend, null);
    if (Near(fire, 3)) return ("Bonfire", null, "bonfire");
    if (Near(trader, 3.2)) return ("Trade", null, "trader");
    if (Near(shady, 3.2)) return ("The Ashmonger", null, "shady");
    if (Near(shrine, 2.6) && !shrine.used) return (Deal.name, null, "shrine");
    if (Near(trial, 2.6) && trialState == "ready") return ("Begin the trial", () => { trialState = "fighting"; trialT = 1.2; level.Shut(map.challengeGates, true); Banner("Trial of the Depths", "Survive 3 waves"); }, null);
    if (Near(note, 2.2)) return ("Read the note", ReadNote, null); if (SecretNearby() is { } secret) return secret;
    foreach (var z in puzzles) {
      if (z.p.type == "runes" && z.state is "idle" or "input" && Near(z.pedestal, 2.2)) return ("Read the runes", () => { z.order = new(); while (z.order.Count < z.p.length) { int n = luck.Int(0, 3); if (z.order.Count == 0 || z.order[^1] != n) z.order.Add(n); } z.state = "showing"; z.shown = 0; z.t = 0.5; z.on = -1; foreach (var s in z.spots) s.on = false; }, null);
      if (z.p.type == "braziers" && z.state != "solved" && z.spots.FirstOrDefault(s => !s.on && Near(s, 2.2)) is { } b) return ("Light the brazier", () => { b.on = true; b.t = z.p.burn; Sound("fire"); }, null);
      if (z.chest.on || !Near(z.chest, 2.3)) continue;
      if (z.p.type == "cursed") { if (z.state == "idle") return ("Open the cursed chest", () => { z.state = "fighting"; Ambush(z); }, null); continue; }
      if (z.state == "solved") return ("Open chest", () => OpenChest(z), null);
      return ("Locked chest", () => Say(z.p.type == "runes" ? "Read the rune stone, then step on the plates in the order they light up." : "Light all four braziers in this room before the first one burns out."), null);
    }
    return null;
  }
  void Descend() { if (relicDue) { OfferRelic(); return; } if (map.rest && !rested) skippedFire = true; Enter(floor + 1); }

  public void RestHere() {
    rested = true; hero.pacts.Clear(); Refresh(); hero.hp = stats.hp; hero.mp = stats.mp; Sound("heal"); Ring(fire.pos, 4, 0xffa040, 0.8);
    if (hero.mode == null) { save(hero); Say("Rested. Health and MP restored. Progress saved."); } else Say("Rested. Health and MP restored. (This run isn't saved.)");
  }

  // ---------- shrine ----------
  public Perk Deal => Data.Shrines.TryGetValue(shrineId, out var s) ? s : Data.Offerings[shrineId];
  public void AcceptDeal() {
    switch (shrineId) {
      case "bloodgift": if (hero.hp <= stats.hp * 0.25) { Say("You're too weak to give blood."); return; } hero.hp -= stats.hp * 0.2; hero.skillPoints++; break;
      case "greedgift": if (hero.gold < 30) { Say("The shrine wants at least 30 gold."); return; } hero.gold -= Math.Floor(hero.gold / 2); double q = luck.Next(); DropRarity(shrine.pos + new V(1.8, 0), q < 0.05 ? "legendary" : q < 0.3 ? "epic" : "rare"); break;
      case "embergift": if (hero.hpPotions == 0) { Say("You need a health potion to offer."); return; } hero.hpPotions--; hero.embers += Rules.Round(40 * Rules.Scale(floor).gold); break;
      case "wrathgift": for (int i = 0; i < 2; i++) { var at = shrine.pos + V.At(Rand(0, 6.28)) * 3; var e = Spawn(Rules.PickMob(luck, floor), level.Fits(at, 0.6) ? at : shrine.pos + new V(i == 0 ? 1.5 : -1.5, 1.5), affix: luck.Pick(Data.Affixes.Keys.ToList())); e.aggro = e.shrine = true; } break;
      default: double share = hero.hp / stats.hp; hero.pacts.Add(shrineId); Refresh(); hero.hp = Math.Max(1, stats.hp * share); hero.mp = Math.Min(hero.mp, stats.mp); break;
    }
    shrine.used = true; hero.run.shrines++; feat("shrines", 1, false); Ring(shrine.pos, 3, 0xff3a5a, 0.7); Banner(Deal.name, Data.Shrines.ContainsKey(shrineId) ? "The pact is sealed until you next rest" : "The offering is taken");
  }

  // Hit the trader three times...
  void PokeTrader(bool shot = false) {
    var d = trader.pos - p.pos; if (bossLocked || time - pokeT < 0.25 || !shot && (d.Length > 3.5 || d.Unit.Dot(p.face) < 0.5)) return; // one attack counts once, however many arrows it has
    if (time - pokeT > 6) pokes = 0; pokeT = time; if (++pokes < 3) { Say($"Trader: \"{Data.PokeLines[pokes - 1]}\""); return; }
    if (floor == 5) TurnDemon(); else StartFight(SpawnBig("boss", "hoarder", trader.pos), "\"Everything's for sale. Including you.\"");
  }
}
