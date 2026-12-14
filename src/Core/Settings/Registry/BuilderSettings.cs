using static PlateUpQoL.Core.Settings.SettingScope;

namespace PlateUpQoL.Core.Settings.Registry;

/// <summary>
/// F1 → Builder (old Restaurant Free Build, origin/main 49a746d). Legacy = old storage, for WP-4a when it
/// replaces the reads: PS = PreferenceSystem key of "local.restaurant.freebuild", PP = PlayerPrefs key,
/// const = hard-coded constant now made a parameter. Wiring hints per field.
/// </summary>
public static class BuilderSettings
{
	// ---- builder/pointer (Options/PointerOptions.cs)
	/// <summary>NEW master of the mouse pointer (facing + pointer interaction). Off = vanilla facing / reach.</summary>
	public static BoolSetting Pointer;

	/// <summary>PointerOptions.FacingPointer (C toggles it; FacingHotkey writes this setting).</summary>
	public static BoolSetting Facing;

	/// <summary>PointerOptions.ArmLength (PointerMath.MinArm..MaxArm); sent with each pointer request.</summary>
	public static IntSetting ArmLength;

	/// <summary>PointerOptions.Obstacles; sent with each pointer request.</summary>
	public static BoolSetting WallsBlockReach;

	/// <summary>PointerOptions.WalkThroughWalls (movement is computed locally). F1: Character → Collision (SettingsLayout).
	/// Took over from the removed shared "builder.collision.building" (a stored false there migrates to true here, QolSettings.Migrations).</summary>
	public static BoolSetting WalkThroughWalls;

	/// <summary>NEW (WP10, design §2.D2): L pings at the mouse pointer, any distance / through walls (far appliance info card, module
	/// windows via the ping router). Per player: travels inside each pointer message (PointerState.PingAtPointer). Off = vanilla ping.</summary>
	public static BoolSetting PingAtPointer;

	// ---- builder/itemSwap (ItemSwap/ItemSwapSettings.LocalEnabled)
	/// <summary>Left-click item swap; per player (ItemSwapSettings reports it to the host, op swap.pref).</summary>
	public static BoolSetting ItemSwap;

	// ---- builder/camera (Camera/*, CentreMath)
	/// <summary>PointerOptions.CentredCameraFeature ("player camera (X)"); off = always map-centred.</summary>
	public static BoolSetting PlayerCentredFeature;

	/// <summary>CentreMath.Key(Normal): auto / map / player (stored 0/1/2 before).</summary>
	public static ChoiceSetting CentrePlay;

	/// <summary>CentreMath.Key(Editor). Build mode has no option any more: always building-centred (merge buildmode-cam f67ca53).</summary>
	public static ChoiceSetting CentreEditor;

	/// <summary>NEW: "auto" turns player-centred when the indoor box is wider than this (hard-coded 16).</summary>
	public static IntSetting AutoCentreWidth;

	/// <summary>NEW: ... or deeper than this (hard-coded 12).</summary>
	public static IntSetting AutoCentreHeight;

	/// <summary>NEW: QuickTween.Seconds (camera move on a mode change), 100 ms.</summary>
	public static IntSetting TransitionMs;

	/// <summary>PointerOptions.CameraZoom (mouse wheel).</summary>
	public static BoolSetting WheelZoom;

	/// <summary>NEW: zoom range of the wheel in play and build mode (user 2026-12-14: 0.5–2×; was 0.4–2.2×; the F8 editor keeps its own 0.25–2× of the fitted height).</summary>
	public static FloatSetting ZoomMin;

	public static FloatSetting ZoomMax;

	// ---- builder/collision (Collision/*, shared: CollisionSync keeps its own mirror; WP-4a points it at these)
	public static BoolSetting CollidePlayers;

	public static BoolSetting CollideCustomers;

	public static BoolSetting CollideDoors;

	// builder.collision.building ("walls & appliances collide", shared) was removed (user 2026-12-14): it overlapped
	// with walk through walls. The Building group of CollisionFlags stays on (vanilla) for good.
	public const string RemovedCollideBuildingKey = "builder.collision.building";


