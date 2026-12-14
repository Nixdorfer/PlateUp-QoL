# Common brief for every QoL model (PlateUp mod "PlateUp QoL")

You are the 3D modeller. Game: PlateUp (Unity 2020.3). The mod loads your OBJ at runtime, maps every `usemtl`
name to the game's own vanilla material and shows it next to vanilla appliances, so it must look like it was made
by the PlateUp artists: chunky low-poly, flat solid colours, soft rounded edges (bevel 0.02-0.05, 2 segments),
simple readable silhouettes, slightly toy-like proportions, no texture detail, no text.

## Where and how
* Working root: `D:/Proj/PlateUp/_wt/qol-b3-wp04` (git worktree; do NOT run git, do NOT touch files outside `models/src/<name>.py`).
* Write ONE Blender 4.5 bpy script `models/src/<name>.py` that starts from an empty scene and builds the model from
  primitives (box / cylinder / cone / sphere / capsule / torus, bevel, boolean or array if needed). It must be re-runnable.
* Use the helper module `models/tools/qolmodel.py` (read it first). Its functions take UNITY coordinates:
  1 tile = 1.0, origin = tile centre on the floor, +Y up, +Z = the model's front, +X = Unity right
  (viewer's LEFT when you look at the front). `q.U(x,y,z)` converts a Unity point to Blender if you use raw bpy.
  Start the script with:
  ```python
  import os, sys
  sys.path.insert(0, os.path.join(os.path.dirname(os.path.abspath(__file__)), "..", "tools"))
  import qolmodel as q
  q.reset()
  ```
  and end it with `q.export("<name>", anchors={...})` (anchors in Unity coords) which applies modifiers, triangulates,
  smooths by angle and writes `models/out/<name>.obj` + `models/out/<name>.anchors.json`.
* Put every size that depends on a vanilla object (heights, widths, scale) in NAMED CONSTANTS at the top of the
  script so the coordinator can retune them after measuring the game.
* Build:   `"C:/Program Files/Blender Foundation/Blender 4.5/blender.exe" -b --factory-startup -P models/src/<name>.py`
* Preview: `"C:/Program Files/Blender Foundation/Blender 4.5/blender.exe" -b --factory-startup -P models/tools/render.py -- <name>`
  writes `models/preview/<name>_{iso,front,side,top}.png` (front = looking at the +Z face; magenta dots = anchors;
  grey square = the 1x1 tile; grey triangle = +Z/front on the floor). LOOK at these PNGs and iterate until the model
  reads well and looks like PlateUp.
* Check:   `python models/tools/validate.py <name>` must print `VALIDATE OK` (bounds, triangle budget, vanilla
  material names, normals/winding, closed outward parts, anchors). Spec per model: `models/tools/specs.json`.

## Hard rules
* `usemtl` names: ONLY the vanilla names listed for the model in specs.json (they must match exactly, including the
  odd spacing like `Metal- Shiny`). Assign them with `q.box(..., "Plastic - Yellow")` / `q.set_mat(obj, name)`.
* Every part is a closed, outward-facing solid (no single planes / open shells). No UVs, no textures, no vertex colours.
* Stay inside the spec bounds and triangle budget. Cylinders 8-16 sides, spheres <= 12x8.
* Objects whose name starts with `_` are not exported (use for helpers only).

## Final answer
Reply with: triangle count, bounding box, the anchors, the constants you exposed, and anything you were unsure about.
