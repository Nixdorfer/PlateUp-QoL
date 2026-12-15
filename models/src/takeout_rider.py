import os, sys
sys.path.insert(0, os.path.join(os.path.dirname(os.path.abspath(__file__)), "..", "tools"))
import qolmodel as q
q.reset()

import bpy
import math


# ---------------------------------------------------------------------------
# Dimensions in Unity tiles, before global scaling.
# ---------------------------------------------------------------------------

SCALE = 1.0

# Seated vanilla customer.
BODY_HEIGHT = 0.555
BODY_RADIUS = 0.170
BODY_Z = 0.012
SEAT_TOP = 0.476
SEAT_SINK = 0.020

# Helmet and face.
HELMET_RADIUS = BODY_RADIUS * 1.085
HELMET_HEIGHT = BODY_RADIUS * 1.045
HELMET_STRIPE_HALF_WIDTH = BODY_RADIUS * 0.125
HELMET_OVERLAP = BODY_RADIUS * 0.560
EYE_OFFSET = 0.051
EYE_RADIUS = 0.022
EYE_BELOW_RIM = 0.096

# Scooter.
WHEEL_RADIUS = 0.090
WHEEL_WIDTH = 0.072
WHEEL_OFFSET = 0.330
DECK_TOP = 0.212
DECK_WIDTH = 0.206
DECK_THICKNESS = 0.092
DECK_STRIPE_HEIGHT = 0.023
SEAT_WIDTH = 0.250

# Steering and rider contact points.
BAR_HEIGHT = 0.680
BAR_WIDTH = 0.364
BAR_Z = -0.193
GRIP_LENGTH = 0.098
GRIP_RADIUS = 0.026
HAND_RADIUS = 0.043
HAND_X = 0.118
ARM_RADIUS = 0.036
ARM_ROOT_Y = 0.744
ARM_ROOT_Z = -0.073

# Rear delivery box.
BOX_WIDTH = 0.232
BOX_DEPTH = 0.218
BOX_HEIGHT = 0.216
BOX_Z = 0.323
BOX_BOTTOM = 0.431
LID_HEIGHT = 0.048

# Steering geometry.
STEM_BOTTOM_Y = 0.202
STEM_BOTTOM_Z = -0.326
SHIELD_HEIGHT = 0.374
SHIELD_WIDTH = 0.188

# Exact vanilla material names.
JACKET = "Plastic - Yellow"
HELMET = "Clothing Hard Hat Yellow"
INK = "Clothing Black"
YELLOW = "Plastic - Yellow"
BLACK = "Plastic - Black"
TYRE = "Plastic - Black Dark"
METAL = "Metal- Shiny"

# Derived dimensions.
BODY_BOTTOM = SEAT_TOP - SEAT_SINK
BODY_TOP = BODY_BOTTOM + BODY_HEIGHT
HELMET_RIM = BODY_TOP - HELMET_OVERLAP
EYE_Y = HELMET_RIM - EYE_BELOW_RIM

HAND_Y = BAR_HEIGHT + 0.017
HAND_Z = BAR_Z + 0.009

BODY_SIDES = 12
ARCH_STEPS = 8


# ---------------------------------------------------------------------------
# Closed solid helpers.
# ---------------------------------------------------------------------------

def solid(name, vertices, faces, material):
    """Create a closed mesh using Unity-space coordinates."""
    mesh = bpy.data.meshes.new(name)
    mesh.from_pydata([q.U(v) for v in vertices], [], faces)
    mesh.update()

    obj = bpy.data.objects.new(name, mesh)
    bpy.context.collection.objects.link(obj)
    q.set_mat(obj, material)
    return obj


def taper_box(obj, bottom_width=1.0, bottom_depth=1.0, bottom_z=0.0):
    """Shape the lower corners before the bevel modifier is evaluated."""
    for vertex in obj.data.vertices:
        if vertex.co.z < 0.0:
            vertex.co.x *= bottom_width
            vertex.co.y *= bottom_depth
            vertex.co.y -= bottom_z

    obj.data.update()
    return obj


