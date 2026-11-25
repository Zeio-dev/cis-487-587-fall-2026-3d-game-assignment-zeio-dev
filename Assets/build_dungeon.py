"""
Dragalia Lost-style dungeon blockout generator (Blender 4.x / 5.x).

Run headless:   blender -b -P build_dungeon.py
Or in Blender:  Scripting tab -> open this file -> Run Script

Layout (north = +Y in Blender):
  Start Room -> Enemy Hall (side door -> Key Room) -> Key Gate corridor
  -> Mini-Boss Room -> Boss Arena (locks behind you) -> Reward Room
"""
import bpy, bmesh, math, os, sys
from mathutils import Vector, Matrix

HERE = os.path.dirname(os.path.abspath(__file__))
OUT = os.path.join(HERE, "out")
os.makedirs(OUT, exist_ok=True)
DO_RENDER = "--no-render" not in sys.argv

bpy.ops.wm.read_factory_settings(use_empty=True)
scene = bpy.context.scene

# ------------------------------------------------------------------ materials
def mat(name, color, rough=0.8, metal=0.0, emit=None, strength=0.0, alpha=1.0):
    m = bpy.data.materials.new(name)
    try:
        m.use_nodes = True
    except Exception:
        pass
    nt = m.node_tree
    p = nt.nodes.get("Principled BSDF")
    if p is None:
        p = nt.nodes.new("ShaderNodeBsdfPrincipled")
        out = nt.nodes.get("Material Output") or nt.nodes.new("ShaderNodeOutputMaterial")
        nt.links.new(p.outputs[0], out.inputs[0])
    p.inputs["Base Color"].default_value = (*color, 1)
    p.inputs["Roughness"].default_value = rough
    p.inputs["Metallic"].default_value = metal
    if emit:
        p.inputs["Emission Color"].default_value = (*emit, 1)
        p.inputs["Emission Strength"].default_value = strength
    if alpha < 1:
        p.inputs["Alpha"].default_value = alpha
        try:
            m.surface_render_method = "BLENDED"
        except Exception:
            pass
    m.diffuse_color = (*color, alpha)
    return m

M = {
    "floorA":   mat("M_Floor_StoneLight", (0.55, 0.46, 0.32)),
    "floorB":   mat("M_Floor_StoneDark",  (0.40, 0.33, 0.23)),
    "path":     mat("M_Floor_Path",       (0.30, 0.28, 0.25)),
    "wall":     mat("M_Wall_Slate",       (0.07, 0.09, 0.20)),
    "trim":     mat("M_Wall_Trim",        (0.55, 0.52, 0.48)),
    "pillar":   mat("M_Pillar",           (0.45, 0.42, 0.40)),
    "gold":     mat("M_Gold",             (0.95, 0.62, 0.12), rough=0.3, metal=0.9),
    "gateKey":  mat("M_Gate_KeyLocked",   (0.55, 0.06, 0.04), rough=0.5, metal=0.4),
    "gateBoss": mat("M_Gate_Boss",        (0.18, 0.03, 0.10), rough=0.4, metal=0.5,
                    emit=(1.0, 0.1, 0.2), strength=0.6),
    "arena":    mat("M_Arena_Floor",      (0.22, 0.18, 0.24)),
    "arena2":   mat("M_Arena_Floor_Inner",(0.32, 0.27, 0.33)),
    "rune":     mat("M_Arena_Rune_Glow",  (1.0, 0.15, 0.10), emit=(1.0, 0.12, 0.08), strength=4.0),
    "crystal":  mat("M_Collectible_Crystal", (0.10, 0.65, 1.0), rough=0.15,
                    emit=(0.15, 0.7, 1.0), strength=2.5),
    "flame":    mat("M_Flame",            (1.0, 0.45, 0.10), emit=(1.0, 0.45, 0.1), strength=10.0),
    "wood":     mat("M_Wood",             (0.22, 0.10, 0.04)),
    "portal":   mat("M_Portal_Glow",      (0.4, 0.75, 1.0), emit=(0.4, 0.75, 1.0), strength=6.0),
    "trigger":  mat("M_TRIGGER_HideInUnity", (0.1, 1.0, 0.3), alpha=0.25),
    # preview-only
    "ground":   mat("M_Preview_Ground",   (0.010, 0.014, 0.012)),
    "pPlayer":  mat("M_Preview_Player",   (0.1, 0.35, 1.0)),
    "pWeak":    mat("M_Preview_Weak",     (0.9, 0.12, 0.08)),
    "pMini":    mat("M_Preview_MiniBoss", (1.0, 0.45, 0.02)),
    "pBoss":    mat("M_Preview_Boss",     (0.45, 0.05, 0.6)),
}

