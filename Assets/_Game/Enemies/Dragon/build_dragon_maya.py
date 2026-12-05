"""
"Abyss Drake" - an original humanoid dragon, built in Maya (run with mayapy, no UI needed):
    "C:/Program Files/Autodesk/Maya2027/bin/mayapy.exe" build_dragon_maya.py <output folder>

Style: tall (~2.7 m) dark-armoured dragon-knight standing upright on digitigrade legs, glowing red crystal
blades (forearms, wing-blades, tail blade, knee spikes), swept-back horns plus a crown of upright horns,
long curling tail. Named joints (empty groups) so it can be animated procedurally in Unity:
  Hips, Torso, Neck, Head, Jaw, Shoulder_R/L, Elbow_R/L, Hand_R/L, Wing_R/L, Leg_R/L, Knee_R/L, Ankle_R/L,
  Foot_R/L, Tail1..Tail6, TailTip.
Faces +Z, Y up, metres. The character's RIGHT side is at -X in Maya (Unity flips X on import).
Writes AbyssDrake.fbx and AbyssDrake.mb into the output folder.
"""
import sys, os, math
import maya.standalone
maya.standalone.initialize(name="python")
import maya.cmds as cmds
import maya.mel as mel
import maya.api.OpenMaya as om

OUT = sys.argv[1] if len(sys.argv) > 1 else os.getcwd()
os.makedirs(OUT, exist_ok=True)
cmds.file(new=True, force=True)
cmds.currentUnit(linear="m")

# ------------------------------------------------------------------ materials
MATS = {}
def mat(name, rgb, glow=(0, 0, 0)):
    sh = cmds.shadingNode("lambert", asShader=True, name="M_" + name)
    cmds.setAttr(sh + ".color", *rgb, type="double3")
    cmds.setAttr(sh + ".incandescence", *glow, type="double3")
    cmds.setAttr(sh + ".diffuse", 0.9)
    sg = cmds.sets(renderable=True, noSurfaceShader=True, empty=True, name="M_" + name + "SG")
    cmds.connectAttr(sh + ".outColor", sg + ".surfaceShader", force=True)
    MATS[name] = sg

mat("Hide",    (0.25, 0.25, 0.29))            # slate-grey scaled hide
mat("Armor",   (0.07, 0.07, 0.09))            # near-black plates
mat("Belly",   (0.34, 0.33, 0.37))            # lighter grey underside
mat("Red",     (0.80, 0.04, 0.09), (0.30, 0.0, 0.02))   # red trim lines
mat("Crystal", (0.92, 0.08, 0.14), (0.45, 0.02, 0.05))  # glowing blades
mat("Claw",    (0.55, 0.03, 0.06))
mat("Eye",     (1.00, 0.30, 0.25), (1.0, 0.15, 0.1))

# ------------------------------------------------------------------ helpers (all positions are WORLD space)
def wpos(node):
    return om.MVector(*cmds.xform(node, query=True, worldSpace=True, translation=True))

def joint(name, parent, p):
    g = cmds.group(empty=True, name=name, parent=parent) if parent else cmds.group(empty=True, name=name)
    local = om.MVector(*p) - (wpos(parent) if parent else om.MVector())
    cmds.setAttr(g + ".translate", local.x, local.y, local.z)
    return g

def place(obj, parent, p, rot=(0, 0, 0), s=(1, 1, 1), m="Hide", smooth=40):
    cmds.polySoftEdge(obj, angle=smooth, constructionHistory=False)
    cmds.delete(obj, constructionHistory=True)
    cmds.sets(obj, edit=True, forceElement=MATS[m])
    obj = cmds.parent(obj, parent)[0]
    local = om.MVector(*p) - wpos(parent)
    cmds.setAttr(obj + ".translate", local.x, local.y, local.z)
    cmds.setAttr(obj + ".rotate", *rot)
    cmds.setAttr(obj + ".scale", *s)
    return obj

def aim_euler(d):
    e = om.MVector(0, 1, 0).rotateTo(om.MVector(*d).normalize()).asEulerRotation()
    return tuple(math.degrees(a) for a in (e.x, e.y, e.z))

def sphere(name, parent, p, s, m="Hide", rot=(0, 0, 0), seg=(16, 10), smooth=180):
    o = cmds.polySphere(radius=1.0, subdivisionsX=seg[0], subdivisionsY=seg[1], name=name)[0]
    return place(o, parent, p, rot, s, m, smooth)