def rounded_capsule(name, start, end, radius, material, sides=12, cap_steps=4):
    """
    True capsule with two complete equator rings and hemispherical ends.

    Start and end are the centres of the two hemispherical caps.
    Its axis may tilt in the Unity YZ plane.
    """
    x0, y0, z0 = start
    x1, y1, z1 = end

    assert abs(x1 - x0) < 1e-8

    length = math.hypot(y1 - y0, z1 - z0)
    assert length > 1e-6

    axis_y = (y1 - y0) / length
    axis_z = (z1 - z0) / length

    def point(distance, radial, angle):
        lateral = radial * math.sin(angle)
        forward = radial * math.cos(angle)

        return (
            x0 + lateral,
            y0 + distance * axis_y + forward * axis_z,
            z0 + distance * axis_z - forward * axis_y,
        )

    vertices = [point(-radius, 0.0, 0.0)]
    faces = []
    rings = []

    def add_ring(distance, radial):
        ring = []

        for i in range(sides):
            angle = 2.0 * math.pi * i / sides
            ring.append(len(vertices))
            vertices.append(point(distance, radial, angle))

        rings.append(ring)

    # Lower hemisphere, including its equator.
    for i in range(1, cap_steps + 1):
        angle = math.pi * 0.5 * i / cap_steps
        add_ring(
            -radius * math.cos(angle),
            radius * math.sin(angle),
        )

    # Upper hemisphere, including its equator.
    for i in range(cap_steps):
        angle = math.pi * 0.5 * i / cap_steps
        add_ring(
            length + radius * math.sin(angle),
            radius * math.cos(angle),
        )

    top_pole = len(vertices)
    vertices.append(point(length + radius, 0.0, 0.0))

    # Unity to Blender reverses handedness.
    for i in range(sides):
        j = (i + 1) % sides
        faces.append((0, rings[0][j], rings[0][i]))

    for lower, upper in zip(rings[:-1], rings[1:]):
        for i in range(sides):
            j = (i + 1) % sides
            faces.append((lower[i], lower[j], upper[j], upper[i]))

    for i in range(sides):
        j = (i + 1) % sides
        faces.append((rings[-1][i], rings[-1][j], top_pole))

    return solid(name, vertices, faces, material)


# ---------------------------------------------------------------------------
# Wheels, hubs and axle supports.
# Both wheels touch the floor. The front wheel is towards -Z.
# ---------------------------------------------------------------------------

for label, wheel_z in (
    ("Front", -WHEEL_OFFSET),
    ("Rear", WHEEL_OFFSET),
):
    q.cylinder(
        label + "Tyre",
        (0.0, WHEEL_RADIUS, wheel_z),
        WHEEL_RADIUS, WHEEL_WIDTH, TYRE,
        axis="x", verts=12, bevel=0.016, segments=2,
    )

    q.cylinder(
        label + "Hub",
        (0.0, WHEEL_RADIUS, wheel_z),
        0.043, 0.098, METAL,
        axis="x", verts=12, bevel=0.0,
    )

q.box(
    "FrontFork",
    (0.0, 0.142, -WHEEL_OFFSET),
    (0.083, 0.146, 0.046),
    BLACK, bevel=0.012, segments=1,
)

q.box(
    "RearSwingarm",
    (0.0, 0.124, 0.244),
    (0.083, 0.084, 0.222),
    BLACK, bevel=0.016, segments=1,
)

q.box(
    "FrontMudguard",
    (0.0, 0.207, -0.327),
    (0.137, 0.066, 0.222),
    YELLOW, bevel=0.029, segments=2,
)


# ---------------------------------------------------------------------------
# Black step-through deck with a continuous yellow side stripe.
# ---------------------------------------------------------------------------

