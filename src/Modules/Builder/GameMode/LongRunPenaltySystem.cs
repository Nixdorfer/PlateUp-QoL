using System;
using System.Collections.Generic;
using Kitchen;
using KitchenData;
using KitchenMods;
using PlateUpQoL.Core;
using Unity.Collections;
using Unity.Entities;
using Unity.Mathematics;
using UnityEngine;

namespace PlateUpQoL.Builder.GameMode;

/// <summary>Why a group left unserved in long run.</summary>
public enum LeaveReason
{
	/// <summary>Its patience ran out (seated / at a stand / waiting for food).</summary>
	Impatient = 0,

	/// <summary>Front group of the queue when the queue's patience ran out.</summary>
	Queue = 1
}

/// <summary>What the last long-run charge did (self-test and log).</summary>
public struct LongRunCharge
{
	public Entity Group;

	public LeaveReason Reason;

	/// <summary>True when the group had ordered (base = its meal), false for the members × average main estimate.</summary>
	public bool Ordered;

	public int Base;

	public float Factor;

	public int Penalty;

	public int Charged;

	public int MoneyBefore;

	public int MoneyAfter;

	public int Frame;
}

/// <summary>
/// Long run (host): charges each group that left unserved ceil(base × k) coins, base = Σ Reward of its current course
/// (<c>CWaitingForItem</c>, served or not) or, before it ordered, members × the menu's average main-dish Reward
/// (<see cref="GameModeRules.UnorderedBase"/>). Money never goes below 0. A negative vanilla money popup shows the amount at the group.
/// Groups come from <see cref="LongRunPatches"/> (impatience lambda / queue); when the impatience hook is missing the system
/// finds them itself (groups starting to leave with active patience ≤ 0). Each group is charged once. No saved state:
/// the pending set lives one frame, the charged set is in memory only.
/// </summary>
[UpdateInGroup(typeof(UpdateCustomerStatesGroup))]
[UpdateBefore(typeof(GroupHandleStartLeaving))]
public class LongRunPenaltySystem : RestaurantSystem, IModSystem
{
	private static readonly List<(Entity group, LeaveReason reason)> PendingList = new List<(Entity, LeaveReason)>();

	private static readonly HashSet<Entity> Charged = new HashSet<Entity>();

	public static LongRunPenaltySystem Current { get; private set; }

	/// <summary>Self-test: the last charge and how many groups were charged.</summary>
	public static LongRunCharge? Last;

	public static int Charges;

	public static int TotalCharged;

	/// <summary>Self-test: coins taken from groups (not from <see cref="LongRunPenalty.Charge(int, Vector3)"/>) since the last reset.</summary>
	public static int GroupCharged;

	/// <summary>Self-test: every group charge since the last reset, by group (another group's charge never hides this one).</summary>
	public static readonly Dictionary<Entity, LongRunCharge> ByGroup = new Dictionary<Entity, LongRunCharge>();

	/// <summary>Self-test: how many times each group was charged since the last reset (must stay 1).</summary>
	public static readonly Dictionary<Entity, int> CountByGroup = new Dictionary<Entity, int>();

	/// <summary>Groups waiting for this system (self-test).</summary>
	public static int Pending => PendingList.Count;

	private EntityQuery Money;

	private EntityQuery MenuItems;

	private EntityQuery Fallback;

	protected override void Initialise()
	{
		base.Initialise();
		Money = GetEntityQuery(typeof(SMoney));
		MenuItems = GetEntityQuery(new QueryHelper().All(typeof(CMenuItem)).None(typeof(CDisabledMenuItem)));
		Fallback = GetEntityQuery(new QueryHelper().All(typeof(CCustomerGroup), typeof(CGroupStartLeaving), typeof(CPatience)));
	}

	/// <summary>A group left unserved (called by the long-run patches).</summary>
	public static void Enqueue(Entity group, LeaveReason reason)
	{
		if (!QolGate.Builder)
		{
			return;
		}
		PendingList.Add((group, reason));
	}

	protected override void OnUpdate()
	{
		if (!QolGate.Builder)
		{
			PendingList.Clear();
			return;
		}
		Current = this;
		if (GameModeRules.Current != GameModeKind.LongRun)
		{
			PendingList.Clear();
			return;
		}
		if (!LongRunPatches.ImpatienceHooked)
		{
			CollectFallback();
		}
		if (PendingList.Count == 0)
		{
			return;
		}
		float k = GameModeRules.CurrentPenaltyFactor;
		List<(Entity group, LeaveReason reason)> work = new List<(Entity, LeaveReason)>(PendingList);
		PendingList.Clear();
		foreach ((Entity group, LeaveReason reason) in work)
		{
			try
			{
				ChargeGroup(group, reason, k);
			}
			catch (Exception ex)
			{
				Debug.LogWarning("[QoL/GameMode] long run: penalty for a group failed: " + ex.Message);
			}
		}
		if (Charged.Count > 4096)
		{
			Charged.Clear();
		}
	}

	private void CollectFallback()
	{
		using NativeArray<Entity> groups = Fallback.ToEntityArray(Allocator.Temp);
		foreach (Entity g in groups)
		{
			CPatience p = EntityManager.GetComponentData<CPatience>(g);
			if (p.Active && p.RemainingTime <= 0f && !Charged.Contains(g))
			{
				PendingList.Add((g, LeaveReason.Impatient));
			}
		}
	}

