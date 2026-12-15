# Model: dish_cabinet  (budget <= 1500 triangles)

An UPRIGHT DISH CABINET: a standing, fridge-like dishwasher appliance for a restaurant kitchen. It washes 8 plates at
once. It stands on one floor tile next to vanilla counters (counter top height 0.9) and a vanilla white Dish Washer, so
it must read as the same family: white body, light grey / silver trim, dark rack, blue water accents.

## Placement / size (Unity coords)
* Footprint x -0.45..0.45, z -0.45..0.45, height y 0..1.45. Origin = tile centre on the floor. +Z = front (the door).
* The translucent wire box in the preview is a vanilla 1x1 counter (y 0..0.9) for scale only.

## IMPORTANT: the game has NO transparent material
All materials are opaque flat colours. The plates (spawned by code at the anchors) must stay VISIBLE from the
front and from above. So the "glass" window in the door and the skylight on top are OPEN APERTURES: model only their
frames (and optionally 2 thin diagonal glint strips of `Metal - Tint Blue` laid ON the frame corners, never covering the
opening). The cabinet body is therefore a hollow box built from separate closed solids (back wall, two side walls,
floor slab, top slab with the skylight hole = 4 boxes around the hole, door with the window hole = boxes around the hole).
Every part must still be a closed, outward-facing solid.

## Shape
* Body `Plastic - White`, rounded look (bevel 0.02-0.03, 2 segments). Wall thickness ~0.04-0.05.
* Black kick plate (`Plastic - Black`) along the bottom front, height 0.08, slightly recessed; 4 small feet
  (`Plastic - Black Dark`, short cylinders r~0.035, 8 sides) under the corners.
* Front (+Z) door: full-width panel (x -0.43..0.43) from y ~0.08 to ~1.30, a bit proud of the body (z up to ~0.44).
  Upper window opening about x -0.33..0.33, y 0.55..1.22, framed by a `Metal - Silver` frame (~0.03 wide).
  Vertical handle `Metal- Shiny` on the door's +X side (Unity right = viewer's LEFT in a front view): a bar ~0.03x0.03,
  from y ~0.6 to ~1.1, on 2 short standoffs, protruding to z <= 0.45 (stay inside bounds!).
* Lower door half (below the window) plain white with a thin `Metal - Silver` trim line.
* Control panel along the top front edge: a strip y ~1.30..1.45, tilted back 15 deg (facing up-forward), `Metal - Silver`,
  carrying: 1 round start button (`Plastic - Blue`, cylinder r~0.04), 1 status lamp (`Indicator Light`, small dome or
  cylinder r~0.025) and 3 small raised water-drop bumps (`Plastic - Blue`, tiny spheres/cones ~0.025).
* Top: a skylight OPENING ~0.6 (x) x 0.4 (z) centred around z ~ -0.02, framed in `Metal - Silver`.
* Inside: two dish racks `Metal Dark` made of thin rods/bars (2-4 rails per level running along X plus a few cross
  bars), lower rack top at y ~0.58, upper rack top at y ~0.93; plates stand in them (not modelled).
  The inside back wall may be `Plastic - White` or `Metal - Silver`.
* Each side (+X and -X faces): a light blue decorative stripe (`Plastic - Blue`, thin box ~0.04 high, inset/proud 0.005)
  around y ~1.0, nearly full depth.
* Keep it clean, chunky and toy-like (PlateUp style). No text.

## Plates (NOT modelled, for clearance only)
Each plate is a disc of diameter ~0.30, thickness ~0.04, standing nearly upright (tilted 75 deg about X, i.e. leaning
back), centred at its anchor. Keep the racks / walls / door frame from intersecting these discs: lower row centres at
y 0.70, upper row at y 1.05, x = -0.27, -0.09, 0.09, 0.27, z = 0.05. Neighbouring plates overlap a little in X; that is
fine. The interior cavity must span at least x -0.42..0.42 (outer plates reach +-0.42), z -0.12..0.22, y 0.55..1.22. Check this in the preview (you may add helper discs named with a leading `_` to the scene
to see them; they are not exported).

## Anchors (Unity coords, all required, [x, y, z])
* `plate0`..`plate3`: [-0.27, 0.70, 0.05], [-0.09, 0.70, 0.05], [0.09, 0.70, 0.05], [0.27, 0.70, 0.05]
* `plate4`..`plate7`: same x / z at y 1.05
* `statusLight`: centre of the status lamp on the panel
* `progressAnchor`: [0, 1.6, 0]
* `doorHinge`: the door's -X edge, mid height, at the door's front face, e.g. [-0.43, 0.70, 0.43]

## Materials (exact names)
`Plastic - White`, `Metal - Silver`, `Metal- Shiny`, `Metal - Tint Blue`, `Metal Dark`, `Plastic - Black`,
`Plastic - Black Dark`, `Plastic - Blue`, `Indicator Light`.
