using static PlateUpQoL.Core.Settings.SettingScope;

namespace PlateUpQoL.Core.Settings.Registry;

/// <summary>
/// F1 → Picker (old Dory's Appliance Picker, origin/main dd2198c: free-buy-2 + door-stack merged).
/// PS = PreferenceSystem key of "dory.plateup.appliancepicker" (NativeMenu.cs), PP = PlayerPrefs.
/// Lists live in picker.json (<see cref="DataFile"/>), not in settings.json.
/// </summary>
public static class PickerSettings
{
	/// <summary>Side file of the lists: { "favourites": [ids], "loadout": "id:count,...,bp:id,orig:0" }.</summary>
	public const string DataFile = "picker.json";

	/// <summary>picker.json.</summary>
	public static readonly QolDataFile Data = new QolDataFile(DataFile);

	/// <summary>Was PP "dory.plateup.appliancepicker.favourites" (ApplianceRegistry).</summary>
	public const string DataFavourites = "favourites";

	/// <summary>Was PP "dory.plateup.appliancepicker.startloadout" (StartingLoadout, LoadoutList text form; host's list applies).</summary>
	public const string DataLoadout = "loadout";

	// ---- picker/window (F6)
	/// <summary>NEW: F6 window available.</summary>
	public static BoolSetting Window;



	public static SettingAction ClearFavourites;

	// ---- picker/spawn
	/// <summary>PS spawnAtOriginalPrice (the window's price button writes it); sent with each F6 spawn request.</summary>
	public static BoolSetting OriginalPrice;

	/// <summary>NEW switch over door-stack: when door area and inside are full, stack on door-front tiles (round-robin) instead of the old fallback.</summary>
	public static BoolSetting DoorStack;

	/// <summary>NEW: spawn notification toasts (SpawnToast).</summary>
	public static BoolSetting SpawnToasts;

	// ---- picker/deleter (Home / Delete)
	/// <summary>PS deleterEnabled.</summary>
	public static BoolSetting Deleter;

	/// <summary>PS deleterRefund; sent with the trash request.</summary>
	public static BoolSetting DeleterRefund;

	/// <summary>NEW: TrashZone.ZoneTiles (3); odd sizes 1 / 3 / 5.</summary>
	public static IntSetting DeleterSize;

	// ---- picker/loadout (starting loadout, host)
	/// <summary>NEW: starting loadout applied at a new run (ProvideStartingLoadout).</summary>
	public static BoolSetting Loadout;

	/// <summary>
	/// The game's own starting furniture at a new run (was only the "orig:0" token of picker.json's loadout, edited in F6).
	/// Default off (user 2026-12-14). Host value; StartingLoadout keeps the loadout's switch equal to it both ways.
	/// </summary>
	public static BoolSetting OriginalFurniture;

	/// <summary>
	/// Starting loadout blueprints cost the original price (user 2026-12-14: "no original furniture, original-price
	/// blueprints"); with original furniture off the removed counters / tables / kitchen set also come as such
	/// blueprints. Off = free (the earlier decision). Host value.
	/// </summary>
	public static BoolSetting LoadoutPaid;


	/// <summary>NEW: LoadoutList.MaxPerEntry (20).</summary>
	public static IntSetting LoadoutMaxPerEntry;

	/// <summary>NEW: LoadoutList.MaxTotal (100).</summary>
	public static IntSetting LoadoutMaxTotal;

	// ---- picker/nightShop (free buy)
	/// <summary>PS nightShopMode ("Random" / "FreePurchase" → random / freePurchase). Host value.</summary>
	public static ChoiceSetting NightShopMode;

	/// <summary>NEW: FreeBuyCart.MaxPerItem (20).</summary>
	public static IntSetting NightShopMaxPerItem;

	/// <summary>NEW: FreeBuyCart.MaxTotal (60).</summary>
	public static IntSetting NightShopMaxTotal;

