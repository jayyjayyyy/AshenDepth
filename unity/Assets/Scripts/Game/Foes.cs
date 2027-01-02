using System;
using System.Collections.Generic;
using System.Linq;

// Enemies, mini-bosses and bosses: what they are, how they think, how they die.
public class Enemy : Body {
  public Foe def; public string kind, name, affix, role, state = "idle"; public double farT; public bool told; // role: its part in a vault or sanctum
  public bool Mighty => isBoss || role is "vault" or "keeper"; // fights like a floor boss
  // kind: mob, mini or boss
  public double hp, maxHp, atk, armor, speed, xp, shield; public double[] gold;
  public bool isBoss, big, golden, summoned, aggro, asleep, dead, enraged, rose, hitYou, frost, shrine, trial, free, chains = true; // free: worth nothing (blew itself up)
  public double t, cd, tick, poisonT, stun, slow, root, poison, poisonDps, mark, confused, down, hitT = -99, weakT, weakCd = 4.5, wander, summonT, lungeCd, pullCd = 8, arenaT = 6, tide, pace = 1, enrageAt = 0.5; public int next;
  public V dir, leapFrom, leapTo, blow = new(0, 1); public V? stroll; public double[] lines; public string[] patterns; public Ally taunt, foe; public Enemy summoner; public Puzzle puzzle;
}

public partial class Game {
  public Enemy boss;
  static readonly HashSet<string> Busy = new() { "fuse", "windup", "aim", "lunge_wind", "lunging" }; // a taunt won't interrupt these

  // ---------- spawning ----------
  Enemy Spawn(string id, V at, bool golden = false, bool summoned = false, string affix = null) {
    var d = Data.Mobs[id]; var s = Rules.Scale(floor); var D = hero.Diff; if (golden || summoned) affix = null;
    var (hp, atk, xp, gold) = golden ? (3, 1.3, 4, 6) : affix != null ? (2.2, 1.25, 2, 1.5) : (1.0, 1.0, 1.0, 1.0);
    var e = new Enemy {
      kind = "mob", def = d, golden = golden, summoned = summoned, affix = affix, name = (golden ? "Golden " : affix != null ? Data.Affixes[affix].name + " " : "") + d.name, model = d.model ?? id, tint = golden ? "golden" : affix ?? d.tint,
      r = d.radius, height = d.height, scale = affix != null ? 1.15 : 1, pos = at + new V(Rand(-0.3, 0.3), Rand(-0.3, 0.3)), yaw = Rand(0, 6.28), armor = d.def, aggro = summoned, cd = Rand(0.3, 1.2), summonT = d.summonEvery, fade = d.ai == "stalker" ? 0.15 : 1,
      maxHp = d.hp * s.hp * hp * D.enemyHp * asc["enemyHp"], atk = d.atk * s.atk * atk * D.enemyAtk * asc["enemyAtk"], speed = d.speed * (golden ? 1.1 : 1) * D.enemySpeed * asc["enemySpeed"] * (affix == "swift" ? 1.45 : 1),
      xp = Rules.Round(d.xp * s.xp * xp * (summoned ? 0.4 : 1) * D.reward), gold = d.gold.Select(g => Rules.Round(g * s.gold * gold * D.reward)).ToArray() };
    return Add(e);
  }
  Enemy SpawnBig(string kind, string id, V at, Foe def = null, double hpMul = 1, string name = null, string role = null, int scaleFloor = 0) {
    bool boss = kind == "boss"; var d = def ?? (boss ? Data.Bosses[id] : Data.Minis[id]); if (scaleFloor == 0) scaleFloor = floor; var s = Rules.Scale(scaleFloor); var D = hero.Diff; double f = scaleFloor - 1;
    var e = new Enemy {
      kind = kind, isBoss = boss, big = true, def = d, name = name ?? d.name, role = role, tint = role is "vault" or "keeper" ? "echo" : null, model = d.model, r = d.radius, height = d.height, pos = at, armor = d.def, speed = d.speed, state = "chase", cd = 2, asleep = boss, patterns = d.patterns,
      maxHp = d.hp * s.hp * hpMul * D.enemyHp * asc["enemyHp"] * (boss ? asc["bossHp"] * 1.15 * (1 + 0.03 * f) : 1), atk = d.atk * s.atk * D.enemyAtk * asc["enemyAtk"] * (boss ? 1 + 0.015 * f : 1),
      pace = boss ? Math.Max(0.7, 1 - 0.012 * f) : 1, enrageAt = Math.Max(Math.Max(D.enrageAt, asc["enrageAt"]), boss ? Math.Min(0.65, 0.5 + 0.006 * f) : 0), xp = Rules.Round(d.xp * s.xp * D.reward), gold = d.gold.Select(g => Rules.Round(g * s.gold * D.reward)).ToArray() };
    return Add(e);
  }
  Enemy Add(Enemy e) { if (Curse.enemyHp > 0) e.maxHp *= Curse.enemyHp; if (Curse.enemySpeed > 0) e.speed *= Curse.enemySpeed; e.hp = e.maxHp; if (e.affix == "shielded") e.shield = e.maxHp * 0.4; foes.Add(e); return e; }

