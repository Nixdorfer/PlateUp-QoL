import os, sys
sys.path.insert(0, os.path.join(os.path.dirname(os.path.abspath(__file__)), "..", "tools"))
import qolmodel as q
q.reset()

import math


# All dimensions and placement coordinates are in Unity tile units.
WIDTH = 1.000
DEPTH = 0.500
HEIGHT = 1.400

# Finished dish-contact surfaces and cell openings.
LOWER_DECK_Y = 0.150
MIDDLE_DECK_Y = 0.640
UPPER_CEILING_Y = 1.120

# Metal trays with thin, warm wooden tops.
DECK_THICKNESS = 0.062
DECK_WIDTH = 0.900
DECK_DEPTH = 0.474
WOOD_THICKNESS = 0.026
WOOD_OVERLAP = 0.006
WOOD_INSET_X = 0.003
WOOD_INSET_Z = 0.004

DIVIDER_WIDTH = 0.052
DIVIDER_DEPTH = 0.444
DIVIDER_EMBED = 0.009

# Four uprights and their individual square foot pads.
POST_SIZE = 0.060
POST_INSET_X = 0.012
POST_INSET_Z = 0.012
POST_BOTTOM_Y = 0.100
POST_TOP_Y = 1.145

FOOT_WIDTH = 0.082
FOOT_DEPTH = 0.082
FOOT_BOTTOM_Y = 0.058
FOOT_TOP_Y = 0.166

# Recessed black plinth and lower structural rail.
PLINTH_WIDTH = 0.944
PLINTH_DEPTH = 0.438
PLINTH_HEIGHT = 0.092

BOTTOM_RAIL_WIDTH = 0.990
BOTTOM_RAIL_DEPTH = 0.486
BOTTOM_RAIL_BOTTOM_Y = 0.064
BOTTOM_RAIL_TOP_Y = 0.104

# Header and thin metal-backed wooden roof.
TOP_RAIL_WIDTH = 0.982
TOP_RAIL_DEPTH = 0.436
CAP_THICKNESS = 0.054
CAP_OVERLAP = 0.010
CAP_WOOD_INSET_X = 0.002
CAP_WOOD_INSET_Z = 0.002

# Matching rider signs on the street and kitchen faces.
BAND_WIDTH = 0.992
BAND_HEIGHT = 0.140
BAND_DEPTH = 0.034
BAND_CENTER_Y = 1.235
BAND_CENTER_Z = 0.226

STRIPE_WIDTH = 0.076
STRIPE_HEIGHT = 0.116
STRIPE_DEPTH = 0.008
STRIPE_ANGLE = 30.0
STRIPE_OFFSETS = (0.105, 0.245, 0.385)
STRIPE_EMBED = 0.002

# Runtime interaction positions.
SLOT_X = 0.250
SLOT_Z = 0.000
RIDER_X = (-0.600, -0.200, 0.200, 0.600)
RIDER_Z = 0.900
RIDER_YAW = 0.0
ORDER_BUBBLE_CLEARANCE = 0.200

# Vanilla materials.
FRAME = "Metal Dark"
SHELF = "Metal"
WOOD = "Wood - Default"
BLACK = "Plastic - Black"
YELLOW = "Plastic - Yellow"

# Edge treatments.
FRAME_BEVEL = 0.017
FOOT_BEVEL = 0.012
DECK_BEVEL = 0.012
WOOD_BEVEL = 0.010
DIVIDER_BEVEL = 0.014
PLINTH_BEVEL = 0.026
RAIL_BEVEL = 0.011
HEADER_BEVEL = 0.024
CAP_BEVEL = 0.014
BAND_BEVEL = 0.011

# Validation limits.
MIN_CELL_WIDTH = 0.400
MIN_CELL_HEIGHT = 0.400
MAX_TRIANGLES = 2000


# ---------------------------------------------------------------------------
# Derived dimensions and clearances.
# ---------------------------------------------------------------------------

post_x = WIDTH / 2 - POST_INSET_X - POST_SIZE / 2
post_z = DEPTH / 2 - POST_INSET_Z - POST_SIZE / 2

cap_bottom = HEIGHT - CAP_THICKNESS
top_rail_top = cap_bottom + CAP_OVERLAP

inner_width = post_x - POST_SIZE / 2 - DIVIDER_WIDTH / 2
lower_clearance = MIDDLE_DECK_Y - DECK_THICKNESS - LOWER_DECK_Y
upper_clearance = UPPER_CEILING_Y - MIDDLE_DECK_Y