def seg(name, parent, a, b, r0, r1, m="Hide", sides=10, smooth=60, flat=1.0):
    """Tapered tube from world point a (radius r0) to b (radius r1). flat < 1 squashes it front-to-back."""
    a, b = om.MVector(*a), om.MVector(*b)
    d = b - a
    h = d.length()
    o = cmds.polyCylinder(radius=r0, height=h, subdivisionsX=sides, subdivisionsY=2, subdivisionsCaps=0, name=name)[0]
    cmds.move(0, h / 2, 0, o + ".vtx[*]", relative=True)
    top = "%s.vtx[%d:%d]" % (o, sides * 2, sides * 3 - 1)
    mid = "%s.vtx[%d:%d]" % (o, sides, sides * 2 - 1)
    if abs(r1 - r0) > 1e-5:
        cmds.scale(r1 / r0, 1, r1 / r0, top, relative=True, pivot=(0, h, 0))
        k = (r0 + r1) / 2 / r0
        cmds.scale(k, 1, k, mid, relative=True, pivot=(0, h / 2, 0))
    if flat != 1.0:
        cmds.scale(1, 1, flat, o + ".vtx[*]", relative=True, pivot=(0, 0, 0))
    return place(o, parent, tuple(a), aim_euler(d), (1, 1, 1), m, smooth)

def spike(name, parent, base, direction, r, h, m="Armor", sides=6, sq=(1, 1), smooth=40):
    """Cone with its BASE at 'base' pointing along 'direction'. sq squashes it (blade-like when sq[1] is small)."""
    o = cmds.polyCone(radius=r, height=h, subdivisionsX=sides, name=name)[0]
    cmds.move(0, h / 2, 0, o + ".vtx[*]", relative=True)
    if sq != (1, 1):
        cmds.scale(sq[0], 1, sq[1], o + ".vtx[*]", relative=True, pivot=(0, 0, 0))
    return place(o, parent, base, aim_euler(direction), (1, 1, 1), m, smooth)

def blade(name, parent, base, direction, width, length, thick=0.02, m="Crystal", flip=0.0):
    """Flat crystal blade (a 4-sided cone squashed thin). 'flip' rolls it about its own length (degrees)."""
    o = cmds.polyCone(radius=width, height=length, subdivisionsX=4, name=name)[0]
    cmds.move(0, length / 2, 0, o + ".vtx[*]", relative=True)
    cmds.scale(1, 1, thick / width, o + ".vtx[*]", relative=True, pivot=(0, 0, 0))
    cmds.rotate(0, 45 + flip, 0, o + ".vtx[*]", relative=True, pivot=(0, 0, 0))
    return place(o, parent, base, aim_euler(direction), (1, 1, 1), m, 10)

def chain(name, parent, pts, radii, m="Armor", sides=8):
    """Smoothly bent tapering horn/tail made from tube segments with balls at the bends."""
    for i in range(len(pts) - 1):
        seg("%s_%d" % (name, i), parent, pts[i], pts[i + 1], radii[i], radii[i + 1], m, sides)
        if 0 < i:
            sphere("%s_k%d" % (name, i), parent, pts[i], (radii[i],) * 3, m, seg=(sides, 6))

def mirror(p, side):
    return (p[0] * side, p[1], p[2])

R, L = -1, 1

# ------------------------------------------------------------------ hierarchy
root = cmds.group(empty=True, name="AbyssDrake")
hips = joint("Hips", root, (0, 1.12, 0))
sphere("Pelvis", hips, (0, 1.12, -0.01), (0.23, 0.15, 0.17), "Armor")
for side in (L, R):   # hip plates (tassets)
    blade("Tasset_%s" % ("L" if side == L else "R"), hips, (side * 0.17, 1.16, 0.04), (side * 0.35, -1, 0.15), 0.12, 0.32, 0.03, "Armor")
    seg("TassetTrim_%s" % ("L" if side == L else "R"), hips, (side * 0.15, 1.12, 0.12), (side * 0.25, 0.86, 0.16), 0.012, 0.004, "Red", 6)

