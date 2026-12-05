"""
Original chibi-anime hero for the game, built in Maya (run with mayapy, no UI needed):
    "C:/Program Files/Autodesk/Maya2027/bin/mayapy.exe" build_hero_maya.py <output folder>

Style: big head (~3.5 heads tall), large anime eyes, spiky stylised hair, adventurer's coat + scarf, sword.
The joints use the SAME names as the game's Knight model (Hips, Torso, Head, Cape, Shoulder_R/L, Elbow_R/L,
Hand_R/L, Sword, SwordTip, MagicPoint, Leg_R/L, Knee_R/L, Foot_R/L), so Knight Rig / Knight Combat animate it.
Faces +Z, Y up, metres. Maya is right-handed, so the character's RIGHT side is at -X here
(Unity flips X on import, putting it at +X there).
Writes Hero.fbx and Hero.mb into the output folder.
"""
import sys, os, math
import maya.standalone
maya.standalone.initialize(name="python")
import maya.cmds as cmds
import maya.api.OpenMaya as om

OUT = sys.argv[1] if len(sys.argv) > 1 else os.getcwd()
os.makedirs(OUT, exist_ok=True)
cmds.file(new=True, force=True)
cmds.currentUnit(linear="m")

# ------------------------------------------------------------------ materials
MATS = {}
def mat(name, rgb):
    sh = cmds.shadingNode("lambert", asShader=True, name="M_" + name)
    cmds.setAttr(sh + ".color", *rgb, type="double3")
    cmds.setAttr(sh + ".diffuse", 0.9)
    sg = cmds.sets(renderable=True, noSurfaceShader=True, empty=True, name="M_" + name + "SG")
    cmds.connectAttr(sh + ".outColor", sg + ".surfaceShader", force=True)
    MATS[name] = sg

mat("Skin",     (1.00, 0.84, 0.74))
mat("Hair",     (0.80, 0.86, 0.98))   # silver with a blue tint
mat("HairDark", (0.55, 0.62, 0.82))
mat("EyeWhite", (1.00, 1.00, 1.00))
mat("Iris",     (0.10, 0.62, 0.62))   # teal
mat("Pupil",    (0.03, 0.06, 0.10))
mat("Line",     (0.12, 0.08, 0.10))   # lashes / brows / mouth
mat("Mouth",    (0.55, 0.20, 0.22))
mat("Coat",     (0.14, 0.20, 0.42))   # navy
mat("Shirt",    (0.93, 0.93, 0.90))
mat("Gold",     (0.92, 0.72, 0.28))
mat("Scarf",    (0.78, 0.16, 0.20))   # red
mat("Leather",  (0.42, 0.26, 0.14))
mat("Pants",    (0.22, 0.22, 0.27))
mat("Blade",    (0.85, 0.90, 0.96))

# ------------------------------------------------------------------ helpers
def joint(name, parent, t):
    g = cmds.group(empty=True, name=name, parent=parent) if parent else cmds.group(empty=True, name=name)
    cmds.setAttr(g + ".translate", *t)
    return g

def place(obj, parent, t=(0, 0, 0), r=(0, 0, 0), s=(1, 1, 1), m="Coat", smooth=30):
    cmds.polySoftEdge(obj, angle=smooth, constructionHistory=False)
    cmds.delete(obj, constructionHistory=True)
    cmds.sets(obj, edit=True, forceElement=MATS[m])
    obj = cmds.parent(obj, parent)[0]
    cmds.setAttr(obj + ".translate", *t)
    cmds.setAttr(obj + ".rotate", *r)
    cmds.setAttr(obj + ".scale", *s)
    return obj

def sphere(name, parent, r, t, s=(1, 1, 1), rot=(0, 0, 0), m="Coat", seg=(16, 10), smooth=180):
    o = cmds.polySphere(radius=r, subdivisionsX=seg[0], subdivisionsY=seg[1], name=name)[0]
    return place(o, parent, t, rot, s, m, smooth)

def cyl(name, parent, r0, r1, h, t, rot=(0, 0, 0), m="Coat", sides=12, smooth=60):
    """Cylinder centred on t; bottom radius r0, top radius r1."""
    o = cmds.polyCylinder(radius=r0, height=h, subdivisionsX=sides, subdivisionsY=1, subdivisionsCaps=0, name=name)[0]
    if abs(r1 - r0) > 1e-5:
        cmds.scale(r1 / r0, 1, r1 / r0, "%s.vtx[%d:%d]" % (o, sides, sides * 2 - 1), relative=True, pivot=(0, h / 2, 0))
    return place(o, parent, t, rot, (1, 1, 1), m, smooth)

