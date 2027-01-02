using System.Collections.Generic;
using System.Linq;
using UnityEngine;

// Plays what the simulation asks for. Recorded clips come in pairs (sword_slash_1 and _2); everything else is one file per name.
public class Sounds {
  readonly List<AudioSource> voices = new(); int next; readonly AudioSource drone, drums; readonly Dictionary<string, AudioClip[]> clips = new(); readonly Dictionary<string, float> last = new(); V ear;
  public Sounds(Transform parent) {
    AudioSource Voice(bool loop) { var a = parent.gameObject.AddComponent<AudioSource>(); a.playOnAwake = false; a.loop = loop; return a; }
    for (int i = 0; i < 18; i++) voices.Add(Voice(false)); drone = Voice(true); drums = Voice(true); drone.clip = Resources.Load<AudioClip>("web/music/calm"); Volume(); drone.Play();
  }
  public void Volume() { drone.volume = Saves.Kept.music; drums.volume = Saves.Kept.music * 0.8f; }
  public void Mood(string mood) { if (mood == "calm") { drums.Stop(); return; } drums.clip = Resources.Load<AudioClip>("web/music/" + mood); drums.Play(); }
  public void Hear(V at) => ear = at;
  AudioClip[] Find(string name) {
    if (clips.TryGetValue(name, out var c)) return c;
    var file = SoundNames.File(name); c = new[] { file, file + "_1", file + "_2" }.Select(f => Resources.Load<AudioClip>("web/sounds/" + f)).Where(x => x).ToArray(); return clips[name] = c;
  }
  public void Play(string name, V? at = null) {
    float volume = Saves.Kept.sound, far = at is { } p ? (float)p.To(ear) : 0; volume *= 1 - Mathf.Clamp01((far - 7) / 19); var list = Find(name);
    if (volume < 0.03f || list.Length == 0 || (last.TryGetValue(name, out float t) && Time.unscaledTime - t < 0.06f)) return; last[name] = Time.unscaledTime;
    var v = voices[next = (next + 1) % voices.Count]; v.clip = list[Random.Range(0, list.Length)]; v.volume = volume; v.pitch = Random.Range(0.95f, 1.05f); v.panStereo = at is { } q ? Mathf.Clamp((float)(q.x - ear.x) / 14, -0.7f, 0.7f) : 0; v.Play();
  }
}