# ---------------------------------------------------------------- collections
def new_coll(name):
    c = bpy.data.collections.new(name)
    scene.collection.children.link(c)
    return c

C_LEVEL = new_coll("Export_Level")
C_PROPS = new_coll("Export_Props")
C_PREVIEW = new_coll("PreviewOnly")
C_PROPS.hide_render = True

def empty(name, loc=(0, 0, 0), parent=None, coll=C_LEVEL, size=0.6, kind="PLAIN_AXES"):
    e = bpy.data.objects.new(name, None)
    e.empty_display_type = kind
    e.empty_display_size = size
    e.location = loc
    coll.objects.link(e)
    if parent:
        e.parent = parent
    return e

# ------------------------------------------------------------- mesh builder
class MB:
    """Accumulates primitives into one mesh object with multiple materials."""
    def __init__(self, name):
        self.name, self.bm, self.mats = name, bmesh.new(), []

    def _mi(self, m):
        if m not in self.mats:
            self.mats.append(m)
        return self.mats.index(m)

    def _tag(self, verts, m):
        i = self._mi(m)
        for f in {f for v in verts for f in v.link_faces}:
            f.material_index = i

    def box(self, c, s, m, rotz=0.0):
        mtx = Matrix.Translation(c) @ Matrix.Rotation(rotz, 4, "Z") @ Matrix.Diagonal((*s, 1))
        self._tag(bmesh.ops.create_cube(self.bm, size=1.0, matrix=mtx)["verts"], m)

    def cyl(self, c, r, h, m, seg=20, r2=None, mtx=None):
        base = Matrix.Translation(c) if mtx is None else mtx
        res = bmesh.ops.create_cone(self.bm, cap_ends=True, cap_tris=False, segments=seg,
                                    radius1=r, radius2=r if r2 is None else r2,
                                    depth=h, matrix=base)
        self._tag(res["verts"], m)

    def torus(self, mtx, R, r, m, su=32, sv=10):
        i = self._mi(m)
        rows = []
        for a in range(su):
            u = 2 * math.pi * a / su
            rows.append([self.bm.verts.new(mtx @ Vector((
                (R + r * math.cos(2 * math.pi * b / sv)) * math.cos(u),
                (R + r * math.cos(2 * math.pi * b / sv)) * math.sin(u),
                r * math.sin(2 * math.pi * b / sv)))) for b in range(sv)])
        for a in range(su):
            for b in range(sv):
                f = self.bm.faces.new((rows[a][b], rows[(a + 1) % su][b],
                                       rows[(a + 1) % su][(b + 1) % sv], rows[a][(b + 1) % sv]))
                f.material_index = i

    def octa(self, c, r, h, m):
        cx, cy, cz = c
        top = self.bm.verts.new((cx, cy, cz + h))
        bot = self.bm.verts.new((cx, cy, cz - h))
        ring = [self.bm.verts.new((cx + r * math.cos(k * math.pi / 2),
                                   cy + r * math.sin(k * math.pi / 2), cz)) for k in range(4)]
        i = self._mi(m)
        for k in range(4):
            a, b = ring[k], ring[(k + 1) % 4]
            self.bm.faces.new((a, b, top)).material_index = i
            self.bm.faces.new((b, a, bot)).material_index = i

    def build(self, coll=C_LEVEL, parent=None, origin=None):
        bmesh.ops.recalc_face_normals(self.bm, faces=self.bm.faces)
        if origin is None:  # bottom-centre of bounds
            xs = [v.co.x for v in self.bm.verts]
            ys = [v.co.y for v in self.bm.verts]
            zs = [v.co.z for v in self.bm.verts]
            origin = ((min(xs) + max(xs)) / 2, (min(ys) + max(ys)) / 2, min(zs))
        origin = Vector(origin)
        bmesh.ops.translate(self.bm, vec=-origin, verts=self.bm.verts)
        me = bpy.data.meshes.new(self.name)
        self.bm.to_mesh(me)
        self.bm.free()
        for m in self.mats:
            me.materials.append(m)
        ob = bpy.data.objects.new(self.name, me)
        ob.location = origin
        coll.objects.link(ob)
        if parent:
            ob.parent = parent
        return ob

