using System;
using System.Collections.Generic;
using System.Linq;

namespace PlateUpQoL.Picker.Logic;

/// <summary>
/// "Original furniture" off: which of the game's starting placements (the layout's CLayoutAppliancePlacement buffer,
/// read by CreateNewKitchen) a new run still gets. Pure, so it is tested offline.
/// <list type="bullet">
/// <item>Generic furniture = every LayoutProfile's Table, Counter (also the hatch counters) and RequiredAppliances
/// (the kitchen set), plus their weak variants. These are removed.</item>
/// <item>Except the ones the starting dish needs, as the game's own HandleNewDish counts them: the basic enabling
/// appliance of each required process (EnablingApplianceCount copies) and the dedicated provider of each minimum
/// ingredient. They stay where the game put them, so the dish can be cooked from the start.</item>
/// <item>The kitchen's ingredient slots ("Item Source Reservation") are not generic: the game's dish setup puts the
/// dish's cooking equipment and ingredient boxes on them (the caller leaves them out of the generic set).</item>
/// <item>Everything else in the buffer is scenery or part of the restaurant setting (street, walls, nameplate, movement
/// blockers, outdoor bin, setting decorators) and stays.</item>
/// </list>
/// Items from the HQ storage (CStartingItem, delivered as parcels by CreateStartingItems) and the dish's own
/// deliveries (HandleNewDish / GrantNecessaryAppliances parcels) are not in this buffer and are never touched.
/// </summary>
public static class OriginalFurnitureRules
{
	/// <summary>How many copies of each appliance the starting dish needs: processes first, then ingredient providers.</summary>
	/// <param name="processEnablers">(basic enabling appliance, EnablingApplianceCount) per required process.</param>
	/// <param name="providers">Dedicated provider of each minimum ingredient (0 = none).</param>
	public static Dictionary<int, int> DishNeeds(IEnumerable<(int appliance, int count)> processEnablers, IEnumerable<int> providers)
	{
		Dictionary<int, int> needs = new Dictionary<int, int>();
		foreach ((int appliance, int count) in processEnablers ?? Enumerable.Empty<(int, int)>())
		{
			if (appliance != 0)
			{
				needs[appliance] = Math.Max(needs.TryGetValue(appliance, out var n) ? n : 0, Math.Max(1, count));
			}
		}
		foreach (int provider in providers ?? Enumerable.Empty<int>())
		{
			if (provider != 0 && !needs.ContainsKey(provider))
			{
				needs[provider] = 1;
			}
		}
		return needs;
	}

	/// <summary>Adds the needs of another dish (e.g. a franchise's extra dish): the larger count wins.</summary>
	public static void Merge(Dictionary<int, int> into, Dictionary<int, int> more)
	{
		foreach (KeyValuePair<int, int> pair in more)
		{
			into[pair.Key] = Math.Max(into.TryGetValue(pair.Key, out var n) ? n : 0, pair.Value);
		}
	}

	public enum Verdict
	{
		/// <summary>Not furniture of the starting kitchen / dining room (scenery, setting decoration): kept.</summary>
		Scenery,
		/// <summary>Generic furniture the starting dish needs: kept in place.</summary>
		DishNeeds,
		/// <summary>Generic furniture: not created.</summary>
		Removed
	}

	/// <summary>
	/// One verdict per placement, in order. A needed appliance is kept as often as the dish needs it (the first
	/// placements of that appliance), further copies are removed.
	/// </summary>
	public static List<Verdict> Classify(IList<int> placements, ICollection<int> generic, IDictionary<int, int> needs)
	{
		Dictionary<int, int> left = new Dictionary<int, int>();
		if (needs != null)
		{
			foreach (KeyValuePair<int, int> pair in needs)
			{
				left[pair.Key] = pair.Value;
			}
		}
		List<Verdict> verdicts = new List<Verdict>(placements?.Count ?? 0);
		if (placements == null)
		{
			return verdicts;
		}
		foreach (int id in placements)
		{
			if (generic == null || !generic.Contains(id))
			{
				verdicts.Add(Verdict.Scenery);
			}
			else if (left.TryGetValue(id, out var n) && n > 0)
			{
				left[id] = n - 1;
				verdicts.Add(Verdict.DishNeeds);
			}
			else
			{
				verdicts.Add(Verdict.Removed);
			}
		}
		return verdicts;
	}
}
