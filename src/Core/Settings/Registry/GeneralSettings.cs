using static PlateUpQoL.Core.Settings.SettingScope;

namespace PlateUpQoL.Core.Settings.Registry;

/// <summary>F1 → General: module switches, hotkeys, UI, multiplayer, diagnostics, maintenance.</summary>
public static class GeneralSettings
{
	// Module switches (hot, decision 7: OFF = every patch / system of the module returns to vanilla at once).
	// Host scope: the host's switch decides the gameplay of everyone (merge-plan §3.5).
	public static BoolSetting Builder;

	public static BoolSetting Picker;

	public static BoolSetting Cards;

	public static BoolSetting Desks;

	// Batch 3 modules (WP01 presets the switches; each feature WP owns its Registry/<X>Settings.cs). F1 draws the facility switches
	// again in their own facility section (SettingsLayout.KeyMirrors).
	public static BoolSetting Extras;

	public static BoolSetting Tables;

	public static BoolSetting Conveyors;

	public static BoolSetting Takeout;

	public static BoolSetting Sushi;

	public static BoolSetting Buffet;

	public static BoolSetting Dishes;

	// Order HUD (WP13 reads these; preset here, design §1 / §2 G: "HUD 设置在 GeneralSettings 预置键"). Per player: each player's own bar.
	public static BoolSetting OrderHud;

	public static IntSetting OrderHudMaxCells;

	// Hotkeys (KeyCode names). QolKeys refuses a binding already used by another QoL action, so F1 and F5 never clash.
	public static KeySetting KeySettings;

	public static KeySetting KeyDesks;

	public static KeySetting KeyPicker;

	public static KeySetting KeyCards;

	public static KeySetting KeyEditor;

	public static KeySetting KeyCentreCamera;

	public static KeySetting KeyFacing;

	public static KeySetting KeyBuildMode;

	public static KeySetting KeyDeleterZone;

	public static KeySetting KeyDeleterDelete;

	public static FloatSetting UiScale;

	public static FloatSetting ToastSeconds;

	public static BoolSetting ClientsEdit;

	public static SettingAction ResetAll;

	public static SettingAction OpenFolder;

	internal static void Register()
	{
		Builder = Def.Bool(QolSettings.ModuleKeyPrefix + "builder", true, "general/modules", Host);
		Picker = Def.Bool(QolSettings.ModuleKeyPrefix + "picker", true, "general/modules", Host);
		Cards = Def.Bool(QolSettings.ModuleKeyPrefix + "cards", true, "general/modules", Host);
		Desks = Def.Bool(QolSettings.ModuleKeyPrefix + "desks", true, "general/modules", Host);
		Extras = Def.Bool(QolSettings.ModuleKeyPrefix + ModuleIds.Extras, true, "general/modules", Host);
		Tables = Def.Bool(QolSettings.ModuleKeyPrefix + ModuleIds.Tables, true, "general/modules", Host);
		Conveyors = Def.Bool(QolSettings.ModuleKeyPrefix + ModuleIds.Conveyors, true, "general/modules", Host);
		Takeout = Def.Bool(QolSettings.ModuleKeyPrefix + ModuleIds.Takeout, true, "general/modules", Host);
		Sushi = Def.Bool(QolSettings.ModuleKeyPrefix + ModuleIds.Sushi, true, "general/modules", Host);
		Buffet = Def.Bool(QolSettings.ModuleKeyPrefix + ModuleIds.Buffet, true, "general/modules", Host);
		Dishes = Def.Bool(QolSettings.ModuleKeyPrefix + ModuleIds.Dishes, true, "general/modules", Host);

		KeySettings = Def.Key("general.hotkeys.settings", "F1", "general/hotkeys");
		KeyDesks = Def.Key("general.hotkeys.desks", "F5", "general/hotkeys");
		KeyPicker = Def.Key("general.hotkeys.picker", "F6", "general/hotkeys", "code:KeyCode.F6");
		KeyCards = Def.Key("general.hotkeys.cards", "F7", "general/hotkeys", "code:KeyCode.F7");
		KeyEditor = Def.Key("general.hotkeys.editor", "F8", "general/hotkeys", "code:EditInput F8");
		KeyCentreCamera = Def.Key("general.hotkeys.centreCamera", "X", "general/hotkeys", "code:KeyCode.X");
		KeyFacing = Def.Key("general.hotkeys.facingPointer", "C", "general/hotkeys", "code:KeyCode.C");
		KeyBuildMode = Def.Key("general.hotkeys.buildMode", "Tab", "general/hotkeys", "code:EditInput Tab");
		KeyDeleterZone = Def.Key("general.hotkeys.deleterZone", "Home", "general/hotkeys", "code:KeyCode.Home");
		KeyDeleterDelete = Def.Key("general.hotkeys.deleterDelete", "Delete", "general/hotkeys", "code:KeyCode.Delete");

		UiScale = Def.Float("general.ui.scale", 1f, 0.8f, 1.5f, 0.05f, "general/ui", unit: "unit.times");
		ToastSeconds = Def.Float("general.toast.seconds", 3f, 1f, 10f, 0.5f, "general/ui", legacy: "const:ToastTiming.Lifetime", unit: "unit.seconds");
		OrderHud = Def.Bool("orderHud.enabled", true, "general/ui", PerPlayer);
		OrderHudMaxCells = Def.Int("orderHud.maxCells", 12, 4, 24, "general/ui", PerPlayer, requires: "orderHud.enabled");

		ClientsEdit = Def.Bool(QolSettings.ClientsEditKey, true, "general/net", Host);


		OpenFolder = Def.Action("general.openFolder", "general/maintenance");
		ResetAll = Def.Action("general.resetAll", "general/maintenance", confirm: true, run: () => QolSettings.ResetAll());
	}
}
