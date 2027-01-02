using System;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Linq;

// The Unity version must give what the web version gives for the same seeds (golden.txt, from tools/unity-golden.mjs).
static class Tests {
  static string N(double v) { v = Math.Round(v, 6); return (v == 0 ? 0 : v).ToString("0.######", CultureInfo.InvariantCulture); }
  static string Hash(string s) { unchecked { uint h = 2166136261; foreach (char c in s) h = (h ^ c) * 16777619; return h.ToString(); } }
  static string Show(Item it) => string.Join(",", it.stats.Select(s => $"{s.Key}={N(s.Value)}"));
  static string Show(Stats s) => string.Join(" ", new[] { "hp", "mp", "atk", "def", "crit", "speed", "lifesteal", "cdr" }.Select(k => N(s[k])));

  static IEnumerable<string> Golden() {
    string T(Tile p) => $"{p.x},{p.y}";
    foreach (int floor in new[] { 1, 2, 3, 4, 7, 8, 13, 16, 22 }) for (int seed = 1; seed <= 40; seed++) {
      var m = Floor.Make(floor, seed * 7919 + floor); var plan = new HazardPlan(m, seed * 31 + floor, new[] { null, "flooded", "forge" }[seed % 3]);
      string hz = string.Join("|", plan.hazards.Select(h => $"{h.type}:" + (h.type switch {
        "saw" => $"{T(h.tiles[0])}>{T(h.tiles[^1])}:{N(h.speed)}:{N(h.phase)}", "arrows" => $"{T(h.tiles[0])}:{h.side}", "pool" => $"{T(h.tiles[0])}:{N(h.r)}",
        _ => $"{string.Join(" ", h.tiles.Select((t, i) => $"{T(t)}@{N(h.phases[i])}"))}:{N(h.period)}" })));
      yield return $"floor {floor} {seed} {Hash(string.Concat(m.open.Select(o => o ? 1 : 0)))} {Hash(string.Join("|", m.rooms.Select(r => $"{r.kind}:{r.x},{r.y},{r.w},{r.h}")))} {Hash(string.Join(" ", m.gates.Select(T)))} {m.shrine?.index ?? -1} {(m.crack != null ? 1 : 0)} {Hash(hz)} {Hash(string.Join("|", plan.puzzles.Select(p => $"{p.type}:{p.room.index}:{T(p.chest)}")))}";
    }
    for (int seed = 1; seed <= 60; seed++) yield return $"run {seed} {Rules.RollCurse(seed, 7, false)} {Rules.RollTheme(seed, 7, false) ?? "null"} {Rules.DailySeed($"2027-01-{seed}")}";
    foreach (var c in Data.ClassOrder) {
      foreach (var slot in Rules.Slots) foreach (var rarity in new[] { "common", "rare", "epic", "legendary" }) for (int seed = 1; seed <= 5; seed++) {
        var it = Rules.MakeItem(new Rng(seed * 97), slot, rarity, 3 + seed * 4, c);
        string a = $"{it.name};{N(it.value)};{it.summon};{it.set};{Show(it)};{N(Rules.UpgradeCost(it))}"; Rules.Upgrade(it); Rules.Upgrade(it);
        yield return $"item {c} {slot} {rarity} {seed} {a};{Show(it)};{N(it.value)}";
      }
      var h = Rules.NewHero(c); yield return $"hero {c} 1 {Show(Rules.Compute(h))}";
      h.level = 30; h.skillPoints = 99; h.relics = Data.Relics.Keys.ToList(); h.pacts = new() { "blood", "iron" }; h.rules = new() { "glass", "overflow" }; h.boons = new() { ["warden"] = 2, ["drake"] = 1 };
      h.triumph = new Timed { id = "fallen", until = 9 }; h.floor = 8; h.kindle = new Timed { id = "blaze", until = 10 };
      foreach (var n in h.Class.tree) for (int i = 0; i < n.maxRank; i++) Rules.Learn(h, n.id);
      foreach (var slot in Rules.Slots) h.worn[slot] = Rules.MakeItem(new Rng(5), slot, "epic", 12, c);
      var s = Rules.Compute(h); var (dmg, cd) = Rules.Power(h, h.slots[0]);
      yield return $"hero {c} 30 {Show(s)} {string.Join(",", s.talents.Select(t => $"{t.Key}={N(t.Value)}").OrderBy(t => t, StringComparer.Ordinal))} {N(dmg)} {N(cd)}";
    }
    foreach (int f in new[] { 1, 9, 25 }) {
      foreach (var s in new[] { "mob", "chest", "mini", "boss" }) yield return $"odds {f} {s} {string.Join(" ", Rules.Odds(f, s).Select(N))}";
      yield return $"misc {f} {N(Rules.MobDropChance(f))} {N(Rules.XpToNext(f))}";
    }
  }