# ---------------------------------------------------------------- constants
T = 0.6     # wall thickness
H = 3.0     # wall height
TILE = 2.0
FLAMES = []  # positions for preview lights

def split(lo, hi, gaps):
    """Return wall intervals along [lo,hi] minus door gaps (centre, width)."""
    out, cur = [], lo
    for c, w in sorted(gaps):
        a, b = c - w / 2, c + w / 2
        if a > cur:
            out.append((cur, a))
        cur = max(cur, b)
    if cur < hi:
        out.append((cur, hi))
    return out

def wall_run(mb, axis, fixed, a, b):
    """Straight wall with a trim cap. axis 'x' => runs along X at y=fixed."""
    L, mid = b - a, (a + b) / 2
    if L <= 0.01:
        return
    if axis == "x":
        mb.box((mid, fixed, H / 2), (L, T, H), M["wall"])
        mb.box((mid, fixed, H + 0.12), (L, T + 0.25, 0.24), M["trim"])
    else:
        mb.box((fixed, mid, H / 2), (T, L, H), M["wall"])
        mb.box((fixed, mid, H + 0.12), (T + 0.25, L, 0.24), M["trim"])

def post(mb, x, y, s=1.1, h=H + 0.7):
    mb.box((x, y, h / 2), (s, s, h), M["pillar"])
    mb.box((x, y, h + 0.15), (s + 0.2, s + 0.2, 0.3), M["gold"])

def brazier(mb, x, y):
    mb.cyl((x, y, 0.6), 0.22, 1.2, M["pillar"], seg=12)
    mb.cyl((x, y, 1.3), 0.45, 0.25, M["gold"], seg=16, r2=0.3)
    mb.cyl((x, y, 1.75), 0.32, 0.7, M["flame"], seg=10, r2=0.02)
    FLAMES.append((x, y, 1.9))

def pillar(mb, x, y, r=0.9, h=4.5):
    mb.cyl((x, y, 0.2), r + 0.25, 0.4, M["trim"], seg=8)
    mb.cyl((x, y, h / 2), r, h, M["pillar"], seg=8)
    mb.cyl((x, y, h + 0.15), r + 0.3, 0.3, M["gold"], seg=8)

def rect_room(name, cx, cy, w, d, doors, root, pillars=(), braziers=()):
    grp = empty(name, parent=root, kind="CUBE", size=0.4)
    fl = MB(f"{name}_Floor")
    nx, ny = int(round(w / TILE)), int(round(d / TILE))
    for i in range(nx):
        for j in range(ny):
            fl.box((cx - w / 2 + TILE * (i + .5), cy - d / 2 + TILE * (j + .5), -0.1),
                   (TILE, TILE, 0.2), M["floorA"] if (i + j) % 2 == 0 else M["floorB"])
    fl.build(parent=grp, origin=(cx, cy, 0))

    wl = MB(f"{name}_Walls")
    hw, hd = w / 2 + T / 2, d / 2 + T / 2
    for side in "SNWE":
        gaps = doors.get(side, [])
        if side in "SN":
            y = cy - hd if side == "S" else cy + hd
            for a, b in split(-hw - T / 2, hw + T / 2, gaps):
                wall_run(wl, "x", y, cx + a, cx + b)
            for c, gw in gaps:
                post(wl, cx + c - gw / 2 - 0.55, y)
                post(wl, cx + c + gw / 2 + 0.55, y)
        else:
            x = cx - hw if side == "W" else cx + hw
            for a, b in split(-hd - T / 2, hd + T / 2, gaps):
                wall_run(wl, "y", x, cy + a, cy + b)
            for c, gw in gaps:
                post(wl, x, cy + c - gw / 2 - 0.55)
                post(wl, x, cy + c + gw / 2 + 0.55)
    for sx in (-1, 1):
        for sy in (-1, 1):
            post(wl, cx + sx * hw, cy + sy * hd, s=1.4, h=H + 1.0)
    wl.build(parent=grp, origin=(cx, cy, 0))

    if pillars or braziers:
        dc = MB(f"{name}_Decor")
        for x, y in pillars:
            pillar(dc, x, y)
        for x, y in braziers:
            brazier(dc, x, y)
        dc.build(parent=grp, origin=(cx, cy, 0))
    return grp

