using static PlateUpQoL.Core.Settings.SettingScope;

namespace PlateUpQoL.Core.Settings.Registry;

/// <summary>
/// F1 → Facilities › Conveyors (WP12, design §2 B). Pages "conveyors/…" land in facility/conveyors (SettingsLayout.ModuleSections);
/// the module switch general.module.conveyors is mirrored at the top of that section.
/// </summary>
[QolSettingsTable(50)]
public static class ConveyorsSettings
{
	/// <summary>The filter grid opens on the items of this run (menu, ingredients, providers and what they turn into); off = every item.</summary>
	public static BoolSetting RelevantOnly;

	public const string RelevantOnlyKey = "conveyors.filterGrid.relevantOnly";

	public static void Register()
	{
		RelevantOnly = Def.Bool(RelevantOnlyKey, true, "conveyors/grid", PerPlayer);
	}

	/// <summary>Unregistered = default on.</summary>
	public static bool RelevantOnlyOn => RelevantOnly == null || RelevantOnly.Value;
}
