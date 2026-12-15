import os, sys
sys.path.insert(0, os.path.join(os.path.dirname(os.path.abspath(__file__)), "..", "tools"))
import qolmodel as q
q.reset()

import math
import bpy
import bmesh


# ---------------------------------------------------------------------------
# Dimensions in Unity tile units.
# ---------------------------------------------------------------------------

WIDTH = 0.900
DEPTH = 0.900
HEIGHT = 1.450

BODY_FRONT_Z = 0.360
WALL_THICKNESS = 0.048
SIDE_SKIN = 0.022
FRONT_JAMB_DEPTH = 0.068

FLOOR_BOTTOM_Y = 0.038
FLOOR_TOP_Y = 0.094
ROOF_THICKNESS = 0.050

BODY_BEVEL = 0.022
DOOR_BEVEL = 0.021
PANEL_BEVEL = 0.020

# Base and feet.
KICK_WIDTH = 0.846
KICK_HEIGHT = 0.080
KICK_FRONT_Z = 0.380
KICK_DEPTH = 0.028
KICK_BEVEL = 0.011

FOOT_RADIUS = 0.035
FOOT_HEIGHT = 0.049
FOOT_X = 0.370
FOOT_Z = (-0.370, 0.285)

# Door and clear front aperture.
DOOR_WIDTH = 0.860
DOOR_BOTTOM_Y = FLOOR_TOP_Y
DOOR_TOP_Y = 1.300
DOOR_FRONT_Z = 0.404
DOOR_THICKNESS = 0.045

WINDOW_WIDTH = 0.660
WINDOW_BOTTOM_Y = 0.550
WINDOW_TOP_Y = 1.220
WINDOW_FRAME_WIDTH = 0.030

TRIM_Y = 0.450
TRIM_WIDTH = 0.764
TRIM_HEIGHT = 0.014
TRIM_DEPTH = 0.009

# Clear skylight aperture.
SKYLIGHT_WIDTH = 0.600
SKYLIGHT_DEPTH = 0.400
SKYLIGHT_CENTER_Z = -0.020
SKYLIGHT_FRAME_WIDTH = 0.026

# Both silver surrounds have a raised, chamfered outside lip.
FRAME_RISE = 0.012
FRAME_EMBED = 0.004
FRAME_CHAMFER = 0.004
FRAME_INNER_RADIUS = 0.026
FRAME_CORNER_SEGMENTS = 2
APERTURE_REBATE = 0.008

# Pull handle on Unity +X.
HANDLE_X = 0.394
HANDLE_BOTTOM_Y = 0.600
HANDLE_TOP_Y = 1.100
HANDLE_WIDTH = 0.032
HANDLE_DEPTH = 0.030
HANDLE_FRONT_Z = 0.450
HANDLE_BEVEL = 0.007

MOUNT_WIDTH = 0.028
MOUNT_HEIGHT = 0.034
MOUNT_INSET_Y = 0.036
MOUNT_EMBED = 0.004

# Control fascia.
PANEL_BOTTOM_Y = DOOR_TOP_Y
PANEL_TOP_Y = HEIGHT
PANEL_WIDTH = 0.880
PANEL_BACK_Z = 0.324
PANEL_BOTTOM_FRONT_Z = 0.421
PANEL_TILT_DEG = 15.0

START_X = 0.312
START_RADIUS = 0.042
START_DEPTH = 0.030
START_LIFT = 0.012
START_BEVEL = 0.004

BUTTON_RING_RADIUS = 0.052
BUTTON_RING_DEPTH = 0.010
BUTTON_RING_LIFT = 0.002

LAMP_X = 0.190
LAMP_RADIUS = 0.026
LAMP_DEPTH = 0.022
LAMP_LIFT = 0.008

DROP_X = (-0.320, -0.248, -0.176)
DROP_RADIUS = 0.022
DROP_LIFT = 0.002
DROP_DEPTH_SCALE = 0.55
DROP_TIP_SCALE = 1.60

# Side water stripes.
STRIPE_Y = 1.000
STRIPE_HEIGHT = 0.040
STRIPE_PROUD = 0.005
STRIPE_EMBED = 0.003
STRIPE_BACK_Z = -0.412
STRIPE_FRONT_Z = 0.319

# Runtime plate geometry and placement.
PLATE_X = (-0.270, -0.090, 0.090, 0.270)
PLATE_Y = (0.700, 1.050)
PLATE_Z = 0.050

