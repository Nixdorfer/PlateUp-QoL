using System;
using System.Collections.Generic;
using System.Linq;
using Kitchen;
using PlateUpQoL.Cards.Helpers;
using KitchenData;
using Unity.Collections;
using Unity.Entities;
using UnityEngine;

namespace PlateUpQoL.Cards;

/// <summary>
/// Essential appliances for a card added with "+ Run" (host only, in a restaurant).
///
/// A card added by this mod goes through the game's own selection path (CProgressionOption.Selected),
/// so the game's HandleNewDish already posts the basic appliances and ingredient parcels a new dish
/// needs. What the game only does at night (GrantNecessaryAppliances: sink, plates, per-customer
/// items, a bigger table) is missing when a card is added during the day. Once the card is applied, the
/// kitchen is checked again with the same rules (<see cref="EssentialsPlanner" />) and anything still
/// missing is posted as a parcel at the front door, the way the game posts it. Whatever the game
/// already delivered (appliances, parcels, appliances still being created) counts as present, so
/// nothing is delivered twice. Removing a card never takes appliances away.
/// </summary>
public partial class CardsManagerController
{
	private EntityQuery _letterAppliances;

	private EntityQuery _letterIngredients;

	private EntityQuery _letterPositions;

	private EntityQuery _itemProviders;

	private EntityQuery _variableProviders;

	private EntityQuery _ingredientRequests;

	private EntityQuery _pendingAppliances;

	private EntityQuery _tables;

	/// <summary>Parcels (appliance / ingredient letters) that existed when the current add started.</summary>
	private readonly HashSet<Entity> _lettersBeforeAdd = new HashSet<Entity>();

	/// <summary>What the last finished "+ Run" posted at the front door (game and this mod), for the self-test.</summary>
	internal static readonly List<string> LastDeliveryNames = new List<string>();

	/// <summary>Parcels created while the last card was added (game and this mod), for the self-test.</summary>
	internal static readonly List<Entity> LastDeliveryEntities = new List<Entity>();

	/// <summary>How many parcels this mod itself posted for the last card (0 when the game already delivered everything).</summary>
	internal static int LastDeliveryOwnCount { get; private set; }

	private void InitialiseEssentials()
	{
		_letterAppliances = GetEntityQuery(typeof(CLetterAppliance));
		_letterIngredients = GetEntityQuery(typeof(CLetterIngredient));
		_letterPositions = GetEntityQuery(new QueryHelper().All(typeof(CPosition)).Any(typeof(CLetter), typeof(CCreateAppliance)));
		_itemProviders = GetEntityQuery(new QueryHelper().All(typeof(CItemProvider)).None(typeof(CDynamicItemProvider)));
		_variableProviders = GetEntityQuery(typeof(CVariableProvider));
		_ingredientRequests = GetEntityQuery(typeof(CNeedsNewIngredient));
		_pendingAppliances = GetEntityQuery(new QueryHelper().All(typeof(CCreateAppliance)).None(typeof(CAppliance)));
		_tables = GetEntityQuery(typeof(CAppliance), typeof(CApplianceTable));
	}

	private void RememberLettersBeforeAdd()
	{
		_lettersBeforeAdd.Clear();
		foreach (Entity entity in Letters())
		{
			_lettersBeforeAdd.Add(entity);
		}
	}

	private List<Entity> Letters()
	{
		List<Entity> list = new List<Entity>();
		using (NativeArray<Entity> appliances = _letterAppliances.ToEntityArray(Allocator.Temp))
		{
			list.AddRange(appliances);
		}
		using (NativeArray<Entity> ingredients = _letterIngredients.ToEntityArray(Allocator.Temp))
		{
			list.AddRange(ingredients);
		}
		return list;
	}

