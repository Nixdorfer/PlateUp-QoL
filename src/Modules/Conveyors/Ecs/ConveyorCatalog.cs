using System;
using System.Collections.Generic;
using System.Linq;
using Kitchen;
using KitchenData;
using PlateUpQoL.Conveyors.Logic;
using Unity.Collections;
using Unity.Entities;

namespace PlateUpQoL.Conveyors.Ecs;

/// <summary>
/// Items of the filter grid (design §2 B1 / conveyors.md §3.2, option A of §3.3): plain items (components = the item) and item
/// groups with their smallest default configuration. Host: the "relevant in this run" list from the world (menu items, available
/// ingredients, placed providers, then everything they turn into). Every player: names from the game data in the player's language.
/// </summary>
public static class ConveyorCatalog
{
	/// <summary>Host: the relevant entries of the running restaurant (empty when the world has no menu yet).</summary>
	public static List<FilterEntry> Relevant(EntityManager em)
	{
		GameData data = GameData.Main;
		if (data == null)
		{
			return new List<FilterEntry>();
		}
		List<int> seeds = new List<int>();
		Dictionary<int, HashSet<int>> ingredientsOf = new Dictionary<int, HashSet<int>>();
		HashSet<int> available = new HashSet<int>();
		using (EntityQuery q = em.CreateEntityQuery(typeof(CAvailableIngredient)))
		using (NativeArray<CAvailableIngredient> all = q.ToComponentDataArray<CAvailableIngredient>(Allocator.Temp))
		{
			foreach (CAvailableIngredient a in all)
			{
				available.Add(a.Ingredient);
				if (!ingredientsOf.TryGetValue(a.MenuItem, out HashSet<int> set))
				{
					ingredientsOf[a.MenuItem] = set = new HashSet<int>();
				}
				set.Add(a.Ingredient);
			}
		}
		using (EntityQuery q = em.CreateEntityQuery(typeof(CMenuItem)))
		using (NativeArray<CMenuItem> all = q.ToComponentDataArray<CMenuItem>(Allocator.Temp))
		{
			foreach (CMenuItem m in all)
			{
				seeds.Add(m.Item);
			}
		}
		seeds.AddRange(available);
		List<FilterEntry> provided = new List<FilterEntry>();
		using (EntityQuery q = em.CreateEntityQuery(typeof(CItemProvider)))
		using (NativeArray<CItemProvider> all = q.ToComponentDataArray<CItemProvider>(Allocator.Temp))
		{
			foreach (CItemProvider p in all)
			{
				if (p.ProvidedItem == 0)
				{
					continue;
				}
				seeds.Add(p.ProvidedItem);
				int[] comps = p.ProvidedComponents.Count > 0 ? p.ProvidedComponents.AsArray() : null;
				if (comps != null && !(comps.Length == 1 && comps[0] == p.ProvidedItem))
				{
					provided.Add(new FilterEntry(p.ProvidedItem, comps));
				}
			}
		}
		List<int> ids = FilterCatalogRules.Closure(seeds, id => Next(data, id));
		List<FilterEntry> entries = new List<FilterEntry>();
		foreach (int id in ids)
		{
			if (!data.TryGet<Item>(id, out Item item, warn_if_fail: false) || item.Prefab == null)
			{
				continue;
			}
			ingredientsOf.TryGetValue(id, out HashSet<int> mine);
			entries.Add(EntryOf(item, i => (mine != null && mine.Contains(i)) || available.Contains(i)));
		}
		entries.AddRange(provided);
		return FilterCatalogRules.Distinct(entries);
	}

	/// <summary>What an item turns into or is made of (processes, automatic process, split portion, dirtying, group components).</summary>
	private static IEnumerable<int> Next(GameData data, int id)
	{
		if (!data.TryGet<Item>(id, out Item item, warn_if_fail: false))
		{
			yield break;
		}
		if (item.DerivedProcesses != null)
		{
			foreach (Item.ItemProcess p in item.DerivedProcesses)
			{
				if (p.Result != null && !p.IsBad)
				{
					yield return p.Result.ID;
				}
			}
		}
		if (item.AutomaticItemProcess.Result != null)
		{
			yield return item.AutomaticItemProcess.Result.ID;
		}
		if (item.SplitSubItem != null)
		{
			yield return item.SplitSubItem.ID;
		}
		if (item.DirtiesTo != null)
		{
			yield return item.DirtiesTo.ID;
		}
		if (item is ItemGroup group && group.DerivedSets != null)
		{
			foreach (ItemGroup.ItemSet set in group.DerivedSets)
			{
				if (set.Items == null)
				{
					continue;
				}
				foreach (Item i in set.Items)
				{
					if (i != null)
					{
						yield return i.ID;
					}
				}
			}
		}
	}