PLATE_DIAMETER = 0.300
PLATE_THICKNESS = 0.040
PLATE_TILT_DEG = 75.0

# The horizontal rails sit outside the plate depth envelope.
# The individual crossbars pass just underneath each plate.
RACK_TOP_Y = (0.580, 0.930)
RAIL_Z = (-0.145, -0.038, 0.225)
RAIL_HEIGHT = 0.034
RAIL_DEPTH = 0.022
RAIL_EMBED = 0.003

CROSSBAR_WIDTH = 0.018
CROSSBAR_HEIGHT = 0.016
CROSSBAR_DROP = 0.032
CROSSBAR_EMBED = 0.005

PROGRESS_Y = 1.600
MAX_TRIANGLES = 1500

# Exact vanilla material names.
WHITE = "Plastic - White"
SILVER = "Metal - Silver"
SHINY = "Metal- Shiny"
DARK_METAL = "Metal Dark"
BLACK = "Plastic - Black"
DARK_BLACK = "Plastic - Black Dark"
BLUE = "Plastic - Blue"
LIGHT = "Indicator Light"


# ---------------------------------------------------------------------------
# Derived dimensions and clearance checks.
# ---------------------------------------------------------------------------

body_x = WIDTH / 2 - STRIPE_PROUD
back_z = -DEPTH / 2
inner_back_z = back_z + WALL_THICKNESS
inner_x = body_x - SIDE_SKIN
jamb_back_z = BODY_FRONT_Z - FRONT_JAMB_DEPTH

roof_top_y = HEIGHT - FRAME_RISE
roof_bottom_y = roof_top_y - ROOF_THICKNESS

door_x = DOOR_WIDTH / 2
door_back_z = DOOR_FRONT_Z - DOOR_THICKNESS
door_mid_y = (DOOR_BOTTOM_Y + DOOR_TOP_Y) / 2

sky_back_z = SKYLIGHT_CENTER_Z - SKYLIGHT_DEPTH / 2
sky_front_z = SKYLIGHT_CENTER_Z + SKYLIGHT_DEPTH / 2

handle_back_z = HANDLE_FRONT_Z - HANDLE_DEPTH

panel_angle = math.radians(PANEL_TILT_DEG)
panel_sin = math.sin(panel_angle)
panel_cos = math.cos(panel_angle)
panel_height = PANEL_TOP_Y - PANEL_BOTTOM_Y
panel_setback = panel_height * math.tan(panel_angle)
panel_mid_y = (PANEL_BOTTOM_Y + PANEL_TOP_Y) / 2
panel_mid_z = PANEL_BOTTOM_FRONT_Z - panel_setback / 2

plate_angle = math.radians(PLATE_TILT_DEG)
plate_half_y = (
    PLATE_DIAMETER / 2 * math.sin(plate_angle)
    + PLATE_THICKNESS / 2 * math.cos(plate_angle)
)
plate_half_z = (
    PLATE_DIAMETER / 2 * math.cos(plate_angle)
    + PLATE_THICKNESS / 2 * math.sin(plate_angle)
)

assert inner_x >= 0.420
assert inner_x >= max(abs(x) for x in PLATE_X) + PLATE_DIAMETER / 2
assert inner_back_z <= -0.120
assert jamb_back_z >= 0.220
assert roof_bottom_y >= 1.220

assert HANDLE_FRONT_Z <= DEPTH / 2
assert handle_back_z > DOOR_FRONT_Z
assert HANDLE_X + HANDLE_WIDTH / 2 < door_x
assert HANDLE_X - HANDLE_WIDTH / 2 > (
    WINDOW_WIDTH / 2 + WINDOW_FRAME_WIDTH
)

assert 0 < APERTURE_REBATE < min(
    WINDOW_FRAME_WIDTH, SKYLIGHT_FRAME_WIDTH
)

assert len(PLATE_Y) == len(RACK_TOP_Y)

for rail_z in RAIL_Z:
    assert abs(rail_z - PLATE_Z) - RAIL_DEPTH / 2 > plate_half_z

for rack_y, plate_y in zip(RACK_TOP_Y, PLATE_Y):
    assert rack_y - CROSSBAR_DROP < plate_y - plate_half_y

assert (
    RACK_TOP_Y[1] - CROSSBAR_DROP - CROSSBAR_HEIGHT
    > PLATE_Y[0] + plate_half_y
)

assert RAIL_HEIGHT > CROSSBAR_DROP


# ---------------------------------------------------------------------------
# Geometry helpers.
# ---------------------------------------------------------------------------