def box(name, parent, size, t, rot=(0, 0, 0), m="Coat", smooth=30):
    o = cmds.polyCube(width=size[0], height=size[1], depth=size[2], name=name)[0]
    return place(o, parent, t, rot, (1, 1, 1), m, smooth)

def cone(name, parent, r, h, base, direction, m="Hair", sides=6, smooth=40, sq=(1, 1)):
    """Cone whose BASE centre is at 'base' and which points along 'direction'."""
    o = cmds.polyCone(radius=r, height=h, subdivisionsX=sides, name=name)[0]
    cmds.move(0, h / 2, 0, o + ".vtx[*]", relative=True)          # base at origin, tip at +Y
    if sq != (1, 1):
        cmds.scale(sq[0], 1, sq[1], o + ".vtx[*]", relative=True, pivot=(0, 0, 0))
    d = om.MVector(*direction).normalize()
    e = om.MVector(0, 1, 0).rotateTo(d).asEulerRotation()
    return place(o, parent, base, tuple(math.degrees(a) for a in (e.x, e.y, e.z)), (1, 1, 1), m, smooth)

def torus(name, parent, r, sr, t, rot=(0, 0, 0), m="Gold", s=(1, 1, 1)):
    o = cmds.polyTorus(radius=r, sectionRadius=sr, subdivisionsX=20, subdivisionsY=6, name=name)[0]
    return place(o, parent, t, rot, s, m, 180)

R, L = -1, 1   # character's right side is -X in Maya

# ------------------------------------------------------------------ hierarchy (chibi: about 2.7 heads tall)
root = cmds.group(empty=True, name="Hero")
hips = joint("Hips", root, (0, 0.45, 0))
cyl("CoatSkirt", hips, 0.175, 0.15, 0.15, (0, -0.05, 0), m="Coat")
torus("SkirtTrim", hips, 0.174, 0.012, (0, -0.125, 0), m="Gold")

torso = joint("Torso", hips, (0, 0.04, 0))
cyl("Body", torso, 0.15, 0.14, 0.25, (0, 0.13, 0), m="Coat")
cyl("Belt", torso, 0.156, 0.156, 0.04, (0, 0.0, 0), m="Leather")
box("Buckle", torso, (0.05, 0.04, 0.02), (0, 0.0, 0.155), m="Gold")
box("CoatOpening", torso, (0.055, 0.21, 0.02), (0, 0.135, 0.14), m="Shirt")
box("TrimL", torso, (0.012, 0.22, 0.022), (0.033, 0.135, 0.142), m="Gold")
box("TrimR", torso, (0.012, 0.22, 0.022), (-0.033, 0.135, 0.142), m="Gold")
torus("Scarf", torso, 0.09, 0.04, (0, 0.26, 0.005), rot=(8, 0, 0), m="Scarf")
box("ScarfTail1", torso, (0.075, 0.2, 0.02), (0.05, 0.16, -0.16), rot=(16, 0, -6), m="Scarf")
box("ScarfTail2", torso, (0.065, 0.15, 0.02), (0.11, 0.18, -0.15), rot=(22, 0, -16), m="Scarf")

# coat tails behind (the rig sways the "Cape" joint)
cape = joint("Cape", torso, (0, 0.02, -0.135))
box("CoatTailL", cape, (0.13, 0.27, 0.02), (L * 0.07, -0.13, 0), rot=(6, 0, L * 5), m="Coat")
box("CoatTailR", cape, (0.13, 0.27, 0.02), (R * 0.07, -0.13, 0), rot=(6, 0, R * 5), m="Coat")
box("TailTrim", cape, (0.27, 0.015, 0.025), (0, -0.265, 0.005), m="Gold")

# ---- head: big and round, jaw tapered to a small anime chin
head = joint("Head", torso, (0, 0.27, 0))
cyl("Neck", head, 0.042, 0.042, 0.07, (0, 0.0, 0), m="Skin")
HR = 0.25
H = (0, 0.25, 0)   # head centre
face = cmds.polySphere(radius=HR, subdivisionsX=28, subdivisionsY=18, name="Face")[0]
for i in range(cmds.polyEvaluate(face, vertex=True)):
    v = "%s.vtx[%d]" % (face, i)
    x, y, z = cmds.pointPosition(v, world=True)
    if y < 0:   # narrow the lower half toward a small chin
        k = -y / HR
        cmds.xform(v, translation=(x * (1 - 0.30 * k), y * 1.02, z * (1 - 0.12 * k) + 0.03 * k * k), worldSpace=True)