  void FillFloor(Rng rng) {
    V Spot(Room r) => Level.Center(rng.Int(r.x + 1, r.x + r.w - 2), rng.Int(r.y + 1, r.y + r.h - 2));
    var normal = map.Normal(true); int extra = (int)hero.Diff.extraMobs;
    foreach (var r in normal) for (int i = 0, n = Math.Min(rng.Int(2, 4) + floor / 3 + extra, 7 + extra); i < n; i++) {
      string id = Rules.PickMob(rng, floor); var at = Spot(r);
      Spawn(id, at, affix: rng.Next() < Math.Min(0.2, 0.05 + floor * 0.01) ? rng.Pick(Data.Affixes.Keys.ToList()) : null);
      if (Data.Mobs[id].pack is { } pack) for (int k = rng.Int((int)pack[0], (int)pack[1]); k > 0 && i < n + 2; k--, i++) { var near = at + new V(Rand(-1.6, 1.6), Rand(-1.6, 1.6)); Spawn(id, level.Fits(near, 0.6) ? near : at); }
    }
    string mini = rng.Pick(Data.Minis.Keys.ToList()); SpawnBig("mini", mini, Level.Center(map.mini));
    for (int i = 0; i < 2 + asc["extraGuards"]; i++) Spawn(Data.Minis[mini].@base, Spot(map.mini));
    if (rng.Next() < 0.5 && normal.Count > 0) { Spawn(Rules.PickMob(rng, floor), Spot(rng.Pick(normal)), golden: true); Later(6, () => Say("A golden enemy lurks on this floor. It's marked in gold on your map.", "gold")); }
  }

  // ---------- every frame ----------
  void UpdateFoes(double dt) {
    foreach (var e in foes.ToList()) {
      if (e.dead) continue;
      e.stun -= dt; e.root -= dt; e.slow -= dt; e.mark -= dt; e.weakT -= dt; e.moving = false;
      if (e.poison > 0) { e.poison -= dt; e.hp -= e.poisonDps * dt; if ((e.poisonT += dt) > 0.5) { e.poisonT = 0; e.Flash(0x5aff3a); } if (e.hp <= 0) { Kill(e); continue; } }
      if (e.down > 0) { if ((e.down -= dt) <= 0) { e.hp = e.maxHp * 0.45; e.aggro = true; e.cd = 0.6; Float(e.pos, "It rises!", "info", e.height); } continue; }
      if (asc["enemyRegen"] > 0 && time - e.hitT > 4) e.hp = Math.Min(e.maxHp, e.hp + e.maxHp * asc["enemyRegen"] * dt);
      if (e.big && hero.classId == "archer" && e.aggro && (e.weakCd -= dt) <= 0) { e.weakCd = 9; e.weakT = 3; Float(e.pos, "Weak point!", "info", e.height); }
      if (!e.asleep && e.stun <= 0) {
        double d = e.pos.To(p.pos);
        if (!e.aggro && p.invisible <= 0 && d < 12 && level.Sees(e.pos, p.pos)) { e.aggro = true; Sound((e.big ? "boss" : e.def.id) + "_aggro", e.pos); }
        if (!e.big) { e.taunt = Closest(e.pos, 0); if (e.taunt != null) e.aggro = true; }
        double speed = e.root > 0 ? 0 : e.speed * (e.slow > 0 ? 0.5 : 1);
        e.moving = e.confused > 0 ? Confused(e, dt, speed) : e.big ? BossThinks(e, dt, d, speed) : MobThinks(e, dt, d, speed);
        if (p.dead) return; if (e.dead) continue;
        if (e.aggro && e.confused <= 0 && e.state != "charging" && e.state != "spin" && e.state != "leaping") e.Face((Target(e)?.pos ?? p.pos) - e.pos);
      }
      foreach (var o in foes) if (o != e && o.down <= 0) { var d = e.pos - o.pos; double min = e.r + o.r, l = d.Length; if (l < min && l > 0.001) level.Move(ref e.pos, d.Unit * ((min - l) / 2), e.r); }
      var off = e.pos - p.pos; if (off.Length < e.r + p.r && off.Length > 0.001) level.Move(ref e.pos, off.Unit * (e.r + p.r - off.Length), e.r);
    }
  }
  // The nearest summon in sight. range 0: one whose taunt reaches this far. A plain loop, because every enemy asks in every frame.
  Ally Closest(V from, double range) {
    Ally best = null; double near = double.MaxValue;
    foreach (var a in allies) { double d = a.pos.To(from); if (a.Alive && d < near && d < (range > 0 ? range : a.def.taunt) && level.Sees(from, a.pos)) { best = a; near = d; } }
    return best;
  }
  static Ally Target(Enemy e) => e.taunt is { Alive: true } ? e.taunt : e.foe is { Alive: true } ? e.foe : null;
  bool Chase(Enemy e, double dt, double speed, double d) {
    var way = d < 9 && level.CanWalk(e.pos, p.pos, e.r) ? (p.pos - e.pos).Unit : level.FlowDir(e.pos, e.r);
    if (way == null) return false;
    level.Move(ref e.pos, way.Value * (speed * dt), e.r); return true;
  }
  bool Confused(Enemy e, double dt, double speed) {
    e.confused -= dt; e.cd -= dt;
    var t = foes.Where(o => o != e && !o.asleep && o.pos.To(e.pos) < 9).OrderBy(o => o.pos.To(e.pos)).FirstOrDefault(); if (t == null) return false;
    var d = t.pos - e.pos; e.Face(d);
    if (d.Length > e.r + t.r + 0.6) { level.Move(ref e.pos, d.Unit * (speed * dt), e.r); return true; }
    if (e.cd <= 0) { e.cd = 0.9; e.Swing("attack", 0.2); Burn(t, e.atk * 1.5); }
    return false;
  }

