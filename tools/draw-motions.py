"""Hand-made motions, drawn from key poses and written on the skeleton Meshy's own motions use, so they sit beside them in tools/motions.

    python3 tools/draw-motions.py

Centimetres on a 1.75 m body facing +z, its left at +x. Each key: time, then only what changes from standing ready:
R, L: where the hands are. staff: which way its head points. hip: how far the hips move. turn: the whole body turned left.
bow, twist: the back bent forward and turned left. nod: the head bent forward. Hands, staff and feet turn with the body.
"""
import os
import numpy as np
from scipy.interpolate import PchipInterpolator
from scipy.spatial.transform import Rotation as Rot

HERE = os.path.join(os.path.dirname(__file__), "motions")
READY = dict(R=(-29, 104, 20), L=(31, 96, 14), staff=(-.45, .75, .5), hip=(0, -5, 0), turn=0, bow=4, twist=0, nod=0)
UP = (0, 1, 0)
NECRO = {
    "necro_bolt": [(0, {}), (.28, dict(R=(-34, 128, -12), staff=(0, .35, .94), L=(22, 118, 38), twist=-32, hip=(0, -6, -7), bow=-5)), (.5, dict(R=(-10, 130, 56), staff=(0, .12, 1), L=(36, 100, -15), twist=28, hip=(0, -9, 11), bow=15)), (.68, dict(R=(-11, 129, 53), staff=(0, .2, 1), L=(36, 100, -13), twist=24, hip=(0, -9, 10), bow=13)), (1.1, {})],
    "necro_claw": [(0, {}), (.26, dict(L=(24, 126, -6), R=(-34, 110, 16), staff=UP, twist=26, hip=(0, -7, -5), bow=2)), (.5, dict(L=(8, 136, 57), R=(-36, 108, 10), staff=UP, twist=-30, hip=(0, -8, 10), bow=12)), (.68, dict(L=(8, 137, 55), R=(-36, 108, 10), staff=UP, twist=-27, hip=(0, -8, 9), bow=10)), (1.1, {})],
    "necro_spear": [(0, {}), (.32, dict(R=(-26, 166, -20), staff=(0, .2, .98), L=(16, 142, 46), twist=-38, hip=(0, -4, -9), bow=-14, nod=8)), (.55, dict(R=(-8, 128, 54), staff=(0, -.25, .97), L=(34, 96, -22), twist=38, hip=(0, -15, 16), bow=28, nod=-16)), (.75, dict(R=(-9, 122, 50), staff=(0, -.3, .95), L=(34, 96, -18), twist=34, hip=(0, -15, 14), bow=26, nod=-16)), (1.25, {})],
    "necro_ward": [(0, {}), (.3, dict(R=(-9, 112, 27), L=(5, 124, 28), staff=UP, hip=(0, -16, 0), bow=18, nod=14)), (.55, dict(R=(-28, 174, 16), L=(50, 142, 8), staff=(.05, 1, 0), hip=(0, 0, 0), bow=-9, nod=-12)), (.95, dict(R=(-28, 172, 17), L=(51, 136, 10), staff=(.05, 1, 0), hip=(0, -1, 0), bow=-8, nod=-10)), (1.45, {})],
    "necro_pact": [(0, {}), (.32, dict(L=(0, 126, 15), R=(-32, 98, 14), staff=(-.3, .9, .3), hip=(0, -16, -3), bow=32, nod=22)), (.58, dict(L=(50, 154, -6), R=(-49, 152, -4), staff=(-.5, .86, 0), hip=(0, 1, 5), bow=-19, nod=-26)), (1, dict(L=(51, 150, -5), R=(-50, 148, -4), staff=(-.5, .86, 0), hip=(0, 0, 4), bow=-16, nod=-22)), (1.45, {})],
    "necro_reap": [(0, {}), (.25, dict(turn=-55, R=(-44, 114, -8), L=(-8, 118, 22), staff=(-.9, .1, -.4), hip=(0, -9, 0), bow=6)), (.55, dict(turn=150, R=(-38, 104, 38), L=(-4, 110, 38), staff=(-.8, -.05, .6), hip=(0, -15, 0), bow=16)), (.85, dict(turn=320, R=(-40, 106, 30), L=(4, 108, 34), staff=(-.8, .05, .6), hip=(0, -11, 0), bow=10)), (1.2, dict(turn=360))],
    "necro_siphon": [(0, {}), (.24, dict(L=(26, 122, 4), R=(-36, 110, 12), staff=UP, twist=18, hip=(0, -6, -3))), (.45, dict(L=(6, 142, 56), R=(-36, 110, 8), staff=UP, twist=-30, hip=(0, -9, 11), bow=13)), (.7, dict(L=(12, 122, 15), R=(-36, 112, 10), staff=UP, twist=16, hip=(0, -12, -9), bow=-9, nod=8)), (.9, dict(L=(12, 124, 16), R=(-36, 112, 10), staff=UP, twist=13, hip=(0, -11, -8), bow=-8, nod=6)), (1.35, {})],
    "necro_slam": [(0, {}), (.32, dict(R=(-9, 176, 14), L=(4, 162, 18), staff=(0, 1, -.15), hip=(0, 1, -3), bow=-13, nod=-14)), (.55, dict(R=(-9, 92, 42), L=(5, 78, 40), staff=(0, .97, .25), hip=(0, -30, 5), bow=30, nod=-8)), (.9, dict(R=(-9, 94, 42), L=(5, 80, 40), staff=(0, .97, .25), hip=(0, -28, 5), bow=28, nod=-10)), (1.4, {})],
    "necro_blight": [(0, {}), (.3, dict(R=(-38, 152, -4), staff=(-.35, .9, -.25), L=(26, 112, 30), twist=-30, hip=(0, -4, -5), bow=-8)), (.55, dict(R=(-2, 100, 46), staff=(.35, -.5, .8), L=(36, 100, -10), twist=30, hip=(0, -15, 9), bow=24, nod=6)), (.8, dict(R=(-28, 98, 42), staff=(-.5, -.45, .75), L=(38, 104, -6), twist=-6, hip=(0, -15, 8), bow=22, nod=6)), (1.3, {})],
    "necro_wail": [(0, {}), (.32, dict(R=(8, 112, 34), staff=(.75, .4, .5), L=(22, 96, 30), twist=36, hip=(0, -17, 0), bow=24, nod=12)), (.6, dict(R=(-50, 146, 20), staff=(-.6, .6, .5), L=(48, 146, 22), twist=-18, hip=(0, -3, 5), bow=-9, nod=-16)), (1, dict(R=(-50, 142, 22), staff=(-.6, .6, .5), L=(49, 141, 24), twist=-14, hip=(0, -4, 4), bow=-7, nod=-13)), (1.45, {})],
    "necro_cage": [(0, {}), (.32, dict(L=(26, 66, 38), R=(-36, 100, 12), staff=UP, twist=-12, hip=(0, -27, 3), bow=34, nod=-6)), (.55, dict(L=(14, 168, 36), R=(-36, 112, 8), staff=UP, twist=-8, hip=(0, -2, 2), bow=-7, nod=-10)), (.85, dict(L=(15, 160, 32), R=(-36, 112, 8), staff=UP, twist=-8, hip=(0, -3, 2), bow=-5, nod=-8)), (1.3, {})],
}

