# Model: sushi_console_topper  (budget <= 800 triangles)

A tiny decorative CONVEYOR-BELT SUSHI CAROUSEL that sits on top of a vanilla PlateUp ordering terminal, turning it into
the "sushi console" (the control box for the conveyor-belt sushi tracks).

## Placement / size (Unity coords)
* MEASURED host: the ordering terminal is a counter (top y 0.5) with a black screen box on it: x -0.343..0.343,
  y 0.491..0.821, z -0.172..0.191. The topper sits ON THAT BOX, so it must fit its 0.363-deep top.
* Footprint: round, diameter <= 0.36 (x and z -0.18..0.18), height y 0..0.25. Origin = centre of its BOTTOM face (it rests on the
  terminal's top surface at y = 0). Front = +Z.

## Shape
* Round base disk `Plastic - White` (radius ~0.175, ~0.035 high, beveled).
* On it a ring-shaped belt `Plastic - Blue` (a flattened torus or a thick ring, centre-line radius ~0.125, ~0.045 wide,
  ~0.03 high) - the sushi lane.
* A raised centre hub `Plastic - Yellow` (radius ~0.055, ~0.08 high, maybe with a small white cap) = the chef's island.
* 3 tiny sushi plates on the ring at 120 deg apart: each a small `Plastic - White` disk (radius ~0.032, 0.012 high) with a
  nigiri on top: a small rounded `Plastic - White` rice block (~0.04 x 0.022 x 0.025) topped with a `Plastic - Red`
  (tuna) / `Plastic - Orange` (salmon) / `Plastic - Yellow` (tamago) slice slightly larger than the rice.
* Optional: one plate with a blue rim (`Plastic - Blue`) and one with a yellow rim, hinting slow/fast lanes.
  Keep it cute and readable from the PlateUp top-down camera.

## Anchors
* `topperRoot`: where this model's origin goes ON THE TERMINAL prefab: [0, TERMINAL_TOP_Y, TERMINAL_TOP_Z].
  Measured: TERMINAL_TOP_Y = 0.821, TERMINAL_TOP_Z = 0.01 (centre of the screen box top); expose them as constants.