  // ---------- regular enemies ----------
  bool MobThinks(Enemy e, double dt, double d, double speed) {
    var k = e.def; var to = (p.pos - e.pos).Unit;
    if (!e.aggro) {
      if ((e.wander -= dt) <= 0) { e.wander = Rand(1.5, 4); e.stroll = Chance(0.5) ? null : new V(Rand(-1, 1), Rand(-1, 1)); }
      if (e.stroll is not { } s) return false;
      level.Move(ref e.pos, s * (0.8 * dt), e.r); e.Face(s); return true;
    }
    if (p.invisible > 0 && !k.relentless && e.taunt == null) { e.aggro = false; return false; }
    e.cd -= dt * hero.Diff.tempo * (e.affix == "swift" ? 1 / 0.7 : 1);
    if (k.ai != "melee" && e.taunt != null && !Busy.Contains(e.state)) return Taunted(e, dt, speed);
    bool Strike(double wind, string state = "windup", string how = "attack") { e.state = state; e.t = wind; e.Swing(how, wind); Sound(k.id + "_attack", e.pos); return false; }
    switch (k.ai) {
      case "melee": {
        if (e.state != "windup") e.foe = e.taunt ?? Closest(e.pos, Math.Min(d - 1.5, 8));
        var ally = Target(e); double reach = k.range + e.r, at = ally != null ? ally.pos.To(e.pos) : d;
        if (e.state == "windup") {
          if ((e.t -= dt) > 0) return false;
          e.state = "idle";
          if (ally != null) { if (at < reach + 0.8) HurtAlly(ally, e.atk); }
          else if (at < reach + 0.6 && Hurt(e.atk, e) && k.grab > 0) { p.slowT = Math.Max(p.slowT, k.grab); Float(p.pos, "Grabbed!", "info"); }
          return false;
        }
        if (at > reach) { if (ally == null) return Chase(e, dt, speed, d); level.Move(ref e.pos, (ally.pos - e.pos).Unit * (speed * dt), e.r); return true; }
        if (e.cd <= 0) { e.cd = k.cd; Strike(0.35); }
        return false;
      }
      case "bomber":
        if (e.state == "fuse") {
          e.Flash(0x7a3a00); if ((e.t -= dt) > 0) return false;
          Ring(e.pos, k.blast, 0xff6a1a); Sparks(e.pos, 0xff8a2a, 16); Shake(0.2); Sound("explosion", e.pos); if (d < k.blast + p.r) Hurt(e.atk, e); HurtAllies(e.pos, k.blast, e.atk); e.free = true; Kill(e); return false;
        }
        if (d < k.range) { Fuse(e); return false; }
        return Chase(e, dt, speed, d);
      case "caster": case "archer": {
        if (e.state == "aim") { if ((e.t -= dt) <= 0) { e.state = "idle"; Bolt(e, e.dir, 17, 15, 1, 0.22, 0xf0d890, "arrow"); } return false; }
        bool sees = level.Sees(e.pos, p.pos);
        if (k.summonEvery > 0 && (e.summonT -= dt) <= 0 && sees) { e.summonT = k.summonEvery; var at = e.pos + new V(Rand(-1.5, 1.5), Rand(-1.5, 1.5)); if (foes.Count(x => x.summoner == e) < 2 && !level.IsWall(at)) { Spawn("skeleton", at, summoned: true).summoner = e; Ring(at, 1.2, 0x6aff8a); e.Swing("skill", 0.3); } }
        if (d > k.range || !sees) return Chase(e, dt, speed, d);
        bool back = d < k.keep - 1.5; if (back) level.Move(ref e.pos, to * (-speed * dt), e.r);
        if (e.cd <= 0) { e.cd = k.cd; e.dir = to; if (k.ai == "archer") { Strike(k.aim, "aim"); WarnLine(e.pos, to, 13, 0.45, k.aim, 0xffd070); } else { e.Swing("attack", 0.2); Bolt(e, to, 10, 14, 1, 0.35, 0x6aff8a, "death"); } }
        return back;
      }
      case "heavy":
        if (e.state == "windup") { if ((e.t -= dt) <= 0) { e.state = "idle"; Slam(e, k.range, 1); } return false; }
        if (e.cd <= 0 && (d < k.range - 0.3 || allies.Any(a => a.pos.To(e.pos) < k.range - 0.3))) { e.cd = k.cd; Warn(e.pos, k.range, k.windup); return Strike(k.windup, how: "slam"); }
        return d > k.range - 0.5 && Chase(e, dt, speed, d);
      default: { // stalker: nearly invisible until it's close or hurt
        e.fade += ((d < 7 || e.hp < e.maxHp || e.state != "idle" ? 1 : 0.15) - e.fade) * Math.Min(1, dt * 5); e.lungeCd -= dt;
        switch (e.state) {
          case "lunge_wind": if ((e.t -= dt) <= 0) { e.state = "lunging"; e.t = 0.32; e.hitYou = false; } return false;
          case "lunging": e.t -= dt; bool wall = level.Move(ref e.pos, e.dir * (20 * dt), e.r); if (!e.hitYou && e.pos.To(p.pos) < e.r + p.r + 0.4) { e.hitYou = true; Hurt(e.atk * 1.4, e); } if (e.t <= 0 || wall) { e.state = "idle"; e.stun = 0.5; } return true;
          case "windup": if ((e.t -= dt) <= 0) { e.state = "idle"; if (d < k.range + e.r + 0.6) Hurt(e.atk * 0.7, e); } return false;
        }
        if (e.cd <= 0 && d > 2.2 && d < k.lunge && level.Sees(e.pos, p.pos)) { e.cd = k.cd; e.dir = to; WarnLine(e.pos, to, 7, e.r * 2 + 0.4, 0.45, 0xb050ff); return Strike(0.45, "lunge_wind", "lunge"); }
        if (d > k.range + e.r) return Chase(e, dt, speed, d);
        if (e.lungeCd <= 0) { e.lungeCd = 1.1; Strike(0.3); }
        return false;
      }
    }
  }
  void Fuse(Enemy e) { e.state = "fuse"; e.t = e.def.fuse; Warn(e.pos, e.def.blast, e.def.fuse, 0xff6a1a); Sound("fuse", e.pos); }
  void Bolt(Enemy e, V dir, double speed, double range, double k, double size, uint color, string look, double slow = 0) => Shoot(new Shot { pos = e.pos, dir = dir, speed = speed, left = range, dmg = e.atk * k, r = size, color = color, from = e, look = look, slow = slow });
  void Slam(Enemy e, double r, double k) {
    Ring(e.pos, r, 0xffa060, 0.45); Sparks(e.pos, 0xc8a070, e.big ? 45 : 20); Shake(e.big ? 0.5 : 0.3); Sound("slam", e.pos); if (e.pos.To(p.pos) < r + p.r) Hurt(e.atk * k, e); HurtAllies(e.pos, r, e.atk * k);
    if (!e.big) return; // a boss or miniboss breaks the floor: rocks fly out all around, with gaps to stand in
    int n = !e.isBoss ? 6 : e.enraged ? 10 : 8; double first = Rand(0, 2 * Math.PI);
    for (int i = 0; i < n; i++) { var dir = V.At(first + i * 2 * Math.PI / n); Shoot(new Shot { pos = e.pos + dir * (r * 0.45), dir = dir, speed = 7.5, left = 8, dmg = e.atk * 0.55, r = 0.38, color = 0xa08868, from = e, look = "rock" }); }
  }
  bool Taunted(Enemy e, double dt, double speed) {
    var k = e.def; var a = e.taunt; var to = (a.pos - e.pos).Unit; bool shoots = k.ai is "archer" or "caster"; double reach = shoots ? Math.Min(k.range, 6) : k.ai == "heavy" ? k.range - 0.3 : k.ai == "bomber" ? k.range : k.range + e.r + a.r;
    if (a.pos.To(e.pos) > reach) { level.Move(ref e.pos, to * (speed * dt), e.r); return true; }
    if (k.ai == "bomber") Fuse(e);
    else if (e.cd <= 0) {
      e.cd = k.cd;
      if (k.ai == "heavy") { e.state = "windup"; e.t = k.windup; Warn(e.pos, k.range, k.windup); e.Swing("slam", k.windup); }
      else { e.Swing("attack", 0.25); if (shoots) Bolt(e, to, k.ai == "caster" ? 10 : 17, 14, 1, 0.3, k.ai == "caster" ? 0x6aff8au : 0xf0d890, k.ai == "caster" ? "death" : "arrow"); else Later(0.3, () => { if (!e.dead && a.Alive && a.pos.To(e.pos) < reach + 0.8) HurtAlly(a, e.atk); }); }
    }
    return false;
  }

