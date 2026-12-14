using System;
using System.Collections.Generic;
using System.Linq;
using PlateUpQoL.Picker.Logic;
using Kitchen;
using KitchenData;
using KitchenMods;
using Unity.Collections;
using Unity.Entities;
using UnityEngine;

namespace PlateUpQoL.Picker.Net;

/// <summary>What the last new restaurant's starting layout contained and what became of it (log and self-test).</summary>
public sealed class FurnitureReport
{
	public struct Item
	{
		public int Appliance;

		public Vector3 Position;

		public OriginalFurnitureRules.Verdict Verdict;
	}

	/// <summary>True when the switch was off and the generic furniture was taken out of the layout.</summary>
	public bool Applied;

	public List<Item> Items = new List<Item>();

	/// <summary>Generic furniture IDs (every layout profile's table, counter and kitchen set, with weak variants).</summary>
	public HashSet<int> Generic = new HashSet<int>();

	/// <summary>What the starting dish needs: appliance -> copies.</summary>
	public Dictionary<int, int> Needs = new Dictionary<int, int>();

	public List<int> Dishes = new List<int>();

	/// <summary>Appliance IDs among the HQ storage items (CStartingItem, delivered as parcels by CreateStartingItems).</summary>
	public List<int> StorageItems = new List<int>();

	public int Count(OriginalFurnitureRules.Verdict verdict)
	{
		return Items.Count((Item i) => i.Verdict == verdict);
	}
}

/// <summary>
/// Host, "Original furniture" off: takes the game's generic starting furniture out of a brand-new restaurant before
/// it is created. Runs in the first frame of the new restaurant right before CreateNewKitchen, which creates one
/// appliance per entry of the layout's CLayoutAppliancePlacement buffer: the entries this removes are simply never
/// created (no flicker, nothing to sell or refund). See OriginalFurnitureRules for what is removed and what stays.
/// <list type="bullet">
/// <item>HQ storage items (CStartingItem appliances) are parcels created by CreateStartingItems, not layout entries:
/// untouched.</item>
/// <item>The kitchen's ingredient slots ("Item Source Reservation") stay: the game's own HandleNewDish /
/// HandleNewIngredients put the dish's cooking equipment and ingredient boxes on them during the first night, as in
/// vanilla (they count the appliances that exist); what does not fit comes as a parcel at the door.</item>
/// <item>GrantNecessaryAppliances still posts a table / sink / plates when the restaurant has none (the game's own
/// safety net, every night).</item>
/// </list>
/// Loading a run (restart day, continue from HQ) does not run CreateNewKitchen with a fresh layout, so nothing here
/// touches a saved restaurant. With the switch on the layout is left exactly as it is (the report is still filled).
/// </summary>
[UpdateInGroup(typeof(ChangeModeGroup))]
[UpdateBefore(typeof(CreateNewKitchen))]
public class TrimOriginalFurniture : GenericSystemBase, IModSystem
{
	/// <summary>The last new restaurant's report (null until one was created on this host).</summary>
	public static FurnitureReport LastReport { get; private set; }

	/// <summary>New restaurants this host looked at (self-test).</summary>
	public static int Runs { get; private set; }

	/// <summary>
	/// The generic furniture the last trim took out (appliance -> copies), handed out as blueprints by the starting
	/// loadout in the same frame (<see cref="ProvideStartingLoadout"/>, user 2026-12-14: "no original furniture,
	/// original-price blueprints"). Taken once.
	/// </summary>
	private static Dictionary<int, int> _replacements = new Dictionary<int, int>();

	/// <summary>The removed furniture of the new restaurant this frame (empty when nothing was removed); clears it.</summary>
	public static Dictionary<int, int> TakeReplacements()
	{
		Dictionary<int, int> r = _replacements;
		_replacements = new Dictionary<int, int>();
		return r;
	}

	protected override void Initialise()
	{
		base.Initialise();
		RequireSingletonForUpdate<SCreateScene>();
	}

