using static PlateUpQoL.Core.Settings.SettingScope;

namespace PlateUpQoL.Core.Settings.Registry;

/// <summary>
/// F1 → Facilities › Edge Riders (WP15, design §2 G): pages "takeout/…" land in facility/takeout (SettingsLayout.ModuleSections); the module
/// switch general.module.takeout is mirrored at the top of that section. Order rules and the shelf price are the host's; the order
/// bubbles above the shelves are each player's own view.
/// </summary>
[QolSettingsTable(70)]
public static class TakeoutSettings
{
	/// <summary>Takeout orders per day = dine-in groups of the day × this.</summary>
	public static FloatSetting Rate;

	/// <summary>Seconds a rider waits for the dish.</summary>
	public static IntSetting PatienceSec;

	/// <summary>Shop price of the shelf (coins).</summary>
	public static IntSetting Price;

	/// <summary>Order bubbles (dish + patience bar) above each shelf (per player).</summary>
	public static BoolSetting Bubbles;

	public const string RateKey = "takeout.rate";

	public const string PatienceKey = "takeout.patienceSec";

	public const string PriceKey = "takeout.price";

	public const string BubblesKey = "takeout.bubbles";

	public static void Register()
	{
		Rate = Def.Float(RateKey, 0.25f, 0f, 2f, 0.05f, "takeout/orders", Host, unit: "unit.times");
		PatienceSec = Def.Int(PatienceKey, 90, 30, 300, "takeout/orders", Host, step: 10, unit: "unit.seconds");
		Price = Def.Int(PriceKey, 80, 0, 500, "takeout/orders", Host, step: 10, unit: "unit.coins");
		Bubbles = Def.Bool(BubblesKey, true, "takeout/view", PerPlayer);
	}

	public static float RateValue => Rate?.Value ?? 0.25f;

	public static float PatienceValue => PatienceSec?.Value ?? 90;

	public static int PriceValue => Price?.Value ?? 80;

	public static bool BubblesOn => Bubbles == null || Bubbles.On;
}