  // ---------- bosses ----------
  bool BossThinks(Enemy e, double dt, double d, double speed) {
    if (!e.aggro) return false;
    var to = (p.pos - e.pos).Unit; double pace = (e.Mighty ? 1.3 : 1.8) * (e.enraged ? hero.Diff.enrageTempo : 1) * e.pace / hero.Diff.tempo;
    bool Done(double wait = 1) { e.state = "chase"; e.cd = pace * wait; return false; }
    if (e.Mighty && !e.enraged && e.hp < e.maxHp * Math.Max(0.5, e.enrageAt)) {
      e.enraged = true; e.speed *= 1.2; Say($"{e.name} is enraged!"); Shake(0.3); Sound("boss_roar", e.pos); if (e == boss) show(new Cue { kind = "mood", text = "enraged" });
      if (e.def.id == "warden") { e.chains = false; e.state = "chase"; e.patterns = new[] { "leap", "slam", "charge", "leap", "melee" }; e.next = 0; e.cd = 0.8; Banner("The chains snap!", "The Iron Warden leaps. Watch for the red circle."); }
      if (e.def.armorBreak) { e.armor *= 0.4; e.speed *= 1.25; e.tint = "broken"; Sparks(e.pos, 0xc0c8d8, 40); Banner("Armor shattered!", $"{e.name} is exposed and furious"); }
    }
    if (e == boss && e.def.arena != null && bossLocked && !map.rest) Arena(e, dt);
    e.t -= dt; double melee = e.r + 2.8;
    switch (e.state) {
      case "melee_chase": if (d < e.r + 2.2 || e.t <= 0) { e.state = "melee_wind"; e.t = e.def.claws > 0 ? e.def.claws : 0.5; e.Swing("attack", e.t); Warn(e.pos, melee, e.t); } return Chase(e, dt, speed * 1.1, d);
      case "melee_wind": if (e.t <= 0) { Ring(e.pos, melee, 0xff5030, 0.25); Sound("boss_hit", e.pos); if (d < melee) Hurt(e.atk * 1.2, e); HurtAllies(e.pos, melee, e.atk * 1.2); Done(); if (e.def.clawsRest > 0) Tire(e, e.def.clawsRest); } return false;
      case "slam_wind": if (e.t <= 0) { Slam(e, e.Mighty ? 5 : 4, 1.7); Done(); } return false;
      case "charge_wind": if (e.t <= 0) { e.state = "charging"; e.t = 0.65; e.hitYou = false; Sound("charge", e.pos); } return false;
      case "charging": { bool wall = level.Move(ref e.pos, e.dir * (17 * dt), e.r); if (!e.hitYou && e.pos.To(p.pos) < e.r + p.r + 0.5) { e.hitYou = true; Hurt(e.atk * 1.5, e); } if (e.t <= 0 || wall) { Done(); if (wall) { e.stun = 0.6; Shake(0.2); } } return true; }
      case "breath_wind": if (e.t <= 0) { show(new Cue { kind = "arc", a = e.pos, b = e.dir, r = 10, w = 70, color = 0xff7a1a, time = 0.5, style = "fire" }); Sound("fire_breath", e.pos); if (d < 10 + p.r && Math.Acos(Rules.Clamp(to.Dot(e.dir), -1, 1)) < 0.646) Hurt(e.atk * 1.5, e); HurtAllies(e.pos + e.dir * 5, 4.5, e.atk * 1.5); Done(); } return false;
      case "spin": { bool go = Chase(e, dt, speed * 0.75, d); e.yaw += dt * 18; if ((e.tick -= dt) <= 0) { e.tick = 0.4; Ring(e.pos, e.r + 2.2, 0xff4040, 0.25); if (e.pos.To(p.pos) < e.r + 2.2 + p.r) Hurt(e.atk * 0.6, e); HurtAllies(e.pos, e.r + 2.2, e.atk * 0.6); } if (e.t <= 0) Done(); return go; }
      case "nova_wind": if (e.t <= 0) { Ring(e.pos, 7.5, e.frost ? 0x9ae8ffu : 0x8a5aff, 0.5); Sound("nova", e.pos); if (d < 7.5 && Hurt(e.atk * 1.4, e) && e.frost) { p.slowT = 2.5; Say("Frozen! You're slowed."); } HurtAllies(e.pos, 7.5, e.atk * 1.4); Done(); if (e.def.novaRest > 0) Tire(e, e.def.novaRest); } return false;
      case "hook_wind": if (e.t <= 0) { Beam(e.pos, e.pos + e.dir * 12, 0xb0a090); Sound("chain", e.pos); if (OnLine(p.pos, e.pos, e.dir, 12, 0.7 + p.r) && Hurt(e.atk * 0.8, e)) { Say("Hooked!"); Reel(e, e.dir); } else Done(); } return false;
      case "pull_wind": Beam(e.pos, p.pos, 0x9aa4b8); if (e.t <= 0) { e.pullCd = 30; if (p.invuln > 0.15) { Say("You slipped the chain!"); return Done(); } Hurt(e.atk * 0.5, e); Say("Chained! The Warden drags you in."); p.dashT = 0; p.slowT = Math.Max(p.slowT, 1); Reel(e, to); } return false;
      case "lines_wind": if (e.t <= 0) { bool hit = false; foreach (double a in e.lines) { var way = V.At(a); Beam(e.pos, e.pos + way * 13, 0x9ae8ff); hit |= OnLine(p.pos, e.pos, way, 13, 0.8 + p.r); foreach (var x in allies) if (OnLine(x.pos, e.pos, way, 13, 0.8 + x.r)) HurtAlly(x, e.atk * 1.3); } Sound("ice", e.pos); if (hit && Hurt(e.atk * 1.3, e)) p.slowT = 1.5; Done(); } return false;
      case "leap_wind": if (e.t <= 0) { e.state = "leaping"; e.t = 0.6; } return false;
      case "leaping": { double k = Math.Min(1, 1 - e.t / 0.6); e.pos = e.leapFrom + (e.leapTo - e.leapFrom) * k; e.lift = (1 - Math.Pow(Math.Abs(2 * k - 1), 2.8)) * 3.2; if (e.t <= 0) { e.lift = 0; bool claws = e.def.leapR > 0; Slam(e, claws ? e.def.leapR : 4.4, claws ? e.def.leapDmg : 1.8); Done(); if (claws) Pattern(e, "melee", d, to, pace); } return true; }
      case "tired": if ((e.tick -= dt) <= 0) { e.tick = 0.25; Sparks(e.pos, 0xff9a50, 4); } if (e.t <= 0) { e.state = "chase"; e.tint = null; e.Flash(0xff6a2a); } return false;
    }
    e.cd -= dt; if (e.tint == "ash" && e.def.clawsRest > 0) e.tint = null; // a stun can cut his rest short
    if (e.def.leapFar > 0) { e.farT = d > e.def.leapFar ? e.farT + dt : 0; if (e.cd <= 0 && e.farT >= e.def.leapPatience) { e.farT = 0; Pattern(e, "leap", d, to, pace); return false; } }
    if (e.def.id == "warden" && e.chains && (e.pullCd -= dt) <= 0 && d > 7 && level.Sees(e.pos, p.pos)) { Pattern(e, "pull", d, to, pace); return false; }
    bool moved = d > e.r + 1.6 && Chase(e, dt, speed, d);
    if (e.cd <= 0) Pattern(e, e.patterns[e.next++ % e.patterns.Length], d, to, pace);
    return moved;
  }
  static bool OnLine(V q, V from, V dir, double len, double wide) { var d = q - from; double along = d.Dot(dir); return along >= 0 && along <= len && Math.Abs(d.x * dir.z - d.z * dir.x) < wide; }
  // Drags you to the boss's feet, then it slams.
  void Reel(Enemy e, V dir) { if (p.dead) return; var at = e.pos + dir * (e.r + 1.4); for (int i = 0; i < 12; i++) level.Move(ref p.pos, (at - p.pos) * (1.0 / (12 - i)), p.r); e.state = "slam_wind"; e.t = 0.9; e.Swing("slam", 0.9); Warn(e.pos, 5, 0.9); }

