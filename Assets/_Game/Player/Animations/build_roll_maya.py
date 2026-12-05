"""
Dodge roll animation for the player, keyframed in Maya on the Human Basic Motions skeleton (HumanM_Model.fbx):
    "C:/Program Files/Autodesk/Maya2027/bin/mayapy.exe" build_roll_maya.py <HumanM_Model.fbx> <output folder>

A quick forward combat roll (0.5 s @ 30 fps): dip and dive -> tuck into a ball -> full 360 degree roll ->
come up into a low crouch -> stand. Keyed every frame on the B- joints, then Euler-filtered.
Exported as Hero@Roll.fbx (skeleton + animation only). Unity imports it as a Humanoid clip (see
RollClipImporter.cs), so it plays on the mannequin and any other humanoid model.

How the pose is built each frame: every joint is reset to the bind (T) pose, the limbs are turned in WORLD
space while the character is still upright and facing +Z (so "+X rotation" always means "tip forward"),
and only then is the hips joint rolled about the side (X) axis - the whole tucked body rolls with it.
"""
import sys, os, math
import maya.standalone
maya.standalone.initialize(name="python")
import maya.cmds as cmds
import maya.mel as mel

SRC = sys.argv[1]
OUT = sys.argv[2] if len(sys.argv) > 2 else os.getcwd()
os.makedirs(OUT, exist_ok=True)
FPS, FRAMES = 30, 15            # 0.5 seconds

cmds.file(new=True, force=True)
cmds.currentUnit(time="ntsc")   # 30 fps
cmds.loadPlugin("fbxmaya", quiet=True)
cmds.file(SRC, i=True, type="FBX", ignoreVersion=True, options="fbx")

def J(name):
    """Joint by its FBX name ('B-hips' is stored as 'BFBXASC045hips' in Maya)."""
    n = name.replace("-", "FBXASC045").replace(".", "FBXASC046")
    found = cmds.ls(n, type="joint")
    if not found:
        raise RuntimeError("joint not found: " + name)
    return found[0]

hips = J("B-hips")
joints = cmds.ls(type="joint")
bind_rot = {j: cmds.getAttr(j + ".rotate")[0] for j in joints}
hips_t = cmds.getAttr(hips + ".translate")[0]
hips_world = cmds.xform(hips, q=True, ws=True, t=True)   # (cm)

# ---------------------------------------------------------------- the pose at time t (0..1)
def smooth(a, b, t):
    t = max(0.0, min(1.0, t))
    t = t * t * (3 - 2 * t)
    return a + (b - a) * t

def curve(keys, t):
    """Piecewise smooth interpolation through (time, value) keys."""
    if t <= keys[0][0]:
        return keys[0][1]
    for (t0, v0), (t1, v1) in zip(keys, keys[1:]):
        if t <= t1:
            return smooth(v0, v1, (t - t0) / (t1 - t0))
    return keys[-1][1]

# 0 = standing with arms down, 1 = fully tucked ball
TUCK = [(0.0, 0.15), (0.12, 0.55), (0.25, 1.0), (0.72, 1.0), (0.88, 0.45), (1.0, 0.1)]
# forward roll angle (degrees about the side axis)
ROLL = [(0.0, 0.0), (0.1, 15.0), (0.25, 95.0), (0.5, 200.0), (0.72, 300.0), (0.88, 350.0), (1.0, 360.0)]
# hips height (cm above the floor); bind height is ~98
HEIGHT = [(0.0, 88.0), (0.12, 68.0), (0.3, 44.0), (0.6, 42.0), (0.8, 52.0), (0.9, 70.0), (1.0, 90.0)]

def wrot(joint, x=0.0, y=0.0, z=0.0):
    """Turn a joint about the WORLD axes (applied X, then Y, then Z)."""
    for ax, a in (("x", x), ("y", y), ("z", z)):
        if abs(a) > 1e-4:
            kw = {"r": True, "ws": True}
            cmds.rotate(a if ax == "x" else 0, a if ax == "y" else 0, a if ax == "z" else 0, joint, **kw)

