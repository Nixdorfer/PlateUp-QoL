# Model: takeout_rider  (budget <= 2500 triangles)

A delivery rider ("edge rider") sitting still on a YELLOW-BLACK electric scooter, wearing a YELLOW helmet, waiting
outside the restaurant's takeout shelf. Four of them stand side by side 0.4 apart, so the model must be narrow.

## Placement / size (Unity coords)
* The rider and scooter FACE -Z (front wheel at -Z, the rider's eyes look towards -Z). Origin = floor point under the
  middle of the scooter. Bounds x -0.19..0.19, y 0..1.15, z -0.45..0.45.
* MEASURED vanilla customer (standing): body capsule 1.14 tall (y 0.055..1.197), 0.42 deep (radius ~0.21).
  Seated on the scooter the rider must stay narrow (4 riders 0.4 apart): body radius ~0.17, total height <= 1.15.
  Expose SCALE / BODY_HEIGHT / BODY_RADIUS constants.

## Rider = a vanilla PlateUp customer
* PlateUp customers are a single soft rounded CAPSULE body (no neck, no separate head), with two small black dot EYES on
  the face near the top, tiny or no arms. Body `Plastic - Yellow` (courier jacket; NOT `Clothing Primary Yellow`, which is a neon #ffff00 in game). Body radius ~0.14-0.16,
  visible body height ~0.5-0.6, sitting on the seat (lower end of the capsule rests on the seat).
* Eyes: two small flattened spheres `Clothing Black` on the -Z side, ~0.05 apart from centre, slightly above mid-face.
* Helmet `Clothing Hard Hat Yellow`: a dome (half sphere slightly larger than the body radius) capping the top of the capsule,
  with one `Clothing Black` stripe running front-to-back over the top (or a band around it) and a small black visor
  lip at the -Z front edge above the eyes.
* Two small stubby hands (`Plastic - Yellow` spheres) resting on the handlebar grips.

## Scooter (e-scooter / moped, chunky and cute)
* Deck/body `Plastic - Yellow` with `Plastic - Black` side stripes, low (top of deck ~0.18-0.22).
* Two small wheels `Plastic - Black Dark` (the game has no `Rubber` material) (cylinders along x, radius ~0.08, width ~0.05) at z ~ -0.33 and z ~ +0.33, hubs `Metal- Shiny`.
* Front: a steering column rising from above the front wheel to a handlebar at y ~0.7-0.75, column `Plastic - Yellow`
  or `Plastic - Black`, handlebar bar + grips `Plastic - Black`, a small front shield/headlight optional (`Metal- Shiny`).
* Seat `Plastic - Black` behind the middle; the rider sits on it.
* Rear delivery box above the rear wheel: `Plastic - Yellow` cube ~0.2-0.24, black lid or black band, sitting behind
  the rider (z ~ +0.25..+0.45), top <= ~0.75.
* Colour read from a distance: yellow and black, unmistakably a delivery rider.

## Anchors
* `root`: [0, 0, 0].
