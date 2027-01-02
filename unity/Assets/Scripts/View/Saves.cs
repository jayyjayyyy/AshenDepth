using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using Newtonsoft.Json;
using UnityEngine;

// What the phone remembers: the run at its last bonfire and at the start of this floor, and everything kept between runs.
public class Kept {
  public Dictionary<string, double> counts = new(); public HashSet<string> unlocked = new(), feats = new(); public List<string> notes = new();
  public float sound = 0.8f, music = 0.6f; public string difficulty = "normal"; public bool told, shadows = true;
}
public static class Saves {
  public static readonly Dictionary<string, (string stat, int need, string text)> Locked = new() { ["deathknight"] = ("bossDeaths", 10, "Die in a boss fight 10 times"), ["jester"] = ("goldenKills", 1, "Defeat a golden enemy"), ["ranger"] = ("flawlessBoss", 1, "Defeat a floor boss without taking a hit in the fight") };
  static Kept kept; static bool dirty; public static Kept Kept => kept ??= Read<Kept>("kept") ?? new();
  static string Path(string name) => System.IO.Path.Combine(Application.persistentDataPath, name + ".json");
  static T Read<T>(string name) where T : class {
    foreach (var file in new[] { Path(name), Path(name) + ".old" }) try { if (File.Exists(file) && JsonConvert.DeserializeObject<T>(File.ReadAllText(file)) is { } v) return v; } catch (Exception e) { Debug.LogWarning($"{file}: {e.Message}"); }
    return null;
  }
  // Written beside the old one first, so closing the app mid-save can't lose both.
  static void Write(string name, object data) {
    try { string file = Path(name); File.WriteAllText(file + ".new", JsonConvert.SerializeObject(data)); if (File.Exists(file)) File.Copy(file, file + ".old", true); File.Copy(file + ".new", file, true); File.Delete(file + ".new"); }
    catch (Exception e) { Debug.LogError($"Could not save {name}: {e.Message}"); }
  }
  static void Drop(string name) { foreach (var end in new[] { "", ".old", ".new" }) File.Delete(Path(name) + end); }

  static Hero Load(string name) => Read<Hero>(name) is { classId: not null } h && Data.Classes.ContainsKey(h.classId) ? h : null;
  public static Hero Floor => Load("floor");
  public static Hero Bonfire { get { var h = Load("bonfire"); if (h != null) h.lost = Read<Lost>("lost"); return h; } }
  public static void Save(Hero h, bool rested) { Write("floor", h); if (rested) Write("bonfire", h); Flush(); }
  // The embers gathered since the last rest stay where you fell. Die again first and they're gone.
  public static void Died(Hero h, int floor) { double gone = h.embers - (Load("bonfire")?.embers ?? h.embers); Drop("floor"); Drop("lost"); if (gone > 0) Write("lost", new Lost { floor = floor, amount = gone }); Flush(); }
  public static void NewRun() { Drop("floor"); Drop("bonfire"); Drop("lost"); }
  public static void Keep() { dirty = false; Write("kept", Kept); }
  public static void Flush() { if (dirty) Keep(); } // kills are counted in memory and written now and then

  // ---------- everything as one code, to carry to another phone ----------
  const string Head = "ASHENU1:"; static readonly string[] Files = { "floor", "bonfire", "lost", "kept" };
  static string Sum(string s) { unchecked { uint h = 2166136261; foreach (char c in s) h = (h ^ c) * 16777619; return h.ToString("x8"); } }
  public static string Export() { Keep(); var b = Convert.ToBase64String(System.Text.Encoding.UTF8.GetBytes(JsonConvert.SerializeObject(Files.Where(f => File.Exists(Path(f))).ToDictionary(f => f, f => File.ReadAllText(Path(f)))))); return $"{Head}{b}.{Sum(b)}"; }
  // Null when it worked, otherwise why it didn't. Nothing is touched unless the whole code is good.
  public static string Import(string code) {
    code = string.Concat((code ?? "").Where(c => !char.IsWhiteSpace(c))); if (code.StartsWith("ASHEN1:")) return "That code is from the web version, which keeps its saves differently. It can't be used here.";
    if (!code.StartsWith(Head)) return "The clipboard doesn't hold an Ashen Depths backup code."; var part = code.Substring(Head.Length).Split('.'); if (part.Length != 2 || Sum(part[0]) != part[1]) return "That code is incomplete or changed. Copy the whole code and try again.";
    try {
      var all = JsonConvert.DeserializeObject<Dictionary<string, string>>(System.Text.Encoding.UTF8.GetString(Convert.FromBase64String(part[0]))); var fresh = JsonConvert.DeserializeObject<Kept>(all["kept"]); foreach (var f in new[] { "floor", "bonfire" }) if (all.TryGetValue(f, out var h)) JsonConvert.DeserializeObject<Hero>(h);
      NewRun(); foreach (var f in Files) if (all.TryGetValue(f, out var text)) Write(f, JsonConvert.DeserializeObject(text)); kept = fresh; return null;
    } catch (Exception e) { Debug.LogWarning(e); return "That code couldn't be read."; }
  }

  public static double Count(string stat) => Kept.counts.TryGetValue(stat, out var v) ? v : 0;
  public static bool Open(string hero) => !Locked.ContainsKey(hero) || Kept.unlocked.Contains(hero);
  public static int Ascension => (int)Math.Min(Data.Ascensions.Length, Count("ascension"));
  // Counts something done. Returns what it just unlocked.
  public static List<string> Feat(string stat, double n, bool best) {
    double was = Count(stat), now = best ? Math.Max(was, n) : was + n; if (now == was) return new(); Kept.counts[stat] = now; dirty = true; if (was == 0 && stat.StartsWith("kill ") && Data.Mobs.TryGetValue(stat.Substring(5), out var mob)) return new() { "New Codex entry: " + mob.name };
    var got = Locked.Where(l => l.Value.stat == stat && now >= l.Value.need && Kept.unlocked.Add(l.Key)).Select(l => $"{Data.Classes[l.Key].name} unlocked!").Concat(Data.Achievements.Where(a => a.stat == stat && now >= a.need && Kept.feats.Add(a.id)).Select(a => $"Achievement: {a.name}")).ToList();
    if (got.Count > 0) Keep(); return got;
  }
}
