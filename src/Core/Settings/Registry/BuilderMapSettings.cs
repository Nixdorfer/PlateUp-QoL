using static PlateUpQoL.Core.Settings.SettingScope;

namespace PlateUpQoL.Core.Settings.Registry;

/// <summary>
/// WP09 (design §I, user U2 / U8): F8 merged-room floor and the lot size. Pages: "builder/editor" (Build › Layout editor F8) and
/// "builder/map" (Gameplay › Starting setup, SettingsLayout). All Host values: the host validates every applied layout and creates
/// the new restaurant. Read by Builder/RoomPartition (unify), Builder/Shape.MaxSize and Builder/StartPadding.
/// </summary>
[QolSettingsTable(15)]
public static class BuilderMapSettings
{
	public const string UnifyFloorKey = "builder.editor.unifyFloor";

	public const string MaxSizeKey = "builder.map.maxSize";

	public const string StartPaddingKey = "builder.map.startPadding";

	/// <summary>Choices of <see cref="MaxSize"/> (mirrors Builder/MapRules.MaxSizeChoices; 48 / 64 are experimental).</summary>
	public static readonly string[] MaxSizeChoices = { "30", "32", "48", "64" };

	/// <summary>Two or more rooms opened into one take the floor (and wallpaper / floor decor) of the largest one.</summary>
	public static BoolSetting UnifyFloor;

	/// <summary>Largest lot side in the F8 size panel (was the constant 30). 48 / 64 = experimental (vanilla room texture is 32×32).</summary>
	public static ChoiceSetting MaxSize;

	/// <summary>A new restaurant gets this many outdoor tiles on the left, right and back (street side unchanged), once, on its first night.</summary>
	public static IntSetting StartPadding;

	public static void Register()
	{
		UnifyFloor = Def.Bool(UnifyFloorKey, true, "builder/editor", Host, "builder.editor.enabled");
		MaxSize = Def.Choice(MaxSizeKey, "32", MaxSizeChoices, "builder/map", Host, legacy: "const:Shape.MaxSize=30");
		StartPadding = Def.Int(StartPaddingKey, 4, 0, 6, "builder/map", Host, step: 2, unit: "unit.tiles");
	}

	/// <summary>Unify is on (unregistered = default on).</summary>
	public static bool UnifyFloorOn => UnifyFloor == null || UnifyFloor.Value;

	/// <summary>Stored max-size choice ("32" when unregistered).</summary>
	public static string MaxSizeChoice => MaxSize?.Value ?? "32";

	public static int StartPaddingTiles => StartPadding?.Value ?? 4;
}
