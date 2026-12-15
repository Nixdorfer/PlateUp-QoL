using System;
using System.Collections.Generic;
using System.Linq;
using PlateUpQoL.Picker.Logic;
using PlateUpQoL.Picker.Net;
using HarmonyLib;
using Kitchen;
using Kitchen.ShopBuilder;
using KitchenData;
using KitchenMods;
using Unity.Collections;
using Unity.Entities;
using UnityEngine;

namespace PlateUpQoL.Picker.FreeBuy;

/// <summary>One blueprint the night shop offers.</summary>
public sealed class FreeBuyItem
{
	public int Id;

	public Appliance Appliance;

	/// <summary>The picker's entry (category, search), or null for an item the picker does not list (pure cosmetics).</summary>
	public PickerEntry Entry;

	public string Name;

	public string CategoryKey;

	/// <summary>Appliance.PurchaseCost.</summary>
	public int BasePrice;

	/// <summary>The letter's price with tonight's discounts (what the blueprint costs when it is bought).</summary>
	public int Price;

	/// <summary>A wallpaper / floor roll of the renovation shop (then <see cref="Appliance" /> is null).</summary>
	public Decor Decor;
}

/// <summary>
/// Host side of the free-purchase night shop (see the README):
/// <list type="bullet">
/// <item>The vanilla night roll is Kitchen.CreateShopRequests: on the first frame of a night (SIsNightFirstUpdate,
/// not on a restarted / loaded day) it creates the night's CNewShop requests (staples + normal blueprints, every 5th
/// night decorations + special-event items) and 6 CNewDecorShop (wallpapers / floors), which HandleNewShop turns into
/// the letters at the door. In free-purchase mode that update is skipped after a day ended (day &gt;= 1, not the new
/// restaurant's first frame); the wallpaper / floor rolls of every 5th night are still requested (they are free and
/// not blueprints, the shop window cannot sell them). Other blueprint sources keep working: cards (extra / first-day
/// shop, starting blueprints), the reroll and blueprint desks, Halloween treats, CGrantsExtraBlueprint. The run's
/// first night (day 0) is untouched.</item>
/// <item>The catalog is the live shop options (CShopBuilderOption after the game's shop filters) that this roll could
/// offer, without upgraded items, intersected with the "shop" part of the mod's blueprint pool.</item>
/// <item>When everyone is ready, ordinary blueprint letters (PostHelpers.CreateBlueprintLetter) are created with the
/// vanilla price rules of HandleNewShop (shop discounts, random prices card, red envelopes) at the door (SpawnPlacer).
/// Opening them gives blueprints that are bought with the restaurant's money as usual.</item>
/// </list>
/// The roll only runs in the host's world, so the host's option decides (see FreeBuyNet for the shared cart).
/// </summary>
public static class FreeBuyShop
{
	/// <summary>Nights whose vanilla roll was skipped (self-test).</summary>
	public static int SuppressedRolls { get; private set; }

	/// <summary>The day of the last skipped roll, -1 when none.</summary>
	public static int LastSuppressedDay { get; private set; } = -1;

	/// <summary>A night whose roll was skipped and whose shop session has not been started yet (-1: none).</summary>
	public static int PendingDay { get; internal set; } = -1;

	/// <summary>Letters created by the last finished session (self-test).</summary>
	internal static List<Entity> LastEntities { get; private set; } = new List<Entity>();

	internal static List<SpawnPlacer.Spot> LastSpots { get; private set; } = new List<SpawnPlacer.Spot>();

	/// <summary>Appliance of each letter in <see cref="LastEntities" />.</summary>
	internal static List<int> LastIds { get; private set; } = new List<int>();

	/// <summary>Each letter as it was created (the self-test checks it even when a mod opens the letters at once).</summary>
	internal static List<CLetterBlueprint> LastLetters { get; private set; } = new List<CLetterBlueprint>();

	/// <summary>Price passed as forcePrice per letter (-1: the appliance's own price; random prices card).</summary>
	internal static List<int> LastForcedPrices { get; private set; } = new List<int>();

	/// <summary>Price multiplier of the last finished session (self-test).</summary>
	internal static float LastMultiplier { get; private set; } = 1f;

	/// <summary>Shop requests (CNewShop) the vanilla roll created since start (self-test).</summary>
	internal static int VanillaRequests;

	internal static int SeenRequests;

	/// <summary>Self-test: the mode the host uses regardless of the option (null: the option).</summary>
	internal static NightShopMode? TestMode;

	public static NightShopMode Mode => TestMode ?? NativeMenu.NightShop;

