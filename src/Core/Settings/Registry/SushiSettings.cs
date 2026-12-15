using static PlateUpQoL.Core.Settings.SettingScope;

namespace PlateUpQoL.Core.Settings.Registry;

/// <summary>
/// F1 → Facilities › Conveyor sushi (batch 3 WP14, design §H). Pages "sushi/…" land in facility/sushi; the module switch
/// general.module.sushi is mirrored at the top of that section. All Host: the host runs the belt and charges for it.
/// </summary>
[QolSettingsTable(70)]
public static class SushiSettings
{
	public const string SlowSpeedKey = "sushi.belt.slowSpeed";

	public const string FastMulKey = "sushi.belt.fastMul";

	public const string PriceSlowKey = "sushi.price.slow";

	public const string PriceFastKey = "sushi.price.fast";

	/// <summary>Slow belt speed in tiles per second (design default 0.5).</summary>
	public static FloatSetting SlowSpeed;

	/// <summary>Fast belt = slow x this (design default 1.5).</summary>
	public static FloatSetting FastMul;

	/// <summary>Coins per slow tile lane (charged only while the Builder charges for construction).</summary>
	public static IntSetting PriceSlow;

	/// <summary>Coins per fast tile lane; upgrading slow → fast costs the difference, downgrading refunds it.</summary>
	public static IntSetting PriceFast;

	public static void Register()
	{
		SlowSpeed = Def.Float(SlowSpeedKey, 0.5f, 0.25f, 2f, 0.25f, "sushi/belt", Host, unit: "unit.tilesPerSecond");
		FastMul = Def.Float(FastMulKey, 1.5f, 1f, 3f, 0.25f, "sushi/belt", Host, unit: "unit.times");
		PriceSlow = Def.Int(PriceSlowKey, 10, 0, 100, "sushi/price", Host, step: 5, unit: "unit.coins");
		PriceFast = Def.Int(PriceFastKey, 20, 0, 200, "sushi/price", Host, step: 5, unit: "unit.coins");
	}

	public static float SlowSpeedValue => SlowSpeed == null ? 0.5f : SlowSpeed.Value;

	public static float FastMulValue => FastMul == null ? 1.5f : FastMul.Value;

	public static int PriceSlowValue => PriceSlow == null ? 10 : PriceSlow.Value;

	public static int PriceFastValue => PriceFast == null ? 20 : PriceFast.Value;
}