assert inner_width >= MIN_CELL_WIDTH
assert lower_clearance >= MIN_CELL_HEIGHT
assert upper_clearance >= MIN_CELL_HEIGHT

assert post_x + FOOT_WIDTH / 2 <= WIDTH / 2
assert post_z + FOOT_DEPTH / 2 <= DEPTH / 2
assert FOOT_BOTTOM_Y < POST_BOTTOM_Y < FOOT_TOP_Y

assert CAP_THICKNESS <= 0.060
assert 0 < WOOD_OVERLAP < WOOD_THICKNESS
assert WOOD_THICKNESS < min(DECK_THICKNESS, CAP_THICKNESS)

assert BAND_CENTER_Y - BAND_HEIGHT / 2 > UPPER_CEILING_Y
assert BAND_CENTER_Y + BAND_HEIGHT / 2 < cap_bottom
assert BAND_CENTER_Z - BAND_DEPTH / 2 < TOP_RAIL_DEPTH / 2


def vertical_box(name, x, z, bottom, top, width, depth, material,
                 bevel, segments=2):
    """Create a closed solid between explicit Unity Y levels."""
    return q.box(
        name,
        (x, (bottom + top) / 2, z),
        (width, top - bottom, depth),
        material,
        bevel=bevel,
        segments=segments,
    )


def laminated_board(name, surface_y, thickness, width, depth,
                    inset_x, inset_z, metal_bevel, metal_segments):
    """Build a metal tray with a wooden surface at exactly surface_y."""
    wood_bottom = surface_y - WOOD_THICKNESS
    metal_top = wood_bottom + WOOD_OVERLAP

    vertical_box(
        name + "_Metal",
        0, 0,
        surface_y - thickness, metal_top,
        width, depth,
        SHELF, metal_bevel,
        segments=metal_segments,
    )

    vertical_box(
        name + "_Wood",
        0, 0,
        wood_bottom, surface_y,
        width - 2 * inset_x,
        depth - 2 * inset_z,
        WOOD, WOOD_BEVEL,
        segments=2,
    )


# ---------------------------------------------------------------------------
# Black kick plate and dark lower frame.
# ---------------------------------------------------------------------------

vertical_box(
    "KickPlate",
    0, 0,
    0.0, PLINTH_HEIGHT,
    PLINTH_WIDTH, PLINTH_DEPTH,
    BLACK, PLINTH_BEVEL,
)

vertical_box(
    "BottomRail",
    0, 0,
    BOTTOM_RAIL_BOTTOM_Y, BOTTOM_RAIL_TOP_Y,
    BOTTOM_RAIL_WIDTH, BOTTOM_RAIL_DEPTH,
    FRAME, RAIL_BEVEL,
    segments=1,
)


# ---------------------------------------------------------------------------
# Four rounded uprights with wider square mounting feet.
# ---------------------------------------------------------------------------

for sx, side_name in ((-1, "L"), (1, "R")):
    for sz, face_name in ((-1, "Kitchen"), (1, "Street")):
        x = sx * post_x
        z = sz * post_z
        suffix = face_name + "_" + side_name

        vertical_box(
            "Foot_" + suffix,
            x, z,
            FOOT_BOTTOM_Y, FOOT_TOP_Y,
            FOOT_WIDTH, FOOT_DEPTH,
            FRAME, FOOT_BEVEL,
            segments=1,
        )

        vertical_box(
            "Post_" + suffix,
            x, z,
            POST_BOTTOM_Y, POST_TOP_Y,
            POST_SIZE, POST_SIZE,
            FRAME, FRAME_BEVEL,
            segments=2,
        )


# ---------------------------------------------------------------------------
# Two metal-backed wooden dish shelves.
# The finished wooden surfaces coincide with the slot anchors.
# ---------------------------------------------------------------------------

for name, surface_y in (
    ("LowerDeck", LOWER_DECK_Y),
    ("MiddleDeck", MIDDLE_DECK_Y),
):
    laminated_board(
        name,
        surface_y,
        DECK_THICKNESS,
        DECK_WIDTH, DECK_DEPTH,
        WOOD_INSET_X, WOOD_INSET_Z,
        DECK_BEVEL, 1,
    )


# ---------------------------------------------------------------------------
# Central dividers leave both faces of all four cells open.
# ---------------------------------------------------------------------------

vertical_box(
    "LowerDivider",
    0, 0,
    LOWER_DECK_Y - DIVIDER_EMBED,
    MIDDLE_DECK_Y - DECK_THICKNESS + DIVIDER_EMBED,
    DIVIDER_WIDTH, DIVIDER_DEPTH,
    FRAME, DIVIDER_BEVEL,
)