  void Pattern(Enemy e, string what, double d, V to, double pace) {
    void Wind(string state, double t, string how) { e.state = state; e.t = t; e.Swing(how, t); }
    void Rest(double more = 0) { e.state = "chase"; e.cd = pace + more; }
    void Fan(int side, double gap, double speed, double k, double size, uint color, string look, double slow = 0) { for (int i = -side; i <= side; i++) Bolt(e, to.Turn(i * gap), speed, 16, k, size, color, look, slow); }
    Sound("boss_" + what, e.pos); e.dir = to;
    switch (what) {
      case "melee": e.state = "melee_chase"; e.t = 2; break;
      case "slam": Wind("slam_wind", 1.05, "slam"); Warn(e.pos, e.Mighty ? 5 : 4, 1.05); break;
      case "charge": Wind("charge_wind", 0.75, "charge"); WarnLine(e.pos, to, 11, e.r * 2 + 0.6, 0.75); break;
      case "volley":
        if (!e.Mighty) { e.Swing("volley", 0.2); Fan(1, 0.14, 12, 0.8, 0.45, 0xff6a2a, "fire"); }
        else { e.Swing("volley", 0.55); WarnLine(e.pos, to, 12, 0.9, 0.55, 0xb070ff); Later(0.55, () => { if (e.dead) return; var aim = (p.pos - e.pos).Unit; int n = e.enraged ? 10 : 8; for (int i = 0; i < n; i++) Bolt(e, aim.Turn(i * 2 * Math.PI / n), 12, 18, e.def.orbs > 0 ? e.def.orbs : 0.8, 0.55, 0xb070ff, "arcane"); }); }
        Rest(0.4); break;
      case "nova": case "frost_nova": e.frost = what == "frost_nova"; double nova = e.def.novaWind > 0 ? e.def.novaWind : 1.3; Wind("nova_wind", nova, "nova"); Warn(e.pos, 7.5, nova, e.frost ? 0x9ae8ffu : 0x8a5aff); break;
      case "hook": Wind("hook_wind", 0.8, "hook"); WarnLine(e.pos, to, 12, 1.4, 0.8, 0xd8a060); break;
      case "pull": Wind("pull_wind", 0.9, "pull"); Say("The Warden readies its chain. Dodge!"); break;
      case "frost_lines": { int n = e.enraged ? 8 : 6; double a = Math.Atan2(to.z, to.x); e.lines = Enumerable.Range(0, n).Select(i => a + i * 2 * Math.PI / n).ToArray(); foreach (double l in e.lines) WarnLine(e.pos, V.At(l), 13, 1.6, 1, 0x6ac8ff); Wind("lines_wind", 1, "nova"); break; }
      case "poison_pools": for (int i = 0; i < (e.enraged ? 3 : 2); i++) Later(i * 0.6, () => { if (!e.dead) AddZone(new Zone { pos = p.pos, r = 2.4, t = 0.9, left = 7, every = 0.5, dmg = e.atk * 0.35, color = 0x8aff3a, from = e }); }); e.Swing("call", 0.3); Rest(0.6); break;
      case "meteor_rain": for (int i = 0; i < (e.enraged ? 4 : 3); i++) Later(i * 0.55, () => { if (!e.dead) AddZone(new Zone { pos = p.pos, r = 2.7, t = 1, left = 1, dmg = e.atk * 1.5, color = 0xff5a1a, from = e, sound = "explosion" }); }); e.Swing("call", 0.4); Rest(0.8); break;
      case "spit": e.Swing("attack", 0.2); Fan(e.enraged ? 2 : 1, 0.17, 11.5, 0.75, 0.5, 0x9aff4a, "venom"); Rest(); break;
      case "web": e.Swing("skill", 0.2); Fan(1, 0.2, 12, 0.6, 0.5, 0xe8e0f0, "web", 2.5); Rest(); break;
      case "breath": Wind("breath_wind", 0.9, "skill"); show(new Cue { kind = "warncone", a = e.pos, b = to, r = 10, w = 70, time = 0.9, color = 0xff3020 }); break;
      case "teleport": { Ring(e.pos, 2, 0xff2a2a); var at = p.pos - p.face * 3; if (level.Fits(at, e.r)) e.pos = at; Ring(e.pos, 2, 0xff2a2a); Wind("melee_wind", 0.65, "attack"); Warn(e.pos, e.r + 2.8, 0.65); break; }
      case "spin": Wind("spin", 1.8, "spin"); e.tick = 0.3; break;
      case "leap": { var land = p.pos; if (e.def.leapR > 0) for (double k = 0; k <= 1 && !level.Fits(land, e.r); k += 0.05) land = p.pos + (e.pos - p.pos) * k; if (!level.Fits(land, e.r)) goto case "slam"; e.leapFrom = e.pos; e.leapTo = land; Wind("leap_wind", 0.55, "leap"); Warn(land, e.def.leapR > 0 ? e.def.leapR : 4.4, 1.15, 0xff5030); break; }
      default: { // summon_*
        string id = what switch { "summon_skeletons" => "skeleton", "summon_goblins" => "goblin", "summon_imps" => "imp", "summon_spiders" => "spider", _ => "ogre" };
        for (int n = Math.Min(id == "ogre" ? 1 : e.Mighty ? 3 : 2, 6 - foes.Count(x => x.summoned)); n > 0; n--) { var at = e.pos + V.At(Rand(0, 6.28)) * 2.5; if (!level.IsWall(at)) { Spawn(id, at, summoned: true); Ring(at, 1.3, 0xb070ff); } }
        e.Swing("call", 0.4); Rest(); break;
      }
    }
  }

