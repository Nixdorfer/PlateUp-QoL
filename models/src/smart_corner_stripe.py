import os, sys
sys.path.insert(0, os.path.join(os.path.dirname(os.path.abspath(__file__)), "..", "tools"))
import qolmodel as q
q.reset()

import bpy
import math


# Measured vanilla input conveyor, in Unity tile units.
RAIL_X = 0.205
BELT_HALF_W = 0.226
RAIL_Y0 = 0.327
RAIL_Y1 = 0.441
Z0 = -0.458
Z1 = -0.172
LEG_X = 0.274
LEG_TOP = 0.397
BELT_TOP = 0.483

# Moving output and grafted camera clearance.
OUTPUT_Z0 = -0.180
CAMERA_Z1 = -0.340
CLEARANCE = 0.002

# Bright exterior stripes.
STRIPE_GAP = 0.002
STRIPE_THICKNESS = 0.020
STRIPE_HEIGHT = 0.070
STRIPE_Y = 0.400
STRIPE_Z0 = -0.480
STRIPE_Z1 = OUTPUT_Z0 - CLEARANCE
STRIPE_BEVEL = 0.009

# Filter marker on the -X input corner.
MARKER_X = -(BELT_HALF_W + 0.018)
MARKER_Z = Z0 - 0.008
MARKER_BASE_Y = BELT_TOP
MARKER_SIDES = 10
MARKER_MAX_Y = 0.560
MARKER_INNER_LIMIT = -0.170

# Dark mounting post, seated into the rear leg and stripe.
POST_X = -(BELT_HALF_W + 0.021)
POST_Z = Z0 + 0.017
POST_RADIUS = 0.020
POST_Y0 = LEG_TOP - 0.004
POST_Y1 = MARKER_BASE_Y + 0.002
POST_SIDES = 8

# Bright yellow mounting pad.
PAD_RADIUS = 0.056
PAD_HEIGHT = 0.016
PAD_BEVEL = 0.004

# Recessed dark-metal funnel.
FUNNEL_TOP_RADIUS = 0.052
FUNNEL_BOTTOM_RADIUS = 0.021
FUNNEL_HEIGHT = 0.060
FUNNEL_RIM_BEVEL = 0.003
FUNNEL_RIM_WIDTH = 0.010
FUNNEL_INNER_RADIUS = 0.013
FUNNEL_INNER_FLOOR = 0.017

YELLOW = "Plastic - Yellow"
DARK = "Metal Dark"


def make_radial_solid(name, profile, base_y, material):
    """Revolve a radius/height profile into a closed outward-facing solid."""
    vertices = []
    faces = []
    n = MARKER_SIDES

    for radius, height in profile:
        for i in range(n):
            angle = math.tau * i / n
            vertices.append(q.U(
                MARKER_X + radius * math.cos(angle),
                base_y + height,
                MARKER_Z + radius * math.sin(angle),
            ))

    for ring in range(len(profile) - 1):
        a = ring * n
        b = (ring + 1) * n

        for i in range(n):
            j = (i + 1) % n
            faces.append((a + i, a + j, b + j, b + i))

    # Downward-facing underside and upward-facing final cap.
    faces.append(tuple(reversed(range(n))))
    last = (len(profile) - 1) * n
    faces.append(tuple(last + i for i in range(n)))

    mesh = bpy.data.meshes.new(name)
    mesh.from_pydata(vertices, [], faces)
    mesh.update()

    obj = bpy.data.objects.new(name, mesh)
    bpy.context.collection.objects.link(obj)
    q.set_mat(obj, material)
    return obj


# Bright stripes retain the enlarged height for in-game readability.
# The +X stripe starts beyond the camera's reserved volume.
stripe_inner_x = BELT_HALF_W + STRIPE_GAP
stripe_outer_x = stripe_inner_x + STRIPE_THICKNESS
stripe_center_x = (stripe_inner_x + stripe_outer_x) * 0.5

for sign, suffix, start_z in (
    (-1, "NegX", STRIPE_Z0),
    (1, "PosX", max(STRIPE_Z0, CAMERA_Z1 + CLEARANCE)),
):
    stripe_length = STRIPE_Z1 - start_z
    assert stripe_length > 2.0 * STRIPE_BEVEL

    q.box(
        "SmartStripe_" + suffix,
        (
            sign * stripe_center_x,
            STRIPE_Y,
            (start_z + STRIPE_Z1) * 0.5,
        ),
        (
            STRIPE_THICKNESS,
            STRIPE_HEIGHT,
            stripe_length,
        ),
        YELLOW,
        bevel=STRIPE_BEVEL,
        segments=1,
    )