	/// <summary>
	/// The card was applied: post whatever it still cannot work without and describe everything that was
	/// posted at the door since the add started (the game's own parcels included). Empty when nothing was.
	/// </summary>
	private string DeliverEssentials(int unlockID)
	{
		// Never let a problem here skip the completion notice: the requesting player (maybe a client)
		// would otherwise keep waiting for this card forever.
		try
		{
			return DeliverEssentialsCore(unlockID);
		}
		catch (Exception ex)
		{
			CardsModule.LogWarning("Could not list the parcels delivered for " + unlockID + ": " + ex);
			return "";
		}
		finally
		{
			_lettersBeforeAdd.Clear();
		}
	}

	private string DeliverEssentialsCore(int unlockID)
	{
		LastDeliveryNames.Clear();
		LastDeliveryEntities.Clear();
		LastDeliveryOwnCount = 0;
		if (!UnlockHelpers.TryGetUnlock(unlockID, out var unlock))
		{
			return "";
		}
		try
		{
			EssentialsPlanner.Needs needs = BuildNeeds(unlock);
			List<EssentialsPlanner.Delivery> plan = needs.IsEmpty ? new List<EssentialsPlanner.Delivery>() : EssentialsPlanner.Plan(needs, ReadKitchen());
			if (plan.Count > 0)
			{
				Post(plan);
				LastDeliveryOwnCount = plan.Count;
				CardsModule.LogInfo("Delivered essentials for " + CardName(unlockID) + ": " + string.Join(", ", plan.Select((EssentialsPlanner.Delivery d) => d.ToString())));
			}
		}
		catch (Exception ex)
		{
			CardsModule.LogWarning("Could not deliver the essential appliances for " + unlockID + ": " + ex);
		}
		List<string> names = new List<string>();
		foreach (Entity entity in Letters())
		{
			if (_lettersBeforeAdd.Contains(entity))
			{
				continue;
			}
			LastDeliveryEntities.Add(entity);
			int appliance = ParcelAppliance(entity);
			names.Add(ApplianceName(appliance));
		}
		_lettersBeforeAdd.Clear();
		LastDeliveryNames.AddRange(names);
		if (names.Count == 0)
		{
			return "";
		}
		// The markers also tell the cards window's undo that this "+ Run" posted parcels.
		return CMText.Choose(UndoEntry.DeliveredMarkerEn, UndoEntry.DeliveredMarkerZh, UndoEntry.DeliveredMarkerDe) + string.Join(", ", names);
	}

	private int ParcelAppliance(Entity entity)
	{
		if (Require<CLetterAppliance>(entity, out CLetterAppliance letter))
		{
			return letter.ApplianceID;
		}
		if (Require<CLetterIngredient>(entity, out CLetterIngredient ingredient) && GameData.Main.TryGet<Item>(ingredient.IngredientID, out var item))
		{
			Appliance provider = item.DedicatedProvider ?? GameData.Main.ReferableObjects.DefaultProvider;
			return (provider != null) ? provider.ID : 0;
		}
		return 0;
	}

	/// <summary>The appliance name in every QoL language (each player reads it in their own; zh-Hant is converted from zh-Hans).</summary>
	internal static string ApplianceName(int id)
	{
		if (id == 0 || !GameData.Main.TryGet<Appliance>(id, out var appliance))
		{
			return CMText.Choose("parcel", "包裹", "Paket");
		}
		string english = null;
		string chinese = null;
		string german = null;
		try
		{
			english = appliance.Info?.Get(Locale.English)?.Name;
			chinese = appliance.Info?.Get(Locale.ChineseSimplified)?.Name;
			german = appliance.Info?.Get(Locale.German)?.Name;
		}
		catch (Exception)
		{
		}
		string fallback = string.IsNullOrWhiteSpace(appliance.Name) ? id.ToString() : appliance.Name;
		return CMText.Choose(string.IsNullOrWhiteSpace(english) ? fallback : english, string.IsNullOrWhiteSpace(chinese) ? (english ?? fallback) : chinese, string.IsNullOrWhiteSpace(german) ? (string.IsNullOrWhiteSpace(english) ? fallback : english) : german);
	}