def block(name, xs, ys, zs, material, bevel=0.0, segments=2,
          round_faces=()):
    """Closed box between explicit Unity coordinate limits.

    When round_faces is supplied, bevel only edges shared by two of
    those exterior faces. The remaining edges stay square at joints.
    """
    bounds = (xs, ys, zs)
    center = tuple((a + b) / 2 for a, b in bounds)
    size = tuple(b - a for a, b in bounds)

    assert min(size) > 0, name

    obj = q.box(
        name, center, size, material,
        bevel=0.0 if round_faces else bevel,
        segments=segments,
    )

    if not round_faces or bevel <= 0:
        return obj

    bm = bmesh.new()
    bm.from_mesh(obj.data)
    bm.normal_update()

    allowed = set(round_faces)
    selected = []

    for edge in bm.edges:
        midpoint = (edge.verts[0].co + edge.verts[1].co) * 0.5
        coords = q.to_unity(midpoint)

        faces = {
            ("+" if value > 0 else "-") + axis
            for axis, value in zip("xyz", coords)
            if abs(value) > 1.0e-7
        }

        if len(faces) == 2 and faces.issubset(allowed):
            selected.append(edge)

    assert selected, name

    bmesh.ops.bevel(
        bm,
        geom=selected,
        offset=bevel,
        segments=segments,
        profile=0.5,
        affect="EDGES",
        clamp_overlap=True,
    )

    bm.normal_update()
    bm.to_mesh(obj.data)
    bm.free()
    obj.data.update()

    return obj


def symmetric(half_extent):
    return (-half_extent, half_extent)


def centered(center, size):
    return (center - size / 2, center + size / 2)


def white_surround(name, half_width, span, thickness,
                   opening_width, opening_span, radius, roof=False):
    """Four closed white panels around an unobstructed aperture.

    Local U is Unity X. Local V is Y on the door and Z on the roof.
    Only the exposed outline receives a two-segment bevel.
    """
    cut_x = opening_width / 2 + APERTURE_REBATE
    cut_low = opening_span[0] - APERTURE_REBATE
    cut_high = opening_span[1] + APERTURE_REBATE

    assert cut_x < half_width
    assert span[0] < cut_low < cut_high < span[1]

    outward = "+y" if roof else "+z"
    v_axis = "z" if roof else "y"

    def piece(suffix, xs, vs, faces):
        ys, zs = (thickness, vs) if roof else (vs, thickness)

        return block(
            name + "_" + suffix,
            xs, ys, zs, WHITE,
            bevel=radius,
            segments=2,
            round_faces=faces,
        )

    piece(
        "Rear" if roof else "Lower",
        symmetric(half_width),
        (span[0], cut_low),
        ("-x", "+x", "-" + v_axis, outward),
    )

    piece(
        "Front" if roof else "Upper",
        symmetric(half_width),
        (cut_high, span[1]),
        ("-x", "+x", "+" + v_axis, outward),
    )

    piece(
        "MinusX",
        (-half_width, -cut_x),
        (cut_low, cut_high),
        ("-x", outward),
    )

    piece(
        "PlusX",
        (cut_x, half_width),
        (cut_low, cut_high),
        ("+x", outward),
    )


