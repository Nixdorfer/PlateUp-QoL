# Architecture / 架构

Restaurant FreeBuild = an in-map layout editor (local, per player) + a host-side construction
authority + a small client→host request channel.

```mermaid
flowchart LR
  subgraph Every player
    Tick[PlayerUITick / MenuUITick] --> EM[EditMode]
    EM --> ES[EditSession<br/>draft, undo/redo]
    EM --> Pick[EditPicker]
    EM --> Layers[MapOverlay · DraftLayer · FurnitureLayer]
    EM --> HUD[EditHud + UiKit + UiText]
    ES --> Tools[EditTools / EditOps]
    EM -- apply / undo all / costs --> FS[FreeBuildService]
    FS --> NC[NetChannel]
  end
  NC -- request (NameplateView.ResponseData) --> NH[NetHost<br/>host only]
  NH --> H[FreeBuildService handlers]
  H --> CS[ConstructionSystem<br/>validate · charge · apply]
  CS --> LN[LayoutNetwork.Broadcast]
  CS -- state push --> NC
  LN -- LayoutView.InitialViewData --> RLP[ReceiveLayoutPatch<br/>clients rebuild]
```

## Modules / 模块

| File | Responsibility |
|---|---|
| `EditCore.cs` | `EditTarget` (tile or canonical edge), `EditTool` base (`Check` / `Apply` / `Describe`, `Drag`, `Affected` for hover areas) + `EdgeTool`, `FloorTool` (paint bucket), `ShapeTool` (indoor / outdoor), `EntranceTool`, the `EditTools` registry, `EditOps` (diff / apply / encode of layout changes), `LayoutDigest` (order- and room-id-independent fingerprint). Pure, no Unity objects. |
| `Shape.cs` | Exterior shape model: `Lot` (building rectangle), `EditContext.Occupied` (tiles with appliances, supplied by the editor or the host), indoor/outdoor tiles, entrance placement rules (`EntranceProblem`, `StreetAccess`), lot resize planning (`PlanResize`, `SetLot`), `ValidateChange` (host + live check of a shape change), offline tests. Pure. |
| `ShapeEffects.cs` | Host-only world updates after a shape change: exterior decorations follow the lot edges, camera bound markers move to the new corners, the nameplate follows the entrance. |
| `BuildingInfo.cs` | Public read-only building size (lot / indoor, tiles and world bounds) + `Changed` event, for other features (camera). |
| `EditSession.cs` | Baseline (applied layout), draft, undo/redo history, strokes (one drag = one undo step), reset, clear layout, quotes, `Rebase` when the applied layout changes. Pure; `RunTests()` covers it offline. |
| `Editing.cs`, `Floors.cs` | Low-level edge/floor rules: `Set`, `EdgeType`, `EditableEdge`, `Validate` (every room reachable from the entrance), `ClearLayout`. |
| `RoomPartition.cs` | Re-derives rooms from enclosed areas (`Normalize`), keeps every tile's painted floor, syncs decor. |
| `EditMode.cs` | State machine (F8 / Esc), picking, painting, shortcuts, baseline sync, layer updates. Public flags for other features: `EditMode.IsActive`, `EditMode.CapturesMouse` (camera zoom etc. must ignore the wheel then). |
| `EditLayers.cs` | `GeometryIndex` (real layout objects by half-tile key), `EditPicker` (ray → tile/edge; colliders first for edge tools), `MapOverlay` (grid, room patches + labels, compare marks, hover), `FurnitureLayer` (hidden / ghost / normal), `DraftLayer` (original / compare ghosts / draft preview built with the game's `LayoutBuilder`). |
| `EditVisuals.cs` | `OverlayMaterials` (transparent shader with fallbacks), `QuadLayer` (one mesh per colour), `RendererHider` (ref-counted `forceRenderingOff`, restores only what it hid), `Ghosts` (renderer-only copies, no physics/scripts). |
| `EditHud.cs`, `UiKit.cs`, `UiText.cs` | uGUI HUD (top status, tools left, actions right, layer bar bottom, toasts, tooltip, room labels); design tokens and widgets; texts in en/ru/de/zh following the game language. |
| `NetChannel.cs` | Generic request channel: `RegisterHandler(op, handler)` (host), `Send(op, payload, onReply)` (anyone), `Push(topic, payload)` / `Subscribe(topic, listener)` (host → all). Transport = singleton view of a custom ViewType; requests ride on vanilla `NameplateView.ResponseData`, replies/pushes on `AchievementDistributionView.ViewData` (JSON), routed by the `FreeBuildRequestChannel` HandleType. Host/single player loop back in-process. |
| `FreeBuildService.cs` | FreeBuild ops on the channel (`fb.apply`, `fb.undoall`, `fb.costs`, `fb.getstate`) and the pushed `HostState` (ready, costs, balance, undo-all refund, busy, digest). |
| `ConstructionSystem.cs` | Host-only ECS system: jobs queue, validation, costs, backups, apply + broadcast, night origin for "Undo all", state push. |
| `LayoutGeometry.cs`, `LayoutNetwork.cs`, `ReceiveLayoutPatch.cs`, patches | Geometry rebuild, host→client layout broadcast, client rebuild, vanilla hooks (walls, floor markers, reachability, cleanup). |
| `SelfTest.cs` | `--freebuild-selftest` in-game test (inert without the argument). |

## Key decisions / 关键决策

| Topic | Decision |
|---|---|
| Source of truth for the editor | The local `LayoutView.Builder.Blueprint` (same on host and clients; clients rebuild it from the broadcast). |
| What is sent to the host | Not the whole blueprint but `EditOps` (edge/floor changes) + the digest of the layout they were made on. The host rejects the request if its layout has a different digest (`err.conflict`), otherwise replays the ops on its own authoritative layout. |
| Draft after someone applies | `EditSession.Rebase`: the draft's ops are replayed on the new layout; ops that are already satisfied disappear, so after your own apply the draft is clean. |
| Validation | Always on the host (`Editing.Validate`, costs, tile positions). Clients validate too, only for the live warning. |
| Undo all | Restores the layout from before the first FreeBuild change of this night (`ConstructionSystem.Origin`, reset when night starts or the layout entity changes) and refunds the coins charged for FreeBuild tonight (`SpentTonight`). Net effect = as if nothing had been built; it can't create money. The old one-level `UndoLast` is kept in code but not in the UI. |
| Costs | Host setting (`PlayerPrefs` on the host), toggled by any player through `fb.costs`; door/hatch 20, wall 10, removal 5, floor 2 per tile, tile → indoor 10, tile → outdoor 5, entrance move 20, lot growth 2 per added tile, shrinking free. Outer walls are free (they follow the shape). |
| Shape ops | `EditOps.Diff` emits, in apply order, `S` (lot rectangle), `T` (tile indoor=1/outdoor=0), `D` (entrance inside/outside tile), then `E` / `F` computed against the intermediate layout. A new indoor tile joins the room of its first indoor neighbour (left, right, below, above), so replay is deterministic; explicit `E` ops only where the draft differs. |
| Entrance | Game facts (Kitchen.Common `LayoutExtensions.GetFrontDoor`, `GenericSystemBase.GetFrontDoor`, `ManageQueue`, `CreateCustomerGroup`): the front door is the `FrontDoor` feature; `CFrontDoorMarker` = inside tile assuming the outside tile is directly south; queue = +x row 1.5 tiles south; customers spawn on the street at z ≈ −6 left of the lot; letters/reroll/practice tiles are relative to the door. So the entrance tool only accepts south-facing outer walls with a clear outdoor column to the street, and there is always exactly one entrance (`SetEntrance` replaces all). `ToEntity` rewrites `CFrontDoorMarker` / `CRoadMarker`, so customers use the new door at once. |
| Lot / size | Lot = bounding rectangle of all blueprint tiles (`LayoutBlueprint.GetBounds` → `CBounds` = camera, player and appliance bounds). The street side (bottom row, `MinY`) never moves: the street decorations and the customer spawn are fixed in world space. Width grows on the side closest to the building and shrinks on the side with the most free columns; height changes at the back. Shrinking that would remove indoor/special tiles, the entrance or an appliance is refused. Max 30 × 30 (the game's `_RoomLayout` shader map is 32 × 32). |
| Navigation | The restaurant navmesh walks on a flat box collider on the `LayoutView` (vanilla x −30..10, z −10..10). `LayoutGeometry.FitNavSurface` grows it to cover the lot (+2.5 tiles) on apply, on clients and when a saved restaurant loads (`ReceiveLayoutPatch` prefix on the first `UpdateData`); `_RoomLayout` is regenerated on every rebuild. |
| Appliances on changed tiles | Blocked: a tile with an appliance cannot become outdoor or be cut off by shrinking (live check from appliance views, final check on the host with `TileManager.GetPrimaryOccupant`). "Undo all" is refused the same way if an appliance now stands on a tile it would make outdoor. Turning outdoor tiles with appliances indoor is allowed. |
| Save / load | Everything lives in the layout entity (`CLayoutRoomTile`, `CLayoutFeature`, `CBounds`, `CFrontDoorMarker`) and in appliance positions, all saved by the game; camera markers are recreated from `CBounds` by `CreateNewKitchen` on load. |
| Ready | Host + restaurant + night + players present, as before. Clients learn it from the pushed state (stale after 10 s). |
| Picking | Edge tools: first wall/door colliders under the builder parent (half-tile key → edge), then the floor plane and the nearest edge of the tile. Tile tools: floor plane. In Draft view colliders are skipped (real walls are hidden). |
| Visual safety | All overlays/ghosts are separate root objects without colliders, never under the `LayoutView`; real renderers are only hidden with `forceRenderingOff` and restored on exit. |

## Extending / 扩展

| Need | Where |
|---|---|
| New tool | Subclass `EditTool` (override `Drag` / `Affected` if needed), register with `EditTools.Register`; the HUD groups tools by `GroupKey` (two per row) and assigns hotkeys by order (1–9). Add texts to `UiText`. |
| New kind of change | Add an op kind to `EditOps` (`Diff`, `Apply`, `Encode`/`Decode` use a one-letter kind), extend `LayoutDigest` if the change is not yet covered (tile positions, inside/outside and the front door already are), price it in `ConstructionCosts.Quote`, validate it in `Shape.ValidateChange`. |
| Camera / anything that needs the building size | `BuildingInfo.Width/Height/IndoorWidth/IndoorHeight/LotWorldBounds/IndoorWorldBounds`, `BuildingInfo.Changed`. |
| Another client→host feature | `NetChannel.RegisterHandler("my.op", req => { … req.Reply(true, json); })` on every player at load, `NetChannel.Send("my.op", json, reply => …)` anywhere. Use a distinct op prefix. |

## Self-test / 自测

Run the game with `--freebuild-selftest` (optionally `--freebuild-selftest-quit`). Results go to
`D:/Proj/PlateUp/_test/RestaurantBuilder/result.txt` (one PASS/FAIL line per check, then
`SELFTEST DONE pass=N fail=M`) plus PNG screenshots (`NN-name.png` rendered offscreen from the
camera, `NN-name-screen.png` from the screen when available).

| Phase | Needs | Checks |
|---|---|---|
| Offline | any scene (runs at load) | smoke/economy/room tests, session + ops + clear layout + digest + rebase + paint bucket, picker math, shape model (indoor/outdoor rules, entrance rules, resize grow/refused shrink/shrink back, street side fixed, S/T/D op replay, prices, appliance blocking, decoration shift, navigation floor), channel carrier types through the game serializer, all UI texts in 4 languages |
| Day (optional) | restaurant during the day | F8 refused with the "night only" message (`00-day-message`) |
| Night | host or single player, restaurant at night | isolated geometry + network broadcast test, state request over the channel, enter edit mode (input blocked, mouse captured, HUD), picking from screen, every edge tool, paint bucket (hover highlights the whole room, price for all tiles, fills the room in one undo step), drag stroke = one undo step, undo/redo, furniture hidden/ghost/normal, rooms show/hide, draft original/compare/draft, reset, clear layout (with confirmation) → apply → one dining room in view and ECS, no interior walls, draft clean, undo all → original layout and room count, then the shape phase below, costs toggle round trip, exit restores everything |
| Night, shape | same | vanilla entrance faces the street and matches `CFrontDoorMarker`; `BuildingInfo` matches the lot; tile → indoor (`10-shape-indoor`), edge tile → outdoor keeping rooms reachable (`11-shape-outdoor`), side wall refused as entrance, entrance moved, exactly one (`12-shape-entrance`), size panel X+ X+ Y+ (`13-size-grow`), shrink through the walls refused in X and Y with the toast (`14-size-refused`); apply → view and ECS equal the draft, lot, tiles, exactly one entrance at the new edge, `CFrontDoorMarker`, `CBounds`, room count, reachability, draft clean, navigation floor covers the lot, `BuildingInfo` updated + `Changed` fired (`15-shape-applied`); shrink back and apply (`16-size-shrunk`); undo all → night layout, entrance, marker and size restored (`17-shape-undo-all`) |

The night phase changes the loaded save (clear layout, shape change, shrink, each followed by undo all); use a test save.
Not covered automatically: customers walking to a moved entrance (start the day after moving it) and save/reload of a changed shape.
Layout backups are written to `Application.persistentDataPath/FreeBuildBackups` before every apply.