def corridor(name, x0, y0, x1, y1, width, root, wall_trim=(0, 0)):
    """Axis-aligned corridor from (x0,y0) to (x1,y1)."""
    grp = empty(name, parent=root, kind="CUBE", size=0.4)
    vertical = abs(x1 - x0) < 1e-6
    fl, wl = MB(f"{name}_Floor"), MB(f"{name}_Walls")
    if vertical:
        cx, a, b = x0, min(y0, y1), max(y0, y1)
        fl.box((cx, (a + b) / 2, -0.1), (width, b - a, 0.2), M["path"])
        for s in (-1, 1):
            wall_run(wl, "y", cx + s * (width / 2 + T / 2), a + wall_trim[0], b - wall_trim[1])
        origin = (cx, (a + b) / 2, 0)
    else:
        cy, a, b = y0, min(x0, x1), max(x0, x1)
        fl.box(((a + b) / 2, cy, -0.1), (b - a, width, 0.2), M["path"])
        for s in (-1, 1):
            wall_run(wl, "x", cy + s * (width / 2 + T / 2), a + wall_trim[0], b - wall_trim[1])
        origin = ((a + b) / 2, cy, 0)
    fl.build(parent=grp, origin=origin)
    wl.build(parent=grp, origin=origin)
    return grp

def gate(name, cx, cy, width, gmat, parent, lock=False, coll=C_LEVEL):
    """Portcullis spanning X. Pivot = bottom centre (slide it down/up in Unity)."""
    g = MB(name)
    g.box((cx, cy, H - 0.15), (width + 0.2, 0.45, 0.3), gmat)
    g.box((cx, cy, 0.15), (width, 0.45, 0.3), gmat)
    g.box((cx, cy, H * 0.55), (width, 0.3, 0.2), gmat)
    n = max(3, int(width / 0.45))
    for k in range(n):
        x = cx - width / 2 + width * (k + 0.5) / n
        g.box((x, cy, H / 2), (0.14, 0.14, H), gmat)
    if lock:
        g.box((cx, cy, 1.55), (0.9, 0.55, 1.0), M["gold"])
        g.cyl((cx, cy - 0.3, 1.65), 0.14, 0.1, M["wall"], seg=12,
              mtx=Matrix.Translation((cx, cy - 0.3, 1.65)) @ Matrix.Rotation(math.pi / 2, 4, "X"))
    return g.build(coll=coll, parent=parent, origin=(cx, cy, 0))

# ------------------------------------------------------------------- props
def make_key(name, c, coll, parent, s=1.7):
    k = MB(name)
    cx, cy, cz = c
    rx = Matrix.Rotation(math.pi / 2, 4, "X")
    k.torus(Matrix.Translation((cx - 0.36 * s, cy, cz)) @ rx, 0.2 * s, 0.06 * s, M["gold"])
    k.box((cx + 0.16 * s, cy, cz), (0.62 * s, 0.09 * s, 0.09 * s), M["gold"])
    k.box((cx + 0.34 * s, cy, cz - 0.09 * s), (0.07 * s, 0.09 * s, 0.16 * s), M["gold"])
    k.box((cx + 0.43 * s, cy, cz - 0.07 * s), (0.07 * s, 0.09 * s, 0.12 * s), M["gold"])
    k.octa((cx - 0.36 * s, cy, cz), 0.08 * s, 0.11 * s, M["crystal"])
    return k.build(coll=coll, parent=parent, origin=c)