	private int Weak(int applianceID, bool weak)
	{
		if (weak && GameData.Main.TryGet<Appliance>(applianceID, out var appliance) && appliance.WeakVariant != null)
		{
			return appliance.WeakVariant.ID;
		}
		return applianceID;
	}

	/// <summary>What a card needs, in ids (see <see cref="EssentialsPlanner" /> for the rules).</summary>
	internal EssentialsPlanner.Needs BuildNeeds(Unlock unlock)
	{
		EssentialsPlanner.Needs needs = new EssentialsPlanner.Needs();
		bool weak = HasStatus(RestaurantStatus.HeatWeakStartingAppliances);
		if (unlock is Dish dish)
		{
			int defaultProvider = GameData.Main.ReferableObjects.DefaultProvider?.ID ?? 0;
			bool cleaning = false;
			if (dish.MinimumIngredients != null)
			{
				foreach (Item item in dish.MinimumIngredients)
				{
					if (item == null)
					{
						continue;
					}
					Appliance dedicated = item.DedicatedProvider;
					needs.Ingredients.Add(new EssentialsPlanner.ItemNeed(item.ID, (dedicated != null) ? dedicated.ID : defaultProvider, dedicated != null));
					cleaning |= item.RequiresCleaning;
				}
			}
			if (dish.RequiredProcesses != null)
			{
				foreach (Process process in dish.RequiredProcesses)
				{
					GameDataObject appliance = process?.BasicEnablingAppliance;
					if (appliance == null)
					{
						continue;
					}
					int id = (appliance is Appliance) ? Weak(appliance.ID, weak) : appliance.ID;
					needs.Processes.Add(new EssentialsPlanner.ProcessNeed(process.ID, id, process.EnablingApplianceCount));
				}
			}
			needs.NeedsCleaning = cleaning;
			needs.CleaningApplianceId = Weak(AssetReference.Sink, weak);
			if (!dish.IsMainThatDoesNotNeedPlates && dish.UnlocksMenuItems != null && dish.UnlocksMenuItems.Any((Dish.MenuItem m) => m.Phase == MenuPhase.Main) && GameData.Main.TryGet<Item>(AssetReference.Plate, out var plate) && plate.DedicatedProvider != null)
			{
				needs.PerCustomer.Add(new EssentialsPlanner.ItemNeed(plate.ID, Weak(plate.DedicatedProvider.ID, weak), dedicated: true));
			}
			if (dish.ProvidePerCustomer != null)
			{
				foreach (Item item2 in dish.ProvidePerCustomer)
				{
					if (item2 != null && item2.DedicatedProvider != null)
					{
						needs.PerCustomer.Add(new EssentialsPlanner.ItemNeed(item2.ID, Weak(item2.DedicatedProvider.ID, weak), dedicated: true));
					}
				}
			}
		}
		else if (unlock is UnlockCard card && card.Effects != null && card.Effects.OfType<ParameterEffect>().Any((ParameterEffect e) => e.Parameters.MaximumGroupSize > 0))
		{
			int largest = 0;
			if (Require<SKitchenParameters>(ParametersEntity, out SKitchenParameters parameters))
			{
				largest = parameters.Parameters.MaximumGroupSize;
			}
			try
			{
				largest = Mathf.Max(largest, GetOrDefault<CreateCustomerSchedule.SAnalysis>().LargestGroupPossibility);
			}
			catch (Exception)
			{
			}
			needs.GroupSize = largest;
			needs.TableApplianceId = Weak(AssetReference.Table, weak);
		}
		return needs;
	}