def skeleton(path):
    order, parent, offset, stack, name = [], {}, {}, [], None
    for line in open(path):
        w = line.split()
        if not w: continue
        if w[0] in ("ROOT", "JOINT"): name = w[1]; order.append(name); parent[name] = stack[-1] if stack else None
        elif w[0] == "End": name = "end"
        elif w[0] == "{": stack.append(name)
        elif w[0] == "}": stack.pop()
        elif w[0] == "OFFSET" and name != "end": offset[name] = np.array(w[1:4], float)
        elif w[0] == "MOTION": break
    return order, parent, offset

def unit(v): return v / max(1e-9, np.linalg.norm(v))
def between(a, b):  # the shortest turn from a to b
    a, b = unit(a), unit(b); axis = np.cross(a, b); s = np.linalg.norm(axis)
    return Rot.identity() if s < 1e-7 else Rot.from_rotvec(axis / s * np.arctan2(s, a @ b))
def reach(start, goal, a, b, pole):  # two bones of length a and b from start to goal: which way each one points
    to = goal - start; d = np.clip(np.linalg.norm(to), abs(a - b) + 1, (a + b) * .995); way = unit(to)
    x = (a * a - b * b + d * d) / (2 * d); knee = start + way * x + unit(pole - way * (pole @ way)) * np.sqrt(max(0, a * a - x * x))
    return unit(knee - start), unit(start + way * d - knee)

