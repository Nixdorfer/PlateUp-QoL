using static PlateUpQoL.Core.Settings.SettingScope;

namespace PlateUpQoL.Core.Settings.Registry;

/// <summary>
/// F1 → Facilities › Dining tables (WP06, design §2 D1). Pages "tables/…" land in facility/tables (SettingsLayout.ModuleSections);
/// the module switch general.module.tables is mirrored at the top of that section.
/// </summary>
[QolSettingsTable(60)]
public static class TablesSettings
{
	/// <summary>Tables join only with the same facing axis; a dropped table keeps the axis of its neighbours (Host).</summary>
	public static BoolSetting SameAxis;

	/// <summary>At night a thin line on every joinable table shows its axis (each player's own view).</summary>
	public static BoolSetting AxisOverlay;

	public const string SameAxisKey = "tables.merge.sameAxis";

	public const string AxisOverlayKey = "tables.axisOverlay";

	public static void Register()
	{
		SameAxis = Def.Bool(SameAxisKey, true, "tables/merge", Host);
		AxisOverlay = Def.Bool(AxisOverlayKey, true, "tables/merge", PerPlayer, requires: SameAxisKey);
	}

	/// <summary>The same-axis rule is on (unregistered = default on).</summary>
	public static bool SameAxisOn => SameAxis == null || SameAxis.Value;

	public static bool AxisOverlayOn => AxisOverlay == null || AxisOverlay.On;
}
