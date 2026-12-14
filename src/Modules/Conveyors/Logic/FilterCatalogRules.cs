using System;
using System.Collections.Generic;
using System.Globalization;
using System.Text;

namespace PlateUpQoL.Conveyors.Logic;

/// <summary>One component set of an item group (pure mirror of <c>ItemGroup.ItemSet</c>).</summary>
public struct GroupSet
{
	public int[] Items;

	public int Min;

	public bool RequiresUnlock;
}

/// <summary>
/// Pure rules of the filter grid (design §2 B1, conveyors.md §3.2 / §3.3 option A): the "relevant in this run" closure, the
/// default component set of a dish (item group), the name fallback chain and the search. Linked into tests/Conveyors.
/// </summary>
public static class FilterCatalogRules
{
	/// <summary>Most items the relevant closure collects.</summary>
	public const int MaxRelevant = 400;

	/// <summary>
	/// Breadth-first closure: the seeds (in order, duplicates and 0 dropped), then everything reachable through
	/// <paramref name="next"/> (processes, splits, dirtying, group components), at most <paramref name="max"/> ids.
	/// </summary>
	public static List<int> Closure(IEnumerable<int> seeds, Func<int, IEnumerable<int>> next, int max = MaxRelevant)
	{
		List<int> order = new List<int>();
		HashSet<int> seen = new HashSet<int>();
		Queue<int> queue = new Queue<int>();
		foreach (int s in seeds)
		{
			if (s != 0 && seen.Add(s))
			{
				order.Add(s);
				queue.Enqueue(s);
				if (order.Count >= max)
				{
					return order;
				}
			}
		}
		while (queue.Count > 0)
		{
			int id = queue.Dequeue();
			IEnumerable<int> more = null;
			try
			{
				more = next(id);
			}
			catch (Exception)
			{
				more = null;
			}
			if (more == null)
			{
				continue;
			}
			foreach (int m in more)
			{
				if (m != 0 && seen.Add(m))
				{
					order.Add(m);
					queue.Enqueue(m);
					if (order.Count >= max)
					{
						return order;
					}
				}
			}
		}
		return order;
	}

	/// <summary>
	/// The deterministic smallest configuration of an item group, as vanilla <c>ItemSetView.GetRandomConfiguration</c> would build
	/// it with every set at its minimum: per set, the first <c>Min</c> items of the list (an unlock-only item counts only when
	/// <paramref name="available"/> says so). Null when the group has no component at all.
	/// </summary>
	public static int[] MinConfiguration(IList<GroupSet> sets, Func<int, bool> available)
	{
		List<int> result = new List<int>();
		if (sets == null)
		{
			return null;
		}
		foreach (GroupSet set in sets)
		{
			int need = set.Min;
			if (set.Items == null)
			{
				continue;
			}
			foreach (int item in set.Items)
			{
				if (need <= 0 || result.Count >= ConveyorWire.MaxComponents)
				{
					break;
				}
				if (set.RequiresUnlock && available != null && !available(item))
				{
					continue;
				}
				result.Add(item);
				need--;
			}
		}
		return result.Count == 0 ? null : result.ToArray();
	}

	/// <summary>First candidate that is not null / blank (trimmed), else <paramref name="fallback"/>.</summary>
	public static string FirstName(string fallback, params string[] candidates)
	{
		foreach (string c in candidates)
		{
			if (!string.IsNullOrEmpty(c) && c.Trim().Length > 0 && c.Trim() != "?")
			{
				return c.Trim();
			}
		}
		return fallback;
	}

	/// <summary>A resource name made readable ("Tomato - Chopped" stays; underscores and repeated blanks go).</summary>
	public static string PrettyResource(string name)
	{
		if (string.IsNullOrEmpty(name))
		{
			return "";
		}
		StringBuilder sb = new StringBuilder(name.Length);
		bool blank = false;
		foreach (char ch in name.Replace('_', ' '))
		{
			if (char.IsWhiteSpace(ch))
			{
				if (!blank && sb.Length > 0)
				{
					sb.Append(' ');
				}
				blank = true;
				continue;
			}
			blank = false;
			sb.Append(ch);
		}
		return sb.ToString().Trim();
	}

	/// <summary>Search: every blank-separated token of <paramref name="query"/> occurs (case-insensitive, invariant) in one of the texts.</summary>
	public static bool Matches(string query, params string[] texts)
	{
		if (string.IsNullOrEmpty(query) || query.Trim().Length == 0)
		{
			return true;
		}
		foreach (string token in query.Trim().Split(new[] { ' ', '\t', '　' }, StringSplitOptions.RemoveEmptyEntries))
		{
			bool found = false;
			foreach (string t in texts)
			{
				if (!string.IsNullOrEmpty(t) && CultureInfo.InvariantCulture.CompareInfo.IndexOf(t, token, CompareOptions.IgnoreCase) >= 0)
				{
					found = true;
					break;
				}
			}
			if (!found)
			{
				return false;
			}
		}
		return true;
	}

	/// <summary>The grid cell the current filter selects: the entry with the same id and the same components (order-free), or -1.</summary>
	public static int IndexOfFilter(IList<FilterEntry> entries, int id, int[] comps)
	{
		if (id == 0 || entries == null)
		{
			return -1;
		}
		string key = new FilterEntry(id, comps).Key;
		for (int i = 0; i < entries.Count; i++)
		{
			if (entries[i].Key == key)
			{
				return i;
			}
		}
		return -1;
	}

	/// <summary>Entries without duplicates (same key), first kept.</summary>
	public static List<FilterEntry> Distinct(IEnumerable<FilterEntry> entries)
	{
		List<FilterEntry> list = new List<FilterEntry>();
		HashSet<string> seen = new HashSet<string>(StringComparer.Ordinal);
		foreach (FilterEntry e in entries)
		{
			if (e.Id != 0 && seen.Add(e.Key))
			{
				list.Add(e);
			}
		}
		return list;
	}
}