torso = joint("Torso", hips, (0, 1.22, 0))
seg("Abdomen", torso, (0, 1.16, 0), (0, 1.58, 0.01), 0.19, 0.24, "Hide", 14, flat=0.78)
for i, y in enumerate((1.24, 1.33, 1.42, 1.51)):   # segmented belly plates
    sphere("BellyPlate%d" % i, torso, (0, y, 0.14), (0.13 - i * 0.003, 0.05, 0.05), "Belly", seg=(12, 6))
sphere("Chest", torso, (0, 1.72, 0.0), (0.33, 0.25, 0.21), "Hide", seg=(20, 12))
sphere("Lats", torso, (0, 1.6, -0.03), (0.3, 0.18, 0.17), "Hide", seg=(16, 10))
sphere("ChestPlateL", torso, (L * 0.13, 1.77, 0.1), (0.17, 0.13, 0.12), "Armor", rot=(-10, L * 15, L * -12))
sphere("ChestPlateR", torso, (R * 0.13, 1.77, 0.1), (0.17, 0.13, 0.12), "Armor", rot=(-10, R * 15, R * -12))
for side in (L, R):   # glowing V lines down the chest
    t = "L" if side == L else "R"
    seg("ChestLine_" + t, torso, (side * 0.24, 1.86, 0.15), (side * 0.03, 1.6, 0.21), 0.013, 0.01, "Red", 6)
    seg("RibLine_" + t, torso, (side * 0.03, 1.58, 0.21), (side * 0.15, 1.3, 0.15), 0.01, 0.006, "Red", 6)
sphere("Core", torso, (0, 1.6, 0.205), (0.035, 0.05, 0.02), "Crystal", seg=(8, 6))
# dorsal spines down the back
for i, (y, z) in enumerate(((1.9, -0.15), (1.78, -0.19), (1.64, -0.2), (1.5, -0.17), (1.36, -0.15), (1.22, -0.15))):
    spike("Spine%d" % i, torso, (0, y, z), (0, 0.5, -1), 0.05 - i * 0.004, 0.2 - i * 0.015, "Armor", 4, sq=(0.35, 1))

# ---- neck + head
neck = joint("Neck", torso, (0, 1.9, 0.0))
seg("NeckTube", neck, (0, 1.86, -0.02), (0, 2.14, 0.06), 0.12, 0.09, "Hide", 10)
sphere("Throat", neck, (0, 2.0, 0.05), (0.07, 0.11, 0.06), "Belly")
for i, y in enumerate((1.95, 2.05)):
    spike("NeckSpike%d" % i, neck, (0, y, -0.06), (0, 0.3, -1), 0.035, 0.14, "Armor", 4, sq=(0.35, 1))

head = joint("Head", neck, (0, 2.2, 0.06))
sphere("Skull", head, (0, 2.25, 0.03), (0.14, 0.13, 0.17), "Armor", seg=(16, 10))
# long armoured snout
snout = seg("Snout", head, (0, 2.22, 0.12), (0, 2.2, 0.4), 0.095, 0.04, "Armor", 8, flat=0.8)
spike("NoseHorn", head, (0, 2.245, 0.34), (0, 0.6, 1), 0.02, 0.09, "Crystal", 4)
seg("BrowRidgeL", head, (L * 0.03, 2.3, 0.3), (L * 0.12, 2.33, 0.08), 0.018, 0.03, "Armor", 6)
seg("BrowRidgeR", head, (R * 0.03, 2.3, 0.3), (R * 0.12, 2.33, 0.08), 0.018, 0.03, "Armor", 6)
for side in (L, R):   # angry glowing eye slits
    t = "L" if side == L else "R"
    sphere("Eye_" + t, head, (side * 0.085, 2.275, 0.175), (0.05, 0.017, 0.035), "Eye", rot=(0, side * 30, side * -18), seg=(10, 6))
    seg("SnoutLine_" + t, head, (side * 0.05, 2.255, 0.36), (side * 0.11, 2.27, 0.14), 0.006, 0.006, "Red", 5)
jaw = joint("Jaw", head, (0, 2.17, 0.05))
seg("LowerJaw", jaw, (0, 2.16, 0.05), (0, 2.14, 0.35), 0.07, 0.03, "Armor", 8, flat=0.6)
for i, x in enumerate((-0.04, 0.04)):
    spike("Fang%d" % i, jaw, (x, 2.17, 0.31), (0, 1, 0.2), 0.009, 0.045, "Belly", 4)
