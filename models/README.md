# QoL models (batch 3, WP04)

Hand-off for WP03 (loader), WP12 (smart corner conveyor), WP14/WP16 (sushi console), WP15 (takeout shelf + riders).
The geometry was authored by gpt-6.3-astra (Blender scripts in `src/`), built, previewed and validated by the coordinator.

| Folder | Content | Shipped |
|---|---|---|
| `src/<name>.py` | Blender 4.5 bpy script, starts from an empty scene, re-runnable | no |
| `out/<name>.obj` + `out/<name>.anchors.json` | runtime asset (embedded by WP03: `models/out/*`) | **yes** |
| `preview/<name>_{iso,isoback,front,back,side,top}.png` | Blender Workbench previews in the game's colours (translucent boxes = measured vanilla host) | no |
| `preview/game/` | the same models rendered IN GAME by `--qol-models-selftest` (game snapshot camera + vanilla materials), alone and mounted on their vanilla hosts, plus `selftest-result.txt` | no |
| `tools/` | `qolmodel.py` helper, `render.py`, `validate.py`, `specs.json`, `palette.json` (game colours), `vanilla-refs.json` (in-game renderer bounds of the hosts), `fixtures/axis_probe.*` | no |
| `briefs/` | the briefs given to the modeller | no |

## Conventions (the loader contract)

| Item | Rule |
|---|---|
| Units | 1 tile = 1.0; origin = tile centre on the floor (exceptions below); +Y up |
| OBJ | exported with forward -Z / up Y, triangulated, `v` / `vn` / `f v//vn` / `usemtl` / `o` / `s` only, no UV, no `mtllib` |
| To Unity | negate X of every position and normal and flip each triangle (a,b,c) -> (a,c,b) (right-handed -> left-handed). Verified in game only (`--qol-models-selftest`: Unity +X shows on the viewer's left in a front view). The offline probe in `tests/Models/ModelAssetTests` only checks the fixture file and OBJ winding vs normals; it does not exercise QolObjLoader, so a loader that negates X but forgets the winding flip (or the reverse) still passes offline |
| Materials | every `usemtl` is an exact vanilla material name from `tools/palette.json` (all use the `Simple Flat` shader, colour `_Color0`). Not in the game: `Belt`, `BeltRotating`, `Rubber`, `Glass` (removed from the whitelist) |
| Anchors | JSON object `name -> [x, y, z]` or `[x, y, z, yawDeg]`, Unity coordinates in the model's own space unless stated; yaw = Unity rotation about +Y |
| Normals | authored (smooth by angle 35 deg); use them, do not recalculate |

## Models

| Model | Tris | Bounds (Unity) | Attach | Anchors |
|---|---|---|---|---|
| `smart_corner_stripe` | <= 300 | x +-0.32, y 0.2..0.66, z -0.56..0 | child of the cloned **GrabberRotatable** prefab root, no offset. Two `Plastic - Yellow` bars on the static input half's belt sides + a mounted funnel at the -X input corner (z < -0.139 only; the output half rotates; clear of the grafted camera) | `stripeRoot` = [0,0,0] |
| `takeout_shelf` | <= 2000 | x +-0.5, y 0..1.4, z +-0.25 | origin = middle of the **wall line**; z < 0 kitchen side, z > 0 street side. The appliance occupies the inner tile, so mount the model at local (0, 0, +0.5) of an appliance whose +Z points to the outside (NoRoom) tile | `slot0..3` dish points (0/1 lower -x/+x, 2/3 upper), `rider0..3` = [x, 0, 0.9, yaw] on the street (rider model already faces -Z), `orderBubble` |
| `takeout_rider` | <= 2500 | x +-0.19, y 0..1.15, z +-0.45 | child of the shelf model at `riderN`; faces -Z (towards the shelf); ~0.96x the vanilla customer height | `root` |
| `sushi_console_topper` | <= 800 | x,z +-0.18, y 0..0.25 | child of the cloned **OrderingTerminal** prefab root at `topperRoot` (top of its screen box) | `topperRoot` = [0, 0.821, 0.01] (in terminal space) |

Vanilla hosts measured in game (`--qol-models-selftest` refs.json): corner conveyor input belt x -0.22..0.226, y 0.28..0.483,
z -0.5..-0.139, rails x +-0.205; smart camera (grafted by WP12) x 0.19..0.36, y 0.36..0.80, z -0.58..-0.34; ordering terminal
counter top y 0.5, screen box x +-0.343, y 0.491..0.821, z -0.172..0.191; customer body y 0.055..1.197, depth 0.42.
Vanilla counters have their drawer handle on local -Z.

## Commands

```
B="C:/Program Files/Blender Foundation/Blender 4.5/blender.exe"
"$B" -b --factory-startup -P models/src/<name>.py                 # build out/<name>.obj + anchors
"$B" -b --factory-startup -P models/tools/render.py -- <name>     # previews
python models/tools/validate.py [<name>]                          # acceptance (same rules as tests/Models/ModelAssetTests)
dotnet run --project tests/Models/ModelAssetTests -c Release       # CI version of the checks
```

In game: start PlateUp with `--qol-models-selftest --qol-models-selftest-dir=<repo>/models --qol-models-selftest-out=<dir>
[--qol-models-selftest-quit]` (runner `_test/QoL-models/run.sh`): resolves the whitelist, exports `palette-game.json`,
measures the vanilla hosts, renders every model alone and mounted on its host with the game's snapshot camera.

## Runtime API (WP03, src/Core/Models + src/Core/Gdo)

| Call | Use |
|---|---|
| `QolObjLoader.Load("takeout_shelf")` | cached `QolModel` (Mesh with one submesh per `usemtl`, `MaterialNames`, `Anchors`, `Bounds`), null when missing; `--qol-models-dir=DIR` overrides the embedded copies while iterating |
| `model.Instantiate(parent)` / `QolPrefabKit.Attach(go, "name", pos, yaw)` | GameObject with vanilla materials + one empty child per anchor (named as the key, position + yaw) |
| `QolMaterials.Get("Plastic - Yellow")` / `Tinted(basis, colour)` | vanilla material by exact name (magenta fallback, logged) / cached recoloured copy (`_Color0`) |
| `QolPrefabKit.CloneVanilla(id)` / `Graft(src, path, dst)` / `SetPrivate(view, "SmartActive", go)` / `HideRenderers(root, keep...)` | prefab building blocks under a hidden store; usable while KitchenLib builds game data |
| `QolGdoSaveSwap.Register(customId, vanillaId, "owner.key")` | custom GDO saved as its vanilla stand-in (also in blueprints / letters / crates); optional `SaveExtra` / `LoadExtra` hooks on the returned entry |
| `QolGdoSaveSwap.AfterLoadRestored += em => ...` | runs after every full-world load once custom ids are back. Hook order is NOT defined between the swap system and other systems' `BeforeSaving` / `AfterLoading`: they may see vanilla stand-in ids and stripped QoL components. Do all save / load work of a custom appliance in `SaveExtra` / `LoadExtra` (or this event), never in an own IPersist hook keyed on the custom id |
