using System.Collections.Generic;

// Which file plays for what the simulation calls a sound. Abilities and attacks come from the web version's tables.
public static class SoundNames {
  static readonly Dictionary<string, string> Same = new() {
    ["card"] = "card_flip", ["fire"] = "fire_cast", ["ice"] = "frost_nova", ["trap"] = "snare", ["chest"] = "chest_open", ["boss_aggro"] = "boss_roar", ["boss_melee"] = "boss_swing", ["boss_slam"] = "swing_heavy", ["boss_charge"] = "charge_rush", ["boss_volley"] = "spell_cast", ["boss_nova"] = "magic_nova", ["boss_frost_nova"] = "magic_nova", ["boss_hook"] = "chain", ["boss_pull"] = "chain", ["boss_frost_lines"] = "frost_nova", ["boss_poison_pools"] = "venom", ["boss_meteor_rain"] = "meteor_call", ["boss_spit"] = "venom", ["boss_web"] = "spell_cast", ["boss_breath"] = "fire_breath", ["boss_teleport"] = "blink", ["boss_spin"] = "whoosh", ["boss_leap"] = "whoosh",
  };
  public static string File(string name) => Data.SoundFor.TryGetValue(name, out var file) || Same.TryGetValue(name, out file) ? file : name.StartsWith("boss_summon") ? "raise_dead" : name;
}
