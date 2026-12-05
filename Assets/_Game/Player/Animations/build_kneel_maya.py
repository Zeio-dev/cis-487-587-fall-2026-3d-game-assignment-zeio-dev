"""
Healing kneel for the player, keyframed in Maya on the Human Basic Motions skeleton (HumanM_Model.fbx):
    "C:/Program Files/Autodesk/Maya2027/bin/mayapy.exe" build_kneel_maya.py <HumanM_Model.fbx> <output folder>

Standing -> drop onto the right knee with the left foot planted in front, head bowed, the right hand pressed to
the chest and the left forearm resting on the front knee (0.5 s @ 30 fps, then it holds the last pose).
Exported as Hero@Kneel.fbx (skeleton + animation only). Unity imports it as a Humanoid clip (RollClipImporter.cs
handles everything in this folder), so it plays on the mannequin and any other humanoid model.

Same approach as build_roll_maya.py: every frame the joints are reset to the bind (T) pose and the limbs are
turned about WORLD axes while the character faces +Z (+X rotation = tip forward / bend down).
"""
import sys, os
import maya.standalone
maya.standalone.initialize(name="python")
import maya.cmds as cmds
import maya.mel as mel

SRC = sys.argv[1]
OUT = sys.argv[2] if len(sys.argv) > 2 else os.getcwd()
os.makedirs(OUT, exist_ok=True)
FRAMES = 15            # 0.5 seconds at 30 fps

cmds.file(new=True, force=True)
cmds.currentUnit(time="ntsc")
cmds.loadPlugin("fbxmaya", quiet=True)
cmds.file(SRC, i=True, type="FBX", ignoreVersion=True, options="fbx")

def J(name):
    n = name.replace("-", "FBXASC045").replace(".", "FBXASC046")
    found = cmds.ls(n, type="joint")
    if not found:
        raise RuntimeError("joint not found: " + name)
    return found[0]

hips = J("B-hips")
joints = cmds.ls(type="joint")
bind_rot = {j: cmds.getAttr(j + ".rotate")[0] for j in joints}
hips_t = cmds.getAttr(hips + ".translate")[0]
hips_world = cmds.xform(hips, q=True, ws=True, t=True)

def ease(t):
    t = max(0.0, min(1.0, t))
    return t * t * (3 - 2 * t)

def wrot(joint, x=0.0, y=0.0, z=0.0):
    for ax, a in (("x", x), ("y", y), ("z", z)):
        if abs(a) > 1e-4:
            cmds.rotate(a if ax == "x" else 0, a if ax == "y" else 0, a if ax == "z" else 0, joint, r=True, ws=True)

KNEEL_HEIGHT = 50.0   # hips height (cm) when kneeling; standing is ~98

def pose(t):
    # the legs get there a bit before the arms / head settle
    k = ease(t / 0.8)
    a = ease((t - 0.15) / 0.85)
    for j in joints:
        cmds.setAttr(j + ".rotate", *bind_rot[j])
    cmds.setAttr(hips + ".translate", *hips_t)

    # --- legs: LEFT foot planted in front (thigh level, shin upright), RIGHT knee on the floor (shin flat behind)
    wrot(J("B-thigh.L"), x=-88 * k, z=4 * k)
    wrot(J("B-shin.L"), x=90 * k)
    wrot(J("B-thigh.R"), x=-6 * k, z=-4 * k)
    wrot(J("B-shin.R"), x=88 * k)
    wrot(J("B-foot.R"), x=-55 * k)            # toes tucked under
    # --- body: lean a little forward, head bowed
    wrot(J("B-spine"), x=8 * a)
    wrot(J("B-chest"), x=8 * a)
    wrot(J("B-neck"), x=12 * a)
    wrot(J("B-head"), x=22 * a)
    # --- arms: T-pose -> down at the sides, then
    #     left forearm resting across the front knee, right hand pressed to the chest
    for s in ("L", "R"):
        side = 1 if s == "L" else -1
        wrot(J("B-upperArm." + s), z=-side * 72)
    # (the arms already lean 16 degrees forward with the spine / chest)
    wrot(J("B-upperArm.L"), x=-28 * a, z=-4 * a)
    wrot(J("B-forearm.L"), x=-10 * a)
    wrot(J("B-upperArm.R"), x=-2 * a, z=-20 * a)     # elbow a little out to the side
    wrot(J("B-forearm.R"), x=-80 * a, y=75 * a)      # across the body, hand over the heart
    wrot(J("B-hand.R"), y=15 * a)

    h = hips_world[1] + (KNEEL_HEIGHT - hips_world[1]) * k
    cmds.move(hips_world[0], h, hips_world[2] - 6 * k, hips, ws=True, absolute=True)

for f in range(FRAMES + 1):
    cmds.currentTime(f)
    pose(f / float(FRAMES))
    cmds.setKeyframe(joints, attribute="rotate", t=f)
    cmds.setKeyframe(hips, attribute="translate", t=f)

curves = cmds.listConnections(joints, type="animCurveTA") or []
if curves:
    cmds.filterCurve(curves, filter="euler")
cmds.playbackOptions(minTime=0, maxTime=FRAMES, animationStartTime=0, animationEndTime=FRAMES)

cmds.file(rename=os.path.join(OUT, "Hero_Kneel_preview.mb").replace("\\", "/"))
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

fbx = os.path.join(OUT, "Hero@Kneel.fbx").replace("\\", "/")
cmds.file(rename=os.path.join(OUT, "Hero_Kneel.mb").replace("\\", "/"))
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
print("KNEEL_OK", fbx, "frames", FRAMES)
maya.standalone.uninitialize()