q.box(
    "BlackFloorboard",
    (0.0, DECK_TOP - DECK_THICKNESS * 0.5, -0.053),
    (DECK_WIDTH, DECK_THICKNESS, 0.530),
    BLACK, bevel=0.026, segments=2,
)

q.box(
    "YellowDeckStripe",
    (0.0, DECK_TOP - 0.056, -0.053),
    (DECK_WIDTH + 0.010, DECK_STRIPE_HEIGHT, 0.522),
    YELLOW, bevel=0.008, segments=1,
)

# Broad black rear skirt gives the scooter a dark lower silhouette.
rear_body = q.box(
    "BlackRearSkirt",
    (0.0, 0.289, 0.127),
    (0.222, 0.286, 0.378),
    BLACK, bevel=0.041, segments=2,
)

taper_box(
    rear_body,
    bottom_width=0.80,
    bottom_depth=0.65,
    bottom_z=-0.018,
)

q.box(
    "Saddle",
    (0.0, SEAT_TOP - 0.036, 0.038),
    (SEAT_WIDTH, 0.072, 0.308),
    BLACK, bevel=0.032, segments=2,
)

q.box(
    "CargoRack",
    (0.0, BOX_BOTTOM - 0.017, 0.302),
    (0.206, 0.044, 0.264),
    BLACK, bevel=0.012, segments=1,
)


# ---------------------------------------------------------------------------
# Yellow insulated delivery box with black lid and rear clasp.
# ---------------------------------------------------------------------------

q.box(
    "DeliveryBox",
    (0.0, BOX_BOTTOM + BOX_HEIGHT * 0.5, BOX_Z),
    (BOX_WIDTH, BOX_HEIGHT, BOX_DEPTH),
    YELLOW, bevel=0.027, segments=2,
)

lid_y = BOX_BOTTOM + BOX_HEIGHT + LID_HEIGHT * 0.5 - 0.008

q.box(
    "DeliveryBoxLid",
    (0.0, lid_y, BOX_Z),
    (BOX_WIDTH + 0.016, LID_HEIGHT, BOX_DEPTH + 0.016),
    BLACK, bevel=0.019, segments=2,
)

q.box(
    "DeliveryBoxClasp",
    (
        0.0,
        BOX_BOTTOM + BOX_HEIGHT - 0.021,
        BOX_Z + BOX_DEPTH * 0.5 + 0.003,
    ),
    (0.052, 0.064, 0.018),
    BLACK, bevel=0.007, segments=1,
)


# ---------------------------------------------------------------------------
# Raked steering column, yellow front shield and round headlight.
# ---------------------------------------------------------------------------

stem_dy = BAR_HEIGHT - STEM_BOTTOM_Y
stem_dz = BAR_Z - STEM_BOTTOM_Z
stem_angle = math.degrees(math.atan2(stem_dz, stem_dy))
stem_length = math.hypot(stem_dy, stem_dz)


def stem_z(y):
    return STEM_BOTTOM_Z + (y - STEM_BOTTOM_Y) * stem_dz / stem_dy


def rake(obj, center):
    return q.tilt(obj, "x", stem_angle, pivot=center)


stem_center = (
    0.0,
    (STEM_BOTTOM_Y + BAR_HEIGHT) * 0.5,
    (STEM_BOTTOM_Z + BAR_Z) * 0.5,
)

stem = q.cylinder(
    "SteeringColumn",
    stem_center,
    0.028, stem_length, BLACK,
    axis="y", verts=8, bevel=0.0,
)

rake(stem, stem_center)

shield_y = 0.374
shield_center = (0.0, shield_y, stem_z(shield_y) - 0.006)

shield = q.box(
    "FrontShield",
    shield_center,
    (SHIELD_WIDTH, SHIELD_HEIGHT, 0.110),
    YELLOW, bevel=0.038, segments=2,
)