def make_crystal(name, c, coll, parent):
    k = MB(name)
    k.octa(c, 0.3, 0.48, M["crystal"])
    return k.build(coll=coll, parent=parent, origin=c)

def make_chest(name, c, coll, parent):
    x, y, z = c
    k = MB(name)
    k.box((x, y, z + 0.32), (1.3, 0.85, 0.64), M["wood"])
    k.box((x, y, z + 0.8), (1.36, 0.9, 0.32), M["wood"])
    for dx in (-0.45, 0.45):
        k.box((x + dx, y, z + 0.5), (0.12, 0.94, 1.0), M["gold"])
    k.box((x, y - 0.47, z + 0.62), (0.22, 0.08, 0.26), M["gold"])
    return k.build(coll=coll, parent=parent, origin=c)

def make_portal(name, c, coll, parent):
    x, y, z = c
    k = MB(name)
    k.cyl((x, y, z + 0.12), 2.0, 0.24, M["trim"], seg=32)
    k.cyl((x, y, z + 0.26), 1.7, 0.06, M["portal"], seg=32)
    rx = Matrix.Rotation(math.pi / 2, 4, "X")
    k.torus(Matrix.Translation((x, y, z + 1.9)) @ rx, 1.45, 0.16, M["gold"], su=40)
    k.cyl((x, y, z + 1.9), 1.32, 0.05, M["portal"], seg=40,
          mtx=Matrix.Translation((x, y, z + 1.9)) @ rx)
    return k.build(coll=coll, parent=parent, origin=c)

# ============================================================= BUILD LEVEL
root = empty("Dungeon_Dragalia_Blockout", kind="ARROWS", size=2)

# 1. Start room
rect_room("Room_01_Start", 0, 0, 14, 14, {"N": [(0, 4)]}, root,
          braziers=[(-3.2, 5.0), (3.2, 5.0)])
corridor("Corridor_01", 0, 7, 0, 15, 4, root)

# 2. Enemy hall (weak enemies) - side door east to key room
rect_room("Room_02_EnemyHall", 0, 26, 22, 22,
          {"S": [(0, 4)], "N": [(0, 4)], "E": [(0, 4)]}, root,
          pillars=[(-6, 20), (6, 20), (-6, 32), (6, 32)],
          braziers=[(-3.2, 16.8), (3.2, 16.8), (-3.2, 35.2), (3.2, 35.2)])
corridor("Corridor_02_ToKeyRoom", 11, 26, 19, 26, 4, root)

# 3. Key room
rect_room("Room_03_KeyRoom", 26, 26, 14, 14, {"W": [(0, 4)]}, root,
          braziers=[(31, 21), (31, 31)])
kd = MB("Room_03_KeyPedestal")
kd.cyl((28.5, 26, 0.45), 0.7, 0.9, M["pillar"], seg=16)
kd.cyl((28.5, 26, 0.97), 0.85, 0.15, M["gold"], seg=16)
kd.cyl((28.5, 26, 0.06), 1.6, 0.12, M["trim"], seg=24)
kd.build(parent=bpy.data.objects["Room_03_KeyRoom"])

# 4. Key-gate corridor
cg = corridor("Corridor_03_KeyGate", 0, 37, 0, 45, 4, root)
gate("Gate_KeyLocked", 0, 41, 4, M["gateKey"], cg, lock=True)

# 5. Mini-boss room
rect_room("Room_04_MiniBoss", 0, 57, 24, 24, {"S": [(0, 4)], "N": [(0, 5)]}, root,
          pillars=[(-8, 49), (8, 49), (-8, 65), (8, 65)],
          braziers=[(-3.4, 46.8), (3.4, 46.8), (-3.8, 67.2), (3.8, 67.2)])
corridor("Corridor_04_ToBoss", 0, 69, 0, 80, 5, root, wall_trim=(0, 0.6))

