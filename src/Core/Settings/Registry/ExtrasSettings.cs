using static PlateUpQoL.Core.Settings.SettingScope;

namespace PlateUpQoL.Core.Settings.Registry;

/// <summary>
/// F1 settings of the conveniences module (WP05, design §2 A): yard sale (Gameplay › Conveniences), put it back (Character ›
/// Pointer &amp; interaction), counters (System › Interface). The pages are mapped in <see cref="SettingsLayout"/> (WP01);
/// the module switch general.module.extras is mirrored at the top of Gameplay › Conveniences.
/// </summary>
[QolSettingsTable(50)]
public static class ExtrasSettings
{
	public const string YardSaleKey = "extras.yardSale.enabled";

	public const string YardSalePercentKey = "extras.yardSale.percent";

	public const string PutBackKey = "extras.putBack.enabled";

	public const string CountSplitsKey = "extras.countUp.splits";

	public const string CountProvidersKey = "extras.countUp.providers";

	public const string CountBinsKey = "extras.countUp.bins";

	public const string HideInfiniteKey = "extras.countUp.hideInfinite";

	public const string ColorblindProvidersKey = "extras.countUp.colorblindProviders";

	/// <summary>Appliances left outside are sold at the start of the day instead of only binned (Host).</summary>
	public static BoolSetting YardSale;

	/// <summary>Sale price in percent of the purchase price (Host, 0–150, step 10, default 50).</summary>
	public static IntSetting YardSalePercent;

	/// <summary>Grab with a portion in the hand at its source puts it back (Host).</summary>
	public static BoolSetting PutBack;

	/// <summary>Portions left on splittable items (this machine only).</summary>
	public static BoolSetting CountSplits;

	/// <summary>Items left in limited supply boxes (this machine only).</summary>
	public static BoolSetting CountProviders;

	/// <summary>Space left in bins (this machine only).</summary>
	public static BoolSetting CountBins;

	/// <summary>No number on items with endless portions (this machine only).</summary>
	public static BoolSetting HideInfinite;

	/// <summary>Also count supply boxes that show a colour-blind label (number moved to the side; this machine only).</summary>
	public static BoolSetting ColorblindProviders;

	public const int DefaultPercent = 50;

	public static void Register()
	{
		YardSale = Def.Bool(YardSaleKey, true, "extras/yardSale", Host);
		YardSalePercent = Def.Int(YardSalePercentKey, DefaultPercent, 0, 150, "extras/yardSale", Host, YardSaleKey, step: 10, unit: "unit.percent");
		PutBack = Def.Bool(PutBackKey, true, "extras/putBack", Host);
		CountSplits = Def.Bool(CountSplitsKey, true, "extras/countUp", Local);
		CountProviders = Def.Bool(CountProvidersKey, true, "extras/countUp", Local);
		CountBins = Def.Bool(CountBinsKey, true, "extras/countUp", Local);
		HideInfinite = Def.Bool(HideInfiniteKey, false, "extras/countUp", Local, CountSplitsKey);
		ColorblindProviders = Def.Bool(ColorblindProvidersKey, false, "extras/countUp", Local, CountProvidersKey);
	}

	// Unregistered (offline tools) = defaults.

	public static bool YardSaleOn => YardSale == null || YardSale.Value;

	public static int Percent => YardSalePercent == null ? DefaultPercent : YardSalePercent.Value;

	public static bool PutBackOn => PutBack == null || PutBack.Value;

	public static bool CountSplitsOn => CountSplits == null || CountSplits.Value;

	public static bool CountProvidersOn => CountProviders == null || CountProviders.Value;

	public static bool CountBinsOn => CountBins == null || CountBins.Value;

	public static bool HideInfiniteOn => HideInfinite != null && HideInfinite.On;

	public static bool ColorblindProvidersOn => ColorblindProviders != null && ColorblindProviders.On;
}
