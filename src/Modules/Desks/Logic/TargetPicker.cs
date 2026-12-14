using System;
using System.Collections.Generic;

namespace PlateUpQoL.Desks.Logic;

/// <summary>Which cabinet a desk targets, and which upgrade a cabinet gets. Pure so it can be tested offline.</summary>
public static class TargetPicker
{
	/// <summary>
	/// The first enabled, eligible cabinet in priority order (0 = none: vanilla then locks the desk's progress).
	/// With <paramref name="avoidClaimed" /> a cabinet another desk of the same kind already targets is skipped,
	/// unless every candidate is claimed. Without priority a random eligible one is taken (vanilla-like).
	/// </summary>
	public static int Pick(IList<int> order, ICollection<int> disabled, Func<int, bool> eligible, ICollection<int> claimed, bool usePriority, bool avoidClaimed, Func<int, int> randomBelow)
	{
		List<int> candidates = new List<int>();
		foreach (int id in order)
		{
			if (id != 0 && (disabled == null || !disabled.Contains(id)) && eligible(id))
			{
				candidates.Add(id);
			}
		}
		if (candidates.Count == 0)
		{
			return 0;
		}
		if (avoidClaimed && claimed != null && claimed.Count > 0)
		{
			List<int> free = candidates.FindAll((int id) => !claimed.Contains(id));
			if (free.Count > 0)
			{
				candidates = free;
			}
		}
		if (!usePriority)
		{
			int r = (randomBelow != null) ? randomBelow(candidates.Count) : 0;
			return candidates[(r < 0 || r >= candidates.Count) ? 0 : r];
		}
		return candidates[0];
	}

	/// <summary>
	/// The upgrade to force, or 0 for vanilla's random pick: the cabinet's chosen result when it was chosen for the
	/// blueprint it holds now and is one of the blueprint's options.
	/// </summary>
	public static int ResolveChoice(int chosen, int chosenFor, int currentAppliance, IList<int> options)
	{
		if (chosen == 0 || chosenFor != currentAppliance || options == null)
		{
			return 0;
		}
		return options.Contains(chosen) ? chosen : 0;
	}
}