  static readonly HashSet<string> heard = new();
  // Plays by itself, as every hero, and checks that nothing breaks.
  static string Play(string cls, string mode, int floors, int seed) {
    var luck = new Rng(seed); var g = new Game(luck); var h = Rules.NewHero(cls); h.mode = mode; var seen = new HashSet<string>(); int wins = 0;
    g.show = c => { seen.Add(c.kind); if (c.kind == "sound") heard.Add(c.text); if (c.kind == "relics") g.TakeRelic(c.list[0]); };
    g.Start(h);
    for (int f = 1; f <= floors; f++) {
      if (g.floor != f) throw new Exception($"on floor {g.floor}, expected {f}");
      if (g.map.rest) { if (f % 10 == 0) g.RestHere(); h.embers += 500; Rules.Kindle(h, "blaze"); }
      if (g.shrine != null) { g.p.pos = g.shrine.pos; g.AcceptDeal(); }
      for (int i = 0; i < 3600; i++) {
        h.hp = Math.Max(h.hp, g.stats.hp * 0.5); h.mp = Math.Max(h.mp, 60);
        if (i == 400 && g.trial != null) { g.p.pos = g.trial.pos; g.Nearby()?.act?.Invoke(); }
        if (i == 1200) foreach (var z in g.puzzles) { g.p.pos = z.chest.pos; g.Nearby()?.act?.Invoke(); }
        if (i == 1800 && g.map.boss != null && !g.bossLocked) g.p.pos = Level.Center(g.map.boss) + new V(3, 3);
        g.attacking = true; g.moveX = Math.Sin(i / 50.0); g.moveZ = Math.Cos(i / 50.0);
        if (i % 20 == 0) foreach (var a in h.slots.Append(Rules.Legendary(h)).Where(a => a != null)) g.Use(a);
        if (i % 90 == 0) { g.PlayCard(); g.Drink(true); }
        g.Update(1 / 30.0);
        if (g.p.dead) { h.hp = g.stats.hp; g.p.dead = false; }
        if (new[] { h.hp, h.mp, h.gold, h.embers, g.p.pos.x, g.p.pos.z, g.stats.atk }.Any(v => double.IsNaN(v) || double.IsInfinity(v))) throw new Exception($"not a number on floor {f}");
        if (g.level.IsWall(g.p.pos)) throw new Exception($"inside a wall on floor {f}");
        if (g.foes.Any(e => double.IsNaN(e.pos.x) || e.hp <= 0 && e.down <= 0)) throw new Exception($"broken enemy on floor {f}");
        if (g.allies.Count(a => a.def.id == "skeleton" && a.Alive) > 4) throw new Exception("more than 4 skeletons");
      }
      if (g.boss != null) { g.Hit(g.boss, 1e9, new AbilityEffect(), g.p.pos); g.Update(0.1); }
      if (g.bossDead) wins++;
      for (int i = 0; i < 120; i++) { h.hp = g.stats.hp; g.p.dead = false; g.Update(1 / 30.0); }
      foreach (var n in h.Class.tree) Rules.Learn(h, n.id);
      foreach (var it in h.bag.ToList()) { if (Rules.CanEquip(cls, it)) Rules.Equip(h, it); h.embers += 200; Rules.TryForge(h, it, Rules.CanAscend(it), luck); }
      if (h.bag.Count > 20) h.bag.Clear();
      foreach (var b in h.souls.Keys.ToList()) { Rules.Absorb(h, b); Rules.ForgeSoul(h, b, luck); }
      g.attacking = false; g.p.pos = g.stairs.pos; if (f < floors) { var go = g.Nearby(); if (go == null) throw new Exception($"no way down from floor {f}"); go.Value.act(); }
    }
    return $"{cls} {mode ?? "normal"}: floor {floors}, level {h.level}, {h.kills} kills, {wins} bosses, {h.relics.Count} relics, saw {seen.Count} kinds of effect";
  }

  static int Main(string[] args) {
    var want = File.ReadAllLines(Path.Combine(AppContext.BaseDirectory, "../../../golden.txt")); var got = Golden().ToList(); int bad = 0;
    for (int i = 0; i < Math.Max(want.Length, got.Count); i++) {
      string w = i < want.Length ? want[i] : "(nothing)", g = i < got.Count ? got[i] : "(nothing)";
      if (w != g && bad++ < 6) Console.WriteLine($"FAIL line {i + 1}\n  web   {w}\n  unity {g}");
    }
    Console.WriteLine(bad == 0 ? $"rules: all {got.Count} results match the web version" : $"rules: {bad} of {want.Length} differ");
    foreach (var c in Data.ClassOrder) Console.WriteLine(Play(c, null, 13, 11));
    Console.WriteLine(Play("necromancer", "rush", 16, 5)); Console.WriteLine(Play("knight", "daily", 7, 6));
    const string sounds = "unity/Assets/Resources/web/sounds"; // only there after `npm run unity:assets`
    if (Directory.Exists(sounds)) foreach (var s in heard.OrderBy(x => x)) if (!Directory.EnumerateFiles(sounds, SoundNames.File(s) + "*").Any()) { bad++; Console.WriteLine($"no sound for {s}"); }
    return bad == 0 ? 0 : 1;
  }
}