for side in (L, R):   # cheek spikes swept back
    t = "L" if side == L else "R"
    spike("Cheek_" + t, head, (side * 0.1, 2.2, 0.02), (side * 0.6, -0.1, -1), 0.03, 0.17, "Armor", 4, sq=(0.4, 1))
# two big swept-back horns
for side in (L, R):
    t = "L" if side == L else "R"
    chain("Horn_" + t, head, [mirror(p, side) for p in ((0.09, 2.33, 0.0), (0.16, 2.41, -0.1), (0.21, 2.46, -0.27),
                                                        (0.24, 2.48, -0.46), (0.25, 2.53, -0.66))],
          (0.055, 0.044, 0.032, 0.018, 0.003), "Armor")
    # crown of tall upright horns with red inner edges
    chain("Crown_" + t, head, [mirror(p, side) for p in ((0.04, 2.33, 0.07), (0.08, 2.5, 0.03), (0.15, 2.68, -0.03),
                                                         (0.17, 2.82, 0.0))],
          (0.028, 0.022, 0.012, 0.002), "Armor", 6)
    blade("CrownEdge_" + t, head, mirror((0.07, 2.44, 0.06), side), mirror((0.35, 1, -0.1), side), 0.03, 0.3, 0.01, "Crystal")
    spike("CrownBarb_" + t, head, mirror((0.13, 2.62, -0.02), side), mirror((1, 0.4, 0), side), 0.018, 0.1, "Armor", 4)

# ---- arms: long, clawed, crystal blades along the forearms, spiked pauldrons
for side in (R, L):
    t = "R" if side == R else "L"
    S, E, H = mirror((0.36, 1.86, -0.01), side), mirror((0.52, 1.47, 0.0), side), mirror((0.6, 1.1, 0.08), side)
    sh = joint("Shoulder_" + t, torso, S)
    sphere("Pauldron_" + t, sh, mirror((0.38, 1.9, -0.01), side), (0.16, 0.12, 0.15), "Armor", rot=(0, 0, side * -20))
    seg("PauldronTrim_" + t, sh, mirror((0.27, 1.92, 0.1), side), mirror((0.5, 1.82, 0.1), side), 0.01, 0.01, "Red", 5)
    spike("PauldronSpike1_" + t, sh, mirror((0.44, 1.97, 0.0), side), mirror((0.6, 1, -0.2), side), 0.05, 0.26, "Armor", 5)
    spike("PauldronSpike2_" + t, sh, mirror((0.47, 1.92, -0.07), side), mirror((1, 0.3, -0.5), side), 0.04, 0.2, "Armor", 5)
    spike("PauldronSpike3_" + t, sh, mirror((0.38, 1.98, -0.09), side), mirror((0.2, 1, -0.6), side), 0.035, 0.17, "Crystal", 4)
    seg("UpperArm_" + t, sh, S, E, 0.11, 0.085, "Hide", 12)
    sphere("Bicep_" + t, sh, mirror((0.45, 1.66, 0.03), side), (0.095, 0.15, 0.095), "Hide", rot=(0, 0, side * 22))
    el = joint("Elbow_" + t, sh, E)
    sphere("ElbowBall_" + t, el, E, (0.09, 0.09, 0.09), "Armor")
    spike("ElbowSpike_" + t, el, E, mirror((0.3, 0.2, -1), side), 0.03, 0.16, "Armor", 4, sq=(0.4, 1))
    seg("Forearm_" + t, el, E, H, 0.095, 0.07, "Armor", 12)
    sphere("Gauntlet_" + t, el, mirror((0.565, 1.3, 0.04), side), (0.1, 0.16, 0.1), "Armor", rot=(0, 0, side * 12))
    seg("ForearmLine_" + t, el, mirror((0.58, 1.43, 0.05), side), mirror((0.645, 1.14, 0.12), side), 0.008, 0.006, "Red", 5)
    # two-piece crystal blade fin running along the outside of the forearm and sweeping past the elbow
    blade("ArmBlade_" + t, el, mirror((0.63, 1.2, 0.05), side), mirror((0.35, 1, -0.35), side), 0.1, 0.7, 0.015, "Crystal", side * 90)
    blade("ArmBladeB_" + t, el, mirror((0.64, 1.32, 0.05), side), mirror((0.75, 0.6, -0.2), side), 0.07, 0.42, 0.012, "Crystal", side * 90)
    hd = joint("Hand_" + t, el, H)
    sphere("Palm_" + t, hd, mirror((0.61, 1.06, 0.09), side), (0.075, 0.08, 0.065), "Hide")
    for i, (dx, dz) in enumerate(((-0.03, 0.04), (0.0, 0.05), (0.03, 0.035))):
        k = mirror((0.61 + dx, 1.02, 0.09 + dz), side)
        seg("Finger%d_%s" % (i, t), hd, k, (k[0], k[1] - 0.07, k[2] + 0.03), 0.022, 0.017, "Hide", 6)
        spike("Claw%d_%s" % (i, t), hd, (k[0], k[1] - 0.07, k[2] + 0.03), (0, -1, 0.6), 0.019, 0.1, "Claw", 5)
    k = mirror((0.57, 1.05, 0.13), side)
    spike("Thumb_" + t, hd, k, mirror((-0.4, -0.6, 1), side), 0.016, 0.08, "Claw", 5)