# 6. Boss arena (circular)
AX, AY, R = 0, 96, 17.0
ag = empty("Room_05_BossArena", parent=root, kind="CUBE", size=0.4)
af = MB("Room_05_BossArena_Floor")
af.cyl((AX, AY, -0.1), R + 0.3, 0.2, M["arena"], seg=64)
af.cyl((AX, AY, 0.005), R * 0.72, 0.01, M["arena2"], seg=64)
af.cyl((AX, AY, 0.015), 7.0, 0.02, M["rune"], seg=64)
af.cyl((AX, AY, 0.03), 6.7, 0.02, M["arena"], seg=64)
af.cyl((AX, AY, 0.045), 4.6, 0.02, M["rune"], seg=48)
af.cyl((AX, AY, 0.06), 4.3, 0.02, M["arena2"], seg=48)
rr = 4.3
for start in (90, 30):  # hexagram
    pts = [(AX + rr * math.cos(math.radians(start + 120 * k)),
            AY + rr * math.sin(math.radians(start + 120 * k))) for k in range(3)]
    for k in range(3):
        (x1, y1), (x2, y2) = pts[k], pts[(k + 1) % 3]
        af.box(((x1 + x2) / 2, (y1 + y2) / 2, 0.08), (math.hypot(x2 - x1, y2 - y1), 0.14, 0.02),
               M["rune"], rotz=math.atan2(y2 - y1, x2 - x1))
af.build(parent=ag, origin=(AX, AY, 0))

aw = MB("Room_05_BossArena_Walls")
N = 60
step = 2 * math.pi / N
rw = R + T / 2
seglen = 2 * rw * math.tan(step / 2) * 1.06
doors = [(math.radians(270), 2.5), (math.radians(90), 2.0)]
for k in range(N):
    ang = k * step
    skip = False
    for da, half in doors:
        d = abs((ang - da + math.pi) % (2 * math.pi) - math.pi)
        if d < math.asin(half / R) + step * 0.6:
            skip = True
    if skip:
        continue
    x, y = AX + rw * math.cos(ang), AY + rw * math.sin(ang)
    aw.box((x, y, H / 2 + 0.5), (T, seglen, H + 1.0), M["wall"], rotz=ang)
    aw.box((x, y, H + 1.12), (T + 0.3, seglen, 0.24), M["trim"], rotz=ang)
for da, half in doors:  # door posts
    for s in (-1, 1):
        post(aw, AX + s * (half + 0.6), AY + math.sin(da) * (rw - 0.2), s=1.3, h=H + 2.0)
for deg in (0, 45, 135, 180, 225, 315):
    a = math.radians(deg)
    pillar(aw, AX + 14.2 * math.cos(a), AY + 14.2 * math.sin(a), r=0.8, h=5.0)
for deg in (22.5, 67.5, 112.5, 157.5, 202.5, 247.5, 292.5, 337.5):
    a = math.radians(deg)
    brazier(aw, AX + 15.2 * math.cos(a), AY + 15.2 * math.sin(a))
aw.build(parent=ag, origin=(AX, AY, 0))

gate("Gate_BossEntrance", 0, 79.4, 5, M["gateBoss"], ag)
gate("Gate_BossExit", 0, 112.7, 4, M["gateBoss"], ag)
tr = MB("TRIGGER_BossRoom")
tr.box((0, 84, 1.5), (10, 3, 3), M["trigger"])
tr.build(parent=ag, origin=(0, 84, 0))

# 7. Reward room
corridor("Corridor_05_ToReward", 0, 112, 0, 122, 4, root, wall_trim=(0.9, 0))
rg = rect_room("Room_06_Reward", 0, 128, 12, 12, {"S": [(0, 4)]}, root,
               braziers=[(-4.5, 124), (4.5, 124)])
make_chest("Chest_Reward", (0, 127.5, 0), C_LEVEL, rg)
make_portal("Portal_Exit", (0, 131.6, 0), C_LEVEL, rg)

# --------------------------------------------------- gameplay items/markers
make_key("Key_Gold", (28.5, 26, 1.75), C_LEVEL, bpy.data.objects["Room_03_KeyRoom"])

col = empty("Collectibles", parent=root, size=0.5)
crystal_spots = [(-4, 3), (4, 3), (0, 11), (-9, 17), (9, 17), (-9, 35), (9, 35),
                 (15, 26), (30, 22), (30, 30), (-10, 67), (10, 67), (-10, 47),
                 (10, 47), (-3.5, 131), (3.5, 131)]
