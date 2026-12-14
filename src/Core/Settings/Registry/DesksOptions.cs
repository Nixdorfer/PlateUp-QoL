using static PlateUpQoL.Core.Settings.SettingScope;

namespace PlateUpQoL.Core.Settings.Registry;

/// <summary>
/// F1 → Desks (desks.md §9 after decisions 2026-12-14): one-shot choice + auto "no research" afterwards
/// is fixed behaviour (no option, #1); no per-type default preference (#2); no Rigged detection or save
/// cleanup (#8, #10); enchanting desk has its own switch (#3). Shared scope = anyone may edit (#6); the
/// host can still lock them with desks.net.clientsEdit. Bound to PlateUpQoL.Desks.DesksSettings by
/// QolSettingsBindings. Per-cabinet data lives in the desks module's side files, not here.
/// </summary>
public static class DesksOptions
{
	public static BoolSetting Targeting;

	public static ChoiceSetting Range;

	public static BoolSetting Priority;

	public static BoolSetting NoSharedTarget;

	public static ChoiceSetting NewCabinet;

	public static BoolSetting UpgradeChoice;

	public static BoolSetting Research;

	public static BoolSetting Discount;

	public static BoolSetting Copy;

	public static BoolSetting Enchant;

	public static BoolSetting ClientsEdit;

	internal static void Register()
	{
		Targeting = Def.Bool("desks.targeting.enabled", true, "desks/targeting", Shared);
		Range = Def.Choice("desks.range", "restaurant", new[] { "adjacent", "room", "restaurant" }, "desks/targeting", Shared, "desks.targeting.enabled");
		Priority = Def.Bool("desks.priority.enabled", true, "desks/targeting", Shared, "desks.targeting.enabled");
		NoSharedTarget = Def.Bool("desks.priority.noSharedTarget", true, "desks/targeting", Shared, "desks.targeting.enabled");
		NewCabinet = Def.Choice("desks.priority.newCabinet", "appendEnabled", new[] { "appendEnabled", "appendDisabled", "top" }, "desks/targeting", Shared, "desks.targeting.enabled");

		UpgradeChoice = Def.Bool("desks.upgradeChoice.enabled", true, "desks/upgrade", Shared);

		Research = Def.Bool("desks.type.research", true, "desks/types", Shared);
		Discount = Def.Bool("desks.type.discount", true, "desks/types", Shared);
		Copy = Def.Bool("desks.type.copy", true, "desks/types", Shared);
		Enchant = Def.Bool("desks.type.enchant", true, "desks/types", Shared);

		ClientsEdit = Def.Bool("desks.net.clientsEdit", true, "desks/net", Host);
	}
}
