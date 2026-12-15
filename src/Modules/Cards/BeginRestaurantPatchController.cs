using System.Collections.Generic;
using Kitchen;
using PlateUpQoL.Cards.Helpers;
using KitchenData;
using KitchenMods;
using Unity.Entities;

namespace PlateUpQoL.Cards;

internal class BeginRestaurantPatchController : GameSystemBase, IModSystem
{
	private static BeginRestaurantPatchController _instance;

	private readonly HashSet<Entity> AppliedLayouts = new HashSet<Entity>();

	internal static string LastAutoAddSummary { get; private set; } = string.Empty;

	protected override void Initialise()
	{
		base.Initialise();
		_instance = this;
	}

	protected override void OnUpdate()
	{
		if (!global::PlateUpQoL.Core.QolGate.Cards) return;
		if (GameInfo.CurrentScene != SceneType.Franchise)
		{
			AppliedLayouts.Clear();
		}
	}

	protected override void OnDestroy()
	{
		if (_instance == this)
		{
			_instance = null;
		}
		AppliedLayouts.Clear();
		base.OnDestroy();
	}

	public static void ApplyAutoAddCards()
	{
		if (_instance == null || !NetworkHelper.IsHost() || GameInfo.CurrentScene != SceneType.Franchise || !_instance.HasSingleton<SPerformSceneTransition>() || _instance.GetSingleton<SPerformSceneTransition>().NextScene != SceneType.Kitchen || !_instance.GetComponentOfSingletonHolder<CItemLayoutMap, SSelectedLayoutPedestal>(out var result) || !_instance.EntityManager.Exists(result.Layout) || !_instance.Has<CSceneChangeData>(result.Layout) || !_instance.Has<SSceneData>(result.Layout) || !_instance.RequireBuffer(result.Layout, out DynamicBuffer<CStartingItem> comp) || !_instance.AppliedLayouts.Add(result.Layout))
		{
			return;
		}
		HashSet<int> hashSet = new HashSet<int>();
		for (int i = 0; i < comp.Length; i++)
		{
			hashSet.Add(comp[i].ID);
		}
		AddSettingUnlock(result.Layout, hashSet);
		DependencyPlanner.Result result2 = UnlockHelpers.PlanAutoAdd(hashSet);
		foreach (int orderedID in result2.OrderedIDs)
		{
			if (hashSet.Add(orderedID))
			{
				comp.Add(new CStartingItem
				{
					ID = orderedID
				});
			}
		}
		foreach (KeyValuePair<int, DependencyPlanner.Issue> issue in result2.Issues)
		{
			Unlock unlock;
			string text = (UnlockHelpers.TryGetUnlock(issue.Key, out unlock) ? UnlockHelpers.GetDisplayName(unlock) : issue.Key.ToString());
			CardsModule.LogWarning(CMText.Choose("Auto add skipped ", "自动添加已跳过 ", "Auto-Hinzufügen übersprungen für ") + text + ": " + UnlockHelpers.FormatAutoAddIssue(issue.Value));
		}
		LastAutoAddSummary = CMText.Choose($"Auto add: {result2.OrderedIDs.Count} added, {result2.Issues.Count} skipped.", $"自动添加：已添加 {result2.OrderedIDs.Count} 张，跳过 {result2.Issues.Count} 张。", $"Auto-Hinzufügen: {result2.OrderedIDs.Count} hinzugefügt, {result2.Issues.Count} übersprungen.");
		if (result2.OrderedIDs.Count > 0 || result2.Issues.Count > 0)
		{
			CardsModule.LogInfo(LastAutoAddSummary);
		}
	}

	internal static HashSet<int> GetKnownStartingUnlockIDs()
	{
		HashSet<int> hashSet = new HashSet<int>();
		if (_instance == null || GameInfo.CurrentScene != SceneType.Franchise)
		{
			return hashSet;
		}
		if (_instance.GetComponentOfSingletonHolder<CItemLayoutMap, SSelectedLayoutPedestal>(out var result) && _instance.EntityManager.Exists(result.Layout))
		{
			if (_instance.RequireBuffer(result.Layout, out DynamicBuffer<CStartingItem> comp))
			{
				for (int i = 0; i < comp.Length; i++)
				{
					hashSet.Add(comp[i].ID);
				}
			}
			AddSettingUnlock(result.Layout, hashSet);
		}
		if (_instance.GetEntityOfSingletonHolder<SSelectedLayoutPedestal>(out var result2))
		{
			AddSettingUnlock(result2, hashSet);
		}
		CSpeedrun result3;
		bool componentOfSingletonHolder = _instance.GetComponentOfSingletonHolder<CSpeedrun, SSelectedLayoutPedestal>(out result3);
		bool flag = false;
		bool flag2 = true;
		if (!componentOfSingletonHolder && _instance.HasSingleton<SFranchiseSelector>())
		{
			SFranchiseSelector singleton = _instance.GetSingleton<SFranchiseSelector>();
			if (singleton.SelectedFranchise != Entity.Null && _instance.EntityManager.Exists(singleton.SelectedFranchise) && _instance.Require<CFranchiseItem>(singleton.SelectedFranchise, out CFranchiseItem comp2))
			{
				flag = true;
				flag2 = singleton.RequiresAdditionalBase;
				foreach (int card in comp2.Cards)
				{
					hashSet.Add(card);
				}
			}
		}
		if (componentOfSingletonHolder)
		{
			hashSet.Add(result3.DishID);
		}
		else if (flag2)
		{
			CDishChoice result5;
			if (!flag && _instance.GetComponentOfSingletonHolder<CDishChoice, SFixedDishPedestal>(out var result4) && result4.Dish != 0)
			{
				hashSet.Add(result4.Dish);
			}
			else if (_instance.GetComponentOfSingletonHolder<CDishChoice, SDishPedestal>(out result5))
			{
				hashSet.Add(result5.Dish);
			}
		}
		hashSet.Remove(0);
		return hashSet;
	}

	private static void AddSettingUnlock(Entity map, HashSet<int> ids)
	{
		if (_instance.Require<CSetting>(map, out CSetting comp) && GameData.Main != null && GameData.Main.TryGet<RestaurantSetting>(comp.RestaurantSetting, out var output) && output.StartingUnlock != null && (!CardsModule.BlacklistModeEnabled || UnlockHelpers.GetEnabledState(output.StartingUnlock)))
		{
			ids.Add(output.StartingUnlock.ID);
		}
	}
}
