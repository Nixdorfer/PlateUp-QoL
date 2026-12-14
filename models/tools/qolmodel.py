"""Shared helpers for the QoL model scripts (Blender 4.5 bpy).

Every model script in models/src/<name>.py does:

    import os, sys
    sys.path.insert(0, os.path.join(os.path.dirname(os.path.abspath(__file__)), "..", "tools"))
    import qolmodel as q
    q.reset()
    ... build geometry with q.box / q.cylinder / q.sphere / q.capsule / q.torus or raw bpy + q.U ...
    q.export("<name>", anchors={...})

Run headless:  blender -b --factory-startup -P models/src/<name>.py

COORDINATES: all helper arguments are UNITY coordinates (1 tile = 1.0, origin = tile centre on the floor,
+Y up, +Z = the model's front, +X = Unity right).  Blender is Z-up/right-handed, the mapping is
    Blender (bx, by, bz) = (-ux, -uz, uy)        Unity (ux, uy, uz) = (-bx, bz, -by)
which is exactly what OBJ export (forward -Z, up Y) + the QoL loader (negates X, flips winding) undo, so a
point you place at Unity (x, y, z) here ends up at Unity (x, y, z) in the game.

MATERIALS: only the vanilla names in models/tools/palette.json are allowed (q.mat raises otherwise).
"""

import json
import math
import os

import bpy
import bmesh
from mathutils import Euler, Matrix, Vector

TOOLS = os.path.dirname(os.path.abspath(__file__))
MODELS = os.path.dirname(TOOLS)
OUT = os.path.join(MODELS, "out")

with open(os.path.join(TOOLS, "palette.json"), encoding="utf-8") as fh:
    PALETTE = {k: v for k, v in json.load(fh).items() if not k.startswith("_")}


# ----------------------------------------------------------------------------- coordinates

def U(x, y=None, z=None):
    """Unity point/size -> Blender Vector.  U((x,y,z)) or U(x,y,z)."""
    if y is None:
        x, y, z = x
    return Vector((-x, -z, y))


def to_unity(v):
    return (-v[0], v[2], -v[1])


# ----------------------------------------------------------------------------- scene

def reset():
    bpy.ops.wm.read_factory_settings(use_empty=True)


def _srgb_to_linear(c):
    return c / 12.92 if c <= 0.04045 else ((c + 0.055) / 1.055) ** 2.4


def hex_rgba(h):
    h = h.lstrip("#")
    r, g, b = (int(h[i:i + 2], 16) / 255.0 for i in (0, 2, 4))
    return (_srgb_to_linear(r), _srgb_to_linear(g), _srgb_to_linear(b), 1.0)


def mat(name):
    """Get/create the material with this exact vanilla name (preview colour from the palette)."""
    if name not in PALETTE:
        raise ValueError("material '%s' is not in the vanilla whitelist (models/tools/palette.json)" % name)
    m = bpy.data.materials.get(name)
    if m is None:
        m = bpy.data.materials.new(name)
        m.diffuse_color = hex_rgba(PALETTE[name])
    return m


def set_mat(obj, name):
    obj.data.materials.clear()
    obj.data.materials.append(mat(name))
    return obj


def _finish(obj, name, material, bevel, segments):
    obj.name = name
    obj.data.name = name
    set_mat(obj, material)
    bpy.context.view_layer.objects.active = obj
    obj.select_set(True)
    bpy.ops.object.transform_apply(location=False, rotation=True, scale=True)
    obj.select_set(False)
    if bevel and bevel > 0:
        mod = obj.modifiers.new("bevel", "BEVEL")
        mod.width = bevel
        mod.segments = segments
        mod.limit_method = "ANGLE"
        mod.angle_limit = math.radians(40)
        mod.harden_normals = False
    return obj


def box(name, center, size, material, bevel=0.03, segments=2):
    """Axis-aligned box: center/size in Unity coords (size = (sx, sy, sz) full extents)."""
    bpy.ops.mesh.primitive_cube_add(size=1.0, location=U(center))
    obj = bpy.context.active_object
    sx, sy, sz = size
    obj.scale = (sx, sz, sy)
    return _finish(obj, name, material, min(bevel, 0.49 * min(size)) if bevel else 0, segments)