	/// <summary>Everything the kitchen has or is about to get (appliances, parcels, pending creations and requests).</summary>
	internal EssentialsPlanner.KitchenState ReadKitchen()
	{
		EssentialsPlanner.KitchenState kitchen = new EssentialsPlanner.KitchenState();
		GameData data = GameData.Main;
		List<int> applianceIds = new List<int>();
		using (NativeArray<CAppliance> appliances = Queries[typeof(CAppliance)].ToComponentDataArray<CAppliance>(Allocator.Temp))
		{
			foreach (CAppliance appliance in appliances)
			{
				applianceIds.Add(appliance.ID);
			}
			using NativeArray<CLetterAppliance> parcels = _letterAppliances.ToComponentDataArray<CLetterAppliance>(Allocator.Temp);
			kitchen.HasCleaning = !CheckSellingRequiredAppliance.IsMissingCleaningProcess(appliances, parcels);
		}
		using (NativeArray<CLetterAppliance> parcels2 = _letterAppliances.ToComponentDataArray<CLetterAppliance>(Allocator.Temp))
		{
			foreach (CLetterAppliance parcel in parcels2)
			{
				applianceIds.Add(parcel.ApplianceID);
			}
		}
		using (NativeArray<CCreateAppliance> pending = _pendingAppliances.ToComponentDataArray<CCreateAppliance>(Allocator.Temp))
		{
			foreach (CCreateAppliance create in pending)
			{
				applianceIds.Add(create.ID);
			}
		}
		foreach (int id in applianceIds)
		{
			if (id == 0 || !data.TryGet<Appliance>(id, out var appliance2))
			{
				continue;
			}
			if (appliance2.Processes != null)
			{
				foreach (Appliance.ApplianceProcesses process in appliance2.Processes)
				{
					if (process.Validity != ProcessValidity.DoesNotRegister && process.Process != null)
					{
						kitchen.Processes.Add(process.Process.ID);
					}
				}
			}
			if (appliance2.GetProperty<CItemProvider>(out var provider) && provider.DefaultProvidedItem != 0)
			{
				kitchen.ProvidedItems.Add(provider.DefaultProvidedItem);
				kitchen.Items.Add(provider.DefaultProvidedItem);
			}
		}
		using (NativeArray<CItemProvider> providers = _itemProviders.ToComponentDataArray<CItemProvider>(Allocator.Temp))
		{
			foreach (CItemProvider provider2 in providers)
			{
				if (provider2.ProvidedComponents.IsNonGroup && provider2.ProvidedItem != 0)
				{
					kitchen.Items.Add(provider2.ProvidedItem);
				}
				if (provider2.DefaultProvidedItem != 0)
				{
					kitchen.ProvidedItems.Add(provider2.DefaultProvidedItem);
				}
			}
		}
		using (NativeArray<CVariableProvider> variable = _variableProviders.ToComponentDataArray<CVariableProvider>(Allocator.Temp))
		{
			foreach (CVariableProvider provider3 in variable)
			{
				kitchen.Items.Add(provider3.Provide1);
				kitchen.Items.Add(provider3.Provide2);
				kitchen.Items.Add(provider3.Provide3);
			}
		}
		using (NativeArray<CLetterIngredient> letters = _letterIngredients.ToComponentDataArray<CLetterIngredient>(Allocator.Temp))
		{
			foreach (CLetterIngredient letter in letters)
			{
				kitchen.Items.Add(letter.IngredientID);
				if (data.TryGet<Item>(letter.IngredientID, out var item) && item.DedicatedProvider != null && item.DedicatedProvider.GetProperty<CItemProvider>(out var provider4))
				{
					kitchen.ProvidedItems.Add(provider4.DefaultProvidedItem);
				}
			}
		}
		using (NativeArray<CNeedsNewIngredient> requests = _ingredientRequests.ToComponentDataArray<CNeedsNewIngredient>(Allocator.Temp))
		{
			foreach (CNeedsNewIngredient request in requests)
			{
				kitchen.Items.Add(request.Item);
			}
		}
		kitchen.Items.Remove(0);
		kitchen.ProvidedItems.Remove(0);
		using (NativeArray<CBlockedIngredient> blocked = Queries[typeof(CBlockedIngredient)].ToComponentDataArray<CBlockedIngredient>(Allocator.Temp))
		{
			foreach (CBlockedIngredient block in blocked)
			{
				kitchen.BlockedItems.Add(block.Item);
			}
		}
		kitchen.MaxTableSeats = MaxTableSeats();
		return kitchen;
	}