	// ---- builder/gameMode (WP07; replaced builder.softcore.enabled, migrated once by QolSettings.Migrations)
	/// <summary>GameModeRules.SettingKey: vanilla / softcore / longrun. Host value (Core cfg.snapshot); read every frame (GameModeRuntime.Mode).</summary>
	public static ChoiceSetting GameMode;

	/// <summary>GameModeRules.PenaltyKey: long run charges ceil(meal price × k) per group that leaves unserved (0 = none). Live only in long run.</summary>
	public static FloatSetting LongRunPenalty;

	// ---- builder/dayEnd
	/// <summary>DayEndRules.Key "manualDayEnd": closed-for-today banner, hold K to prep. Host value applies (DayEndMode.LocalOption).</summary>
	public static BoolSetting ManualDayEnd;

	// ---- builder/editor (F8)
	/// <summary>NEW: F8 layout editor available.</summary>
	public static BoolSetting Editor;

	/// <summary>ConstructionCosts.Enabled (PP FreeBuild.Costs).</summary>
	public static BoolSetting ChargeCosts;

	/// <summary>EditMode.Furniture default layer (PP FreeBuild.Layer.Furniture 0/1/2).</summary>
	public static ChoiceSetting LayerFurniture;

	/// <summary>EditMode.ShowRooms (PP FreeBuild.Layer.Rooms).</summary>
	public static BoolSetting LayerRooms;

	/// <summary>EditMode.DraftView (PP FreeBuild.Layer.Draft 0/1/2).</summary>
	public static ChoiceSetting LayerDraft;

	/// <summary>NEW: ConstructionSystem writes FreeBuildBackups/*.layout on every apply and never cleans up; keep the newest N (0 = keep all, never delete; default).</summary>
	public static IntSetting BackupsKeep;


	// ---- builder/buildMode (Crane/CraneFeature). Other crane parts (K readies, WASD pan, L ping, no excavator)
	// stay always on for now: they have no single switch point yet.
	/// <summary>NEW: start each preparation phase in build mode. Per player (user 2026-12-14): every player reports its own
	/// value to the host (CraneAutoPref, op crane.auto), which applies it to that player in CraneModeSystem.</summary>
	public static BoolSetting BuildModeAutoEnter;

	/// <summary>NEW: Tab toggles chef / build mode.</summary>
	public static BoolSetting BuildModeTab;





