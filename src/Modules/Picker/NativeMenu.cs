using PlateUpQoL.Picker.Logic;
using PlateUpQoL.Picker.Net;
using S = PlateUpQoL.Core.Settings.Registry.PickerSettings;

namespace PlateUpQoL.Picker;

/// <summary>
/// The Picker's options, now read from the Core settings registry (F1 → Appliances; WP-4b). The old
/// PreferenceSystem pause menu (and its appliance lists) is gone; this class keeps the old API so the
/// window, the systems and the self-test are unchanged. Everything is read live (hot, decision 7).
/// </summary>
public static class NativeMenu
{
	/// <summary>Kept for the old callers: there is nothing to build any more.</summary>
	public static bool IsBuilt => true;

	/// <summary>Old pause-menu texts (always 0 now: the F1 sheet translates itself).</summary>
	internal static int UntrackedTexts => 0;

	internal static int TrackedTexts => 1;

	internal static int StaleTexts() => 0;

	public static void Build()
	{
	}

	public static void SyncLanguage()
	{
	}

	/// <summary>Deleter (Home / Delete) switched on for this player.</summary>
	public static bool IsDeleterEnabled => S.Deleter?.On ?? false;

	public static bool IsRefundEnabled => S.DeleterRefund?.Value ?? true;

	public static bool SpawnAtOriginalPrice => S.OriginalPrice?.Value ?? false;

	/// <summary>Where the night's blueprints come from (only the host's setting is used; module off = vanilla random).</summary>
	public static NightShopMode NightShop => S.NightShopMode != null && S.NightShopMode.Applies && S.NightShopMode.Value == "freePurchase" ? NightShopMode.FreePurchase : NightShopMode.Random;

	/// <summary>Spawns the blueprint (or wallpaper / floor) at the front door, free or at its original price; clients ask the host.</summary>
	internal static SpawnService.Outcome Spawn(PickerEntry entry)
	{
		return SpawnService.Spawn(entry, SpawnAtOriginalPrice, out var _);
	}

	/// <summary>Changes the night blueprints option (self-test).</summary>
	internal static void SetNightShop(NightShopMode mode)
	{
		S.NightShopMode?.Set(mode == NightShopMode.FreePurchase ? "freePurchase" : "random");
	}

	/// <summary>Changes the Free / Original Price option (the window's price button).</summary>
	internal static void SetSpawnAtOriginalPrice(bool value)
	{
		S.OriginalPrice?.Set(value);
	}
}