	/// <summary>Self-test: the renovation shop switch regardless of the setting (null: the setting).</summary>
	internal static bool? TestRenovationShop;

	/// <summary>Host setting picker.renovation.mode = shop (batch 3 E1): the renovation night opens the renovation shop.</summary>
	public static bool RenovationShop => TestRenovationShop ?? (Core.Settings.Registry.PickerSettings.RenovationMode != null && Core.Settings.Registry.PickerSettings.RenovationMode.Applies && Core.Settings.Registry.PickerSettings.RenovationMode.Value == Core.Settings.Registry.PickerSettings.RenovationShop);

	/// <summary>Host setting picker.renovation.decorFree: wallpapers / floors cost nothing in the renovation shop (greyed out = the default, free).</summary>
	public static bool DecorFree => Core.Settings.Registry.PickerSettings.RenovationDecorFree == null || !Core.Settings.Registry.PickerSettings.RenovationDecorFree.Applies || Core.Settings.Registry.PickerSettings.RenovationDecorFree.Value;

	/// <summary>Tonight opens the shop window (free purchase, or the renovation shop's night).</summary>
	public static bool ShopOpens(int day)
	{
		return FreeBuyRules.ShopOpens(Mode, day, RenovationShop);
	}

	/// <summary>Wallpaper / floor rolls the last finished session delivered, and the coins they cost (self-test).</summary>
	internal static List<int> LastDecorIds { get; private set; } = new List<int>();

	internal static int LastDecorSpent { get; private set; }

	/// <summary>Paid wallpaper / floor rolls the coins did not cover in the last finished session (self-test).</summary>
	internal static int LastDecorUnpaid { get; private set; }

	/// <summary>The last suppressed night's decision (self-test).</summary>
	internal static RollDecision LastRollDecision { get; private set; }

	/// <summary>Called by the CreateShopRequests prefix. True: skip the vanilla roll.</summary>
	internal static bool ShouldSuppress(EntityManager em)
	{
		if (Mode != NightShopMode.FreePurchase && !RenovationShop)
		{
			return false;
		}
		// Not the night's first frame: the game only grants a pending first-day shop (card) here, left alone.
		// A restarted / loaded day has no roll in vanilla either. The new restaurant's first frame is the run start.
		if (!HasAny(em, typeof(SIsNightFirstUpdate)) || HasAny(em, typeof(SIsRestartedDay)) || HasAny(em, typeof(CreateNewKitchen.SKitchenFirstFrame)))
		{
			return false;
		}
		int day = DayOf(em);
		RollDecision decision = FreeBuyRules.Roll(Mode, day, RenovationShop);
		if (decision == RollDecision.Vanilla)
		{
			return false;
		}
		if (decision == RollDecision.SkipKeepDecorRolls)
		{
			// Free purchase without the renovation shop: the wallpaper / floor rolls of a decoration night stay
			// (CreateShopRequests.AddDecorShop). With the renovation shop they are sold in the shop instead.
			for (int i = 0; i < 6; i++)
			{
				em.CreateEntity(typeof(CNewDecorShop));
			}
		}
		SuppressedRolls++;
		LastSuppressedDay = day;
		LastRollDecision = decision;
		PendingDay = day;
		Debug.Log("[Dory's Appliance Picker] Night " + day + " roll skipped (" + decision + (FreeBuyRules.IsRenovationNight(day) && RenovationShop ? ", renovation shop" : "") + "), the night shop opens for every player");
		return true;
	}

	internal static bool HasAny(EntityManager em, Type type)
	{
		using EntityQuery query = em.CreateEntityQuery(type);
		return !query.IsEmptyIgnoreFilter;
	}

	internal static int DayOf(EntityManager em)
	{
		using EntityQuery query = em.CreateEntityQuery(typeof(SDay));
		if (query.CalculateEntityCount() != 1)
		{
			return 0;
		}
		return query.GetSingleton<SDay>().Day;
	}

	/// <summary>Tonight's catalog of a normal night from the host world's live shop options (empty when there are none).</summary>
	public static List<FreeBuyItem> BuildCatalog(EntityManager em)
	{
		return BuildCatalog(em, FreeBuyKind.Normal);
	}

