using static PlateUpQoL.Core.Settings.SettingScope;

namespace PlateUpQoL.Core.Settings.Registry;

/// <summary>
/// F1 → Cards (old Cards Manager, origin/main d6060fd). PS = PreferenceSystem key of
/// "IcedMilo.PlateUp.CardsManager" (Main.RegisterPreferences). The ~540 per-card values move to
/// cards.json (<see cref="DataFile"/>); "Language" is dropped (the UI follows the game).
/// </summary>
public static class CardsSettings
{
	/// <summary>{ "enabled": {id: bool}, "autoAdd": {id: bool}, "favourites": [ids] } — was PS "&lt;UnlockID&gt;", "&lt;UnlockID&gt;_AutoAdd", "Favourites". Shared (host's table, CardsNet mirror).</summary>
	public const string DataFile = "cards.json";

	/// <summary>cards.json.</summary>
	public static readonly QolDataFile Data = new QolDataFile(DataFile);

	// ---- cards/rules (shared: CardsNet mirror)
	/// <summary>PS Mode (int 0/1/2). The cards window's mode buttons write it.</summary>
	public static ChoiceSetting Mode;

	/// <summary>PS ResetMode (int 0/1/2): ResetModeOnNewRun / ResetModeOnFranchiseEnter.</summary>
	public static ChoiceSetting ResetMode;

	/// <summary>PS CardGroupsEnabled ("ALL" / "VANILLA" / "MODDED").</summary>
	public static ChoiceSetting Groups;

	/// <summary>PS CardDayInterval: -1 = game default, 0 = no cards, 1–10 = every N days.</summary>
	public static IntSetting DayInterval;

	/// <summary>PS AddRemoveValidityCheck.</summary>
	public static BoolSetting PreventInvalidCombos;

	// ---- cards/window (F7)
	/// <summary>NEW: F7 window available.</summary>
	public static BoolSetting Window;

	/// <summary>PS dishCardsGrouping (UnlockHelpers.BuildCardGroup: 0 = mod / unlock group, 1 = dishes also split by dish type); was not in the menu.</summary>
	public static ChoiceSetting DishGrouping;

	public static SettingAction ClearFavourites;

	public static SettingAction OpenWindow;

	// ---- cards/hold (seconds of the hold-to-confirm buttons; were not in the menu)
	public static FloatSetting HoldEnableDisable;

	public static FloatSetting HoldAddRemove;

	public static FloatSetting HoldAutoAdd;

	// ---- cards/pick (card choice screen)
	/// <summary>
	/// NEW: coins one paid reroll of the card choice costs (grey middle card "Reroll"), default 10, 10-50 in steps of 5. Host's value applies.
	/// PAGE: the user wants this under F1 "Gameplay → General" (游戏玩法 → 通用). That page comes with the F1 restructure branch; until it
	/// is merged the row lives on its own section "cards/pick". The integrator moves it by changing only the page argument below.
	/// </summary>
	public static IntSetting RerollCost;

	// ---- cards/maintenance
	/// <summary>Main.ResetAll equivalent: every card back to its default + rules to default (confirm).</summary>
	public static SettingAction ResetCards;

	internal static void Register()
	{
		Mode = Def.Choice("cards.mode", "blacklist", new[] { "vanilla", "blacklist", "whitelist" }, "cards/rules", Shared, legacy: "PS:Mode(int)");
		ResetMode = Def.Choice("cards.resetMode", "never", new[] { "never", "newRun", "hq" }, "cards/rules", Shared, legacy: "PS:ResetMode(int)");
		Groups = Def.Choice("cards.groups", "all", new[] { "all", "vanilla", "modded" }, "cards/rules", Shared, legacy: "PS:CardGroupsEnabled");
		DayInterval = Def.Int("cards.dayInterval", -1, -1, 10, "cards/rules", Shared, legacy: "PS:CardDayInterval");
		PreventInvalidCombos = Def.Bool("cards.preventInvalidCombos", true, "cards/rules", Shared, legacy: "PS:AddRemoveValidityCheck");

		Window = Def.Bool("cards.window.enabled", true, "cards/window");
		DishGrouping = Def.Choice("cards.window.dishGrouping", "byGroup", new[] { "byGroup", "byDishType" }, "cards/window", Local, "cards.window.enabled", "PS:dishCardsGrouping(int)");
		OpenWindow = Def.Action("cards.openWindow", "cards/window");
		ClearFavourites = Def.Action("cards.clearFavourites", "cards/window", confirm: true);

		HoldEnableDisable = Def.Float("cards.hold.enableDisable", 1.5f, 0.5f, 5f, 0.1f, "cards/hold", legacy: "PS:EnableDisableHoldDuration", unit: "unit.seconds");
		HoldAddRemove = Def.Float("cards.hold.addRemove", 3f, 1f, 6f, 0.1f, "cards/hold", legacy: "PS:AddRemoveHoldDuration", unit: "unit.seconds");
		HoldAutoAdd = Def.Float("cards.hold.autoAdd", 3f, 1f, 6f, 0.1f, "cards/hold", legacy: "PS:AutoAddHoldDuration", unit: "unit.seconds");

		RerollCost = Def.Int("cards.pick.rerollCost", 10, 10, 50, "cards/pick", Host, step: 5, unit: "unit.coins");

		ResetCards = Def.Action("cards.resetAll", "cards/maintenance", confirm: true);
	}
}
