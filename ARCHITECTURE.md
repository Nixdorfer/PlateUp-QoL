# Architecture / 架构

Restaurant FreeBuild = an in-map layout editor (local, per player) + a host-side construction
authority + a small client→host request channel + pointer facing / reach / walk-through / camera
features (local per player, interaction target chosen on the host).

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

```mermaid
flowchart LR
  subgraph Every player
    LP[LocalPointer<br/>mouse → ground / table plane] --> FP[FacingPatch<br/>chef faces pointer]
    LP -- PointerState --> PN[PointerNet]
    Cam[PointerCamera<br/>wheel zoom · X centring] --> BI[BuildingInfo<br/>indoor size + Changed]
    Cam --> UB[UiBlockers]
    EM2[EditMode.IsActive / CapturesMouse] -. suspends .-> LP
    EM2 -. vanilla framing, input ignored .-> Cam
    UB --> EM2
    Opt[PointerOptions<br/>PreferenceSystem] --> LP
    Opt --> Cam
  end
  PN -- host: direct --> PR[PointerRegistry]
  PN -- client: NetChannel.Notify ptr.state --> NH2[NetHost] --> PR
  PR --> PIS[PointerInteractionSystem<br/>host: rewrite target after AttemptInteraction]
  PR --> Reach[PointerReach<br/>arm length, walls]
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
| `EditHud.cs`, `UiKit.cs`, `UiText.cs` | uGUI HUD (top status, tools left, actions right, layer bar bottom, toasts, tooltip, room labels); design tokens and widgets; texts in en/ru/de/zh following the game language. Laid out in 1280×720 canvas units, scaled by min(width / 1280, height / 720) so it never outgrows the screen; `EditHud.FreeArea` = the space between the panels (pixels, any resolution). |
| `NetChannel.cs` | Generic request channel: `RegisterHandler(op, handler)` (host), `Send(op, payload, onReply)` (anyone), `Push(topic, payload)` / `Subscribe(topic, listener)` (host → all). Transport = singleton view of a custom ViewType; requests ride on vanilla `NameplateView.ResponseData`, replies/pushes on `AchievementDistributionView.ViewData` (JSON), routed by the `FreeBuildRequestChannel` HandleType. Host/single player loop back in-process. |
| `FreeBuildService.cs` | FreeBuild ops on the channel (`fb.apply`, `fb.undoall`, `fb.costs`, `fb.getstate`) and the pushed `HostState` (ready, costs, balance, undo-all refund, busy, digest). |
| `ConstructionSystem.cs` | Host-only ECS system: jobs queue, validation, costs, backups, apply + broadcast, night origin for "Undo all", state push. |
| `LayoutGeometry.cs`, `LayoutNetwork.cs`, `ReceiveLayoutPatch.cs`, patches | Geometry rebuild, host→client layout broadcast, client rebuild, vanilla hooks (walls, floor markers, reachability, cleanup). |
| `Pointer/LocalPointer.cs` | Local driver: mouse → world (floor plane and table-top plane y = 0.8), publishes each local keyboard player's `PointerState`, walk-through-walls collision ignores, keeps the chef inside the playable bounds. `Suspended` = `EditMode.IsActive` (facing and targeting off while editing). |
| `Pointer/FacingPatch.cs` | Prefix on `PlayerWalkingComponent.UpdateMovement`: keyboard + mouse chef faces the pointer, WASD moves independently. |
| `Pointer/PointerInteraction.cs` | Host: after vanilla `AttemptInteraction`, rewrites the target to the object under the player's pointer (arm length, walls); widens reach only inside the appliance pick-up / drop systems. |
| `Pointer/PointerTransport.cs` | `PointerNet`: host writes `PointerRegistry` directly; clients send `PointerWire` text with `NetChannel.Notify("ptr.state", …, playerId)` (20 Hz on change, 2 Hz heartbeat, coalesced per player); the host handler calls `PointerNet.Receive`. Stale after 2 s → vanilla. |
| `Pointer/PointerMath.cs` | Pure maths (distance, line-of-reach, zoom steps, auto-centre threshold, wire format, registry); offline tests in `tests/PointerMathTests`. |
| `Pointer/PointerFeature.cs` | Applies the pointer patches one by one (a missing target only disables that feature), registers the channel handler, adds `EditMode.CapturesMouse` to `UiBlockers.Extra`. |
| `Camera/FramingMath.cs`, `Camera/EditFraming.cs` | Editor framing: pure HUD layout maths + closest-camera fit (lot corners inside a screen box, perspective constraints are linear in the camera position → bisection on depth), offline tests in `tests/PointerMathTests`; Unity side collects the lot corners (draft ∪ applied lot, floor + wall tops) and the free HUD area. |
| `Camera/PointerCamera.cs` | Own Cinemachine virtual camera (game priority + 50): wheel zoom (0.4–2.2 × vanilla distance), building- / player-centred (X), auto player-centred when the indoor size from `BuildingInfo` exceeds 16 × 12 (re-evaluated on `BuildingInfo.Changed` and by a 1 s poll). Off (pure vanilla camera) at zoom 1 + building-centred. In the editor it eases to the `EditFraming` pose (same orientation/lens) so the whole lot sits between the editor panels. |
| `Camera/UiBlockers.cs` | Whether wheel / X belong to UI: pointer over uGUI, text field, IMGUI, locked/consumed local input, FreeBuild edit mode, other mods' open flags by reflection. |
| `Options/PointerOptions.cs` | PreferenceSystem menu (main + pause menu, "Restaurant Free Build"), texts rebuilt when the game language changes; defaults without PreferenceSystem. |
| `Pointer/PointerL10n.cs` | Facade over `UiText` rows `ptr.*`. |
| `L10n.cs` | Host / validation messages produced as Russian source text, translated on the receiving player (en / de / zh per row). |
| `SelfTest.cs`, `SelfTestFraming.cs`, `Pointer/PointerSelfTest.cs` | `--freebuild-selftest` in-game test (inert without the argument); `--freebuild-pointer-selftest` = pointer-only sub-mode. `frame.*` checks project the lot corners to the screen and assert they are outside every panel (live screen + simulated 1280×720 / 1920×1080 / 2560×1440 / 3440×1440 / 2560×1080). |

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
| Entrance | Game facts (Kitchen.Common `LayoutExtensions.GetFrontDoor`, `GenericSystemBase.GetFrontDoor`, `ManageQueue`, `CreateCustomerGroup`): the front door is the `FrontDoor` feature; `CFrontDoorMarker` = inside tile assuming the outside tile is directly south; queue = +x row 1.5 tiles south; customers spawn on the street at z ≈ −6 left of the lot; letters/reroll/practice tiles are relative to the door. So the entrance tool only accepts south-facing outer walls with a clear outdoor column to the street, and there is always exactly one entrance (`SetEntrance` replaces all). `ToEntity` rewrites `CFrontDoorMarker` / `CRoadMarker`, so customers use the new door at once. Decorations: the street-front border (`CountrysideDecorator` FrontBorder, z = MinY − 0.7, gap at the door) — the scenery piece in front of the new door moves into the old gap (`ShapeEffects.MoveFrontBorder`); the cobblestone path still ends at the old door (cosmetic). |
| Lot / size | Lot = bounding rectangle of all blueprint tiles (`LayoutBlueprint.GetBounds` → `CBounds` = camera, player and appliance bounds). The street side (bottom row, `MinY`) never moves: the street decorations and the customer spawn are fixed in world space. Consequence: the building can never grow towards the street. Vanilla lots have **no outdoor margin** (the blueprint holds only the building's tiles, e.g. lot = indoor = 16 × 12), so the Indoor tool has no target until the size panel adds outdoor ground; the tool hint and the tooltip (`why.outsideLotGrow`) say so. Width grows on the side closest to the building and shrinks on the side with the most free columns; height changes at the back. Shrinking that would remove indoor/special tiles, the entrance or an appliance is refused. Max 30 × 30 (the game's `_RoomLayout` shader map is 32 × 32). |
| Navigation | The restaurant navmesh walks on a flat box collider on the `LayoutView` (vanilla x −30..10, z −10..10). `LayoutGeometry.FitNavSurface` grows it to cover the lot (+2.5 tiles) on apply, on clients and when a saved restaurant loads (`ReceiveLayoutPatch` prefix on the first `UpdateData`); `_RoomLayout` is regenerated on every rebuild. |
| Appliances on changed tiles | Blocked: a tile with an appliance cannot become outdoor or be cut off by shrinking (live check from appliance views, final check on the host with `TileManager.GetPrimaryOccupant`). The live check mirrors the host's occupancy: scenery (`Appliance.IsNonInteractive` → `CDoesNotOccupy`: hedges, cobblestones, trees, the ground piece, movement blockers) and held appliances do not count, and tiles the draft itself added to the lot (`Shape.AddedByDraft`) count as free, because the decorations standing there move outward with the lot edge on apply. Without this the street-front hedge row made every entrance edge "occupied" and + then − in one draft was refused. "Undo all" is refused the same way if an appliance now stands on a tile it would make outdoor. Turning outdoor tiles with appliances indoor is allowed. |
| Save / load | Everything lives in the layout entity (`CLayoutRoomTile`, `CLayoutFeature`, `CBounds`, `CFrontDoorMarker`) and in appliance positions, all saved by the game; camera markers are recreated from `CBounds` by `CreateNewKitchen` on load. |
| Ready | Host + restaurant + night + players present, as before. Clients learn it from the pushed state (stale after 10 s). |
| Picking | Edge tools: first wall/door colliders under the builder parent (half-tile key → edge), then the floor plane and the nearest edge of the tile. Tile tools: floor plane. In Draft view colliders are skipped (real walls are hidden). |
| Edit mode vs camera | While `EditMode.IsActive` the pointer camera eases back to the vanilla building framing (zoom 1, building-centred) and ignores wheel / X; the player's `ZoomTarget` and `PlayerCentred` are kept and return on exit. Chosen over "picking with a zoomed camera" because the editor has no pan, so a zoomed or player-centred view could hide parts of the lot. Picking itself uses `Camera.main` and works with any pose. |
| Edit mode vs pointer | `LocalPointer.Suspended` (= edit mode) → no facing, and the published `PointerState.Active` is false, so the host keeps vanilla targeting for that player. |
| Building size for the camera | Indoor bounding box (`BuildingInfo.IndoorWidth/IndoorHeight`), not the lot. Vanilla lots have no outdoor margin (lot = indoor box), but an enlarged lot gains outdoor columns/rows that should not switch the camera to player-centred by themselves. Outside a restaurant (HQ) the camera measures the LayoutView itself. |
| Pointer transport | Fire-and-forget `NetChannel.Notify` (no id, no pending entry, no reply; newest message per player replaces an unsent older one). Player id is self-reported; the host binds each player id to the first sender that reports it (trust on first use, `PointerNet.Claim`, released after 30 s of silence; the host's own players are claimed by the host). |
| Trust model | Co-op by design: every player may apply, undo all and toggle costs without approval. The host validates every layout change (rules, digest, money), so a client cannot corrupt the layout, but `fb.costs` from any client writes the host's `PlayerPrefs` key `FreeBuild.Costs`, and channel sender ids (`NetChannel.LocalSender`, a random id per game instance) are self-reported: a modified client could impersonate another player's pointer after the 30 s window or flip costs. Not a defence against cheaters. |
| Channel serialisation | `NetBatch` JSON is written/parsed by hand (`MiniJson`): Unity's `JsonUtility` dropped the nested `List<NetMessage>` for the runtime-loaded mod assembly in game, so clients never received replies or pushes. Flat payload types (`HostState`, `ApplyRequest`, `ApplyResult`) still use `JsonUtility`. |
| Mod start-up | MonoBehaviours created in `PostActivate` are destroyed by the boot sequence before they update. `LocalPointer` (+ `PointerCamera`) and the self-test runner are created lazily from `Application.onBeforeRender` once the title screen or a game scene exists. Pointer Harmony targets are resolved inside a try per patch (`TileManager.CanReach` by exact signature: `GenericSystemBase` has a protected overload, so a name-only lookup is ambiguous), and `PointerFeature.Initialize` is wrapped so the editor always loads. |
| Edit-mode costs per frame | `EditSession.Ops()` / `Quote()` are cached per draft `Version` (HUD refresh + `CanApply` used to diff and price the whole draft four times every 0.1 s); code that edits `Draft` directly calls `MarkChanged()`. The host re-reads the layout entity only when an allocation-free fingerprint of its tile/feature buffers changes (fallback every 10 s) and caches the digest per snapshot. Hover result, bucket area and price are recomputed whenever the draft version or the costs setting changes (undo/redo, rebase after another player's apply). |
| Esc while dragging | `EditSession.CancelStroke` reverts only what the open stroke painted; a stroke that changed nothing (invalid target, no change, bucket on a filled room) leaves the history alone. |
| F8 and other UI | F8 does not enter edit mode while `UiBlockers.OtherUiOpen()` (focused text field, other mods' open flags by reflection, a locked or consumed local player such as the pause menu); a toast explains. |
| Other mods rebuilding the view | FriendOS ("expansion") rebuilds the `LayoutView` on every new `InitialViewData` with a fresh vanilla `LayoutBuilder` and disposes the previous builder; FreeBuild's geometry shares that builder's `LayoutMaterialSet`, so its walls lost their wallpaper materials (magenta) next to the other mod's copy. A last-priority postfix on `LayoutView.UpdateData` (`LayoutGeometry.DropIfReplaced`) removes FreeBuild's geometry when the view's builder is no longer the one FreeBuild built, re-applies decor and rebuilds the navmesh. Self-test: `visual.wall-materials-*` (no empty material slot after every apply). |
| Game HUD in edit mode | The game draws its HUD (coins, expected groups, progress stars, day label, player cards) with its own `UI Camera` after overlay canvases, so it covered the editor bars. Edit mode switches cameras whose culling mask is only the UI layer off and back on when it closes (`EditHud.SetVanillaHudHidden`). |
| Mouse over UI | `UiBlockers.PointerOverUi` (gate for pointer facing/targeting, wheel zoom, X) counts only visible uGUI hits: the game keeps the faded-out loading screen backdrop (`Loading Bar Fadeout/Canvas/Backdrop`) raycastable over the whole screen, so `EventSystem.IsPointerOverGameObject()` alone was always true and the real mouse, wheel and X did nothing. Self-test `pointer.real_*` feeds Input System events (mouse position, wheel notch, X key) instead of the test hooks. |
| Visual safety | All overlays/ghosts are separate root objects without colliders, never under the `LayoutView`; real renderers are only hidden with `forceRenderingOff` and restored on exit. |

## Extending / 扩展

| Need | Where |
|---|---|
| New tool | Subclass `EditTool` (override `Drag` / `Affected` if needed), register with `EditTools.Register`; the HUD groups tools by `GroupKey` (two per row) and assigns hotkeys by order (1–9). Add texts to `UiText`. |
| New kind of change | Add an op kind to `EditOps` (`Diff`, `Apply`, `Encode`/`Decode` use a one-letter kind), extend `LayoutDigest` if the change is not yet covered (tile positions, inside/outside and the front door already are), price it in `ConstructionCosts.Quote`, validate it in `Shape.ValidateChange`. |
| Camera / anything that needs the building size | `BuildingInfo.Width/Height/IndoorWidth/IndoorHeight/LotWorldBounds/IndoorWorldBounds`, `BuildingInfo.Changed`. |
| Another client→host feature | `NetChannel.RegisterHandler("my.op", req => { … req.Reply(true, json); })` on every player at load, `NetChannel.Send("my.op", json, reply => …)` anywhere; for high-rate state without reply use `NetChannel.Notify("my.op", payload, coalesceKey)`. Use a distinct op prefix (`fb.*` editor, `ptr.*` pointer). |
| Another camera / input feature that must stay out of the editor's way | Check `EditMode.IsActive` (editor open) or `EditMode.CapturesMouse` (open or pointer over its HUD), or add a hook to `UiBlockers.Extra`. |

## Self-test / 自测

Run the game with `--freebuild-selftest` (optionally `--freebuild-selftest-quit`, and `--freebuild-selftest-startrun` to go title screen → HQ → random restaurant automatically); `--freebuild-pointer-selftest`
alone runs only the offline checks and the pointer phase (any time in HQ or a restaurant, day or night). Results go to
`D:/Proj/PlateUp/_test/RestaurantBuilder/result.txt` (one PASS/FAIL line per check, then
`SELFTEST DONE pass=N fail=M`) plus PNG screenshots (`NN-name.png` rendered offscreen from the
camera, `NN-name-screen.png` from the screen when available).

| Phase | Needs | Checks |
|---|---|---|
| Offline | any scene (runs at load) | smoke/economy/room tests, session + ops + clear layout + digest + rebase + paint bucket, picker math, shape model (indoor/outdoor rules, entrance rules, resize grow/refused shrink/shrink back, street side fixed, S/T/D op replay, prices, appliance blocking, decoration shift, navigation floor), channel carrier types through the game serializer, notifications (coalescing, no reply, unknown op silent), all UI texts in en/ru/de/zh (incl. `ptr.*`), all host messages in en/de/zh, pointer maths (8-neighbour distance, arm clamp, wall on the reach line, zoom steps, 16 × 12 threshold), pointer wire format alone and inside a channel batch, client transport = shared channel |
| Day (optional) | restaurant during the day | F8 refused with the "night only" message (`00-day-message`) |
| Night | host or single player, restaurant at night | isolated geometry + network broadcast test, state request over the channel, enter edit mode (input blocked, mouse captured, HUD), picking from screen, every edge tool, paint bucket (hover highlights the whole room, price for all tiles, fills the room in one undo step), drag stroke = one undo step, undo/redo, Esc on a stroke that changed nothing keeps the history, furniture hidden/ghost/normal, rooms show/hide, draft original/compare/draft, reset, clear layout (with confirmation) → apply → one dining room in view and ECS, no interior walls, draft clean, undo all → original layout and room count, then the shape phase below, costs toggle round trip, exit restores everything |
| Night, shape | same | vanilla entrance faces the street and matches `CFrontDoorMarker`; `BuildingInfo` matches the lot; size panel X+ X+ Y+ first (vanilla lots have no outdoor tiles), − back to the original size in the same draft and + again (`13-size-grow`); tile → indoor on the new outdoor ground (`10-shape-indoor`), edge tile → outdoor keeping rooms reachable (`11-shape-outdoor`), side wall refused as entrance, entrance moved, exactly one (`12-shape-entrance`), shrink through the walls refused in X and Y with the walls toast (`14-size-refused`); apply → view and ECS equal the draft, lot, tiles, exactly one entrance at the new edge, `CFrontDoorMarker`, `CBounds`, room count, reachability, draft clean, navigation floor covers the lot, `BuildingInfo` updated + `Changed` fired (`15-shape-applied`); turn the added tile outdoor again, shrink back and apply (`16-size-shrunk`); undo all → night layout, entrance, marker and size restored (`17-shape-undo-all`) |
| Night, integration | same, after the editor phases | camera size = `BuildingInfo` indoor size; auto-centre for 20×10 on, 12×8 off, a 17×9 change picked up by the poll and restored; pointer state sent with `NetChannel.Notify` reaches `PointerRegistry`; zoom 0.5 + player-centred → own camera live (`ptr-integration-zoomed-before-edit`); enter edit mode → vanilla framing, zoom / centring choice kept, `UiBlockers` blocks, facing off, published state inactive, no host target override, tile picking from screen still exact (`ptr-integration-edit-camera`); exit → player camera and facing back |
| Pointer | host or single player, HQ or restaurant, local chef (in the full test: right after the integration phase) | PreferenceSystem registered; facing east/north/west/south within 15°, option off keeps rotation (`ptr-facing-east`); arm 1 vs 5 on an appliance 2–4 tiles away, `CAttemptingInteraction` + `CBeingLookedAt` on the target (`ptr-reach5-target`), empty floor = no target at the pointed tile; wall blocks with "walls block reach" on, not when off (`ptr-reach-through-wall`); walk-through off blocked, on crosses an interior wall (`ptr-walkthrough`), clamped to playable bounds, off restores collisions; camera vanilla when idle (`ptr-camera-vanilla`), zoom 0.5 distance + main camera follows (`ptr-zoom-in`), max/min clamps (`ptr-zoom-out`), X toggles player-centred with the chef within 0.75 tiles of the screen centre (`ptr-player-centred`), X does nothing with the feature off; real Input System events: mouse position moves the pointer and the facing, a wheel notch zooms (not with the option off), X toggles (`pointer.real_*`) |

The night phase first closes the day-1 popups of a fresh run (accept / dismiss, as a player would). It changes the loaded save (clear layout, shape change, shrink, each followed by undo all); use a test save.
Not covered automatically: customers walking to a moved entrance (start the day after moving it) and save/reload of a changed shape. Also not covered: real WASD strafing (needs key input), a real client sending pointer state over the network, PreferenceSystem menu texts after a language change. The pointer phase teleports and pushes the local chef.
Layout backups are written to `Application.persistentDataPath/FreeBuildBackups` before every apply.