# ---- blade-wings on the back: a dark strut with glowing crystal feathers fanning out
for side in (R, L):
    t = "R" if side == R else "L"
    W = mirror((0.14, 1.86, -0.17), side)
    wg = joint("Wing_" + t, torso, W)
    sphere("WingRoot_" + t, wg, W, (0.06, 0.06, 0.06), "Armor")
    elbow = mirror((0.55, 2.3, -0.42), side)
    tip = mirror((1.05, 2.15, -0.55), side)
    seg("WingArm_" + t, wg, W, elbow, 0.06, 0.045, "Armor", 8)
    sphere("WingJoint_" + t, wg, elbow, (0.045, 0.045, 0.045), "Armor")
    seg("WingFore_" + t, wg, elbow, tip, 0.045, 0.014, "Armor", 8)
    spike("WingClaw_" + t, wg, elbow, mirror((0.1, 1, 0.1), side), 0.025, 0.14, "Armor", 4)
    for i in range(5):
        f = i / 4.0
        base = (elbow[0] + (tip[0] - elbow[0]) * f, elbow[1] + (tip[1] - elbow[1]) * f, elbow[2] + (tip[2] - elbow[2]) * f)
        d = mirror((0.25 + f * 0.9, -1.0 + f * 0.35, -0.25), side)
        blade("WingBlade%d_%s" % (i, t), wg, base, d, 0.13 - f * 0.03, 0.8 - abs(f - 0.35) * 0.5, 0.014, "Crystal")

# ---- digitigrade legs: thick thigh, backward-bent shin, long foot on its toes
for side in (R, L):
    t = "R" if side == R else "L"
    Hp, K, A, F = mirror((0.15, 1.08, 0.0), side), mirror((0.2, 0.68, 0.17), side), mirror((0.22, 0.27, -0.12), side), mirror((0.22, 0.06, 0.02), side)
    lg = joint("Leg_" + t, hips, Hp)
    seg("Thigh_" + t, lg, Hp, K, 0.15, 0.1, "Hide", 12)
    sphere("ThighMuscle_" + t, lg, mirror((0.18, 0.92, 0.07), side), (0.13, 0.2, 0.13), "Hide", rot=(-22, 0, 0))
    blade("ThighPlate_" + t, lg, mirror((0.2, 1.02, 0.08), side), (side * 0.08, -1, 0.42), 0.1, 0.36, 0.03, "Armor")
    seg("ThighLine_" + t, lg, mirror((0.25, 0.98, 0.08), side), mirror((0.26, 0.74, 0.17), side), 0.008, 0.006, "Red", 5)
    kn = joint("Knee_" + t, lg, K)
    sphere("KneeCap_" + t, kn, K, (0.1, 0.1, 0.1), "Armor")
    blade("KneeBlade_" + t, kn, (K[0], K[1] + 0.02, K[2] + 0.04), (side * 0.1, 0.45, 1), 0.05, 0.22, 0.015, "Crystal", side * 90)
    seg("Shin_" + t, kn, K, A, 0.09, 0.06, "Armor", 10)
    spike("ShinSpur_" + t, kn, ((K[0] + A[0]) / 2, (K[1] + A[1]) / 2, (K[2] + A[2]) / 2 - 0.04), (0, 0.4, -1), 0.03, 0.15, "Armor", 4, sq=(0.4, 1))
    an = joint("Ankle_" + t, kn, A)
    sphere("AnkleBall_" + t, an, A, (0.055, 0.055, 0.055), "Armor")
    seg("Metatarsal_" + t, an, A, F, 0.06, 0.05, "Hide", 8)
    spike("HeelSpike_" + t, an, A, (0, 0.2, -1), 0.03, 0.14, "Armor", 4)
    ft = joint("Foot_" + t, an, F)
    sphere("FootPad_" + t, ft, (F[0], 0.05, F[2] + 0.02), (0.07, 0.045, 0.08), "Armor")
    for i, dx in enumerate((-0.045, 0.0, 0.045)):
        k = (F[0] + dx, 0.05, F[2] + 0.07)
        seg("Toe%d_%s" % (i, t), ft, k, (k[0] + dx * 0.6, 0.035, k[2] + 0.1), 0.022, 0.016, "Hide", 6)
        spike("ToeClaw%d_%s" % (i, t), ft, (k[0] + dx * 0.6, 0.035, k[2] + 0.1), (0, -0.4, 1), 0.017, 0.08, "Claw", 5)