for i, (x, y) in enumerate(crystal_spots, 1):
    make_crystal(f"COLLECTIBLE_Crystal_{i:02d}", (x, y, 1.0), C_LEVEL, col)

mk = empty("Markers", parent=root, size=0.5)
SPAWNS = {
    "SPAWN_Player": (0, -3),
    "SPAWN_Enemy_Weak_01": (-3, 23), "SPAWN_Enemy_Weak_02": (3, 23),
    "SPAWN_Enemy_Weak_03": (-3, 29), "SPAWN_Enemy_Weak_04": (3, 29),
    "SPAWN_Enemy_Weak_05": (-8, 26), "SPAWN_Enemy_Weak_06": (8, 26),
    "SPAWN_Enemy_Weak_07": (23, 29), "SPAWN_Enemy_Weak_08": (23, 23),
    "SPAWN_Enemy_Weak_09": (-6, 52), "SPAWN_Enemy_Weak_10": (6, 52),
    "SPAWN_MiniBoss": (0, 60),
    "SPAWN_Boss": (0, 100),
}
for n, (x, y) in SPAWNS.items():
    empty(n, (x, y, 0), parent=mk, size=1.0, kind="SINGLE_ARROW")

# --------------------------------------------------- separate props pack
for i, fn in enumerate([
        lambda: make_key("Prop_Key_Gold", (0, 0, 0.6), C_PROPS, None),
        lambda: make_crystal("Prop_Crystal_Collectible", (3, 0, 0.5), C_PROPS, None),
        lambda: make_chest("Prop_Chest", (6, 0, 0), C_PROPS, None),
        lambda: make_portal("Prop_Portal", (11, 0, 0), C_PROPS, None)]):
    fn()
gate("Prop_Gate_KeyLocked", 16, 0, 4, M["gateKey"], None, lock=True, coll=C_PROPS)
gate("Prop_Gate_Boss", 22, 0, 5, M["gateBoss"], None, coll=C_PROPS)

# ------------------------------------------------- preview-only dressing
g = MB("Preview_Ground")
g.box((10, 63, -0.6), (260, 320, 0.4), M["ground"])
g.build(coll=C_PREVIEW)

def capsule(name, x, y, r, h, m):
    c = MB(name)
    c.cyl((x, y, h / 2), r, h - 2 * r, m, seg=16)
    c.cyl((x, y, h - r * 0.6), r * 0.9, r * 1.2, m, seg=16, r2=r * 0.3)
    c.cyl((x, y, r * 0.6), r * 0.3, r * 1.2, m, seg=16, r2=r * 0.9)
    c.build(coll=C_PREVIEW)

capsule("Preview_Player", 0, -3, 0.4, 1.8, M["pPlayer"])
for n, (x, y) in SPAWNS.items():
    if "Weak" in n:
        capsule("Preview_" + n, x, y, 0.45, 1.4, M["pWeak"])
capsule("Preview_MiniBoss", 0, 60, 1.0, 3.2, M["pMini"])
capsule("Preview_Boss", 0, 100, 2.2, 6.5, M["pBoss"])

# ================================================================== EXPORT
def export_fbx(path, coll):
    bpy.ops.object.select_all(action="DESELECT")
    for o in coll.all_objects:
        o.select_set(True)
    bpy.context.view_layer.objects.active = next(iter(coll.all_objects))
    bpy.ops.export_scene.fbx(
        filepath=path, use_selection=True, object_types={"EMPTY", "MESH"},
        apply_scale_options="FBX_SCALE_ALL", axis_forward="-Z", axis_up="Y",
        bake_space_transform=True, use_mesh_modifiers=True,
        mesh_smooth_type="FACE", add_leaf_bones=False, bake_anim=False,
        path_mode="AUTO")
    bpy.ops.object.select_all(action="DESELECT")

export_fbx(os.path.join(OUT, "Dungeon_Level.fbx"), C_LEVEL)
export_fbx(os.path.join(OUT, "Dungeon_Props.fbx"), C_PROPS)