# The octagonal metal post overlaps the rear leg and stripe at its
# lower end and enters the pad slightly at its upper end.
q.cylinder(
    "FilterMountPost",
    (
        POST_X,
        (POST_Y0 + POST_Y1) * 0.5,
        POST_Z,
    ),
    POST_RADIUS,
    POST_Y1 - POST_Y0,
    DARK,
    axis="y",
    verts=POST_SIDES,
    bevel=0.0,
    segments=1,
)


# Flat underside for the mounting post, chamfered upper edge.
# Three rings save 20 triangles for the supporting geometry.
pad_profile = (
    (PAD_RADIUS, 0.0),
    (PAD_RADIUS, PAD_HEIGHT - PAD_BEVEL),
    (PAD_RADIUS - PAD_BEVEL, PAD_HEIGHT),
)

make_radial_solid(
    "FilterPad",
    pad_profile,
    MARKER_BASE_Y,
    YELLOW,
)


# Wide metal lip, tapered exterior and recessed interior.
funnel_profile = (
    (FUNNEL_BOTTOM_RADIUS, 0.0),
    (
        FUNNEL_TOP_RADIUS,
        FUNNEL_HEIGHT - FUNNEL_RIM_BEVEL,
    ),
    (
        FUNNEL_TOP_RADIUS - FUNNEL_RIM_BEVEL,
        FUNNEL_HEIGHT,
    ),
    (
        FUNNEL_TOP_RADIUS - FUNNEL_RIM_WIDTH,
        FUNNEL_HEIGHT,
    ),
    (
        FUNNEL_TOP_RADIUS - FUNNEL_RIM_WIDTH - FUNNEL_RIM_BEVEL,
        FUNNEL_HEIGHT - FUNNEL_RIM_BEVEL,
    ),
    (FUNNEL_INNER_RADIUS, FUNNEL_INNER_FLOOR),
)

make_radial_solid(
    "FilterFunnel",
    funnel_profile,
    MARKER_BASE_Y + PAD_HEIGHT,
    DARK,
)


# Placement and geometry invariants.
marker_radius = max(PAD_RADIUS, FUNNEL_TOP_RADIUS)
marker_top = MARKER_BASE_Y + PAD_HEIGHT + FUNNEL_HEIGHT
post_offset = math.hypot(POST_X - MARKER_X, POST_Z - MARKER_Z)

assert stripe_inner_x > BELT_HALF_W
assert stripe_outer_x <= 0.320
assert 0.0 < STRIPE_BEVEL < STRIPE_THICKNESS * 0.5
assert STRIPE_Y - STRIPE_HEIGHT * 0.5 >= RAIL_Y0
assert STRIPE_Y + STRIPE_HEIGHT * 0.5 <= RAIL_Y1
assert -0.560 <= STRIPE_Z0 < STRIPE_Z1 < OUTPUT_Z0

assert POST_Y0 < LEG_TOP < RAIL_Y1 < POST_Y1
assert MARKER_BASE_Y < POST_Y1 < MARKER_BASE_Y + PAD_HEIGHT
assert POST_X - POST_RADIUS >= -0.320
assert POST_X + POST_RADIUS <= MARKER_INNER_LIMIT
assert POST_Z - POST_RADIUS >= -0.560
assert POST_Z + POST_RADIUS < OUTPUT_Z0
assert post_offset + POST_RADIUS < PAD_RADIUS

assert MARKER_BASE_Y >= BELT_TOP
assert marker_top <= MARKER_MAX_Y
assert MARKER_X - marker_radius >= -0.320
assert MARKER_X + marker_radius <= MARKER_INNER_LIMIT
assert MARKER_Z - marker_radius >= -0.560
assert MARKER_Z + marker_radius < OUTPUT_Z0

assert 0.0 < PAD_BEVEL < PAD_HEIGHT * 0.5
assert 0.0 < FUNNEL_INNER_RADIUS < FUNNEL_BOTTOM_RADIUS
assert 0.0 < FUNNEL_INNER_FLOOR < FUNNEL_HEIGHT
assert FUNNEL_RIM_WIDTH > FUNNEL_RIM_BEVEL

assert q.triangle_count() <= 300

q.export("smart_corner_stripe", anchors={
    "stripeRoot": (0.0, 0.0, 0.0),
})