	private int MaxTableSeats()
	{
		Dictionary<int, int> counts = new Dictionary<int, int>();
		using (NativeArray<CAppliance> tables = _tables.ToComponentDataArray<CAppliance>(Allocator.Temp))
		{
			foreach (CAppliance table in tables)
			{
				counts.TryGetValue(table.ID, out var n);
				counts[table.ID] = n + 1;
			}
		}
		using (NativeArray<CLetterAppliance> parcels = _letterAppliances.ToComponentDataArray<CLetterAppliance>(Allocator.Temp))
		{
			foreach (CLetterAppliance parcel in parcels)
			{
				counts.TryGetValue(parcel.ApplianceID, out var n2);
				counts[parcel.ApplianceID] = n2 + 1;
			}
		}
		int seats = 0;
		foreach (KeyValuePair<int, int> pair in counts)
		{
			if (GameData.Main.TryGet<Appliance>(pair.Key, out var appliance) && appliance.GetProperty<CApplianceTable>(out var table2) && !table2.IsWaitingTable)
			{
				seats = Mathf.Max(seats, EssentialsPlanner.MaxSeats(table2.MaxSeats, pair.Value, !table2.IsIndividualTable));
			}
		}
		return seats;
	}

	/// <summary>Posts the parcels on free tiles outside the front door (inside, when the game's "letters spawn inside" option is on).</summary>
	private List<Entity> Post(List<EssentialsPlanner.Delivery> plan)
	{
		List<Entity> created = new List<Entity>();
		List<Vector3> tiles = GetPostTiles();
		HashSet<Vector2Int> used = UsedPostTiles();
		int next = 0;
		foreach (EssentialsPlanner.Delivery delivery in plan)
		{
			Vector3 tile = Vector3.zero;
			bool found = false;
			while (!found && next < tiles.Count)
			{
				tile = tiles[next++];
				if (!used.Contains(TileKey(tile)) && base.TileManager.GetOccupant(tile) == default(Entity) && !base.TileManager.GetTile(tile).HasFeature)
				{
					found = true;
				}
			}
			if (!found)
			{
				tile = GetFallbackTile();
			}
			used.Add(TileKey(tile));
			created.Add((delivery.Kind == EssentialsPlanner.DeliveryKind.Ingredient) ? PostHelpers.CreateIngredientParcel(new EntityContext(base.EntityManager), tile, delivery.Id) : PostHelpers.CreateApplianceParcel(base.EntityManager, tile, delivery.Id));
		}
		return created;
	}

	/// <summary>Tiles taken by parcels that may not be registered with the tile manager yet, and the reserved door tiles.</summary>
	private HashSet<Vector2Int> UsedPostTiles()
	{
		HashSet<Vector2Int> used = new HashSet<Vector2Int>
		{
			TileKey(GetFrontDoor()),
			TileKey(GetNameplateTile()),
			TileKey(GetRerollTile()),
			TileKey(GetPracticeTile())
		};
		using (NativeArray<CPosition> positions = _letterPositions.ToComponentDataArray<CPosition>(Allocator.Temp))
		{
			foreach (CPosition position in positions)
			{
				used.Add(TileKey(position.Position));
			}
		}
		return used;
	}

	private static Vector2Int TileKey(Vector3 position)
	{
		return new Vector2Int(Mathf.RoundToInt(position.x), Mathf.RoundToInt(position.z));
	}

	// ----- self-test access (host, in a restaurant) -----