def cylinder(name, center, radius, depth, material, axis="y", verts=12, bevel=0.02, segments=2):
    """Cylinder centred at `center` (Unity), axis 'x' | 'y' | 'z' (Unity axes), full length `depth`."""
    bpy.ops.mesh.primitive_cylinder_add(vertices=verts, radius=radius, depth=depth, location=U(center))
    obj = bpy.context.active_object
    if axis == "x":
        obj.rotation_euler = Euler((0.0, math.radians(90), 0.0))
    elif axis == "z":
        obj.rotation_euler = Euler((math.radians(90), 0.0, 0.0))
    return _finish(obj, name, material, min(bevel, 0.45 * radius, 0.45 * depth) if bevel else 0, segments)


def sphere(name, center, radius, material, scale=(1.0, 1.0, 1.0), segments=12, rings=8):
    """UV sphere; `scale` is a Unity (sx, sy, sz) stretch."""
    bpy.ops.mesh.primitive_uv_sphere_add(segments=segments, ring_count=rings, radius=radius, location=U(center))
    obj = bpy.context.active_object
    sx, sy, sz = scale
    obj.scale = (sx, sz, sy)
    return _finish(obj, name, material, 0, 0)


def capsule(name, center, radius, height, material, segments=12, rings=8):
    """Vertical (Unity Y) capsule of total height `height`, centred at `center`."""
    bpy.ops.mesh.primitive_uv_sphere_add(segments=segments, ring_count=rings if rings % 2 == 0 else rings + 1,
                                         radius=radius, location=U(center))
    obj = bpy.context.active_object
    half = max(0.0, height / 2.0 - radius)
    bm = bmesh.new()
    bm.from_mesh(obj.data)
    for v in bm.verts:
        if v.co.z > 1e-6:
            v.co.z += half
        elif v.co.z < -1e-6:
            v.co.z -= half
    bm.to_mesh(obj.data)
    bm.free()
    return _finish(obj, name, material, 0, 0)


def torus(name, center, major, minor, material, axis="y", major_segments=24, minor_segments=8):
    bpy.ops.mesh.primitive_torus_add(major_radius=major, minor_radius=minor, major_segments=major_segments,
                                     minor_segments=minor_segments, location=U(center))
    obj = bpy.context.active_object
    if axis == "x":
        obj.rotation_euler = Euler((0.0, math.radians(90), 0.0))
    elif axis == "z":
        obj.rotation_euler = Euler((math.radians(90), 0.0, 0.0))
    return _finish(obj, name, material, 0, 0)


def rotate_yaw(obj, deg, pivot=(0.0, 0.0, 0.0)):
    """Rotate an object about the Unity Y axis through `pivot` (Unity). Positive deg turns +Z toward +X (Unity yaw)."""
    p = U(pivot)
    # Unity yaw +a turns +Z toward +X; with Unity X = -Blender X and Unity Z = -Blender Y that is Blender -a about +Z.
    m = Matrix.Translation(p) @ Matrix.Rotation(math.radians(-deg), 4, "Z") @ Matrix.Translation(-p)
    obj.matrix_world = m @ obj.matrix_world
    return obj


def tilt(obj, axis, deg, pivot=(0.0, 0.0, 0.0)):
    """Rotate about a Unity axis ('x' or 'z') through pivot (Unity). Positive deg follows the Unity left-hand rule."""
    p = U(pivot)
    # Unity X axis = Blender -X, Unity Z axis = Blender -Y; the handedness flip and the axis flip cancel for the sign.
    baxis = {"x": "X", "z": "Y"}[axis]
    m = Matrix.Translation(p) @ Matrix.Rotation(math.radians(deg), 4, baxis) @ Matrix.Translation(-p)
    obj.matrix_world = m @ obj.matrix_world
    return obj


