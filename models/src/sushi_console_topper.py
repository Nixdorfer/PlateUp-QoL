import os, sys
sys.path.insert(0, os.path.join(os.path.dirname(os.path.abspath(__file__)), "..", "tools"))
import qolmodel as q
q.reset()

import math
import bpy


# ---------------------------------------------------------------------------
# Measured mounting point on the vanilla ordering terminal.
# These coordinates belong to the terminal prefab, not the local mesh.
# ---------------------------------------------------------------------------

TERMINAL_TOP_Y = 0.821
TERMINAL_TOP_Z = 0.010

# ---------------------------------------------------------------------------
# Topper dimensions in Unity tile units.
# The measured screen box is 0.363 deep. The 0.350 diameter pedestal leaves
# clearance on both sides while preserving the circular silhouette.
# ---------------------------------------------------------------------------

BASE_RADIUS = 0.175
BASE_HEIGHT = 0.035
BASE_BEVEL = 0.008

BELT_RADIUS = 0.125
BELT_WIDTH = 0.046
BELT_HEIGHT = 0.032
BELT_BEVEL = 0.005

HUB_RADIUS = 0.055
HUB_HEIGHT = 0.090
HUB_BEVEL = 0.012

PLATE_RADIUS = 0.040
PLATE_HEIGHT = 0.015
PLATE_BEVEL = 0.004

RICE_LENGTH = 0.047
RICE_WIDTH = 0.028
RICE_HEIGHT = 0.027
RICE_CORNER = 0.007

SLICE_LENGTH = 0.057
SLICE_WIDTH = 0.034
SLICE_HEIGHT = 0.021
SLICE_CORNER = 0.008
SLICE_BEVEL = 0.004
SLICE_DROOP = 0.0035

FIRST_PLATE_ANGLE = 0.0
CONTACT_OVERLAP = 0.001

# Fixed topology keeps the complete assembly within 800 triangles.
BASE_SIDES = 16
BELT_SIDES = 16
HUB_SIDES = 12
PLATE_SIDES = 10

WHITE = "Plastic - White"
BLUE = "Plastic - Blue"
YELLOW = "Plastic - Yellow"
RED = "Plastic - Red"
ORANGE = "Plastic - Orange"


# ---------------------------------------------------------------------------
# Closed profiled primitives.
# Perimeter rings run counterclockwise in Blender XY after q.U conversion.
# ---------------------------------------------------------------------------

def make_mesh(name, vertices, faces, material):
    mesh = bpy.data.meshes.new(name)
    mesh.from_pydata([q.U(v) for v in vertices], [], faces)
    mesh.update()

    obj = bpy.data.objects.new(name, mesh)
    bpy.context.collection.objects.link(obj)
    q.set_mat(obj, material)
    return obj


def loft(name, rings, material, cyclic=False):
    """Join equal-sized perimeter rings into a closed outward-facing solid."""
    count = len(rings[0])
    assert count >= 3
    assert all(len(ring) == count for ring in rings)

    vertices = [point for ring in rings for point in ring]
    faces = []

    pair_count = len(rings) if cyclic else len(rings) - 1

    for j in range(pair_count):
        lower = j * count
        upper = ((j + 1) % len(rings)) * count

        for i in range(count):
            nxt = (i + 1) % count
            faces.append((
                lower + i,
                lower + nxt,
                upper + nxt,
                upper + i,
            ))

    if not cyclic:
        faces.append(tuple(reversed(range(count))))
        top = (len(rings) - 1) * count
        faces.append(tuple(top + i for i in range(count)))

    return make_mesh(name, vertices, faces, material)


def round_profile(name, profile, sides, material,
                  center_x=0.0, center_z=0.0, cyclic=False, phase=0.0):
    """Revolve a sequence of (radius, height) points around Unity Y."""
    rings = []

    for radius, height in profile:
        ring = []

        for i in range(sides):
            angle = phase + math.tau * i / sides
            ring.append((
                center_x + radius * math.cos(angle),
                height,
                center_z + radius * math.sin(angle),
            ))

        rings.append(ring)

    return loft(name, rings, material, cyclic=cyclic)


def rounded_rectangle(length, width, corner):
    """Eight-vertex footprint with softened corners."""
    a = length * 0.5
    b = width * 0.5
    c = min(corner, a * 0.9, b * 0.9)

    return [
        ( a,     -b + c),
        ( a,      b - c),
        ( a - c,  b),
        (-a + c,  b),
        (-a,      b - c),
        (-a,     -b + c),
        (-a + c, -b),
        ( a - c, -b),
    ]


def sushi_ring(cx, cz, angle, length, width, corner, height, droop=0.0):
    """Orient the nigiri tangentially to the conveyor lane."""
    result = []
    cosine = math.cos(angle)
    sine = math.sin(angle)

    for u, v in rounded_rectangle(length, width, corner):
        end_fraction = abs(u) / (length * 0.5)
        y = height - droop * end_fraction ** 3

        result.append((
            cx + u * cosine + v * sine,
            y,
            cz - u * sine + v * cosine,
        ))

    return result


# ---------------------------------------------------------------------------
# White pedestal with a two-segment rounded upper shoulder.
# 4 rings x 16 vertices = 124 triangles.
# ---------------------------------------------------------------------------