def pose(t):
    k = curve(TUCK, t)
    for j in joints:
        cmds.setAttr(j + ".rotate", *bind_rot[j])
    cmds.setAttr(hips + ".translate", *hips_t)

    # --- body: curl forward, chin to chest
    wrot(J("B-spine"), x=22 * k)
    wrot(J("B-chest"), x=22 * k)
    wrot(J("B-neck"), x=18 * k)
    wrot(J("B-head"), x=22 * k)
    # --- legs: knees pulled up to the chest, heels to the seat, toes pointed
    for s in ("L", "R"):
        side = 1 if s == "L" else -1
        wrot(J("B-thigh." + s), x=-125 * k, z=side * 6 * k)
        wrot(J("B-shin." + s), x=142 * k)
        wrot(J("B-foot." + s), x=30 * k)
    # --- arms: from the T-pose down to the sides (always), then wrapped forward around the knees when tucked
    for s in ("L", "R"):
        side = 1 if s == "L" else -1
        arm = J("B-upperArm." + s)
        wrot(arm, z=-side * 72)                       # T-pose -> arms down
        wrot(arm, x=-48 * k, z=side * 10 * k)          # forward along the thighs
        wrot(J("B-forearm." + s), x=-22 * k - 10, z=side * 25 * k)   # hands wrap in over the shins
        wrot(J("B-hand." + s), x=-15 * k)

    # --- the roll itself: the whole tucked body turns about the side axis, around the middle of the "ball"
    #     (a bit above and in front of the hips), so the head and back stay above the floor
    h = curve(HEIGHT, t)
    cmds.move(hips_world[0], h, hips_world[2], hips, ws=True, absolute=True)
    centre = (hips_world[0], h + 26 * k, hips_world[2] + 14 * k)
    cmds.rotate(curve(ROLL, t), 0, 0, hips, r=True, ws=True, pivot=centre)

for f in range(FRAMES + 1):
    cmds.currentTime(f)
    pose(f / float(FRAMES))
    cmds.setKeyframe(joints, attribute="rotate", t=f)
    cmds.setKeyframe(hips, attribute="translate", t=f)

# keep rotations continuous through the full turn (no flips between keys)
curves = cmds.listConnections(joints, type="animCurveTA") or []
if curves:
    cmds.filterCurve(curves, filter="euler")
cmds.playbackOptions(minTime=0, maxTime=FRAMES, animationStartTime=0, animationEndTime=FRAMES)

# a copy with the mannequin's mesh, for preview renders
cmds.file(rename=os.path.join(OUT, "Hero_Roll_preview.mb").replace("\\", "/"))
cmds.file(save=True, type="mayaBinary")

# ---------------------------------------------------------------- export: skeleton + animation only
mesh_parents = set()
for m in cmds.ls(type="mesh", long=True):
    mesh_parents.update(cmds.listRelatives(m, parent=True, fullPath=True) or [])
for t in sorted(mesh_parents, key=len, reverse=True):
    if cmds.objExists(t):
        cmds.delete(t)
top = hips
while True:
    p = cmds.listRelatives(top, parent=True)
    if not p:
        break
    top = p[0]

mb = os.path.join(OUT, "Hero_Roll.mb").replace("\\", "/")
fbx = os.path.join(OUT, "Hero@Roll.fbx").replace("\\", "/")
cmds.file(rename=mb)
cmds.file(save=True, type="mayaBinary")

for c in ["FBXResetExport", "FBXExportBakeComplexAnimation -v true", "FBXExportBakeComplexStart -v 0",
          "FBXExportBakeComplexEnd -v %d" % FRAMES, "FBXExportBakeComplexStep -v 1", "FBXExportUpAxis y",
          "FBXExportSkins -v false", "FBXExportShapes -v false", "FBXExportCameras -v false", "FBXExportLights -v false",
          "FBXExportInputConnections -v false", "FBXExportFileVersion -v FBX202000"]:
    try:
        mel.eval(c)
    except Exception as ex:
        print("FBX option skipped:", c, ex)
cmds.select(top, hierarchy=True)
mel.eval('FBXExport -f "%s" -s' % fbx)
print("ROLL_OK", fbx, "top", top, "frames", FRAMES)
maya.standalone.uninitialize()
