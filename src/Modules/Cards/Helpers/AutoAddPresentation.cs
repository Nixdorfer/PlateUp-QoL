using System.Collections.Generic;
using KitchenData;

namespace PlateUpQoL.Cards.Helpers;

internal static class AutoAddPresentation
{
	private static readonly Dictionary<int, AutoAddIndicatorState> States = new Dictionary<int, AutoAddIndicatorState>();

	private static HashSet<int> StartingIDs = new HashSet<int>();

	private static int CatalogRevision = -1;

	private static int ViewsRevision = -1;

	private static object Preferences;

	private static bool ValidateCombinations;

	private static bool Initialised;

	internal static int Revision { get; private set; }

	internal static bool Refresh()
	{
		int catalogRevision = UnlockHelpers.CatalogRevision;
		int viewsRevision = CardsModule.SettingsRevision;
		object prefManager = CardsModule.PrefManager;
		bool value = default(bool);
		bool flag = !CardsModule.TryGetPreference<bool>("AddRemoveValidityCheck", out value) || value;
		HashSet<int> knownStartingUnlockIDs = BeginRestaurantPatchController.GetKnownStartingUnlockIDs();
		if (Initialised && CatalogRevision == catalogRevision && ViewsRevision == viewsRevision && Preferences == prefManager && ValidateCombinations == flag && StartingIDs.SetEquals(knownStartingUnlockIDs))
		{
			return false;
		}
		DependencyPlanner.Result result = UnlockHelpers.PlanAutoAdd(knownStartingUnlockIDs);
		HashSet<int> hashSet = new HashSet<int>();
		List<Unlock> list = new List<Unlock>();
		foreach (Unlock item in UnlockHelpers.GetAllUnlocksEnumerable())
		{
			hashSet.Add(item.ID);
			if (UnlockHelpers.GetAutoAddState(item))
			{
				list.Add(item);
			}
		}
		HashSet<int> hashSet2 = new HashSet<int>(result.OrderedIDs);
		hashSet2.UnionWith(knownStartingUnlockIDs);
		States.Clear();
		foreach (Unlock item2 in list)
		{
			States[item2.ID] = (result.Issues.TryGetValue(item2.ID, out var value2) ? ClassifyIssue(value2, hashSet) : (hashSet2.Contains(item2.ID) ? AutoAddIndicatorState.Ready : AutoAddIndicatorState.Blocked));
		}
		StartingIDs = knownStartingUnlockIDs;
		CatalogRevision = UnlockHelpers.CatalogRevision;
		ViewsRevision = viewsRevision;
		Preferences = prefManager;
		ValidateCombinations = flag;
		Initialised = true;
		Revision++;
		return true;
	}

	internal static AutoAddIndicatorState GetState(Unlock unlock)
	{
		if (unlock == null || !UnlockHelpers.GetAutoAddState(unlock))
		{
			return AutoAddIndicatorState.Hidden;
		}
		if (!UnlockHelpers.IsValidUnlock(unlock.ID))
		{
			return AutoAddIndicatorState.Blocked;
		}
		if (!Initialised || CatalogRevision != UnlockHelpers.CatalogRevision || ViewsRevision != CardsModule.SettingsRevision || Preferences != CardsModule.PrefManager)
		{
			Refresh();
		}
		if (!States.TryGetValue(unlock.ID, out var value))
		{
			return AutoAddIndicatorState.Blocked;
		}
		return value;
	}

	internal static AutoAddIndicatorState ClassifyIssue(DependencyPlanner.Issue issue, ISet<int> validIDs)
	{
		if (issue == null)
		{
			return AutoAddIndicatorState.Ready;
		}
		while (issue != null && issue.Kind == DependencyPlanner.IssueKind.RejectedRequirement)
		{
			issue = issue.Cause;
		}
		if (issue == null || issue.Kind != DependencyPlanner.IssueKind.MissingRequirement || issue.RelatedID == 0 || validIDs == null || !validIDs.Contains(issue.RelatedID))
		{
			return AutoAddIndicatorState.Blocked;
		}
		return AutoAddIndicatorState.MissingRequirement;
	}
}
