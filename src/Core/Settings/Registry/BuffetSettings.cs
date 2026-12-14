using static PlateUpQoL.Core.Settings.SettingScope;

namespace PlateUpQoL.Core.Settings.Registry;

/// <summary>
/// F1 settings of the buffet override (WP18, design §2 K.4 with the user's K-U1..K-U6): Facilities › Buffet (the page lands there
/// through <see cref="SettingsLayout.ModuleSections"/>; the module switch general.module.buffet is mirrored at its top). All host:
/// the buffet runs in host ECS. K-U3 replaced the design's <c>buffet.plateRadius</c>: only plate stacks in the customer's room count.
/// </summary>
[QolSettingsTable(85)]
public static class BuffetSettings
{
	public const string PlatesPage = "buffet/plates";

	public const string CountersPage = "buffet/counters";

	public const string SelfCleaningKey = "buffet.selfCleaningStacks";

	public const string PlatterMaxKey = "buffet.platterMax";

	public const string RequireClearTableKey = "buffet.requireClearTable";

	public const string AlwaysInShopKey = "buffet.alwaysInShop";

	public const int PlatterMaxDefault = 3;

	public const int PlatterMaxMin = 3;

	public const int PlatterMaxMax = 8;

	/// <summary>Self-Cleaning Plate Stacks count as plate stacks (host, default on).</summary>
	public static BoolSetting SelfCleaningStacks;

	/// <summary>Portions a Buffet Platter holds (host, 3–8, vanilla 3).</summary>
	public static IntSetting PlatterMax;

	/// <summary>Tables next to a buffet must be cleared before new customers sit (vanilla Buffet lets them sit at dirty tables).</summary>
	public static BoolSetting RequireClearTable;

	/// <summary>The Buffet Counter is sold in the normal shop without the Christmas card (host, default off).</summary>
	public static BoolSetting AlwaysInShop;

	public static void Register()
	{
		SelfCleaningStacks = Def.Bool(SelfCleaningKey, true, PlatesPage, Host);
		PlatterMax = Def.Int(PlatterMaxKey, PlatterMaxDefault, PlatterMaxMin, PlatterMaxMax, CountersPage, Host);
		RequireClearTable = Def.Bool(RequireClearTableKey, true, CountersPage, Host);
		AlwaysInShop = Def.Bool(AlwaysInShopKey, false, CountersPage, Host);
	}

	// Unregistered (offline tools) = defaults.

	public static bool SelfCleaningOn => SelfCleaningStacks == null || SelfCleaningStacks.Value;

	public static int PlatterMaxNow => PlatterMax == null ? PlatterMaxDefault : PlatterMax.Value;

	public static bool RequireClearTableOn => RequireClearTable == null || RequireClearTable.Value;

	public static bool AlwaysInShopOn => AlwaysInShop != null && AlwaysInShop.Value;
}