place(face, head, H, (0, 0, 0), (1.06, 1.0, 0.98), "Skin", 180)
sphere("EarL", head, 0.04, (L * 0.255, 0.22, -0.01), s=(0.55, 1.15, 1.0), m="Skin")
sphere("EarR", head, 0.04, (R * 0.255, 0.22, -0.01), s=(0.55, 1.15, 1.0), m="Skin")

EY = 0.19   # eye height: below the middle of the head, anime-style
for side, tag in ((L, "L"), (R, "R")):
    x = side * 0.092
    ry = side * 17
    sphere("EyeWhite_" + tag, head, 1.0, (x, EY, 0.228), s=(0.062, 0.08, 0.02), rot=(0, ry, 0), m="EyeWhite")
    sphere("Iris_" + tag, head, 1.0, (x - side * 0.005, EY - 0.006, 0.244), s=(0.047, 0.066, 0.012), rot=(0, ry, 0), m="Iris")
    sphere("Pupil_" + tag, head, 1.0, (x - side * 0.006, EY - 0.01, 0.254), s=(0.024, 0.038, 0.008), rot=(0, ry, 0), m="Pupil")
    sphere("Shine_" + tag, head, 0.015, (x + side * 0.012, EY + 0.022, 0.262), m="EyeWhite", seg=(8, 6))
    sphere("Shine2_" + tag, head, 0.007, (x - side * 0.02, EY - 0.035, 0.258), m="EyeWhite", seg=(6, 4))
    box("Lash_" + tag, head, (0.085, 0.017, 0.016), (x + side * 0.004, EY + 0.077, 0.238), rot=(0, ry, side * -6), m="Line")
    box("LashFlick_" + tag, head, (0.025, 0.012, 0.014), (x + side * 0.05, EY + 0.062, 0.222), rot=(0, ry, side * -35), m="Line")
box("Mouth", head, (0.04, 0.009, 0.01), (0, 0.075, 0.236), m="Mouth")
box("MouthCornerL", head, (0.012, 0.008, 0.01), (L * 0.024, 0.079, 0.233), rot=(0, 0, L * 30), m="Mouth")
box("MouthCornerR", head, (0.012, 0.008, 0.01), (R * 0.024, 0.079, 0.233), rot=(0, 0, R * 30), m="Mouth")
sphere("Nose", head, 0.008, (0, 0.125, 0.254), m="Skin", seg=(6, 4))

# hair: big soft volume, chunky bangs over the forehead, layered spikes swept back, side locks, a cowlick
sphere("HairBack", head, 0.262, (0, 0.25, -0.05), s=(1.05, 1.03, 1.0), m="Hair", seg=(22, 14))
sphere("HairTop", head, 0.262, (0, 0.31, -0.02), s=(1.07, 0.94, 0.9), m="Hair", seg=(22, 14))
for i, x in enumerate((-0.17, -0.11, -0.055, 0.0, 0.055, 0.11, 0.17)):
    length = 0.2 - abs(x) * 0.25
    z = 0.2 - abs(x) * 0.35
    cone("Bang%d" % i, head, 0.068, length, (x, 0.47 - abs(x) * 0.25, z), (x * 1.3, -1.0, 0.45), sides=5, sq=(1, 0.45))
spikes = [(0, 0.5, -1), (0.5, 0.45, -0.9), (-0.5, 0.45, -0.9), (0.3, 0.95, -0.45), (-0.3, 0.95, -0.45),
          (0.85, 0.25, -0.5), (-0.85, 0.25, -0.5), (0.25, 0.05, -1), (-0.25, 0.05, -1), (0.65, -0.2, -0.75),
          (-0.65, -0.2, -0.75), (0, 1, -0.15), (0.95, 0.5, -0.1), (-0.95, 0.5, -0.1)]
for i, d in enumerate(spikes):
    v = om.MVector(*d).normalize()
    base = (H[0] + v.x * 0.2, H[1] + 0.05 + v.y * 0.2, H[2] - 0.04 + v.z * 0.2)
    cone("Spike%d" % i, head, 0.1, 0.2 + (i % 3) * 0.03, base, d, sides=5, sq=(1, 0.75))
cone("SideLockL", head, 0.065, 0.26, (L * 0.225, 0.27, 0.09), (L * 0.12, -1, 0.12), sides=5, sq=(0.55, 1))
cone("SideLockR", head, 0.065, 0.26, (R * 0.225, 0.27, 0.09), (R * 0.12, -1, 0.12), sides=5, sq=(0.55, 1))
cone("Cowlick", head, 0.035, 0.17, (0.03, 0.53, 0.04), (0.45, 1, 0.5), sides=5)