	protected override void OnUpdate()
	{
		if (!global::PlateUpQoL.Core.QolGate.Picker) return;
		if (!PickerNet.Simulates(base.World) || GetSingleton<SCreateScene>().Type != SceneType.Kitchen || !TryGetSingletonEntity<SSceneData>(out var scene))
		{
			return;
		}
		// CreateNewKitchen adds SKitchenLayout to the scene data in the same frame: this runs once per new restaurant.
		if (base.EntityManager.HasComponent<SKitchenLayout>(scene) || !base.EntityManager.HasComponent<CLayoutAppliancePlacement>(scene))
		{
			return;
		}
		try
		{
			// Part of the starting loadout: with the loadout off a new run is vanilla (original furniture kept).
			_replacements = new Dictionary<int, int>();
			bool loadoutOn = global::PlateUpQoL.Core.Settings.Registry.PickerSettings.Loadout?.On ?? true;
			Trim(scene, StartingLoadout.Local.OriginalFurniture || !loadoutOn);
		}
		catch (Exception ex)
		{
			Debug.LogError("[Dory's Appliance Picker] Original furniture: " + ex);
		}
	}

	private void Trim(Entity scene, bool keepAll)
	{
		EntityManager em = base.EntityManager;
		FurnitureReport report = new FurnitureReport
		{
			Generic = GenericFurniture()
		};
		if (em.HasComponent<CStartingItem>(scene))
		{
			using NativeArray<CStartingItem> items = em.GetBuffer<CStartingItem>(scene).ToNativeArray(Allocator.Temp);
			foreach (CStartingItem item in items)
			{
				if (GameData.Main.TryGet<Dish>(item.ID, out var dish, warn_if_fail: false) && dish != null)
				{
					report.Dishes.Add(dish.ID);
				}
				else if (GameData.Main.TryGet<Appliance>(item.ID, out var appliance, warn_if_fail: false) && appliance != null)
				{
					report.StorageItems.Add(appliance.ID);
				}
			}
		}
		if (em.HasComponent<SRunHeat>(scene))
		{
			int heatDish = em.GetComponentData<SRunHeat>(scene).Dish;
			if (heatDish != 0 && !report.Dishes.Contains(heatDish) && GameData.Main.TryGet<Dish>(heatDish, out var _, warn_if_fail: false))
			{
				report.Dishes.Add(heatDish);
			}
		}
		foreach (int dishId in report.Dishes)
		{
			OriginalFurnitureRules.Merge(report.Needs, DishNeeds(GameData.Main.Get<Dish>(dishId)));
		}
		DynamicBuffer<CLayoutAppliancePlacement> buffer = em.GetBuffer<CLayoutAppliancePlacement>(scene);
		List<CLayoutAppliancePlacement> placements = new List<CLayoutAppliancePlacement>(buffer.Length);
		for (int i = 0; i < buffer.Length; i++)
		{
			placements.Add(buffer[i]);
		}
		List<OriginalFurnitureRules.Verdict> verdicts = OriginalFurnitureRules.Classify(placements.Select((CLayoutAppliancePlacement p) => p.Appliance).ToList(), report.Generic, report.Needs);
		for (int j = 0; j < placements.Count; j++)
		{
			report.Items.Add(new FurnitureReport.Item
			{
				Appliance = placements[j].Appliance,
				Position = placements[j].Position,
				Verdict = verdicts[j]
			});
		}
		report.Applied = !keepAll;
		if (!keepAll)
		{
			buffer.Clear();
			for (int k = 0; k < placements.Count; k++)
			{
				if (verdicts[k] != OriginalFurnitureRules.Verdict.Removed)
				{
					buffer.Add(placements[k]);
				}
				else if (GameData.Main.TryGet<Appliance>(placements[k].Appliance, out var removed, warn_if_fail: false) && removed != null)
				{
					_replacements.TryGetValue(removed.ID, out var n);
					_replacements[removed.ID] = n + 1;
				}
			}
		}
		LastReport = report;
		Runs++;
		Debug.Log("[Dory's Appliance Picker] Original furniture " + (keepAll ? "on" : "off") + ": " + placements.Count + " layout pieces, generic " + (keepAll ? "kept" : "removed") + " " + report.Count(OriginalFurnitureRules.Verdict.Removed) + " (" + Describe(report, OriginalFurnitureRules.Verdict.Removed) + "), kept for the dish " + report.Count(OriginalFurnitureRules.Verdict.DishNeeds) + " (" + Describe(report, OriginalFurnitureRules.Verdict.DishNeeds) + "), scenery " + report.Count(OriginalFurnitureRules.Verdict.Scenery) + "; dishes " + string.Join(",", report.Dishes.Select(Name).ToArray()) + "; storage items " + report.StorageItems.Count);
	}