	/// <summary>Plan for a card against the current kitchen, or null when there is no restaurant.</summary>
	/// <summary>Self-test: why the controller has no restaurant context (null controller, scene, host, markers).</summary>
	internal static string TestContextInfo()
	{
		CardsManagerController c = ActiveController;
		if (c == null)
		{
			return "controller=null worlds=" + string.Join("|", World.All.Count);
		}
		if (!c.World.IsCreated)
		{
			return "controller world disposed";
		}
		string layout = c.GetEntityQuery(typeof(SLayout)).CalculateEntityCount().ToString();
		string pars = c.GetEntityQuery(typeof(SKitchenParameters)).CalculateEntityCount().ToString();
		return "world=" + c.World.Name + " enabled=" + c.Enabled + " scene=" + GameInfo.CurrentScene + " host=" + NetworkHelper.IsHost() + " gameplay=" + c.Has<SGameplayMarker>() + " transition=" + c.Has<SPerformSceneTransition>() + " SLayout=" + layout + " SKitchenParameters=" + pars + " gate=" + global::PlateUpQoL.Core.QolGate.Cards;
	}

	internal static List<EssentialsPlanner.Delivery> TestPlan(Unlock unlock, bool emptyKitchen)
	{
		if (ActiveController == null || !ActiveController.World.IsCreated || !ActiveController.BindRestaurantContext())
		{
			return null;
		}
		EssentialsPlanner.Needs needs = ActiveController.BuildNeeds(unlock);
		return EssentialsPlanner.Plan(needs, emptyKitchen ? new EssentialsPlanner.KitchenState() : ActiveController.ReadKitchen());
	}

	/// <summary>Posts one appliance parcel the way a delivery does and returns its entity and tile.</summary>
	internal static bool TestPost(int applianceID, out Entity entity, out Vector3 tile, out Vector3 frontDoor)
	{
		entity = default(Entity);
		tile = Vector3.zero;
		frontDoor = Vector3.zero;
		if (ActiveController == null || !ActiveController.World.IsCreated || !ActiveController.BindRestaurantContext())
		{
			return false;
		}
		frontDoor = ActiveController.GetFrontDoor();
		entity = ActiveController.Post(new List<EssentialsPlanner.Delivery>
		{
			new EssentialsPlanner.Delivery(EssentialsPlanner.DeliveryKind.Appliance, applianceID, applianceID)
		})[0];
		if (!ActiveController.Require<CPosition>(entity, out CPosition position))
		{
			return false;
		}
		tile = position.Position;
		return ActiveController.Has<CLetterAppliance>(entity);
	}

	/// <summary>Post tiles the game would use right now (outside the door unless letters spawn inside).</summary>
	internal static List<Vector3> TestPostTiles()
	{
		if (ActiveController == null || !ActiveController.World.IsCreated || !ActiveController.BindRestaurantContext())
		{
			return new List<Vector3>();
		}
		return ActiveController.GetPostTiles();
	}

	/// <summary>Self-test: the restaurant is open (day time).</summary>
	internal static bool TestIsDay()
	{
		return ActiveController != null && ActiveController.World.IsCreated && ActiveController.Has<SIsDayTime>();
	}

	internal static int TestDay()
	{
		return (ActiveController != null && ActiveController.World.IsCreated) ? ActiveController.GetOrDefault<SDay>().Day : -1;
	}

	/// <summary>Self-test: starts the day the way the game's "everyone ready" does (StartNewDay.STriggerStartDay).</summary>
	internal static void TestTriggerStartDay()
	{
		if (ActiveController != null && ActiveController.World.IsCreated)
		{
			ActiveController.Set<StartNewDay.STriggerStartDay>();
		}
	}

