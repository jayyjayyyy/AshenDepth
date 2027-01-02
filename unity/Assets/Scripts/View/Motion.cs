using System.Collections.Generic;
using System.Linq;
using UnityEngine;

// Natural movement on top of the model's own clips: strides that match the ground, leaning, twisting into a swing, folding
// around a blow and falling the way it pushed. Only the drawing moves. Ported from src/game/motion.js, without its leg IK and ragdoll.
public class Motion {
  public class Gait { public float speed, strike, length; } // speed: metres a second for someone one metre tall. strike: when the left foot lands, 0-1
  public readonly List<Transform> legs = new(); // the hips and everything under the thighs
  public Gait run, walk; public float phase = Random.value, runK = 1, moving; public Vector3 push = Vector3.forward;
  readonly Transform hips, neck, head; readonly List<Transform> spine = new(), arms = new(), thighs = new(), shins = new(); readonly List<(Transform bone, Quaternion raw)> turned = new();
  Vector3 last, speed, force, bend, bendSpeed; Quaternion facing; float yaw, leanX, leanZ, turn, way = 1; bool fresh = true;
  float swingT, swingHit, twist, fold; // the swing being played

  public Motion(Transform body) {
    var all = body.GetComponentsInChildren<Transform>(); Transform Bone(string n) => all.FirstOrDefault(t => t.name == n);
    hips = Bone("Hips"); neck = Bone("neck"); head = Bone("Head"); if (!hips || !neck) { hips = null; return; }
    for (var b = neck.parent; b && b != hips; b = b.parent) spine.Insert(0, b); // Meshy numbers the spine backwards on some
    foreach (var s in new[] { "Left", "Right" }) { if (Bone(s + "Arm") is { } a) arms.Add(a); if (Bone(s + "UpLeg") is { } t) { thighs.Add(t); legs.AddRange(t.GetComponentsInChildren<Transform>().Where(x => !x.name.StartsWith("cloth_"))); } if (Bone(s + "Leg") is { } l) shins.Add(l); }
    if (legs.Count > 0) legs.Insert(0, hips);
  }

  // Follows where the body really goes, and returns how it should stand.
  public Quaternion Track(Vector3 at, Quaternion want, bool walking, float tall, float dt) {
    if (fresh) { fresh = false; last = at; facing = want; yaw = want.eulerAngles.y; }
    if (dt <= 0) return Lean();
    var step = at - last; step.y = 0; last = at; if (step.magnitude / dt > 26) { step = Vector3.zero; speed = force = Vector3.zero; } // a blink or a pull, not a step
    facing = Quaternion.Slerp(facing, want, 1 - Mathf.Exp(-14 * dt)); var was = speed; speed = Vector3.Lerp(speed, step / dt, 1 - Mathf.Exp(-16 * dt)); force = Vector3.Lerp(force, (speed - was) / dt, 1 - Mathf.Exp(-10 * dt));
    float v = speed.magnitude; moving = Mathf.Lerp(moving, walking ? 1 : 0, 1 - Mathf.Exp(-12 * dt));
    var ahead = facing * Vector3.forward; var side = facing * Vector3.right; float heavy = Mathf.Clamp(2.3f / tall, 0.45f, 1.15f), k = 1 - Mathf.Exp(-9 * dt); // big things lean less
    leanX += (Mathf.Clamp(Vector3.Dot(force, ahead) * 0.007f + Vector3.Dot(speed, ahead) * 0.016f, -0.2f, 0.26f) * heavy - leanX) * k; leanZ += (Mathf.Clamp(-Vector3.Dot(force, side) * 0.011f, -0.24f, 0.24f) * heavy - leanZ) * k;
    // The legs point where the body travels while the chest keeps facing the target. Past sideways they walk backwards instead.
    float to = 0, back = 1; if (walking && v > 0.4f) { to = Vector3.SignedAngle(ahead, speed, Vector3.up); if (Mathf.Abs(to) > (way < 0 ? 76 : 104)) { back = -1; to = Mathf.DeltaAngle(0, to + 180); } }
    way = back; turn += (Mathf.Clamp(to, -70, 70) - turn) * (1 - Mathf.Exp(-11 * dt));
    if (run != null && walking) {
      var w = walk ?? run; float vw = w.speed * tall, vr = Mathf.Max(run.speed * tall, vw * 1.05f); runK += ((walk == null ? 1 : Mathf.SmoothStep(0, 1, (v - vw * 1.05f) / Mathf.Max(0.01f, (vr - vw) * 0.75f))) - runK) * k;
      float beat = Mathf.Lerp(1 / w.length, 1 / run.length, runK), stride = Mathf.Lerp(vw * w.length, vr * run.length, runK); phase = Mathf.Repeat(phase + way * dt * beat * Mathf.Clamp(v / Mathf.Max(0.001f, stride * beat), 0.45f, 1.8f), 1);
    }
    // A blow bends the body, and it springs back.
    for (float left = dt; left > 0; left -= 0.012f) { float h = Mathf.Min(left, 0.012f); bendSpeed += (-bend * 105 - bendSpeed * 9.5f) * h; bend += bendSpeed * h; } bend = Vector3.ClampMagnitude(bend, 0.75f);
    if (swingHit > 0) swingT += dt;
    return Lean();
  }
  Quaternion Lean() => facing * Quaternion.Euler(leanX * Mathf.Rad2Deg, 0, leanZ * Mathf.Rad2Deg) * (hips ? Quaternion.identity : Quaternion.Euler(Rear(), 0, 0) * Quaternion.Inverse(facing) * Tip(bend, 32) * facing);
  float Rear() { if (swingHit <= 0 || fold <= 0) return 0; float c = Coil(0) * fold; return c < 0 ? c * 30 : c * 12; } // a beast with no spine to fold rears up, then comes down
  static Quaternion Tip(Vector3 to, float degrees) => to.sqrMagnitude < 1e-5f ? Quaternion.identity : Quaternion.AngleAxis(to.magnitude * degrees, Vector3.Cross(Vector3.up, to));