  // What the room itself does during some boss fights.
  void Arena(Enemy e, double dt) {
    var r = map.boss; V a = Level.Center(r.x, r.y), b = Level.Center(r.x + r.w - 1, r.y + r.h - 1), mid = Level.Center(r); e.arenaT -= dt;
    if (e.def.arena == "ash_tide") { // burning ash closes in from the walls
      double half = Math.Min(b.x - a.x, b.z - a.z) / 2 + 1; if (e.tide < 12 && e.tide + dt >= 12) Say("Burning ash creeps in from the walls. Stay near the middle!");
      e.tide += dt; double safe = Math.Max(4.5, half - Math.Max(0, e.tide - 15) * (half - 4.5) / 60);
      if (e.tide > 12 && e.arenaT <= 0) { e.arenaT = 0.5; Ring(mid, safe, 0x8a8090, 0.5); if (e.tide > 15 && p.pos.To(mid) > safe) Hurt(e.atk * 0.3, e); }
    } else if (e.arenaT <= 0) {
      if (e.def.arena == "rubble") { e.arenaT = e.enraged ? 5 : 7; for (int i = 0; i < (e.enraged ? 4 : 3); i++) AddZone(new Zone { pos = i == 0 ? p.pos : new V(Rand(a.x, b.x), Rand(a.z, b.z)), r = 1.8, t = 1.3, left = 1, dmg = e.atk * 1.1, color = 0xa08060, from = e }); return; }
      e.arenaT = e.enraged ? 6.5 : 9; bool across = Chance(0.5), aimed = Chance(0.6); var dir = across ? new V(1, 0) : new V(0, 1); double len = (across ? b.x - a.x : b.z - a.z) + 2;
      var from = across ? new V(a.x - 1, aimed ? p.pos.z : Rand(a.z, b.z)) : new V(aimed ? p.pos.x : Rand(a.x, b.x), a.z - 1);
      WarnLine(from, dir, len, 1.8, 1.1, 0xc8b8a0); Later(1.1, () => { if (e.dead) return; Beam(from, from + dir * len, 0xe8d8c0); if (OnLine(p.pos, from, dir, len, 0.9 + p.r)) Hurt(e.atk * 1.2, e); });
    }
  }