# ================================================================== RENDER
world = bpy.data.worlds.new("World")
scene.world = world
world.use_nodes = True
bg = world.node_tree.nodes["Background"]
bg.inputs[0].default_value = (0.20, 0.26, 0.38, 1)
bg.inputs[1].default_value = 0.55

sun = bpy.data.objects.new("Sun", bpy.data.lights.new("Sun", "SUN"))
sun.data.energy = 3.2
sun.data.angle = math.radians(8)
sun.data.color = (1.0, 0.93, 0.82)
sun.rotation_euler = (math.radians(40), math.radians(10), math.radians(30))
C_PREVIEW.objects.link(sun)
for i, (x, y, z) in enumerate(FLAMES):
    L = bpy.data.objects.new(f"FlameLight_{i}", bpy.data.lights.new(f"FL{i}", "POINT"))
    L.data.energy = 90
    L.data.color = (1.0, 0.55, 0.25)
    L.data.shadow_soft_size = 0.3
    L.location = (x, y, z + 0.4)
    C_PREVIEW.objects.link(L)
for nm, loc, col_ in [("RuneLight", (0, 96, 1.0), (1, 0.2, 0.15)),
                      ("PortalLight", (0, 130.5, 2.0), (0.4, 0.7, 1.0))]:
    L = bpy.data.objects.new(nm, bpy.data.lights.new(nm, "POINT"))
    L.data.energy = 600
    L.data.color = col_
    L.location = loc
    C_PREVIEW.objects.link(L)

def camera(name, loc, target, ortho=None, lens=32):
    cam = bpy.data.objects.new(name, bpy.data.cameras.new(name))
    cam.location = loc
    if ortho:
        cam.data.type = "ORTHO"
        cam.data.ortho_scale = ortho
    else:
        cam.data.lens = lens
    cam.data.clip_end = 1000
    C_PREVIEW.objects.link(cam)
    tgt = empty(name + "_Target", target, coll=C_PREVIEW)
    con = cam.constraints.new("TRACK_TO")
    con.target = tgt
    con.track_axis = "TRACK_NEGATIVE_Z"
    con.up_axis = "UP_Y"
    return cam

shots = [
    ("Preview_1_Map_TopDown.png", camera("Cam_Map", (10.5, 63.5, 120), (10.5, 63.6, 0), ortho=152), (1000, 1800)),
    ("Preview_2_Overview.png", camera("Cam_Overview", (73, -27, 95), (6, 62, 0), ortho=138), (1800, 1100)),
    ("Preview_3_EnemyHall.png", camera("Cam_EnemyHall", (0, 6, 20), (0, 26.5, 0), lens=26), (1600, 900)),
    ("Preview_4_BossArena.png", camera("Cam_Arena", (0, 70, 28), (0, 97, 0), lens=24), (1600, 900)),
    ("Preview_5_KeyRoom.png", camera("Cam_KeyRoom", (16, 16, 13), (27, 26.5, 0), lens=26), (1600, 900)),
]

bpy.ops.wm.save_as_mainfile(filepath=os.path.join(OUT, "Dungeon_Dragalia_Blockout.blend"))

if DO_RENDER:
    scene.render.engine = "CYCLES"
    scene.cycles.device = "CPU"
    scene.cycles.samples = int(os.environ.get("SAMPLES", "48"))
    scene.cycles.use_denoising = True
    scene.cycles.max_bounces = 4
    scene.view_settings.view_transform = "AgX" if "AgX" in [
        i.identifier for i in scene.view_settings.bl_rna.properties["view_transform"].enum_items] else "Filmic"
    scene.view_settings.look = "None"
    only = os.environ.get("ONLY")
    for fname, cam, (rx, ry) in shots:
        if only and only not in fname:
            continue
        scene.camera = cam
        scene.render.resolution_x, scene.render.resolution_y = rx, ry
        scene.render.resolution_percentage = int(os.environ.get("PCT", "100"))
        scene.render.filepath = os.path.join(OUT, fname)
        bpy.ops.render.render(write_still=True)
        print("RENDERED", fname, flush=True)

print("DONE", flush=True)