round_profile(
    "CarouselBase",
    [
        (BASE_RADIUS, 0.0),
        (BASE_RADIUS, BASE_HEIGHT - BASE_BEVEL),
        (
            BASE_RADIUS - BASE_BEVEL * (1.0 - math.sqrt(0.5)),
            BASE_HEIGHT - BASE_BEVEL * (1.0 - math.sqrt(0.5)),
        ),
        (BASE_RADIUS - BASE_BEVEL, BASE_HEIGHT),
    ],
    BASE_SIDES,
    WHITE,
)


# ---------------------------------------------------------------------------
# Continuous blue conveyor with a flat running surface, bevelled shoulders
# and a closed underside. The annular opening exposes the white pedestal.
# 6 rings x 16 vertices = 192 triangles.
# ---------------------------------------------------------------------------

belt_inner = BELT_RADIUS - BELT_WIDTH * 0.5
belt_outer = BELT_RADIUS + BELT_WIDTH * 0.5
belt_bottom = BASE_HEIGHT - CONTACT_OVERLAP
belt_top = BASE_HEIGHT + BELT_HEIGHT

round_profile(
    "SushiConveyor",
    [
        (belt_outer, belt_bottom),
        (belt_outer, belt_top - BELT_BEVEL),
        (belt_outer - BELT_BEVEL, belt_top),
        (belt_inner + BELT_BEVEL, belt_top),
        (belt_inner, belt_top - BELT_BEVEL),
        (belt_inner, belt_bottom),
    ],
    BELT_SIDES,
    BLUE,
    cyclic=True,
)


# ---------------------------------------------------------------------------
# Taller yellow chef's island with a rounded crown.
# Its top sits just below the coloured nigiri toppings.
# 4 rings x 12 vertices = 92 triangles.
# ---------------------------------------------------------------------------

hub_top = BASE_HEIGHT + HUB_HEIGHT

round_profile(
    "ChefIsland",
    [
        (HUB_RADIUS, BASE_HEIGHT - CONTACT_OVERLAP),
        (HUB_RADIUS, hub_top - HUB_BEVEL),
        (
            HUB_RADIUS - HUB_BEVEL * (1.0 - math.sqrt(0.5)),
            hub_top - HUB_BEVEL * (1.0 - math.sqrt(0.5)),
        ),
        (HUB_RADIUS - HUB_BEVEL, hub_top),
    ],
    HUB_SIDES,
    YELLOW,
)


# ---------------------------------------------------------------------------
# Three enlarged servings spaced evenly around the smaller conveyor.
# Each white saucer overhangs the blue lane slightly for overhead contrast.
#
# Per serving:
#   Flared white saucer     56 triangles
#   Rounded rice block      28 triangles
#   Draped topping          44 triangles
#                          ---
#                          128 triangles
# ---------------------------------------------------------------------------

def add_serving(label, angle_deg, topping_material):
    angle = math.radians(angle_deg)
    cx = BELT_RADIUS * math.sin(angle)
    cz = BELT_RADIUS * math.cos(angle)

    plate_bottom = belt_top - CONTACT_OVERLAP
    plate_top = belt_top + PLATE_HEIGHT

    round_profile(
        label + "Plate",
        [
            (PLATE_RADIUS * 0.76, plate_bottom),
            (PLATE_RADIUS, plate_top - PLATE_BEVEL),
            (PLATE_RADIUS * 0.94, plate_top),
        ],
        PLATE_SIDES,
        WHITE,
        center_x=cx,
        center_z=cz,
        phase=-angle,
    )

    rice_bottom = plate_top - CONTACT_OVERLAP
    rice_top = plate_top + RICE_HEIGHT

    loft(
        label + "Rice",
        [
            sushi_ring(
                cx, cz, angle,
                RICE_LENGTH * 0.92,
                RICE_WIDTH * 0.92,
                RICE_CORNER,
                rice_bottom,
            ),
            sushi_ring(
                cx, cz, angle,
                RICE_LENGTH,
                RICE_WIDTH,
                RICE_CORNER,
                rice_top,
            ),
        ],
        WHITE,
    )

    slice_bottom = rice_top - CONTACT_OVERLAP
    slice_top = rice_top + SLICE_HEIGHT

    # Broad coloured top faces remain legible from the gameplay camera.
    # Slightly lowered ends suggest a slice draped over the rice.
    loft(
        label + "Topping",
        [
            sushi_ring(
                cx, cz, angle,
                SLICE_LENGTH,
                SLICE_WIDTH,
                SLICE_CORNER,
                slice_bottom,
                SLICE_DROOP,
            ),
            sushi_ring(
                cx, cz, angle,
                SLICE_LENGTH,
                SLICE_WIDTH,
                SLICE_CORNER,
                slice_top - SLICE_BEVEL,
                SLICE_DROOP,
            ),
            sushi_ring(
                cx, cz, angle,
                SLICE_LENGTH - 2.0 * SLICE_BEVEL,
                SLICE_WIDTH - 2.0 * SLICE_BEVEL,
                SLICE_CORNER * 0.70,
                slice_top,
            ),
        ],
        topping_material,
    )


add_serving("Tuna", FIRST_PLATE_ANGLE, RED)
add_serving("Salmon", FIRST_PLATE_ANGLE + 120.0, ORANGE)
add_serving("Tamago", FIRST_PLATE_ANGLE + 240.0, YELLOW)


# ---------------------------------------------------------------------------
# Export local geometry with the measured terminal mounting offset.
# ---------------------------------------------------------------------------

q.export("sushi_console_topper", anchors={
    "topperRoot": (0.0, TERMINAL_TOP_Y, TERMINAL_TOP_Z),
})
