# Model: takeout_shelf  (budget <= 2000 triangles)

A free-standing, double-sided TAKEOUT PICK-UP SHELF that replaces a piece of the restaurant's OUTER WALL.
Players inside put finished dishes into it; delivery riders ("edge riders") wait OUTSIDE on the street and take them.

## Placement / size (Unity coords)
* Footprint 1.0 wide (x -0.5..0.5) x 0.5 deep (z -0.25..0.25) x 1.4 high (y 0..1.4). Origin = middle of the wall line
  on the floor. The shelf straddles the wall line: z < 0 = kitchen side (inside), z > 0 = street side (outside, +Z = front).
  The wall segment behind it is hidden in game, so BOTH faces are seen and both must look finished. Symmetric in X.

## Shape
* Sturdy frame in `Metal Dark`: 4 corner posts (~0.06 square), top and bottom rails.
* Kick plate / plinth at the bottom (`Plastic - Black` or `Metal Dark`, ~0.1 high).
* Shelf boards in `Metal` (or `Wood - Default` tops for warmth) forming 2 ROWS x 2 COLUMNS = 4 open cells; a vertical
  divider at x = 0. Cells are open THROUGH (no back panel) so you can see from the kitchen to the street.
  Lower deck surface around y 0.15, middle board around y 0.62-0.65, upper cell ceiling around y 1.12. Each cell must fit
  a PlateUp plate (~0.3 wide, ~0.15 tall dish) with room: inner width >= 0.40, inner height >= 0.40.
* Top: a flat platform/cap (orders are shown floating above it), and on the +Z (street) face above the cells a sign bar
  for the "edge rider" brand: a `Plastic - Yellow` band ~0.1-0.12 high across the full width with 4-6 slanted
  `Plastic - Black` hazard stripes (thin boxes rotated ~30 deg, kept inside the band). Mirror the band on the -Z face
  too or give the -Z face a plain yellow trim strip. Total height must not exceed 1.4.
* Optional small touches: yellow trim along the front edge of each board, rounded feet. Keep it clean and chunky.

## Anchors (Unity coords, all required)
* `slot0` lower-left cell (x = -0.25), `slot1` lower-right (x = +0.25), `slot2` upper-left (x = -0.25), `slot3` upper-right
  (x = +0.25): point where a dish sits = centre of the cell on the TOP SURFACE of its board, z = 0.  [x, y, z]
* `rider0..rider3`: where a rider waits on the street: [x, 0, 0.9, 0] with x = -0.6, -0.2, 0.2, 0.6, yaw 0
  (the rider model already faces -Z, towards the shelf).
* `orderBubble`: [0, 1.6, 0] (0.2 above the top).
