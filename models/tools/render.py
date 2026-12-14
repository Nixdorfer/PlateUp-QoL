"""Preview renderer: blender -b --factory-startup -P models/tools/render.py -- <name> [<name> ...]

Imports models/out/<name>.obj exactly as shipped (forward -Z, up Y), colours each vanilla material with the
palette preview colour, draws the 1x1 tile footprint and the anchors (small magenta markers), and writes
models/preview/<name>_{iso,front,side,top,back,isoback}.png (Workbench, orthographic, outline).

Views are named in UNITY terms: front = looking at the model's +Z face, side = looking at its +X face,
top = from above with the front at the bottom of the image, iso = front-right-above (front +Z, right +X),
back = looking at the -Z face, isoback = back-left-above.
"""

import json
import math
import os
import sys

import bpy
from mathutils import Euler, Vector

TOOLS = os.path.dirname(os.path.abspath(__file__))
sys.path.insert(0, TOOLS)
import qolmodel as q  # noqa: E402

MODELS = q.MODELS
PREVIEW = os.path.join(MODELS, "preview")


def setup_scene():
    q.reset()
    scene = bpy.context.scene
    scene.render.engine = "BLENDER_WORKBENCH"
    scene.render.resolution_x = 512
    scene.render.resolution_y = 512
    scene.render.film_transparent = False
    scene.display.shading.light = "STUDIO"
    scene.display.shading.color_type = "MATERIAL"
    scene.display.shading.show_object_outline = True
    scene.display.shading.object_outline_color = (0.05, 0.05, 0.05)
    scene.display.shading.show_cavity = True
    scene.display.shading.cavity_type = "WORLD"
    scene.display.shading.background_type = "VIEWPORT"
    scene.display.shading.background_color = (0.78, 0.82, 0.86)
    scene.view_settings.view_transform = "Standard"
    world = bpy.data.worlds.new("w")
    scene.world = world
    world.color = (0.78, 0.82, 0.86)


def footprint():
    m = bpy.data.materials.new("_tile")
    m.diffuse_color = (0.55, 0.58, 0.6, 1.0)
    s = 0.012
    for c, size in (((0, -0.002, 0.5), (1.0, 0.004, s)), ((0, -0.002, -0.5), (1.0, 0.004, s)),
                    ((0.5, -0.002, 0), (s, 0.004, 1.0)), ((-0.5, -0.002, 0), (s, 0.004, 1.0))):
        bpy.ops.mesh.primitive_cube_add(size=1.0, location=q.U(c))
        o = bpy.context.active_object
        o.scale = (size[0], size[2], size[1])
        o.name = "_tile"
        o.data.materials.append(m)
    # +Z (front) arrow on the floor
    bpy.ops.mesh.primitive_cone_add(vertices=3, radius1=0.05, depth=0.001, location=q.U((0, 0.001, 0.56)))
    a = bpy.context.active_object
    a.name = "_front"
    a.data.materials.append(m)


def anchors(name):
    path = os.path.join(MODELS, "out", name + ".anchors.json")
    if not os.path.exists(path):
        return
    m = bpy.data.materials.new("_anchor")
    m.diffuse_color = (1.0, 0.0, 1.0, 1.0)
    with open(path, encoding="utf-8") as fh:
        data = json.load(fh)
    for key, v in data.items():
        bpy.ops.mesh.primitive_uv_sphere_add(segments=8, ring_count=6, radius=0.025, location=q.U(v[:3]))
        o = bpy.context.active_object
        o.name = "_a_" + key
        o.data.materials.append(m)
        if len(v) >= 4:  # yaw arrow: model forward (+Z) turned by yaw
            yaw = math.radians(v[3])
            d = (math.sin(yaw) * 0.12, 0.0, math.cos(yaw) * 0.12)
            bpy.ops.mesh.primitive_cylinder_add(vertices=6, radius=0.008, depth=0.12,
                                                location=q.U((v[0] + d[0] / 2, v[1], v[2] + d[2] / 2)))
            c = bpy.context.active_object
            c.rotation_euler = Euler((math.radians(90), 0.0, -yaw))
            c.name = "_a_dir_" + key
            c.data.materials.append(m)


