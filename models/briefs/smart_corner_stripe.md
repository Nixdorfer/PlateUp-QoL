# Model: smart_corner_stripe  (budget <= 300 triangles)

A small decoration added onto the vanilla CORNER CONVEYOR (GrabberRotatable) to mark the new "smart filter corner
conveyor" and tell it apart from the plain corner conveyor. (The smart grabber's camera-on-a-stand is grafted onto it in
code at x 0.19..0.36, y 0.36..0.80, z -0.58..-0.34 - keep clear of that volume.)

## The host, MEASURED IN GAME (Unity coords of the corner conveyor prefab, origin = tile centre on the floor)
It is NOT a box: it is an open frame on 4 thin legs with two belt halves on top.
* static INPUT half (never rotates): legs (`Metal- Shiny Blue` tubes) x -0.274..0.274, y 0..0.397, z -0.431..-0.204;
  side rails x = +-0.205, y 0.327..0.441, z -0.458..-0.172; input belt x -0.22..0.226, y 0.28..0.483, z -0.5..-0.139.
* the OUTPUT half (z -0.18..0.17) ROTATES in game to point the output left/right/forward - put NOTHING there.
* whole prefab top y 0.491.

## Placement / size
* Origin = the conveyor's own origin, attached with NO offset. Bounds x -0.32..0.32, y 0.2..0.66, z -0.56..0.0.
* Expose constants at the top: RAIL_X = 0.205, BELT_HALF_W = 0.226, RAIL_Y0 = 0.327, RAIL_Y1 = 0.441, Z0 = -0.458,
  Z1 = -0.172, LEG_X = 0.274, LEG_TOP = 0.397.

## Shape
* Two thin colour stripes `Plastic - Yellow` (same yellow as the vanilla belt arrows; `Plastic - Light Yellow` is a dull khaki in game) running along z on the OUTER sides of the input half, hugging the
  belt/rail side: each ~0.27 long (z -0.45..-0.18), 0.05 high (centre y ~0.38, inside the rail band), 0.02 thick,
  inner face at x = +-(BELT_HALF_W + 0.002) so they sit right against the belt side. Slight bevel.
* A small "filter funnel" marker `Metal Dark` at the input end on the -X side (x ~ -0.24, z ~ -0.47): an upside-down
  truncated cone (wide end up, ~0.10 diameter top, ~0.04 bottom, ~0.06 tall) on a tiny `Plastic - Light Yellow` pad,
  standing on top of the leg/rail corner (bottom y ~0.44, top <= 0.56). Must not hang over the belt centre.
* Very cheap geometry: 8-10 sided cones, 1-segment bevels.

## Anchors
* `stripeRoot`: [0, 0, 0] (attach point on the conveyor prefab).