def draw(name, keys, source=os.path.join(HERE, "heavy_charge.bvh")):
    order, parent, off = skeleton(source); head = open(source).read().split("MOTION")[0]
    flat = lambda k: np.concatenate([np.atleast_1d(np.array({**READY, **k}[c], float)) for c in READY]); times = [t for t, _ in keys]
    path = PchipInterpolator(times, np.array([flat(k) for _, k in keys])); frames = []
    staff0 = between(np.array([-.35, -.93, .1]), np.array([-1., 0, 0])).apply(unit(np.array([-.49, .28, .83])))  # in the palm, arms out
    for f in range(round(times[-1] * 30) + 1):
        v, at, p = path(min(times[-1], f / 30)), 0, {}
        for c, d in READY.items(): n = np.size(d); p[c] = v[at:at + n] if n > 1 else v[at]; at += n
        p["bow"] *= 1.5; p["twist"] *= 1.5  # he's small and seen from above
        whole = Rot.from_euler("y", p["turn"], degrees=True); D = {n: whole for n in order}; back = lambda k: whole * Rot.from_euler("yx", [p["twist"] * k, p["bow"] * k], degrees=True)
        D["Root"] = Rot.identity(); D["Spine1"], D["Spine2"], D["Chest"] = back(.35), back(.7), back(1); pos = {"Root": np.zeros(3), "Hips": np.array([0, 100., 0]) + whole.apply(p["hip"])}
        look = whole * Rot.from_euler("yx", [p["twist"] * .25, p["bow"] * .4 + p["nod"]], degrees=True)
        for n in order[2:]:
            if n in ("Neck1", "Neck2"): D[n] = Rot.concatenate([back(1), look]).mean()
            elif n in ("Head", "HeadEnd", "Jaw", "LeftEye", "RightEye"): D[n] = look
            elif "Shoulder" in n: D[n] = D["Chest"]
            pos[n] = pos[parent[n]] + D[parent[n]].apply(off[n])
            side = n.replace("Arm", "") if n in ("LeftArm", "RightArm") else None
            if side:
                out = 1 if side == "Left" else -1; fore, hand = side + "ForeArm", side + "Hand"; goal = whole.apply(p[side[0]])
                up, low = reach(pos[n], goal, np.linalg.norm(off[fore]), np.linalg.norm(off[hand]), whole.apply([out * .7, -1, -.5])); rest = np.array([out, 0., 0])
                D[n] = between(D["Chest"].apply(rest), up) * D["Chest"]; D[fore] = between(D[n].apply(rest), low) * D[n]; D[hand] = D[fore]
                if out < 0: D[hand] = between(D[fore].apply(staff0), whole.apply(p["staff"])) * D[fore]
            if n in ("LeftLeg", "RightLeg"):
                s = n[:-3]; out = 1 if s == "Left" else -1; sole = sum(off[b] for b in ("Hips", n, s + "Shin", s + "Foot")); goal = whole.apply(sole + [out * 6, 0, 9 * out])
                up, low = reach(pos[n], goal, np.linalg.norm(off[s + "Shin"]), np.linalg.norm(off[s + "Foot"]), whole.apply([out * .25, 0, 1]))
                D[n] = between(whole.apply(off[s + "Shin"]), up) * whole; D[s + "Shin"] = between(whole.apply(off[s + "Foot"]), low) * whole
            for finger in ("Thumb", "Index", "Middle", "Ring", "Pinky"):
                if finger in n: D[n] = D[n.split("Hand")[0] + "Hand"]
        row = []
        for n in order:
            turn = (D[parent[n]].inv() * D[n] if parent[n] else Rot.identity()).as_euler("ZYX", degrees=True) if n != "Hips" else D[n].as_euler("ZYX", degrees=True)
            if n in ("Root", "Hips"): row += list(pos[n])
            row += list(turn)
        frames.append(" ".join(f"{x:.3f}".rstrip("0").rstrip(".") if abs(x) >= 5e-4 else "0" for x in row))
    with open(os.path.join(HERE, name + ".bvh"), "w") as out: out.write(f"{head}MOTION\nFrames: {len(frames)}\nFrame Time: 0.03333333333333333\n" + "\n".join(frames) + "\n")

for name, keys in NECRO.items(): draw(name, keys)