	private static string Describe(FurnitureReport report, OriginalFurnitureRules.Verdict verdict)
	{
		return string.Join(", ", (from i in report.Items
			where i.Verdict == verdict
			group i by i.Appliance into g
			select Name(g.Key) + "x" + g.Count()).ToArray());
	}

	internal static string Name(int id)
	{
		if (GameData.Main != null && GameData.Main.TryGet<GameDataObject>(id, out var gdo, warn_if_fail: false) && gdo != null)
		{
			return gdo.name;
		}
		return id.ToString();
	}

	/// <summary>Every layout profile's table, counter and kitchen set (RequiredAppliances), plus their weak variants.</summary>
	internal static HashSet<int> GenericFurniture()
	{
		HashSet<int> ids = new HashSet<int>();
		foreach (LayoutProfile profile in GameData.Main.Get<LayoutProfile>())
		{
			if (profile == null)
			{
				continue;
			}
			AddWithWeak(ids, profile.Table);
			AddWithWeak(ids, profile.Counter);
			if (profile.RequiredAppliances == null)
			{
				continue;
			}
			foreach (GameDataObject required in profile.RequiredAppliances)
			{
				AddWithWeak(ids, required);
			}
		}
		// Not the ingredient slots ("Item Source Reservation"): the game's HandleNewDish / HandleNewIngredients turn
		// them into the dish's cooking equipment and ingredient boxes, in the kitchen.
		ids.RemoveWhere((int id) => IsIngredientSlot(id));
		return ids;
	}

	/// <summary>A placeholder the dish setup fills with its equipment / ingredient boxes (CApplianceIngredientSlot).</summary>
	internal static bool IsIngredientSlot(int id)
	{
		return GameData.Main.TryGet<Appliance>(id, out var appliance, warn_if_fail: false) && appliance?.Properties != null && appliance.Properties.Any((IApplianceProperty p) => p is CApplianceIngredientSlot);
	}

	private static void AddWithWeak(HashSet<int> ids, GameDataObject gdo)
	{
		if (gdo == null)
		{
			return;
		}
		ids.Add(gdo.ID);
		if (gdo is Appliance appliance && appliance.WeakVariant != null)
		{
			ids.Add(appliance.WeakVariant.ID);
		}
	}

	/// <summary>The appliances a dish needs at the start, counted like the game's HandleNewDish.</summary>
	internal static Dictionary<int, int> DishNeeds(Dish dish)
	{
		List<(int appliance, int count)> processes = new List<(int, int)>();
		if (dish?.RequiredProcesses != null)
		{
			foreach (Process process in dish.RequiredProcesses)
			{
				if (process?.BasicEnablingAppliance != null)
				{
					processes.Add((process.BasicEnablingAppliance.ID, process.EnablingApplianceCount));
				}
			}
		}
		List<int> providers = new List<int>();
		if (dish?.MinimumIngredients != null)
		{
			foreach (Item item in dish.MinimumIngredients)
			{
				if (item?.DedicatedProvider != null)
				{
					providers.Add(item.DedicatedProvider.ID);
				}
			}
		}
		return OriginalFurnitureRules.DishNeeds(processes, providers);
	}
}
