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
| `EditCore.cs` | `EditTarget` (tile or canonical edge), `EditTool` base + `EdgeTool` / `FloorTool`, the `EditTools` registry, `EditOps` (diff / apply / encode of layout changes), `LayoutDigest` (order- and room-id-independent fingerprint). Pure, no Unity objects. |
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
| Costs | Host setting (`PlayerPrefs` on the host), toggled by any player through `fb.costs`; prices unchanged (door/hatch 20, wall 10, removal 5, floor 2). |
| Ready | Host + restaurant + night + players present, as before. Clients learn it from the pushed state (stale after 10 s). |
| Picking | Edge tools: first wall/door colliders under the builder parent (half-tile key → edge), then the floor plane and the nearest edge of the tile. Tile tools: floor plane. In Draft view colliders are skipped (real walls are hidden). |
| Visual safety | All overlays/ghosts are separate root objects without colliders, never under the `LayoutView`; real renderers are only hidden with `forceRenderingOff` and restored on exit. |

## Extending (PART 2) / 扩展

| Need | Where |
|---|---|
| New tool (indoor/outdoor tile, entrance, …) | Subclass `EditTool` (or add a new `TargetKind`), register with `EditTools.Register`; the HUD groups tools by `GroupKey` and assigns hotkeys by order. Add texts to `UiText`. |
| New kind of change | Add an op kind to `EditOps` (`Diff`, `Apply`, `Encode`/`Decode` use a one-letter kind), extend `LayoutDigest` if the change is not yet covered (tile positions, inside/outside and the front door already are). |
| Shape changes (resize, outdoor tiles) | `ConstructionCosts.Quote` and `ReceiveLayoutPatch` currently require identical tile positions (`LayoutViews.SamePositions`); relax them together with `ConstructionSystem.Process`. |
| Another client→host feature | `NetChannel.RegisterHandler("my.op", req => { … req.Reply(true, json); })` on every player at load, `NetChannel.Send("my.op", json, reply => …)` anywhere. Use a distinct op prefix. |

## Self-test / 自测

Run the game with `--freebuild-selftest` (optionally `--freebuild-selftest-quit`). Results go to
`D:/Proj/PlateUp/_test/RestaurantBuilder/result.txt` (one PASS/FAIL line per check, then
`SELFTEST DONE pass=N fail=M`) plus PNG screenshots (`NN-name.png` rendered offscreen from the
camera, `NN-name-screen.png` from the screen when available).

| Phase | Needs | Checks |
|---|---|---|
| Offline | any scene (runs at load) | smoke/economy/room tests, session + ops + clear layout + digest + rebase, picker math, channel carrier types through the game serializer, all UI texts in 4 languages |
| Day (optional) | restaurant during the day | F8 refused with the "night only" message (`00-day-message`) |
| Night | host or single player, restaurant at night | isolated geometry + network broadcast test, state request over the channel, enter edit mode (input blocked, mouse captured, HUD), picking from screen, every tool, drag stroke = one undo step, undo/redo, furniture hidden/ghost/normal, rooms show/hide, draft original/compare/draft, reset, clear layout (with confirmation) → apply → one dining room in view and ECS, no interior walls, draft clean, undo all → original layout and room count, costs toggle round trip, exit restores everything |

The night phase changes the loaded save (clear layout, then undo all); use a test save.
Layout backups are written to `Application.persistentDataPath/FreeBuildBackups` before every apply.
