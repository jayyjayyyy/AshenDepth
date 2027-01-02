using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using Newtonsoft.Json;
using UnityEngine;

// What the phone remembers: the run at its last bonfire and at the start of this floor, and everything kept between runs.
public class Kept {
  public Dictionary<string, double> counts = new(); public HashSet<string> unlocked = new(), feats = new();
  public float sound = 0.8f, music = 0.6f; public string difficulty = "normal"; public bool told;
}
public static class Saves {
  public static readonly Dictionary<string, (string stat, int need, string text)> Locked = new() { ["deathknight"] = ("bossDeaths", 10, "Die in a boss fight 10 times"), ["jester"] = ("goldenKills", 1, "Defeat a golden enemy"), ["ranger"] = ("flawlessBoss", 1, "Defeat a floor boss without taking a hit in the fight") };
  static Kept kept; public static Kept Kept => kept ??= Read<Kept>("kept") ?? new();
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
  public static Hero Floor => Load("floor"); public static Hero Bonfire => Load("bonfire");
  public static void Save(Hero h, bool rested) { Write("floor", h); if (rested) Write("bonfire", h); }
  public static void Died() => Drop("floor");
  public static void NewRun() { Drop("floor"); Drop("bonfire"); }
  public static void Keep() => Write("kept", Kept);

  public static double Count(string stat) => Kept.counts.TryGetValue(stat, out var v) ? v : 0;
  public static bool Open(string hero) => !Locked.ContainsKey(hero) || Kept.unlocked.Contains(hero);
  public static int Ascension => (int)Math.Min(Data.Ascensions.Length, Count("goal"));
  // Counts something done. Returns what it just unlocked.
  public static List<string> Feat(string stat, double n, bool best) {
    double was = Count(stat), now = best ? Math.Max(was, n) : was + n; if (now == was) return new(); Kept.counts[stat] = now;
    var got = Locked.Where(l => l.Value.stat == stat && now >= l.Value.need && Kept.unlocked.Add(l.Key)).Select(l => $"{Data.Classes[l.Key].name} unlocked!").Concat(Data.Achievements.Where(a => a.stat == stat && now >= a.need && Kept.feats.Add(a.id)).Select(a => $"Achievement: {a.name}")).ToList();
    Keep(); return got;
  }
}