  public void Hit(Vector3 from, float hard) { if (from.sqrMagnitude < 1e-4f) return; push = from.normalized; bendSpeed = Vector3.ClampMagnitude(bendSpeed + push * (9 * hard), 11); }
  // hitIn: seconds until the blow lands. big: how far the body folds over it, as an overhead slam does.
  public void Swing(float hitIn, float turnInto, float big) { swingT = 0; swingHit = hitIn; twist = turnInto; fold = big; }
  // -1 while coiling, whips to +1 through the strike, then lets go. lead: seconds early.
  float Coil(float lead) { float t = swingT - swingHit + lead, w = Mathf.Max(0.12f, swingHit); return t < -0.1f ? -Mathf.Sin(Mathf.PI / 2 * Mathf.Clamp01((t + w) / Mathf.Max(0.02f, w - 0.1f))) : t < 0.04f ? -1 + 2 * Mathf.SmoothStep(0, 1, (t + 0.1f) / 0.14f) : 1 - Mathf.SmoothStep(0, 1, (t - 0.04f) / 0.3f); }

  // Takes last frame's bends off again, before the clips play.
  public void Restore() { foreach (var (b, raw) in turned) b.localRotation = raw; turned.Clear(); }
  void Turn(Transform b, Quaternion by) { turned.Add((b, b.localRotation)); b.rotation = by * b.rotation; }
  public void Apply(bool legsRun) {
    if (!hips) return; var right = facing * Vector3.right; float hipTurn = legsRun ? turn * moving : 0, into = 0, over = 0;
    if (swingHit > 0) { into = twist; over = fold * (Coil(0) < 0 ? Coil(0) * 0.3f : Coil(0)); if (swingT > swingHit + 0.4f) swingHit = 0; }
    Turn(hips, Quaternion.AngleAxis(hipTurn + (into != 0 ? Coil(0.075f) * 9 * into : 0), Vector3.up));
    int n = Mathf.Max(1, spine.Count); foreach (var b in spine) Turn(b, Tip(bend, 54f / n) * Quaternion.AngleAxis(over * 50 / n, right) * Quaternion.AngleAxis((-hipTurn + (into != 0 ? Coil(0.03f) * 12 * into : 0)) / n, Vector3.up));
    if (bend.sqrMagnitude > 1e-4f) { Turn(neck, Tip(bend, 26)); foreach (var a in arms) Turn(a, Tip(bend, 40)); }
    if (head && over != 0) Turn(head, Quaternion.AngleAxis(-over * 30, right)); // eyes stay up
  }

  // Goes limp: k runs from 0, standing, to 1, on the floor. The pose it died in is the starting point.
  public Quaternion Fall(float k) {
    Restore(); if (hips) {
      var right = facing * Vector3.right; float limp = Mathf.Sin(Mathf.Min(1, k * 1.15f) * Mathf.PI * 0.62f);
      foreach (var b in spine) Turn(b, Tip(push, -26f * limp / spine.Count) * Quaternion.AngleAxis(10 * limp, right)); if (head) Turn(head, Tip(push, 34 * k));
      for (int i = 0; i < thighs.Count; i++) Turn(thighs[i], Quaternion.AngleAxis((i == 0 ? -34 : -12) * limp, right)); for (int i = 0; i < shins.Count; i++) Turn(shins[i], Quaternion.AngleAxis((i == 0 ? 58 : 30) * limp, right));
      for (int i = 0; i < arms.Count; i++) Turn(arms[i], Tip(push, -46 * limp) * Quaternion.AngleAxis((i == 0 ? 20 : -20) * k, Vector3.up));
    }
    return Tip(push, 88 * k) * facing;
  }
}