taper_box(shield, bottom_width=0.75, bottom_depth=0.90)
rake(shield, shield_center)

lamp_y = 0.520
lamp_z = stem_z(lamp_y) - 0.059
lamp_center = (0.0, lamp_y, lamp_z)

lamp_housing = q.cylinder(
    "HeadlampHousing",
    lamp_center,
    0.068, 0.051, BLACK,
    axis="z", verts=12, bevel=0.010, segments=1,
)

rake(lamp_housing, lamp_center)

lamp_angle = math.radians(stem_angle)

lens_center = (
    0.0,
    lamp_y + 0.027 * math.sin(lamp_angle),
    lamp_z - 0.027 * math.cos(lamp_angle),
)

lamp_lens = q.cylinder(
    "HeadlampLens",
    lens_center,
    0.052, 0.022, METAL,
    axis="z", verts=12, bevel=0.0,
)

rake(lamp_lens, lens_center)


# ---------------------------------------------------------------------------
# Lower handlebar with separate thick black grips.
# ---------------------------------------------------------------------------

q.cylinder(
    "Handlebar",
    (0.0, BAR_HEIGHT, BAR_Z),
    0.017, BAR_WIDTH - 0.030, BLACK,
    axis="x", verts=8, bevel=0.0,
)

for side, sign in (("Left", -1.0), ("Right", 1.0)):
    grip_x = sign * (BAR_WIDTH - GRIP_LENGTH) * 0.5

    q.cylinder(
        side + "Grip",
        (grip_x, BAR_HEIGHT, BAR_Z),
        GRIP_RADIUS, GRIP_LENGTH, BLACK,
        axis="x", verts=8, bevel=0.0,
    )


# ---------------------------------------------------------------------------
# Vanilla-style yellow customer.
# A single continuous capsule with round ends and straight middle walls.
# ---------------------------------------------------------------------------

rounded_capsule(
    "Courier",
    (0.0, BODY_BOTTOM + BODY_RADIUS, BODY_Z),
    (0.0, BODY_TOP - BODY_RADIUS, BODY_Z),
    BODY_RADIUS,
    JACKET,
    sides=BODY_SIDES,
    cap_steps=4,
)

# The eyes sit on the actual polygonal face of the capsule.
# This preserves their apparent size without leaving a gap.
face_angle = math.pi / BODY_SIDES
face_depth = BODY_RADIUS - EYE_OFFSET * math.tan(face_angle)
eye_z = BODY_Z - face_depth - 0.0025

for side, sign in (("Left", -1.0), ("Right", 1.0)):
    # Short rounded sleeves bridge the torso and the hands.
    # The wrist and shoulder ends overlap their adjoining solids.
    rounded_capsule(
        side + "Arm",
        (sign * HAND_X, HAND_Y + 0.004, HAND_Z + 0.011),
        (sign * HAND_X, ARM_ROOT_Y, ARM_ROOT_Z),
        ARM_RADIUS,
        JACKET,
        sides=8,
        cap_steps=3,
    )

    # Hands overlap the upper and rear portions of the grips.
    # The outer black ends remain exposed.
    q.sphere(
        side + "Hand",
        (sign * HAND_X, HAND_Y, HAND_Z),
        HAND_RADIUS, JACKET,
        scale=(0.98, 1.0, 1.04),
        segments=8, rings=6,
    )

    eye_center = (
        sign * EYE_OFFSET,
        EYE_Y,
        eye_z,
    )

    eye = q.sphere(
        side + "Eye",
        eye_center,
        EYE_RADIUS, INK,
        scale=(1.0, 1.12, 0.60),
        segments=8, rings=4,
    )

    # Align each flattened eye to its local cheek surface.
    q.rotate_yaw(
        eye,
        -sign * math.degrees(face_angle),
        pivot=eye_center,
    )


# ---------------------------------------------------------------------------
# Golden helmet with a closed dome and raised black longitudinal stripe.
# ---------------------------------------------------------------------------

