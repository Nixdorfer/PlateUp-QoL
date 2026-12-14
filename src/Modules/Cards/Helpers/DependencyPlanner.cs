using System;
using System.Collections.Generic;
using System.Linq;

namespace KitchenCardsManager.Helpers;

internal static class DependencyPlanner
{
	internal sealed class Node
	{
		internal readonly int ID;

		internal readonly int[] Requires;

		internal readonly int[] BlockedBy;

		internal readonly bool IsEligible;

		internal Node(int id, IEnumerable<int> requires = null, IEnumerable<int> blockedBy = null, bool isEligible = true)
		{
			ID = id;
			Requires = (requires ?? Enumerable.Empty<int>()).Distinct().ToArray();
			BlockedBy = (blockedBy ?? Enumerable.Empty<int>()).Distinct().ToArray();
			IsEligible = isEligible;
		}
	}

	internal enum IssueKind
	{
		InvalidCard,
		UnavailableCard,
		MissingRequirement,
		Blocked,
		Cycle,
		RejectedRequirement
	}

	internal sealed class Issue
	{
		internal readonly IssueKind Kind;

		internal readonly int CardID;

		internal readonly int RelatedID;

		internal readonly Issue Cause;

		internal readonly int[] Cycle;

		internal Issue(IssueKind kind, int cardID, int relatedID = 0, Issue cause = null, int[] cycle = null)
		{
			Kind = kind;
			CardID = cardID;
			RelatedID = relatedID;
			Cause = cause;
			Cycle = cycle ?? Array.Empty<int>();
		}
	}

	internal sealed class Result
	{
		internal readonly List<int> OrderedIDs = new List<int>();

		internal readonly Dictionary<int, Issue> Issues = new Dictionary<int, Issue>();
	}

	internal static Result Plan(IReadOnlyDictionary<int, Node> nodes, IEnumerable<int> selectedIDs, IEnumerable<int> startingIDs, bool validateCombinations)
	{
		if (nodes == null)
		{
			throw new ArgumentNullException("nodes");
		}
		Result result = new Result();
		HashSet<int> starting = new HashSet<int>(startingIDs ?? Enumerable.Empty<int>());
		List<int> list = (from id in (selectedIDs ?? Enumerable.Empty<int>()).Distinct()
			where id == 0 || !starting.Contains(id) || !nodes.ContainsKey(id)
			select id).ToList();
		HashSet<int> selected = new HashSet<int>(list);
		HashSet<int> hashSet = new HashSet<int>(starting);
		hashSet.UnionWith(selected);
		Dictionary<int, int> blockers = new Dictionary<int, int>();
		if (validateCombinations)
		{
			foreach (int item in hashSet.OrderBy((int id) => id))
			{
				if (!nodes.TryGetValue(item, out var value) || value == null)
				{
					continue;
				}
				int[] blockedBy = value.BlockedBy;
				foreach (int num2 in blockedBy)
				{
					if (hashSet.Contains(num2))
					{
						if (selected.Contains(item) && !blockers.ContainsKey(item))
						{
							blockers.Add(item, num2);
						}
						if (selected.Contains(num2) && !blockers.ContainsKey(num2))
						{
							blockers.Add(num2, item);
						}
					}
				}
			}
		}
		Dictionary<int, byte> state = new Dictionary<int, byte>();
		List<int> path = new List<int>();
		foreach (int item2 in list)
		{
			Visit(item2);
		}
		return result;
		bool Visit(int id)
		{
			if (id != 0 && starting.Contains(id) && nodes.ContainsKey(id))
			{
				return true;
			}
			int[] array2;
			if (state.TryGetValue(id, out var value2))
			{
				if (value2 == 1)
				{
					int count = path.IndexOf(id);
					int[] array = path.Skip(count).Concat(new int[1] { id }).ToArray();
					array2 = array;
					foreach (int num3 in array2)
					{
						result.Issues[num3] = new Issue(IssueKind.Cycle, num3, 0, null, array);
					}
					return false;
				}
				return value2 == 2;
			}
			if (id == 0 || !nodes.TryGetValue(id, out var value3) || value3 == null || value3.ID != id)
			{
				result.Issues[id] = new Issue(IssueKind.InvalidCard, id);
				state[id] = 3;
				return false;
			}
			if (validateCombinations && !value3.IsEligible)
			{
				result.Issues[id] = new Issue(IssueKind.UnavailableCard, id);
				state[id] = 3;
				return false;
			}
			if (blockers.TryGetValue(id, out var value4))
			{
				result.Issues[id] = new Issue(IssueKind.Blocked, id, value4);
				state[id] = 3;
				return false;
			}
			state[id] = 1;
			path.Add(id);
			bool flag = true;
			array2 = value3.Requires;
			foreach (int num4 in array2)
			{
				if (!starting.Contains(num4) || num4 == 0 || !nodes.ContainsKey(num4))
				{
					if (!selected.Contains(num4))
					{
						if (validateCombinations)
						{
							result.Issues[id] = new Issue(IssueKind.MissingRequirement, id, num4);
							flag = false;
							break;
						}
					}
					else if (!Visit(num4))
					{
						if (!result.Issues.ContainsKey(id))
						{
							result.Issues[id] = new Issue(IssueKind.RejectedRequirement, id, num4, result.Issues[num4]);
						}
						flag = false;
						break;
					}
				}
			}
			path.RemoveAt(path.Count - 1);
			state[id] = (byte)(flag ? 2 : 3);
			if (flag)
			{
				result.OrderedIDs.Add(id);
			}
			return flag;
		}
	}
}