  // ---------- death ----------
  void Kill(Enemy e) {
    if (e.dead) return;
    if (e.def.rise > 0 && !e.rose && !e.summoned && !e.golden && !e.free && Chance(e.def.rise)) { e.rose = true; e.down = 2.6; e.hp = 1; e.poison = 0; e.state = "idle"; return; } // some zombies get back up once
    e.dead = true; foes.Remove(e); Sound(e.big ? "boss_die" : e.def.id + "_die", e.pos); Sparks(e.pos, e.golden ? 0xffd040u : 0xbfb6a8, e.big ? 30 : 10);
    if (stats.Talent("rampage") > 0) { rampage = rampageT > time ? Math.Min(5, rampage + 1) : 1; rampageT = time + 6; }
    Heal(stats.hp * stats.Talent("feast") * asc["healMul"]);
    if (e.trial) TrialKill();
    if (e.free) return;
    double streakK = 1; hero.kills++; hero.run.kills++; if (!e.summoned) feat("kill " + e.def.id, 1, false); if (e.kind == "mini") hero.run.minis++;
    if (!e.summoned) { streak = (time <= streakT ? streak : 0) + (e.isBoss ? 5 : e.big ? 3 : 1); streakT = time + 4; streakK = Rules.StreakMul(streak); if (streak > hero.run.bestStreak) { hero.run.bestStreak = streak; feat("bestStreak", streak, true); } }
    double gold = Rules.Round(luck.Int((int)e.gold[0], (int)Math.Max(e.gold[0], e.gold[1])) * (Sig == "goblinking" ? 1.6 : 1) * stats.goldMul * stats.mods["goldMul"] * streakK); hero.gold += gold; hero.run.gold += gold; Float(e.pos, $"+{gold}g", "gold", 0.6);
    if (!e.summoned) {
      var (lo, hi) = e.def.embers != null ? ((int)e.def.embers[0], (int)e.def.embers[1]) : e.isBoss ? (40, 60) : e.big ? (15, 25) : (1, 3);
      double embers = Rules.Round(luck.Int(lo, hi) * Rules.Scale(floor).gold * (e.golden ? 4 : 1) * (Curse.embers > 0 ? Curse.embers : 1) * (e.affix != null ? 3 : 1) * (Has("ember_magnet") ? 1.3 : 1) * (Sig == "emberking" ? 1.4 : 1) * stats.mods["emberMul"] * streakK);
      hero.embers += embers; hero.run.embers += embers; Float(e.pos, $"+{embers} embers", "ember", 1.2);
    }
    if (e.affix != null) feat("elites", 1, false); if (e.golden) feat("goldenKills", 1, false);
    if (e.affix == "explosive") AddZone(new Zone { pos = e.pos, r = 3, t = 0.9, left = 1, dmg = e.atk * 1.6, color = 0xff8a2a, from = e });
    if (Curse.@volatile && !e.big) AddZone(new Zone { pos = e.pos, r = 2.2, t = 0.7, left = 1, dmg = e.atk * 1.1, color = 0xff6a1a, from = e });
    if (Has("bone_charm") && Chance(0.12)) Heal(stats.hp * 0.05 * asc["healMul"], true);
    if (Has("soul_lantern")) hero.mp = Math.Min(stats.mp, hero.mp + stats.mp * 0.04);
    if (hero.classId == "deathknight" && !e.isBoss) souls.Add(new Soul { pos = e.pos, t = 5 });
    if (Sig == "lichlord" && !e.isBoss && Chance(0.2)) Summon("ghoul", 12, 0.9).pos = e.pos;
    int up = Rules.GainXp(hero, Rules.Round(e.xp * (1 + (streakK - 1) / 2)), floor);
    if (e.shrine) DropRarity(e.pos, "epic");
    if (e.def.relentless) { Say("The Ash Hunter falls. The ash settles... for now."); Bonus("hunter", e.pos); }
    if (e.golden) {
      Bonus("golden", e.pos); Ring(e.pos, 4, 0xffd040, 1);
      if (Chance(0.5)) { bool leg = Chance(0.1125); DropRarity(e.pos, leg ? "legendary" : "epic"); Banner("Golden treasure!", leg ? "A legendary item dropped" : "An epic item dropped"); }
      else { int n = Chance(0.5) ? 1 : 2; hero.skillPoints += n; Banner("Golden treasure!", n == 1 ? "+1 skill point" : "+2 skill points"); }
    } else if (e.role is "vault" or "keeper") GuardianDown(e);
    else if (e.def.id == "merchant_demon") DemonDown(e);
    else if (e.isBoss) BossDown(e);
    else if (e.big) DropItem(e.pos, Rules.MakeLoot(luck, floor, "mini", hero.classId));
    else if (Chance(Rules.MobDropChance(floor))) DropItem(e.pos, Rules.MakeLoot(luck, floor, "mob", hero.classId));
    if (up > 0) LevelUp(up);
  }
  void LevelUp(int n) { Banner($"Level {hero.level}!", n == 1 ? "+1 skill point. Open the menu to spend it." : $"+{n} skill points. Open the menu to spend them."); Ring(p.pos, 3, 0xffd040, 0.8); Sound("level_up"); Refresh(); }
  void DropItem(V at, Item it) { drops.Add(new Drop { pos = at, item = it }); }
  void DropRarity(V at, string rarity) => DropItem(at, Rules.MakeItem(luck, luck.Pick(Rules.Slots), rarity, floor, hero.classId));
  void Bonus(string source, V at) {
    string got = Rules.BonusRarity(luck, source, floor);
    if (got == "epic") DropRarity(at, "epic"); else if (got == "mythic") { DropItem(at, Rules.MakeMythic(luck, floor)); Banner("A MYTHIC weapon!", "Wild stats that surge every floor. Any class can use it."); }
  }