	/// <summary>Self-test: why StartNewDay does not start the day.</summary>
	internal static string TestDayBlockers()
	{
		CardsManagerController c = ActiveController;
		if (c == null || !c.World.IsCreated)
		{
			return "no restaurant";
		}
		string warnings = "none";
		if (c.HasSingleton<SStartDayWarnings>())
		{
			SStartDayWarnings w = c.GetSingleton<SStartDayWarnings>();
			warnings = "post=" + w.PostUnopened + " table=" + w.TableSize + " ready=" + w.PlayersNotReady + " oneTable=" + w.MoreThanOneTable + " popups=" + w.PopupsOpen + " selling=" + w.SellingRequiredAppliance;
		}
		return "trigger=" + c.Has<StartNewDay.STriggerStartDay>() + " paused=" + c.Time.IsPaused + " recalc=" + c.GetEntityQuery(typeof(CRequireStartDayWarningRecalculation)).CalculateEntityCount() + " held=" + c.GetEntityQuery(typeof(CHeldAppliance)).CalculateEntityCount() + " preventPost=" + c.GetEntityQuery(typeof(CPreventStartDayPost)).CalculateEntityCount() + " gameOver=" + c.HasSingleton<SGameOver>() + " unlockSelectPopups=" + c.GetEntityQuery(new QueryHelper().Any(typeof(CUnlockSelectPopup), typeof(CUnlockSelectPopupResult))).CalculateEntityCount() + " popups=" + c.GetEntityQuery(typeof(CPopup)).CalculateEntityCount() + " warnings: " + warnings;
	}

	/// <summary>
	/// Self-test only (a throw-away run): takes every appliance with a cleaning process out of the kitchen,
	/// so a card added afterwards needs a sink the game would only grant at night. Returns how many went.
	/// </summary>
	internal static int TestRemoveCleaning()
	{
		CardsManagerController c = ActiveController;
		if (c == null || !c.World.IsCreated)
		{
			return 0;
		}
		int removed = 0;
		EntityQuery query = c.GetEntityQuery(typeof(CAppliance));
		using (NativeArray<Entity> entities = query.ToEntityArray(Allocator.Temp))
		{
			foreach (Entity entity in entities)
			{
				if (!c.Require<CAppliance>(entity, out CAppliance appliance) || !GameData.Main.TryGet<Appliance>(appliance.ID, out var data) || data.Processes == null)
				{
					continue;
				}
				if (data.Processes.Any((Appliance.ApplianceProcesses p) => p.Validity != ProcessValidity.DoesNotRegister && p.Process != null && AssetReference.MustHaveOneOfProcesses.Contains(p.Process.ID)))
				{
					c.EntityManager.DestroyEntity(entity);
					removed++;
				}
			}
		}
		return removed;
	}

	/// <summary>The front door tile, or zero when there is no restaurant.</summary>
	internal static Vector3 TestFrontDoor()
	{
		if (ActiveController == null || !ActiveController.World.IsCreated || !ActiveController.BindRestaurantContext())
		{
			return Vector3.zero;
		}
		return ActiveController.GetFrontDoor();
	}

	/// <summary>Where an entity (a parcel) stands.</summary>
	internal static bool TestPosition(Entity entity, out Vector3 position)
	{
		position = Vector3.zero;
		if (ActiveController == null || !ActiveController.World.IsCreated || !ActiveController.EntityManager.Exists(entity) || !ActiveController.Require<CPosition>(entity, out CPosition p))
		{
			return false;
		}
		position = p.Position;
		return true;
	}

	/// <summary>Removes parcels the self-test caused (they are not opened, so nothing else refers to them).</summary>
	internal static int TestDestroy(IEnumerable<Entity> entities)
	{
		if (ActiveController == null || !ActiveController.World.IsCreated)
		{
			return 0;
		}
		int removed = 0;
		foreach (Entity entity in entities.ToList())
		{
			if (ActiveController.EntityManager.Exists(entity))
			{
				ActiveController.EntityManager.DestroyEntity(entity);
				removed++;
			}
		}
		return removed;
	}
}
