namespace PlateUpQoL.Core.L10n;

/// <summary>
/// WP13 texts: the top order bar (the F1 rows orderHud.enabled / orderHud.maxCells are WP01 presets in QolText.Facility.cs).
/// Contract shape <c>Def(key, en, zhHans, de)</c> (WP02).
/// </summary>
public static partial class QolText
{
	private static void AddOrderHud()
	{
		// Short tags at the bottom of a cell (a cell is about 45 px wide at 720p: keep them to a word).
		Def("hud.orders.takeout", "Takeout", "外卖", "Liefer.");
		Def("hud.orders.extra", "Extra", "加料", "Extra");
	}
}