	/// <summary>
	/// Tonight's catalog: normal night = staples + default blueprints (with the renovation shop on, nothing with the
	/// Decoration tag and no pure cosmetics); renovation shop = the decoration / special event blueprints plus every
	/// visible wallpaper and floor (free, or PriceTier.DecoCheap with the "free" setting off).
	/// </summary>
	public static List<FreeBuyItem> BuildCatalog(EntityManager em, FreeBuyKind kind)
	{
		List<ShopOptionFacts> options = ReadOptions(em);
		if (!ApplianceRegistry.IsReady)
		{
			ApplianceRegistry.Build();
		}
		Dictionary<int, string> pool = ApplianceRegistry.Pool;
		float multiplier = PriceMultiplier(em, out _, out _);
		bool renovationShop = RenovationShop || kind == FreeBuyKind.Renovation;
		List<int> ids = FreeBuyRules.Catalog(options, kind, renovationShop, (int id) => FreeBuyRules.IsShopPoolEntry(pool, id), (int id) => IsAllowed(id, kind, renovationShop));
		List<string> order = CategoryOrder();
		List<FreeBuyItem> items = new List<FreeBuyItem>();
		foreach (int id in ids)
		{
			FreeBuyItem item = Describe(id, multiplier);
			if (item != null)
			{
				items.Add(item);
			}
		}
		if (kind == FreeBuyKind.Renovation)
		{
			bool free = DecorFree;
			foreach (Decor decor in ApplianceRegistry.Decors)
			{
				FreeBuyItem item = Describe(decor.ID, multiplier);
				if (item != null)
				{
					item.Price = FreeBuyRules.DecorPrice(free, multiplier);
					items.Add(item);
				}
			}
		}
		return items.OrderBy((FreeBuyItem i) => CategoryIndex(order, i.CategoryKey)).ThenBy((FreeBuyItem i) => i.Name, StringComparer.CurrentCultureIgnoreCase).ToList();
	}

	/// <summary>Category key of a wallpaper roll in the night shop (renovation shop).</summary>
	public const string WallpaperCategory = "Wallpaper";

	/// <summary>Category key of a floor roll in the night shop (renovation shop).</summary>
	public const string FloorCategory = "Floor";

	/// <summary>The F6 picker's categories, then wallpapers and floors (renovation shop).</summary>
	public static List<string> CategoryOrder()
	{
		List<string> order = PickerCategories.Build(includeAllAndFavourites: false).Select((SidebarCategory c) => c.Key).ToList();
		order.Add(WallpaperCategory);
		order.Add(FloorCategory);
		return order;
	}

	/// <summary>A wallpaper / floor of the game data (null when <paramref name="id" /> is none).</summary>
	public static Decor DecorOf(int id)
	{
		return (GameData.Main != null && GameData.Main.TryGet<Decor>(id, out var decor, warn_if_fail: false)) ? decor : null;
	}

	/// <summary>Name, category and prices of one appliance or wallpaper / floor (null when the game data has neither).</summary>
	public static FreeBuyItem Describe(int id, float multiplier)
	{
		if (!GameData.Main.TryGet<Appliance>(id, out var appliance, warn_if_fail: false))
		{
			Decor decor = DecorOf(id);
			if (decor == null)
			{
				return null;
			}
			PickerEntry decorEntry = ApplianceRegistry.GetEntry(id);
			return new FreeBuyItem
			{
				Id = id,
				Decor = decor,
				Entry = decorEntry,
				Name = (decorEntry != null) ? ApplianceRegistry.GetDisplayName(decorEntry) : id.ToString(),
				CategoryKey = (decor.Type == LayoutMaterialType.Floor) ? FloorCategory : WallpaperCategory,
				BasePrice = DecorFree ? 0 : FreeBuyRules.DecorBasePrice,
				Price = FreeBuyRules.DecorPrice(DecorFree, multiplier)
			};
		}
		PickerEntry entry = ApplianceRegistry.GetEntry(id);
		return new FreeBuyItem
		{
			Id = id,
			Appliance = appliance,
			Entry = entry,
			Name = (entry != null) ? ApplianceRegistry.GetDisplayName(entry) : ApplianceRegistry.GetDisplayName(appliance),
			CategoryKey = entry?.CategoryKey ?? "OtherDecor",
			BasePrice = appliance.PurchaseCost,
			Price = FreeBuyRules.LetterPrice(appliance.PurchaseCost, multiplier)
		};
	}

	private static int CategoryIndex(List<string> order, string key)
	{
		int index = order.IndexOf(key);
		return index < 0 ? order.Count : index;
	}