	internal static void Register()
	{
		Pointer = Def.Bool("builder.pointer.enabled", true, "builder/pointer");
		Facing = Def.Bool("builder.pointer.facing", true, "builder/pointer", Local, "builder.pointer.enabled", "PS:pointerFacing");
		ArmLength = Def.Int("builder.pointer.armLength", 1, 1, 10, "builder/pointer", PerPlayer, "builder.pointer.enabled", "PS:pointerArmLength", unit: "unit.tiles");
		WallsBlockReach = Def.Bool("builder.pointer.wallsBlockReach", true, "builder/pointer", PerPlayer, "builder.pointer.enabled", "PS:pointerObstacles");
		WalkThroughWalls = Def.Bool("builder.pointer.walkThroughWalls", false, "builder/pointer", Local, legacy: "PS:pointerWalkThroughWalls");
		PingAtPointer = Def.Bool("builder.pointer.pingAtPointer", true, "builder/pointer", PerPlayer, "builder.pointer.enabled");

		ItemSwap = Def.Bool("builder.itemSwap.enabled", true, "builder/itemSwap", PerPlayer, legacy: "PS:itemSwap");

		PlayerCentredFeature = Def.Bool("builder.camera.playerCentredFeature", true, "builder/camera", Local, legacy: "PS:pointerCentredCamera");
		CentrePlay = Def.Choice("builder.camera.centre.play", "auto", new[] { "auto", "map", "player" }, "builder/camera", Local, "builder.camera.playerCentredFeature", "PS:cameraCentrePlay(int)");
		CentreEditor = Def.Choice("builder.camera.centre.editor", "map", new[] { "auto", "map", "player" }, "builder/camera", Local, "builder.camera.playerCentredFeature", "PS:cameraCentreEditor(int)");
		AutoCentreWidth = Def.Int("builder.camera.autoCentreWidth", 16, 8, 40, "builder/camera", Local, "builder.camera.playerCentredFeature", "const:16", unit: "unit.tiles");
		AutoCentreHeight = Def.Int("builder.camera.autoCentreHeight", 12, 6, 30, "builder/camera", Local, "builder.camera.playerCentredFeature", "const:12", unit: "unit.tiles");
		TransitionMs = Def.Int("builder.camera.transitionMs", 100, 0, 500, "builder/camera", Local, legacy: "const:QuickTween.Seconds", step: 25, unit: "unit.ms");
		WheelZoom = Def.Bool("builder.camera.wheelZoom", true, "builder/camera", Local, legacy: "PS:pointerZoom");
		ZoomMin = Def.Float("builder.camera.zoomMin", 0.5f, 0.2f, 1f, 0.05f, "builder/camera", Local, "builder.camera.wheelZoom", "const:0.4", "unit.times");
		ZoomMax = Def.Float("builder.camera.zoomMax", 2f, 1f, 4f, 0.1f, "builder/camera", Local, "builder.camera.wheelZoom", "const:2.2", "unit.times");

		CollidePlayers = Def.Bool("builder.collision.players", false, "builder/collision", Shared, legacy: "PS:collisionPlayers+PP:FreeBuild.CollisionOwn");
		CollideCustomers = Def.Bool("builder.collision.customers", false, "builder/collision", Shared, legacy: "PS:collisionCustomers+PP:FreeBuild.CollisionOwn");
		CollideDoors = Def.Bool("builder.collision.doors", false, "builder/collision", Shared, legacy: "PS:collisionDoors+PP:FreeBuild.CollisionOwn");

		GameMode = Def.Choice("builder.gameMode", "vanilla", new[] { "vanilla", "softcore", "longrun" }, "builder/gameMode", Host, legacy: "PS:softcoreMode+builder.softcore.enabled(bool)");
		LongRunPenalty = Def.Float("builder.gameMode.longRunPenalty", 0f, 0f, 10f, 0.25f, "builder/gameMode", Host, "builder.gameMode=longrun", unit: "unit.times");

		ManualDayEnd = Def.Bool("builder.dayEnd.manual", true, "builder/dayEnd", Host, legacy: "PS:manualDayEnd");

		Editor = Def.Bool("builder.editor.enabled", true, "builder/editor");
		ChargeCosts = Def.Bool("builder.editor.chargeCosts", false, "builder/editor", Host, "builder.editor.enabled", "PP:FreeBuild.Costs(int)");
		LayerFurniture = Def.Choice("builder.editor.layer.furniture", "ghost", new[] { "hidden", "ghost", "normal" }, "builder/editor", Local, "builder.editor.enabled", "PP:FreeBuild.Layer.Furniture(int)");
		LayerRooms = Def.Bool("builder.editor.layer.rooms", true, "builder/editor", Local, "builder.editor.enabled", "PP:FreeBuild.Layer.Rooms(int)");
		LayerDraft = Def.Choice("builder.editor.layer.draft", "compare", new[] { "original", "compare", "draft" }, "builder/editor", Local, "builder.editor.enabled", "PP:FreeBuild.Layer.Draft(int)");
		BackupsKeep = Def.Int("builder.editor.backups.keep", 0, 0, 500, "builder/editor", Host, "builder.editor.enabled", step: 10);

		BuildModeAutoEnter = Def.Bool("builder.buildMode.autoEnter", true, "builder/buildMode", PerPlayer);
		BuildModeTab = Def.Bool("builder.buildMode.tabToggle", true, "builder/buildMode", Local);

	}
}