def silver_surround(name, opening_width, opening_span,
                    surface, band_width, roof=False):
    """Closed annular solid with rounded corners and a raised silver lip.

    The five nested loops form the underside, outside wall, chamfer,
    front face and inner reveal. There is no face across the aperture.
    """
    half_u = opening_width / 2
    half_v = (opening_span[1] - opening_span[0]) / 2
    center_v = (opening_span[0] + opening_span[1]) / 2

    radius = FRAME_INNER_RADIUS
    steps = FRAME_CORNER_SEGMENTS

    assert 0 < radius < min(half_u, half_v)
    assert 0 < FRAME_CHAMFER < min(FRAME_RISE, band_width)

    profile = (
        (0.0, -FRAME_EMBED),
        (band_width, -FRAME_EMBED),
        (band_width, FRAME_RISE - FRAME_CHAMFER),
        (band_width - FRAME_CHAMFER, FRAME_RISE),
        (0.0, FRAME_RISE),
    )

    corners = (
        (1, 1, 0.0),
        (-1, 1, 90.0),
        (-1, -1, 180.0),
        (1, -1, 270.0),
    )

    vertices = []
    faces = []

    for offset, elevation in profile:
        for su, sv, start_angle in corners:
            cu = su * (half_u - radius)
            cv = center_v + sv * (half_v - radius)

            for step in range(steps + 1):
                angle = math.radians(
                    start_angle + 90.0 * step / steps
                )

                u = cu + (radius + offset) * math.cos(angle)
                v = cv + (radius + offset) * math.sin(angle)
                w = surface + elevation

                point = (u, w, v) if roof else (u, v, w)
                vertices.append(tuple(q.U(point)))

    loop_size = 4 * (steps + 1)

    for layer in range(len(profile)):
        next_layer = (layer + 1) % len(profile)

        for index in range(loop_size):
            next_index = (index + 1) % loop_size

            face = (
                layer * loop_size + index,
                layer * loop_size + next_index,
                next_layer * loop_size + next_index,
                next_layer * loop_size + index,
            )

            # The door's local coordinate mapping reverses handedness.
            faces.append(face if roof else tuple(reversed(face)))

    mesh = bpy.data.meshes.new(name)
    mesh.from_pydata(vertices, [], faces)
    mesh.update()

    bm = bmesh.new()
    bm.from_mesh(mesh)
    bm.normal_update()

    assert all(edge.is_manifold for edge in bm.edges), name
    assert bm.calc_volume(signed=True) > 0.0, name

    bm.free()

    obj = bpy.data.objects.new(name, mesh)
    bpy.context.collection.objects.link(obj)
    q.set_mat(obj, SILVER)

    return obj


# ---------------------------------------------------------------------------
# Feet, floor and recessed black kick plate.
# ---------------------------------------------------------------------------

for sx, side in ((-1, "MinusX"), (1, "PlusX")):
    for index, z in enumerate(FOOT_Z):
        q.cylinder(
            "Foot_%s_%d" % (side, index),
            (sx * FOOT_X, FOOT_HEIGHT / 2, z),
            FOOT_RADIUS, FOOT_HEIGHT, DARK_BLACK,
            axis="y", verts=8, bevel=0.0,
        )

block(
    "Base",
    symmetric(body_x),
    (FLOOR_BOTTOM_Y, FLOOR_TOP_Y),
    (back_z, BODY_FRONT_Z),
    WHITE,
    bevel=BODY_BEVEL,
    round_faces=("-x", "+x", "-y", "-z", "+z"),
)

block(
    "KickPlate",
    symmetric(KICK_WIDTH / 2),
    (FLOOR_TOP_Y - KICK_HEIGHT, FLOOR_TOP_Y),
    (KICK_FRONT_Z - KICK_DEPTH, KICK_FRONT_Z),
    BLACK,
    bevel=KICK_BEVEL,
    round_faces=("-x", "+x", "+z"),
)


# ---------------------------------------------------------------------------
# Hollow cabinet body.
#
# The thinner central side skins preserve the required 0.840-wide
# plate cavity. Full-thickness front jambs and rear wall provide the
# substantial white outline visible from outside.
# ---------------------------------------------------------------------------

body_ys = (FLOOR_TOP_Y, roof_bottom_y)

block(
    "BackWall",
    symmetric(body_x),
    body_ys,
    (back_z, inner_back_z),
    WHITE,
    bevel=BODY_BEVEL,
    round_faces=("-x", "+x", "-z"),
)

for sx, side in ((-1, "MinusX"), (1, "PlusX")):
    outside_face = "-x" if sx < 0 else "+x"

    skin_xs = tuple(sorted((
        sx * inner_x,
        sx * body_x,
    )))

    jamb_xs = tuple(sorted((
        sx * (body_x - WALL_THICKNESS),
        sx * body_x,
    )))

    stripe_xs = tuple(sorted((
        sx * (body_x - STRIPE_EMBED),
        sx * (body_x + STRIPE_PROUD),
    )))

    block(
        "SideWall_" + side,
        skin_xs,
        body_ys,
        (inner_back_z, jamb_back_z),
        WHITE,
    )

    block(
        "FrontJamb_" + side,
        jamb_xs,
        body_ys,
        (jamb_back_z, BODY_FRONT_Z),
        WHITE,
        bevel=BODY_BEVEL,
        round_faces=(outside_face, "+z"),
    )

    block(
        "WaterStripe_" + side,
        stripe_xs,
        centered(STRIPE_Y, STRIPE_HEIGHT),
        (STRIPE_BACK_Z, STRIPE_FRONT_Z),
        BLUE,
    )