# ---- arms (short and chunky, chibi-style)
for side, tag in ((R, "R"), (L, "L")):
    sh = joint("Shoulder_" + tag, torso, (side * 0.165, 0.22, 0))
    sphere("ShoulderPuff_" + tag, sh, 0.068, (side * 0.008, 0.0, 0), m="Coat")
    cyl("Sleeve_" + tag, sh, 0.05, 0.058, 0.15, (0, -0.075, 0), m="Coat")
    if side == L:   # a single gold pauldron on the off-hand shoulder
        sphere("Pauldron", sh, 0.088, (side * 0.02, 0.03, 0), s=(1.1, 0.7, 1.1), m="Gold", seg=(12, 8))
    el = joint("Elbow_" + tag, sh, (0, -0.16, 0))
    cyl("Forearm_" + tag, el, 0.046, 0.05, 0.07, (0, -0.035, 0), m="Coat")
    cyl("Glove_" + tag, el, 0.048, 0.054, 0.08, (0, -0.1, 0), m="Leather")
    torus("Cuff_" + tag, el, 0.054, 0.012, (0, -0.065, 0), m="Gold")
    hand = joint("Hand_" + tag, el, (0, -0.15, 0))
    sphere("Fist_" + tag, hand, 0.052, (0, -0.02, 0.005), s=(0.95, 1.05, 1.0), m="Leather")
    if side == R:
        sword = joint("Sword", hand, (0, -0.03, 0))
        cmds.setAttr(sword + ".rotate", 90, 0, 0)            # blade (+Y) points forward (+Z) with the arm down
        cyl("Grip", sword, 0.017, 0.017, 0.14, (0, -0.02, 0), m="Leather", sides=8)
        sphere("Pommel", sword, 0.026, (0, -0.1, 0), m="Gold", seg=(8, 6))
        box("Guard", sword, (0.18, 0.028, 0.042), (0, 0.065, 0), m="Gold")
        cone("GuardWingL", sword, 0.017, 0.065, (0.09, 0.065, 0), (1, 0.6, 0), m="Gold", sides=4)
        cone("GuardWingR", sword, 0.017, 0.065, (-0.09, 0.065, 0), (-1, 0.6, 0), m="Gold", sides=4)
        blade = cmds.polyCube(width=0.056, height=0.62, depth=0.013, name="Blade")[0]
        cmds.scale(0.02, 1, 1, blade + ".vtx[2:5]", relative=True, pivot=(0, 0.31, 0))   # taper the top to a point
        place(blade, sword, (0, 0.39, 0), m="Blade", smooth=20)
        joint("SwordTip", sword, (0, 0.71, 0))
    else:
        joint("MagicPoint", hand, (0, -0.06, 0.06))

# ---- legs (short), with rounded boots
for side, tag in ((R, "R"), (L, "L")):
    leg = joint("Leg_" + tag, hips, (side * 0.075, -0.04, 0))
    cyl("Thigh_" + tag, leg, 0.054, 0.064, 0.17, (0, -0.085, 0), m="Pants")
    knee = joint("Knee_" + tag, leg, (0, -0.17, 0))
    cyl("Boot_" + tag, knee, 0.055, 0.064, 0.17, (0, -0.085, 0), m="Leather")
    torus("BootTrim_" + tag, knee, 0.064, 0.011, (0, -0.008, 0), m="Gold")
    foot = joint("Foot_" + tag, knee, (0, -0.18, 0))
    sphere("Shoe_" + tag, foot, 1.0, (0, -0.02, 0.035), s=(0.065, 0.05, 0.11), m="Leather", seg=(14, 8))

# ------------------------------------------------------------------ save + export
cmds.select(root)
mb = os.path.join(OUT, "Hero.mb").replace("\\", "/")
fbx = os.path.join(OUT, "Hero.fbx").replace("\\", "/")
cmds.file(rename=mb)
cmds.file(save=True, type="mayaBinary")

cmds.loadPlugin("fbxmaya", quiet=True)
for c in ["FBXResetExport", "FBXExportSmoothingGroups -v true", "FBXExportUpAxis y", "FBXExportInputConnections -v false",
          "FBXExportEmbeddedTextures -v false", "FBXExportCameras -v false", "FBXExportLights -v false",
          "FBXExportFileVersion -v FBX202000"]:
    try:
        import maya.mel as mel
        mel.eval(c)
    except Exception as ex:
        print("FBX option skipped:", c, ex)
cmds.select(root)
mel.eval('FBXExport -f "%s" -s' % fbx)

tris = sum(cmds.polyEvaluate(m, triangle=True) for m in cmds.ls(type="mesh"))
bb = cmds.exactWorldBoundingBox(root)
print("HERO_OK", fbx, "tris", tris, "height %.2f" % (bb[4] - bb[1]))
maya.standalone.uninitialize()