	/// <summary>
	/// Nothing the picker hides as junk / scenery. Pure cosmetics are allowed where the roll offers them (decoration
	/// nights; every night without the renovation shop, the earlier catalog).
	/// </summary>
	private static bool IsAllowed(int id, FreeBuyKind kind, bool renovationShop)
	{
		if (!GameData.Main.TryGet<Appliance>(id, out var appliance, warn_if_fail: false))
		{
			return false;
		}
		string reason = CatalogRules.HiddenReason(ApplianceRegistry.FactsOf(appliance, ApplianceRegistry.Pool.Keys));
		return FreeBuyRules.AllowsHiddenReason(reason, kind, renovationShop);
	}

	public static List<ShopOptionFacts> ReadOptions(EntityManager em)
	{
		List<ShopOptionFacts> list = new List<ShopOptionFacts>();
		using EntityQuery query = em.CreateEntityQuery(typeof(CShopBuilderOption));
		using NativeArray<CShopBuilderOption> options = query.ToComponentDataArray<CShopBuilderOption>(Allocator.Temp);
		foreach (CShopBuilderOption option in options)
		{
			list.Add(new ShopOptionFacts
			{
				Appliance = option.Appliance,
				Tags = (int)option.Tags,
				IsRemoved = option.IsRemoved,
				SellAsUpgrade = option.SellAsUpgrade,
				Staple = (int)option.Staple
			});
		}
		return list;
	}

	/// <summary>HandleNewShop's price rules for tonight: discount multiplier, random prices (card), red envelopes.</summary>
	public static float PriceMultiplier(EntityManager em, out bool randomPrices, out bool redEnvelopes)
	{
		List<float> discounts = new List<float>();
		using (EntityQuery query = em.CreateEntityQuery(typeof(CGrantsShopDiscount)))
		{
			using NativeArray<CGrantsShopDiscount> list = query.ToComponentDataArray<CGrantsShopDiscount>(Allocator.Temp);
			foreach (CGrantsShopDiscount d in list)
			{
				discounts.Add(d.Amount);
			}
		}
		randomPrices = HasAny(em, typeof(CRandomiseShopPrices));
		redEnvelopes = false;
		using (EntityQuery status = em.CreateEntityQuery(typeof(SGlobalStatusList)))
		{
			if (status.CalculateEntityCount() == 1)
			{
				redEnvelopes = status.GetSingleton<SGlobalStatusList>().Has(RestaurantStatus.JanuaryRedEnvelopes);
			}
		}
		return FreeBuyRules.PriceMultiplier(discounts, redEnvelopes);
	}

	/// <summary>HandleNewShop.RandomPrice (the random shop prices card).</summary>
	private static int RandomPrice()
	{
		int tier = 0;
		for (int i = 0; i < 5 && !(UnityEngine.Random.value < 0.1f * (float)(i + 1)); i++)
		{
			tier++;
		}
		return Appliance.GetPrice((PriceTier)tier);
	}

	/// <summary>
	/// Host: one blueprint letter per copy (<paramref name="letters" />, grouped by blueprint) at the door (then
	/// inside, see SpawnPlacer), priced like the game's own shop letters; a toast for every player. Returns the number
	/// of letters created.
	/// </summary>
	public static int SpawnLetters(World world, List<int> letters)
	{
		LastEntities = new List<Entity>();
		LastSpots = new List<SpawnPlacer.Spot>();
		LastIds = new List<int>();
		LastLetters = new List<CLetterBlueprint>();
		LastForcedPrices = new List<int>();
		LastDecorIds = new List<int>();
		LastDecorSpent = 0;
		LastDecorUnpaid = 0;
		if (letters == null || letters.Count == 0)
		{
			return 0;
		}
		if (!PickerNet.Simulates(world))
		{
			throw new InvalidOperationException("no host world");
		}
		EntityManager em = world.EntityManager;
		float multiplier = PriceMultiplier(em, out var randomPrices, out var red);
		LastMultiplier = multiplier;
		// Wallpaper / floor rolls (renovation shop): free, or charged from the coins now while they last.
		letters = PayDecors(em, letters, multiplier);
		List<SpawnPlacer.Spot> spots = SpawnService.Place(world, letters.Count, PlayerUpdatePatch.LocalPlayerPosition);
		Dictionary<int, List<Placement>> kinds = new Dictionary<int, List<Placement>>();
		List<int> order = new List<int>();
		for (int i = 0; i < letters.Count && i < spots.Count; i++)
		{
			int id = letters[i];
			Decor decor = DecorOf(id);
			if (decor != null)
			{
				// Same components as the vanilla roll's roll inside, without CShopEntity: kept until it is used.
				LastEntities.Add(SpawnService.SpawnDecor(em, decor, spots[i].Position));
				LastLetters.Add(default(CLetterBlueprint));
				LastForcedPrices.Add(-1);
				LastDecorIds.Add(id);
			}
			else
			{
				int forcePrice = randomPrices ? RandomPrice() : (-1);
				Entity letter = PostHelpers.CreateBlueprintLetter(em, spots[i].Position, id, multiplier, forcePrice, red);
				LastEntities.Add(letter);
				LastLetters.Add(em.HasComponent<CLetterBlueprint>(letter) ? em.GetComponentData<CLetterBlueprint>(letter) : default(CLetterBlueprint));
				LastForcedPrices.Add(forcePrice);
			}
			LastSpots.Add(spots[i]);
			LastIds.Add(id);
			if (!kinds.TryGetValue(id, out var list))
			{
				kinds[id] = list = new List<Placement>();
				order.Add(id);
			}
			list.Add(spots[i].Kind);
		}
		foreach (int id in order)
		{
			SpawnService.Announce(id, kinds[id]);
		}
		Debug.Log("[Dory's Appliance Picker] Night shop: " + (LastEntities.Count - LastDecorIds.Count) + " blueprint letter(s) and " + LastDecorIds.Count + " wallpaper / floor roll(s) at the door (price x" + multiplier.ToString("0.###") + (randomPrices ? ", random prices" : "") + (LastDecorSpent > 0 ? ", rolls paid " + LastDecorSpent : "") + (LastDecorUnpaid > 0 ? ", " + LastDecorUnpaid + " roll(s) not affordable" : "") + ")");
		return LastEntities.Count;
	}