# ---------------------------------------------------------------------------
# White roof with an open, silver-edged skylight.
# ---------------------------------------------------------------------------

white_surround(
    "Roof",
    body_x,
    (back_z, BODY_FRONT_Z),
    (roof_bottom_y, roof_top_y),
    SKYLIGHT_WIDTH,
    (sky_back_z, sky_front_z),
    BODY_BEVEL,
    roof=True,
)

silver_surround(
    "SkylightFrame",
    SKYLIGHT_WIDTH,
    (sky_back_z, sky_front_z),
    roof_top_y,
    SKYLIGHT_FRAME_WIDTH,
    roof=True,
)


# ---------------------------------------------------------------------------
# Two open dish racks.
#
# Three transverse rails per level and four lower crossbars provide
# a readable wire-rack pattern without cutting into the tilted discs.
# ---------------------------------------------------------------------------

rack_half_width = inner_x + RAIL_EMBED

for level, top_y in enumerate(RACK_TOP_Y):
    prefix = "LowerRack" if level == 0 else "UpperRack"

    for index, rail_z in enumerate(RAIL_Z):
        block(
            "%s_Rail_%d" % (prefix, index),
            symmetric(rack_half_width),
            (top_y - RAIL_HEIGHT, top_y),
            centered(rail_z, RAIL_DEPTH),
            DARK_METAL,
        )

    cross_top = top_y - CROSSBAR_DROP

    for index, plate_x in enumerate(PLATE_X):
        block(
            "%s_Crossbar_%d" % (prefix, index),
            centered(plate_x, CROSSBAR_WIDTH),
            (cross_top - CROSSBAR_HEIGHT, cross_top),
            (
                min(RAIL_Z) - CROSSBAR_EMBED,
                max(RAIL_Z) + CROSSBAR_EMBED,
            ),
            DARK_METAL,
        )


# ---------------------------------------------------------------------------
# Door with an open window, silver surround and lower trim.
# ---------------------------------------------------------------------------

white_surround(
    "Door",
    door_x,
    (DOOR_BOTTOM_Y, DOOR_TOP_Y),
    (door_back_z, DOOR_FRONT_Z),
    WINDOW_WIDTH,
    (WINDOW_BOTTOM_Y, WINDOW_TOP_Y),
    DOOR_BEVEL,
)

silver_surround(
    "WindowFrame",
    WINDOW_WIDTH,
    (WINDOW_BOTTOM_Y, WINDOW_TOP_Y),
    DOOR_FRONT_Z,
    WINDOW_FRAME_WIDTH,
)

block(
    "DoorTrim",
    symmetric(TRIM_WIDTH / 2),
    centered(TRIM_Y, TRIM_HEIGHT),
    (
        DOOR_FRONT_Z - TRIM_DEPTH / 3,
        DOOR_FRONT_Z + 2 * TRIM_DEPTH / 3,
    ),
    SILVER,
)


# ---------------------------------------------------------------------------
# Vertical shiny pull and two short standoffs.
# ---------------------------------------------------------------------------

block(
    "DoorPull",
    centered(HANDLE_X, HANDLE_WIDTH),
    (HANDLE_BOTTOM_Y, HANDLE_TOP_Y),
    (handle_back_z, HANDLE_FRONT_Z),
    SHINY,
    bevel=HANDLE_BEVEL,
    segments=1,
)

for index, mount_y in enumerate((
    HANDLE_BOTTOM_Y + MOUNT_INSET_Y,
    HANDLE_TOP_Y - MOUNT_INSET_Y,
)):
    block(
        "PullMount_%d" % index,
        centered(HANDLE_X, MOUNT_WIDTH),
        centered(mount_y, MOUNT_HEIGHT),
        (
            DOOR_FRONT_Z - MOUNT_EMBED,
            handle_back_z + MOUNT_EMBED,
        ),
        SHINY,
    )


# ---------------------------------------------------------------------------
# Control fascia.
#
# Shear the upper front edge of a closed box rearward. Its back stays
# vertical and its top and bottom stay horizontal against the cabinet.
# The resulting front normal points 15 degrees upward from Unity +Z.
# ---------------------------------------------------------------------------

panel = block(
    "ControlPanel",
    symmetric(PANEL_WIDTH / 2),
    (PANEL_BOTTOM_Y, PANEL_TOP_Y),
    (PANEL_BACK_Z, PANEL_BOTTOM_FRONT_Z),
    SILVER,
    bevel=PANEL_BEVEL,
    segments=2,
)