# ---- long tail sweeping behind and curling to one side, ending in a crystal blade
TP = [(0, 1.08, -0.15), (0, 0.98, -0.45), (0, 0.78, -0.8), (0.04, 0.52, -1.12), (0.16, 0.3, -1.42),
      (0.36, 0.18, -1.66), (0.62, 0.17, -1.8)]
TR = (0.16, 0.135, 0.11, 0.085, 0.062, 0.042, 0.024)
parent = hips
for i in range(len(TP) - 1):
    tj = joint("Tail%d" % (i + 1), parent, TP[i])
    seg("TailSeg%d" % (i + 1), tj, TP[i], TP[i + 1], TR[i], TR[i + 1], "Hide", 10)
    sphere("TailBall%d" % (i + 1), tj, TP[i], (TR[i],) * 3, "Hide", seg=(10, 6))
    mid = tuple((TP[i][k] + TP[i + 1][k]) / 2 for k in range(3))
    sphere("TailPlate%d" % (i + 1), tj, (mid[0], mid[1] + TR[i] * 0.75, mid[2]), (TR[i] * 0.8, TR[i] * 0.35, TR[i] * 1.4), "Armor",
           rot=(math.degrees(math.atan2(TP[i][1] - TP[i + 1][1], TP[i][2] - TP[i + 1][2])) * -1, 0, 0), seg=(10, 6))
    if i < 5:
        spike("TailSpike%d" % (i + 1), tj, (mid[0], mid[1] + TR[i] * 0.9, mid[2]), (0, 1, -0.9), TR[i] * 0.4, 0.07 + TR[i] * 0.6,
              "Crystal" if i % 2 else "Armor", 4, sq=(0.35, 1))
    parent = tj
tip = joint("TailTip", parent, TP[-1])
blade("TailBlade", tip, TP[-1], (1, 0.15, -0.35), 0.11, 0.45, 0.02, "Crystal", 90)
blade("TailBladeB", tip, TP[-1], (0.35, 0.1, -1), 0.07, 0.3, 0.015, "Crystal", 90)

# ------------------------------------------------------------------ save + export
cmds.select(root)
mb = os.path.join(OUT, "AbyssDrake.mb").replace("\\", "/")
fbx = os.path.join(OUT, "AbyssDrake.fbx").replace("\\", "/")
cmds.file(rename=mb)
cmds.file(save=True, type="mayaBinary")

cmds.loadPlugin("fbxmaya", quiet=True)
for c in ["FBXResetExport", "FBXExportSmoothingGroups -v true", "FBXExportUpAxis y", "FBXExportInputConnections -v false",
          "FBXExportEmbeddedTextures -v false", "FBXExportCameras -v false", "FBXExportLights -v false",
          "FBXExportFileVersion -v FBX202000"]:
    try:
        mel.eval(c)
    except Exception as ex:
        print("FBX option skipped:", c, ex)
cmds.select(root)
mel.eval('FBXExport -f "%s" -s' % fbx)

tris = sum(cmds.polyEvaluate(m, triangle=True) for m in cmds.ls(type="mesh"))
bb = cmds.exactWorldBoundingBox(root)
print("DRAGON_OK", fbx, "tris", tris, "height %.2f" % (bb[4] - bb[1]))
maya.standalone.uninitialize()