	private void ChargeGroup(Entity group, LeaveReason reason, float k)
	{
		EntityManager em = EntityManager;
		if (!em.Exists(group) || !em.HasComponent<CCustomerGroup>(group) || !Charged.Add(group))
		{
			return;
		}
		bool ordered = false;
		int baseReward;
		List<int> rewards = new List<int>();
		if (em.HasComponent<CWaitingForItem>(group))
		{
			DynamicBuffer<CWaitingForItem> items = em.GetBuffer<CWaitingForItem>(group);
			for (int i = 0; i < items.Length; i++)
			{
				rewards.Add(items[i].Reward);
			}
			ordered = items.Length > 0;
		}
		if (ordered)
		{
			baseReward = GameModeRules.MealBase(rewards);
		}
		else
		{
			int members = em.HasComponent<CGroupMember>(group) ? em.GetBuffer<CGroupMember>(group).Length : 1;
			baseReward = GameModeRules.UnorderedBase(members, MainRewards());
		}
		int penalty = GameModeRules.Penalty(baseReward, k);
		Vector3 pos = em.HasComponent<CPosition>(group) ? (Vector3)em.GetComponentData<CPosition>(group).Position : Vector3.zero;
		LongRunCharge c = Pay(penalty, pos);
		c.Group = group;
		c.Reason = reason;
		c.Ordered = ordered;
		c.Base = baseReward;
		c.Factor = k;
		Last = c;
		Charges++;
		GroupCharged += c.Charged;
		ByGroup[group] = c;
		CountByGroup[group] = (CountByGroup.TryGetValue(group, out int n) ? n : 0) + 1;
		Debug.Log("[QoL/GameMode] long run: group left unserved (" + reason + (ordered ? ", meal " : ", not ordered, estimate ") + baseReward + " × " + k + ") → charged " + c.Charged + " (money " + c.MoneyBefore + " → " + c.MoneyAfter + ").");
	}

	/// <summary>Takes up to <paramref name="penalty"/> coins (never below 0) and shows the amount at <paramref name="pos"/>.</summary>
	internal LongRunCharge Pay(int penalty, Vector3 pos)
	{
		LongRunCharge c = new LongRunCharge { Penalty = penalty, Frame = UnityEngine.Time.frameCount, MoneyBefore = -1, MoneyAfter = -1 };
		if (Money.CalculateEntityCount() != 1)
		{
			return c;
		}
		int money = Money.GetSingleton<SMoney>().Amount;
		int after = GameModeRules.Pay(money, penalty, out int charged);
		c.MoneyBefore = money;
		c.MoneyAfter = after;
		c.Charged = charged;
		if (charged > 0)
		{
			Money.SetSingleton((SMoney)after);
			TotalCharged += charged;
			ShowPopup(-charged, pos);
		}
		return c;
	}

	private void ShowPopup(int change, Vector3 pos)
	{
		try
		{
			EntityManager em = EntityManager;
			Entity e = em.CreateEntity();
			em.AddComponentData(e, new CMoneyPopup { Change = change });
			em.AddComponentData(e, new CPosition(pos));
			em.AddComponentData(e, new CLifetime(1f));
			em.AddComponentData(e, new CRequiresView { Type = ViewType.MoneyPopup });
		}
		catch (Exception ex)
		{
			Debug.LogWarning("[QoL/GameMode] long run: money popup failed: " + ex.Message);
		}
	}

	/// <summary>Reward of every enabled main dish on today's menu (for groups that left before ordering).</summary>
	internal List<int> MainRewards()
	{
		List<int> rewards = new List<int>();
		using NativeArray<CMenuItem> items = MenuItems.ToComponentDataArray<CMenuItem>(Allocator.Temp);
		foreach (CMenuItem m in items)
		{
			if (m.Phase == MenuPhase.Main && GameData.Main.TryGet(m.Item, out Item item))
			{
				rewards.Add(item.Reward);
			}
		}
		return rewards;
	}

	/// <summary>Self-test: forget charged groups and counters.</summary>
	internal static void ResetStats()
	{
		Last = null;
		Charges = 0;
		TotalCharged = 0;
		GroupCharged = 0;
		ByGroup.Clear();
		CountByGroup.Clear();
	}
}

/// <summary>
/// Long-run coin penalty for other features (contract, design §1; e.g. WP15 takeout orders that time out).
/// Only charges in long run with a factor above 0 (host); returns the coins actually taken.
/// </summary>
public static class LongRunPenalty
{
	/// <summary>Charges ceil(<paramref name="baseReward"/> × k) at <paramref name="pos"/> (money popup). 0 when not long run, k = 0, no restaurant, or not the host.</summary>
	public static int Charge(int baseReward, float3 pos) => Charge(baseReward, new Vector3(pos.x, pos.y, pos.z));

	public static int Charge(int baseReward, Vector3 pos)
	{
		if (!QolGate.Builder)
		{
			return 0;
		}
		LongRunPenaltySystem system = LongRunPenaltySystem.Current;
		if (system == null || GameModeRules.Current != GameModeKind.LongRun)
		{
			return 0;
		}
		int penalty = GameModeRules.Penalty(baseReward, GameModeRules.CurrentPenaltyFactor);
		if (penalty <= 0)
		{
			return 0;
		}
		try
		{
			return system.Pay(penalty, pos).Charged;
		}
		catch (Exception ex)
		{
			Debug.LogWarning("[QoL/GameMode] long run: charge failed: " + ex.Message);
			return 0;
		}
	}
}