for vertex in panel.data.vertices:
    # Blender -Y is Unity +Z. Blender +Z is Unity +Y.
    if vertex.co.y < 0.0 and vertex.co.z > 0.0:
        vertex.co.y += panel_setback

panel.data.update()


def panel_point(x, lift=0.0, vertical_offset=0.0):
    """Point on the inclined fascia, displaced along its outward normal."""
    return (
        x,
        panel_mid_y + vertical_offset * panel_cos + lift * panel_sin,
        panel_mid_z - vertical_offset * panel_sin + lift * panel_cos,
    )


def panel_disc(name, x, radius, depth, lift, material,
               verts=8, bevel=0.0):
    center = panel_point(x, lift)

    obj = q.cylinder(
        name,
        center,
        radius,
        depth,
        material,
        axis="z",
        verts=verts,
        bevel=bevel,
        segments=1,
    )

    # Negative Blender X rotation tips Unity +Z toward Unity +Y.
    q.tilt(obj, "x", -PANEL_TILT_DEG, pivot=center)
    return obj


# A narrow dark socket gives the blue start button a clear outline.
panel_disc(
    "StartSocket",
    START_X,
    BUTTON_RING_RADIUS,
    BUTTON_RING_DEPTH,
    BUTTON_RING_LIFT,
    DARK_METAL,
    verts=12,
)

panel_disc(
    "StartButton",
    START_X,
    START_RADIUS,
    START_DEPTH,
    START_LIFT,
    BLUE,
    verts=12,
    bevel=START_BEVEL,
)

lamp_center = panel_point(LAMP_X, LAMP_LIFT)

panel_disc(
    "StatusLamp",
    LAMP_X,
    LAMP_RADIUS,
    LAMP_DEPTH,
    LAMP_LIFT,
    LIGHT,
    verts=8,
)


# ---------------------------------------------------------------------------
# Three raised water drops.
#
# Reshape small closed UV spheres before tilting them onto the panel.
# Each has a broad lower bowl and a narrow, upward-pointing tip.
# ---------------------------------------------------------------------------

for index, x in enumerate(DROP_X):
    center = panel_point(x, DROP_LIFT)

    drop = q.sphere(
        "WaterDrop_%d" % index,
        center,
        DROP_RADIUS,
        BLUE,
        scale=(1.0, 1.0, DROP_DEPTH_SCALE),
        segments=8,
        rings=3,
    )

    for vertex in drop.data.vertices:
        t = vertex.co.z / DROP_RADIUS

        if t > 0.90:
            vertex.co.z = DROP_TIP_SCALE * DROP_RADIUS

        elif t > 0.0:
            vertex.co.z = 0.03 * DROP_RADIUS
            vertex.co.x *= 1.08
            vertex.co.y *= 1.08

        elif t > -0.90:
            vertex.co.z = -0.70 * DROP_RADIUS
            vertex.co.x *= 0.95
            vertex.co.y *= 0.95

        else:
            vertex.co.z = -1.07 * DROP_RADIUS

    drop.data.update()

    q.tilt(
        drop,
        "x",
        -PANEL_TILT_DEG,
        pivot=center,
    )


# ---------------------------------------------------------------------------
# Runtime anchors in Unity coordinates.
# ---------------------------------------------------------------------------

anchors = {}

for row, y in enumerate(PLATE_Y):
    for column, x in enumerate(PLATE_X):
        index = row * len(PLATE_X) + column
        anchors["plate%d" % index] = (x, y, PLATE_Z)

anchors["statusLight"] = lamp_center
anchors["progressAnchor"] = (0.0, PROGRESS_Y, 0.0)
anchors["doorHinge"] = (-door_x, door_mid_y, DOOR_FRONT_Z)

assert len(anchors) == 11

for name, point in anchors.items():
    x, y, z = point
    assert -0.46 <= x <= 0.46, name
    assert 0.0 <= y <= 1.70, name
    assert -0.46 <= z <= 0.50, name


# ---------------------------------------------------------------------------
# Check evaluated geometry before export.
# ---------------------------------------------------------------------------

bpy.context.view_layer.update()

triangles = q.triangle_count()

print("dish_cabinet triangle budget: %d / %d" % (
    triangles, MAX_TRIANGLES
))

assert triangles <= MAX_TRIANGLES, (
    "dish_cabinet exceeds triangle budget: %d / %d"
    % (triangles, MAX_TRIANGLES)
)

q.export("dish_cabinet", anchors=anchors)