def mirror_x(obj, name=None):
    """Duplicate `obj` mirrored across Unity x=0 (symmetry helper)."""
    dup = obj.copy()
    dup.data = obj.data.copy()
    if name:
        dup.name = name
    bpy.context.collection.objects.link(dup)
    dup.matrix_world = Matrix.Scale(-1, 4, (1, 0, 0)) @ obj.matrix_world
    bpy.context.view_layer.objects.active = dup
    for o in bpy.context.selected_objects:
        o.select_set(False)
    dup.select_set(True)
    bpy.ops.object.transform_apply(location=False, rotation=True, scale=True)
    # a negative scale flips the winding: recompute outward normals
    bpy.ops.object.mode_set(mode="EDIT")
    bpy.ops.mesh.select_all(action="SELECT")
    bpy.ops.mesh.normals_make_consistent(inside=False)
    bpy.ops.object.mode_set(mode="OBJECT")
    dup.select_set(False)
    return dup


# ----------------------------------------------------------------------------- export

def _mesh_objects():
    return [o for o in bpy.context.scene.objects if o.type == "MESH" and not o.hide_render and not o.name.startswith("_")]


def triangle_count():
    dg = bpy.context.evaluated_depsgraph_get()
    total = 0
    for o in _mesh_objects():
        ev = o.evaluated_get(dg)
        me = ev.to_mesh()
        me.calc_loop_triangles()
        total += len(me.loop_triangles)
        ev.to_mesh_clear()
    return total


def export(name, anchors, smooth_angle=35.0, out_dir=None):
    """Apply modifiers, triangulate, smooth-by-angle, export models/out/<name>.obj (+ .anchors.json, Unity coords).

    anchors: {"slot0": (x, y, z), "rider0": (x, y, z, yawDeg), ...} in Unity coordinates.
    Objects whose name starts with '_' are helpers and are not exported."""
    out_dir = out_dir or OUT
    os.makedirs(out_dir, exist_ok=True)
    objs = _mesh_objects()
    for o in bpy.context.scene.objects:
        o.select_set(False)
    for o in objs:
        o.select_set(True)
        bpy.context.view_layer.objects.active = o
        for mod in list(o.modifiers):
            bpy.ops.object.modifier_apply(modifier=mod.name)
        tri = o.modifiers.new("tri", "TRIANGULATE")
        bpy.ops.object.modifier_apply(modifier=tri.name)
        try:
            bpy.ops.object.shade_smooth_by_angle(angle=math.radians(smooth_angle))
        except Exception:
            bpy.ops.object.shade_flat()
        o.select_set(False)
    for o in objs:
        o.select_set(True)
    path = os.path.join(out_dir, name + ".obj")
    bpy.ops.wm.obj_export(
        filepath=path,
        export_selected_objects=True,
        forward_axis="NEGATIVE_Z",
        up_axis="Y",
        global_scale=1.0,
        apply_modifiers=True,
        export_triangulated_mesh=True,
        export_materials=True,
        export_uv=False,
        export_normals=True,
        export_colors=False,
        export_object_groups=False,
        export_material_groups=False,
        path_mode="STRIP",
    )
    _clean_obj(path)
    clean = {}
    for k, v in anchors.items():
        clean[k] = [round(float(c), 4) for c in v]
    with open(os.path.join(out_dir, name + ".anchors.json"), "w", encoding="utf-8", newline="\n") as fh:
        json.dump(clean, fh, indent=2)
        fh.write("\n")
    print("QOLMODEL exported %s: %d triangles, %d objects" % (name, triangle_count(), len(objs)))


def _clean_obj(path):
    """Drop the mtllib line and the .mtl file; map any '_'-sanitised usemtl names back to the vanilla names."""
    mtl = os.path.splitext(path)[0] + ".mtl"
    if os.path.exists(mtl):
        os.remove(mtl)
    back = {n.replace(" ", "_"): n for n in PALETTE}
    out = []
    with open(path, encoding="utf-8") as fh:
        for line in fh:
            if line.startswith("mtllib "):
                continue
            if line.startswith("usemtl "):
                n = line[7:].strip()
                if n not in PALETTE:
                    n = back.get(n, n)
                line = "usemtl " + n + "\n"
            out.append(line.rstrip("\r\n") + "\n")
    with open(path, "w", encoding="utf-8", newline="\n") as fh:
        fh.writelines(out)