def arch_point(x, height, depth, step, base_y):
    angle = math.pi * step / ARCH_STEPS
    rise = 0.0 if step in (0, ARCH_STEPS) else math.sin(angle)

    return (
        x,
        base_y + height * rise,
        BODY_Z - depth * math.cos(angle),
    )


def make_helmet():
    vertices = [(-HELMET_RADIUS, HELMET_RIM, BODY_Z)]
    faces = []
    sections = []

    for degrees in (-66, -44, -24, -7, 7, 24, 44, 66):
        latitude = math.radians(degrees)
        x = HELMET_RADIUS * math.sin(latitude)
        radial = math.cos(latitude)

        section = []

        for step in range(ARCH_STEPS + 1):
            section.append(len(vertices))
            vertices.append(
                arch_point(
                    x,
                    HELMET_HEIGHT * radial,
                    HELMET_RADIUS * radial,
                    step,
                    HELMET_RIM,
                )
            )

        sections.append(section)

    right_pole = len(vertices)
    vertices.append((HELMET_RADIUS, HELMET_RIM, BODY_Z))

    for step in range(ARCH_STEPS):
        faces.append((
            0,
            sections[0][step],
            sections[0][step + 1],
        ))

    for left, right in zip(sections[:-1], sections[1:]):
        for step in range(ARCH_STEPS):
            faces.append((
                left[step],
                right[step],
                right[step + 1],
                left[step + 1],
            ))

    for step in range(ARCH_STEPS):
        faces.append((
            sections[-1][step],
            right_pole,
            sections[-1][step + 1],
        ))

    # Close the entire underside of the helmet.
    bottom = [0]
    bottom.extend(section[-1] for section in sections)
    bottom.append(right_pole)
    bottom.extend(section[0] for section in reversed(sections))
    faces.append(tuple(bottom))

    return solid("HelmetDome", vertices, faces, HELMET)


def make_helmet_stripe():
    vertices = []
    faces = []
    sections = []

    crown_factor = math.cos(math.radians(7.0))
    stripe_height = HELMET_HEIGHT * crown_factor + 0.004
    stripe_depth = HELMET_RADIUS * crown_factor + 0.004
    stripe_base = HELMET_RIM + 0.001

    for x in (-HELMET_STRIPE_HALF_WIDTH, HELMET_STRIPE_HALF_WIDTH):
        section = []

        for step in range(ARCH_STEPS + 1):
            section.append(len(vertices))
            vertices.append(
                arch_point(
                    x,
                    stripe_height,
                    stripe_depth,
                    step,
                    stripe_base,
                )
            )

        sections.append(section)

    left, right = sections

    for step in range(ARCH_STEPS):
        faces.append((
            left[step],
            right[step],
            right[step + 1],
            left[step + 1],
        ))

    faces.append(tuple(left))
    faces.append(tuple(reversed(right)))
    faces.append((left[-1], right[-1], right[0], left[0]))

    return solid("HelmetStripe", vertices, faces, INK)


make_helmet()
make_helmet_stripe()

# A shorter visor leaves both eyes readable from the elevated game camera.
q.sphere(
    "HelmetVisor",
    (
        0.0,
        HELMET_RIM - 0.004,
        BODY_Z - HELMET_RADIUS * 0.905,
    ),
    HELMET_RADIUS, INK,
    scale=(0.745, 0.092, 0.390),
    segments=12, rings=4,
)


# ---------------------------------------------------------------------------
# Global fit adjustment around the floor origin.
# ---------------------------------------------------------------------------

if SCALE != 1.0:
    for obj in bpy.context.scene.objects:
        if obj.type == "MESH":
            obj.location *= SCALE
            obj.scale *= SCALE

bpy.context.view_layer.update()

q.export("takeout_rider", anchors={"root": (0.0, 0.0, 0.0)})
