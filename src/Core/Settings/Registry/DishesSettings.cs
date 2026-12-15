using static PlateUpQoL.Core.Settings.SettingScope;

namespace PlateUpQoL.Core.Settings.Registry;

/// <summary>
/// F1 → Facilities › Dishwashing (WP19, design §2.K.4 + user K-U4). Pages "dishes/…" land in facility/dishes
/// (SettingsLayout.ModuleSections); the module switch general.module.dishes is mirrored at the top of that section.
/// All host settings: the cabinet systems run on the host only.
/// </summary>
[QolSettingsTable(90)]
public static class DishesSettings
{
	/// <summary>Wash speed of the Dish Cabinet: duration = vanilla Dish Washer duration ÷ speed (K-U4; 1 = vanilla).</summary>
	public static FloatSetting Speed;

	/// <summary>A cabinet with 8 dirty plates starts by itself.</summary>
	public static BoolSetting AutoStart;

	/// <summary>Clean plates go one by one to a plate stack next to the cabinet.</summary>
	public static BoolSetting AutoUnload;

	public const string SpeedKey = "dishes.cabinet.speed";

	public const string AutoStartKey = "dishes.cabinet.autoStartWhenFull";

	public const string AutoUnloadKey = "dishes.cabinet.autoUnload";

	public const string Page = "dishes/cabinet";

	/// <summary>K-U4 range (pure copies of DishCabinetRules.Speed*: this table is also compiled into tests/Core/SettingsTests).</summary>
	public const float SpeedMin = 0.5f;

	public const float SpeedMax = 5f;

	public const float SpeedStep = 0.25f;

	public const float SpeedDefault = 1f;

	public static void Register()
	{
		Speed = Def.Float(SpeedKey, SpeedDefault, SpeedMin, SpeedMax, SpeedStep, Page, Host, unit: "unit.times");
		AutoStart = Def.Bool(AutoStartKey, true, Page, Host);
		AutoUnload = Def.Bool(AutoUnloadKey, true, Page, Host);
	}

	/// <summary>Speed in effect (unregistered = default 1 = vanilla duration).</summary>
	public static float SpeedNow => Speed == null ? SpeedDefault : Speed.Value;

	public static bool AutoStartOn => AutoStart == null || AutoStart.Value;

	public static bool AutoUnloadOn => AutoUnload == null || AutoUnload.Value;
}