	/// <summary>
	/// Batch 3 C2: the blueprint desk's night letter costs half (rounded up; duplicator copies too) on nights the shop
	/// window replaces the roll (free purchase, renovation shop). Host.
	/// </summary>
	public static BoolSetting NightShopDeskHalfPrice;

	// ---- picker/renovation (batch 3 E1)
	public const string RenovationVanilla = "vanilla";

	public const string RenovationShop = "shop";

	/// <summary>
	/// Every 5th night: "shop" = the night shop window sells wallpapers, floors and decoration furniture (no vanilla
	/// roll, no random rolls inside; the other nights no longer sell decorations); "vanilla" = the earlier behaviour. Host.
	/// </summary>
	public static ChoiceSetting RenovationMode;

	/// <summary>Wallpapers / floors in the renovation shop cost nothing (off: 30 each with the shop discounts, paid when they arrive). Host.</summary>
	public static BoolSetting RenovationDecorFree;



	internal static void Register()
	{
		Window = Def.Bool("picker.window.enabled", true, "picker/window");
		ClearFavourites = Def.Action("picker.clearFavourites", "picker/window", confirm: true);

		OriginalPrice = Def.Bool("picker.spawn.originalPrice", false, "picker/spawn", PerPlayer, legacy: "PS:spawnAtOriginalPrice");
		DoorStack = Def.Bool("picker.spawn.doorStack", true, "picker/spawn", Host);
		SpawnToasts = Def.Bool("picker.spawn.toasts", true, "picker/spawn");

		Deleter = Def.Bool("picker.deleter.enabled", false, "picker/deleter", Local, legacy: "PS:deleterEnabled");
		DeleterRefund = Def.Bool("picker.deleter.refund", true, "picker/deleter", PerPlayer, "picker.deleter.enabled", "PS:deleterRefund");
		DeleterSize = Def.Int("picker.deleter.size", 3, 1, 5, "picker/deleter", PerPlayer, "picker.deleter.enabled", "const:TrashZone.ZoneTiles", step: 2, unit: "unit.tiles");

		Loadout = Def.Bool("picker.loadout.enabled", true, "picker/loadout", Host);
		OriginalFurniture = Def.Bool("picker.loadout.originalFurniture", false, "picker/loadout", Host, "picker.loadout.enabled", legacy: "picker.json loadout orig:0");
		LoadoutPaid = Def.Bool("picker.loadout.paidBlueprints", true, "picker/loadout", Host, "picker.loadout.enabled");
		LoadoutMaxPerEntry = Def.Int("picker.loadout.maxPerEntry", 20, 1, 50, "picker/loadout", Host, "picker.loadout.enabled", "const:LoadoutList.MaxPerEntry");
		LoadoutMaxTotal = Def.Int("picker.loadout.maxTotal", 100, 10, 300, "picker/loadout", Host, "picker.loadout.enabled", "const:LoadoutList.MaxTotal", step: 10);

		NightShopMode = Def.Choice("picker.nightShop.mode", "random", new[] { "random", "freePurchase" }, "picker/nightShop", Host, legacy: "PS:nightShopMode");
		NightShopMaxPerItem = Def.Int("picker.nightShop.maxPerItem", 20, 1, 99, "picker/nightShop", Host, legacy: "const:FreeBuyCart.MaxPerItem");
		NightShopMaxTotal = Def.Int("picker.nightShop.maxTotal", 60, 5, 300, "picker/nightShop", Host, legacy: "const:FreeBuyCart.MaxTotal", step: 5);
		NightShopDeskHalfPrice = Def.Bool("picker.nightShop.deskHalfPrice", true, "picker/nightShop", Host);

		RenovationMode = Def.Choice("picker.renovation.mode", RenovationShop, new[] { RenovationVanilla, RenovationShop }, "picker/renovation", Host);
		RenovationDecorFree = Def.Bool("picker.renovation.decorFree", true, "picker/renovation", Host, "picker.renovation.mode=" + RenovationShop);
	}
}