vertical_box(
    "UpperDivider",
    0, 0,
    MIDDLE_DECK_Y - DIVIDER_EMBED,
    UPPER_CEILING_Y + DIVIDER_EMBED,
    DIVIDER_WIDTH, DIVIDER_DEPTH,
    FRAME, DIVIDER_BEVEL,
)


# ---------------------------------------------------------------------------
# Recessed dark header and thin overhanging roof.
# The complete roof, including wood, is 0.054 tile units thick.
# ---------------------------------------------------------------------------

vertical_box(
    "TopRail",
    0, 0,
    UPPER_CEILING_Y, top_rail_top,
    TOP_RAIL_WIDTH, TOP_RAIL_DEPTH,
    FRAME, HEADER_BEVEL,
)

laminated_board(
    "TopCap",
    HEIGHT,
    CAP_THICKNESS,
    WIDTH, DEPTH,
    CAP_WOOD_INSET_X, CAP_WOOD_INSET_Z,
    CAP_BEVEL, 2,
)


# ---------------------------------------------------------------------------
# Double-sided yellow rider fascia with six black hazard stripes per face.
#
# Each stripe is a closed sheared cube. Horizontal ends preserve the yellow
# border. Mirrored slopes maintain exact X symmetry. Sharp graphic edges
# avoid spending bevel triangles on these very thin decorative solids.
# ---------------------------------------------------------------------------

stripe_shear = math.tan(math.radians(STRIPE_ANGLE))

stripe_outer_z = (
    BAND_CENTER_Z + BAND_DEPTH / 2
    + STRIPE_DEPTH - STRIPE_EMBED
)
stripe_center_z = stripe_outer_z - STRIPE_DEPTH / 2

stripe_half_span = (
    STRIPE_WIDTH / 2
    + stripe_shear * STRIPE_HEIGHT / 2
)

assert stripe_outer_z <= DEPTH / 2
assert STRIPE_HEIGHT < BAND_HEIGHT
assert min(STRIPE_OFFSETS) > stripe_half_span
assert max(STRIPE_OFFSETS) + stripe_half_span < BAND_WIDTH / 2 - BAND_BEVEL

for sz, face_name in ((1, "Street"), (-1, "Kitchen")):
    q.box(
        "YellowBand_" + face_name,
        (0, BAND_CENTER_Y, sz * BAND_CENTER_Z),
        (BAND_WIDTH, BAND_HEIGHT, BAND_DEPTH),
        YELLOW,
        bevel=BAND_BEVEL,
        segments=2,
    )

    for sx, side_name in ((-1, "L"), (1, "R")):
        for index, offset in enumerate(STRIPE_OFFSETS):
            stripe = q.box(
                "Hazard_%s_%s_%02d" % (face_name, side_name, index),
                (sx * offset, BAND_CENTER_Y, sz * stripe_center_z),
                (STRIPE_WIDTH, STRIPE_HEIGHT, STRIPE_DEPTH),
                BLACK,
                bevel=0.0,
            )

            # Unity X = -Blender X, Unity Y = Blender Z.
            # Stripe tops lean inward on each half of the sign.
            slope = -sx * stripe_shear

            for vertex in stripe.data.vertices:
                vertex.co.x -= slope * vertex.co.z

            stripe.data.update()


# ---------------------------------------------------------------------------
# Runtime anchors.
# ---------------------------------------------------------------------------

anchors = {
    "slot0": (-SLOT_X, LOWER_DECK_Y, SLOT_Z),
    "slot1": ( SLOT_X, LOWER_DECK_Y, SLOT_Z),
    "slot2": (-SLOT_X, MIDDLE_DECK_Y, SLOT_Z),
    "slot3": ( SLOT_X, MIDDLE_DECK_Y, SLOT_Z),

    "rider0": (RIDER_X[0], 0.0, RIDER_Z, RIDER_YAW),
    "rider1": (RIDER_X[1], 0.0, RIDER_Z, RIDER_YAW),
    "rider2": (RIDER_X[2], 0.0, RIDER_Z, RIDER_YAW),
    "rider3": (RIDER_X[3], 0.0, RIDER_Z, RIDER_YAW),

    "orderBubble": (0.0, HEIGHT + ORDER_BUBBLE_CLEARANCE, 0.0),
}

triangles = q.triangle_count()
assert triangles <= MAX_TRIANGLES, (
    "takeout_shelf exceeds triangle budget: %d / %d"
    % (triangles, MAX_TRIANGLES)
)

q.export("takeout_shelf", anchors=anchors)