	/// <summary>
	/// The cart's copies with the paid wallpaper / floor rolls the coins do not cover left out (in cart order); the
	/// covered ones are charged from SMoney now. Free rolls (the default) and blueprints pass unchanged.
	/// </summary>
	private static List<int> PayDecors(EntityManager em, List<int> letters, float multiplier)
	{
		if (DecorFree || !letters.Any((int id) => DecorOf(id) != null))
		{
			return letters;
		}
		List<int> decorIndexes = new List<int>();
		for (int i = 0; i < letters.Count; i++)
		{
			if (DecorOf(letters[i]) != null)
			{
				decorIndexes.Add(i);
			}
		}
		int price = FreeBuyRules.DecorPrice(free: false, multiplier);
		using EntityQuery query = em.CreateEntityQuery(typeof(SMoney));
		if (query.CalculateEntityCount() != 1)
		{
			return letters;
		}
		SMoney money = query.GetSingleton<SMoney>();
		List<int> paid = FreeBuyRules.AffordableDecors(decorIndexes.Select((int _) => price).ToList(), money.Amount, out var spent);
		HashSet<int> dropped = new HashSet<int>(decorIndexes.Where((int index, int n) => !paid.Contains(n)));
		money.Amount -= spent;
		query.SetSingleton(money);
		LastDecorSpent = spent;
		LastDecorUnpaid = dropped.Count;
		return letters.Where((int id, int index) => !dropped.Contains(index)).ToList();
	}
}

/// <summary>Skips the vanilla night roll in free-purchase mode (see <see cref="FreeBuyShop" />).</summary>
[HarmonyPatch(typeof(CreateShopRequests), "OnUpdate")]
internal static class CreateShopRequestsPatch
{
	private static EntityQuery _newShops;

	private static World _queryWorld;

	/// <summary>Counts the requests the vanilla roll created (self-test: random mode is untouched).</summary>
	[HarmonyPostfix]
	private static void Postfix(CreateShopRequests __instance)
	{
		if (!global::PlateUpQoL.Core.QolGate.Picker) return;
		try
		{
			if (_queryWorld != __instance.World || !_queryWorld.IsCreated)
			{
				_queryWorld = __instance.World;
				_newShops = __instance.EntityManager.CreateEntityQuery(typeof(CNewShop));
			}
			int count = _newShops.CalculateEntityCount();
			if (count > FreeBuyShop.SeenRequests)
			{
				FreeBuyShop.VanillaRequests += count - FreeBuyShop.SeenRequests;
			}
			FreeBuyShop.SeenRequests = count;
		}
		catch (Exception)
		{
		}
	}

	[HarmonyPrefix]
	private static bool Prefix(CreateShopRequests __instance)
	{
		if (!global::PlateUpQoL.Core.QolGate.Picker) return true;
		try
		{
			return !FreeBuyShop.ShouldSuppress(__instance.EntityManager);
		}
		catch (Exception ex)
		{
			Debug.LogError("[Dory's Appliance Picker] Night shop check failed, the game rolls the blueprints: " + ex);
			return true;
		}
	}
}