  public bool relicDue;
  void BossDown(Enemy e) {
    bossDead = true; slowMo = 0.9; boss = null; hero.bossKills++; hero.run.bosses++; feat("bosses", 1, false); if (e.def.id == "emberking") feat("emberking", 1, false); if (!bossHurtMe) feat("flawlessBoss", 1, false);
    Sound("victory"); show(new Cue { kind = "mood", text = "calm" }); Banner($"{e.name} defeated!", map.rest ? "He won't be selling anything now." : "The stairs to the next floor are open.");
    if (e.def.secret) { feat("secretBoss", 1, false); DropRarity(e.pos + new V(1.5, 0), "legendary"); }
    relicDue = true; Later(1.6, OfferRelic);
    if (!map.rest) level.Shut(map.gates, false);
    var spot = new[] { new V(3, 0), new V(-3, 0), new V(0, 3), new V(0, -3) }.Select(o => StairsAt + o).FirstOrDefault(s => level.Fits(s, 0.5)); if (!level.Fits(spot, 0.5)) spot = e.pos;
    DropItem(spot, Rules.MakeLoot(luck, floor, "boss", hero.classId)); Bonus("boss", spot); if (hero.Diff.bossPotion) hero.hpPotions++;
    if (Data.SoulWeapons.ContainsKey(e.def.id)) { Rules.AddSoul(hero, e.def.id); hero.triumph = new Timed { id = e.def.id, until = floor + 2 }; Later(2.8, () => Say($"+1 soul of {e.name}. Use it at the trader (Souls). Its boon is yours through the next floor.")); }
    foreach (var x in foes.ToList()) if (x.summoned) { x.free = true; Kill(x); }
  }
  public void OfferRelic() {
    if (!relicDue || p.dead) return; relicDue = false; var pick = Rules.RelicChoices(hero, luck);
    if (pick.Count > 0) show(new Cue { kind = "relics", list = pick }); else { double n = Rules.Round(60 * Rules.Scale(floor).gold); hero.embers += n; Banner("Every relic found", $"+{n} embers instead"); }
  }
  public void TakeRelic(string id) { if (Has(id)) return; hero.relics.Add(id); Refresh(); feat("relics", 1, false); Banner(Data.Relics[id].name, Data.Relics[id].desc); Sound("loot"); }
}