	/// <summary>The grid entry of an item: plain = [id]; group = its smallest configuration (falls back to plain).</summary>
	public static FilterEntry EntryOf(Item item, Func<int, bool> available)
	{
		if (item is ItemGroup group && group.DerivedSets != null && group.DerivedSets.Count > 0)
		{
			List<GroupSet> sets = new List<GroupSet>();
			foreach (ItemGroup.ItemSet s in group.DerivedSets)
			{
				sets.Add(new GroupSet
				{
					Items = s.Items?.Where(i => i != null).Select(i => i.ID).ToArray() ?? new int[0],
					Min = s.Min,
					RequiresUnlock = s.RequiresUnlock
				});
			}
			int[] comps = FilterCatalogRules.MinConfiguration(sets, available);
			if (comps != null)
			{
				return new FilterEntry(item.ID, comps);
			}
		}
		return FilterEntry.Plain(item.ID);
	}

	/// <summary>Every item with a prefab ("show all").</summary>
	public static List<FilterEntry> All()
	{
		List<FilterEntry> list = new List<FilterEntry>();
		GameData data = GameData.Main;
		if (data == null)
		{
			return list;
		}
		foreach (Item item in data.Get<Item>())
		{
			if (item != null && item.Prefab != null)
			{
				list.Add(EntryOf(item, _ => true));
			}
		}
		return FilterCatalogRules.Distinct(list);
	}

	// ------------------------------------------------------------------ names (every player, its own language)

	private static Dictionary<int, string> _dishNames;

	private static Dictionary<int, string> _providerNames;

	private static Dictionary<int, (int parent, int process)> _madeFrom;

	private static Locale _namesLocale = (Locale)(-1);

	/// <summary>Drops the name caches (game data rebuilt, language changed).</summary>
	public static void ResetNames()
	{
		_dishNames = null;
		_providerNames = null;
		_madeFrom = null;
	}

	private static void EnsureNames()
	{
		if (_dishNames != null && _namesLocale == Localisation.CurrentLocale)
		{
			return;
		}
		_namesLocale = Localisation.CurrentLocale;
		_dishNames = new Dictionary<int, string>();
		_providerNames = new Dictionary<int, string>();
		_madeFrom = new Dictionary<int, (int, int)>();
		GameData data = GameData.Main;
		if (data == null)
		{
			return;
		}
		foreach (Dish dish in data.Get<Dish>())
		{
			if (dish?.UnlocksMenuItems == null)
			{
				continue;
			}
			foreach (Dish.MenuItem m in dish.UnlocksMenuItems)
			{
				if (m.Item != null && !_dishNames.ContainsKey(m.Item.ID))
				{
					_dishNames[m.Item.ID] = dish.Name;
				}
			}
		}
		foreach (Appliance a in data.Get<Appliance>())
		{
			if (a?.Properties == null)
			{
				continue;
			}
			foreach (IApplianceProperty p in a.Properties)
			{
				if (p is CItemProvider provider && provider.DefaultProvidedItem != 0 && !_providerNames.ContainsKey(provider.DefaultProvidedItem) && a.IsPurchasable)
				{
					_providerNames[provider.DefaultProvidedItem] = a.Name;
				}
			}
		}
		foreach (Item item in data.Get<Item>())
		{
			if (item?.DerivedProcesses == null)
			{
				continue;
			}
			foreach (Item.ItemProcess p in item.DerivedProcesses)
			{
				if (p.Result != null && p.Process != null && !p.IsBad && !_madeFrom.ContainsKey(p.Result.ID))
				{
					_madeFrom[p.Result.ID] = (item.ID, p.Process.ID);
				}
			}
		}
	}

	/// <summary>Display name (dish → providing appliance → "parent (process)" → resource name) and the resource name.</summary>
	public static (string name, string resource) NameOf(int id)
	{
		EnsureNames();
		GameData data = GameData.Main;
		Item item = null;
		if (data == null || !data.TryGet<Item>(id, out item, warn_if_fail: false))
		{
			return (id.ToString(System.Globalization.CultureInfo.InvariantCulture), "");
		}
		string resource = FilterCatalogRules.PrettyResource(item.name);
		string dish = _dishNames.TryGetValue(id, out string d) ? d : null;
		string provider = _providerNames.TryGetValue(id, out string p) ? p : null;
		string processed = null;
		if (_madeFrom.TryGetValue(id, out (int parent, int process) from))
		{
			string parent = _dishNames.TryGetValue(from.parent, out string pd) ? pd : _providerNames.TryGetValue(from.parent, out string pp) ? pp : null;
			string process = ProcessName(data, from.process);
			if (!string.IsNullOrEmpty(parent) && !string.IsNullOrEmpty(process))
			{
				processed = parent + " (" + process + ")";
			}
		}
		return (FilterCatalogRules.FirstName(resource, dish, provider, processed), resource);
	}

	private static string ProcessName(GameData data, int id)
	{
		try
		{
			if (data.TryGet<Process>(id, out Process process, warn_if_fail: false) && process.Info != null)
			{
				return process.Info.Get(Localisation.CurrentLocale)?.Name;
			}
		}
		catch (Exception)
		{
		}
		return null;
	}
}