def host(name):
    """Translucent boxes for the measured vanilla host (specs.json previewHost), for context only."""
    with open(os.path.join(TOOLS, "specs.json"), encoding="utf-8") as fh:
        spec = json.load(fh).get(name, {})
    boxes = spec.get("previewHost", [])
    if not boxes:
        return
    m = bpy.data.materials.new("_host")
    m.diffuse_color = (0.35, 0.45, 0.55, 0.35)
    bpy.context.scene.display.shading.show_xray = False
    for i, (lo, hi) in enumerate(boxes):
        c = [(lo[k] + hi[k]) / 2 for k in range(3)]
        bpy.ops.mesh.primitive_cube_add(size=1.0, location=q.U(c))
        o = bpy.context.active_object
        o.scale = (hi[0] - lo[0], hi[2] - lo[2], hi[1] - lo[1])
        o.name = "_host%d" % i
        o.data.materials.append(m)
        o.display_type = "WIRE" if spec.get("previewHostWire") else "SOLID"
        o.show_transparent = True


def import_obj(name):
    path = os.path.join(MODELS, "out", name + ".obj")
    bpy.ops.wm.obj_import(filepath=path, forward_axis="NEGATIVE_Z", up_axis="Y")
    objs = [o for o in bpy.context.selected_objects if o.type == "MESH"]
    for o in objs:
        for slot in o.material_slots:
            if slot.material is None:
                continue
            base = slot.material.name.split(".")[0]
            col = q.PALETTE.get(base)
            slot.material.diffuse_color = q.hex_rgba(col) if col else (1.0, 0.0, 1.0, 1.0)
    return objs


def bounds(objs):
    lo = Vector((1e9, 1e9, 1e9))
    hi = Vector((-1e9, -1e9, -1e9))
    for o in objs:
        for c in o.bound_box:
            w = o.matrix_world @ Vector(c)
            lo = Vector(map(min, lo, w))
            hi = Vector(map(max, hi, w))
    return lo, hi


VIEWS = {
    # name: (blender euler degrees, direction the camera looks along (Blender))
    "front": (90, 0, 0),
    "side": (90, 0, -90),
    "top": (0, 0, 0),
    "iso": (60, 0, -35),
    "back": (90, 0, 180),
    "isoback": (60, 0, 145),
}


def render(name):
    setup_scene()
    objs = import_obj(name)
    lo, hi = bounds(objs)
    footprint()
    anchors(name)
    host(name)
    lo2, hi2 = bounds([o for o in bpy.context.scene.objects if o.type == "MESH"])
    lo = Vector(map(min, lo, lo2))
    hi = Vector(map(max, hi, hi2))
    centre = (lo + hi) / 2
    extent = max((hi - lo).length, 0.5)
    cam_data = bpy.data.cameras.new("cam")
    cam_data.type = "ORTHO"
    cam_data.ortho_scale = extent * 1.08
    cam_data.clip_start = 0.01
    cam_data.clip_end = 100
    cam = bpy.data.objects.new("cam", cam_data)
    bpy.context.collection.objects.link(cam)
    bpy.context.scene.camera = cam
    os.makedirs(PREVIEW, exist_ok=True)
    for view, rot in VIEWS.items():
        e = Euler([math.radians(a) for a in rot])
        cam.rotation_euler = e
        look = e.to_matrix() @ Vector((0, 0, -1))
        cam.location = centre - look * 20
        bpy.context.scene.render.filepath = os.path.join(PREVIEW, "%s_%s.png" % (name, view))
        bpy.ops.render.render(write_still=True)
    print("QOLRENDER %s ok" % name)


def main():
    argv = sys.argv[sys.argv.index("--") + 1:] if "--" in sys.argv else []
    for name in argv:
        render(name)


main()
