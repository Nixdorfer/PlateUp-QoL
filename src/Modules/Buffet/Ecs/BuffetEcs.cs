using System;
using System.Collections.Generic;
using Kitchen;
using KitchenData;
using PlateUpQoL.Buffet.Logic;
using Unity.Entities;

namespace PlateUpQoL.Buffet.Ecs;

/// <summary>
/// Shared host reads of the buffet override. A customer's plated-order walk keeps no QoL state: the plate (and every later piece)
/// is taken off the order item with the vanilla piecemeal mechanism (<c>COriginalOrderBeforePiecemeal</c> keeps the full list,
/// <c>CItem.Items</c> what is still to take), so the phase is read from vanilla components alone and nothing new is ever saved
/// (customers do not exist at night, when the game saves).
/// </summary>
public static class BuffetEcs
{
	private static readonly Dictionary<int, HashSet<int>> MandatoryCache = new Dictionary<int, HashSet<int>>();

	private static readonly Dictionary<int, bool> SplittableCache = new Dictionary<int, bool>();

	private static readonly Dictionary<int, bool> PiecemealCache = new Dictionary<int, bool>();

	/// <summary>Game data was rebuilt: drop the caches.</summary>
	public static void ResetCaches()
	{
		MandatoryCache.Clear();
		SplittableCache.Clear();
		PiecemealCache.Clear();
	}

	public static int[] Arr(ItemList list)
	{
		int[] a = new int[list.Count];
		for (int i = 0; i < a.Length; i++)
		{
			a[i] = list[i];
		}
		return a;
	}

	/// <summary>The order's full component list (before any piece was taken) and what is still to take.</summary>
	public static void OrderLists(EntityManager em, Entity orderItem, out int[] original, out int[] current, out bool hasOriginal)
	{
		original = new int[0];
		current = new int[0];
		hasOriginal = false;
		if (orderItem == Entity.Null || !em.Exists(orderItem) || !em.HasComponent<CItem>(orderItem))
		{
			return;
		}
		current = Arr(em.GetComponentData<CItem>(orderItem).Items);
		if (em.HasComponent<COriginalOrderBeforePiecemeal>(orderItem))
		{
			hasOriginal = true;
			original = Arr(em.GetComponentData<COriginalOrderBeforePiecemeal>(orderItem).OriginalItems);
		}
		else
		{
			original = current;
		}
	}

	/// <summary>
	/// The order's plate phase. Dishes the game itself serves piece by piece (<c>Item.CanBeOrderedPiecemeal</c>, e.g. breakfast:
	/// vanilla AcceptIntoPiecemealSatisfaction hands out their plate first) stay vanilla: always <see cref="PlatePhase.NotPlated"/>,
	/// so a chef-served piecemeal plate is never read as a buffet plate (no hand plate, no extra dirty plate, no plate trip).
	/// </summary>
	public static PlatePhase Phase(EntityManager em, CWaitingForItem order)
	{
		if (IsVanillaPiecemeal(order.ItemID))
		{
			return PlatePhase.NotPlated;
		}
		OrderLists(em, order.Item, out int[] original, out int[] current, out _);
		return BuffetRules.PhaseOf(original, current, order.Satisfied);
	}

	/// <summary>The game serves this dish piece by piece itself (<c>Item.CanBeOrderedPiecemeal</c>), cached per id.</summary>
	public static bool IsVanillaPiecemeal(int itemId)
	{
		if (PiecemealCache.TryGetValue(itemId, out bool v))
		{
			return v;
		}
		v = false;
		try
		{
			v = GameData.Main != null && GameData.Main.TryGet<Item>(itemId, out Item item, warn_if_fail: false) && item.CanBeOrderedPiecemeal;
		}
		catch (Exception)
		{
			v = false;
		}
		PiecemealCache[itemId] = v;
		return v;
	}

	/// <summary>The proposal moves a whole dish that is served in portions (vanilla AcceptIntoOrderSatisfaction never accepts it).</summary>
	public static bool IsWholeSplittable(EntityManager em, Entity item)
	{
		return item != Entity.Null && em.Exists(item) && em.HasComponent<CSplittableItem>(item);
	}

	/// <summary>Mandatory components of the ordered item group (its sets with Min &gt; 0), cached per id.</summary>
	public static HashSet<int> MandatoryOf(int itemId)
	{
		if (MandatoryCache.TryGetValue(itemId, out HashSet<int> m))
		{
			return m;
		}
		List<(IList<int>, int, bool)> sets = new List<(IList<int>, int, bool)>();
		try
		{
			if (GameData.Main != null && GameData.Main.TryGet<ItemGroup>(itemId, out ItemGroup group, warn_if_fail: false) && group.DerivedSets != null)
			{
				foreach (ItemGroup.ItemSet set in group.DerivedSets)
				{
					List<int> ids = new List<int>();
					if (set.Items != null)
					{
						foreach (Item i in set.Items)
						{
							if (i != null)
							{
								ids.Add(i.ID);
							}
						}
					}
					sets.Add((ids, set.Min, set.IsMandatory));
				}
			}
		}
		catch (Exception)
		{
			sets.Clear();
		}
		m = BuffetRules.Mandatory(sets);
		MandatoryCache[itemId] = m;
		return m;
	}

	/// <summary>Served in portions (vanilla <c>Item.IsSplittable</c> or split by copying), cached per id.</summary>
	public static bool IsSplittable(int itemId)
	{
		if (SplittableCache.TryGetValue(itemId, out bool s))
		{
			return s;
		}
		s = false;
		try
		{
			if (GameData.Main != null && GameData.Main.TryGet<Item>(itemId, out Item item, warn_if_fail: false))
			{
				s = item.IsSplittable || item.SplitByCopying;
			}
		}
		catch (Exception)
		{
			s = false;
		}
		SplittableCache[itemId] = s;
		return s;
	}

	public static BuffetKind KindOf(EntityManager em, Entity appliance)
	{
		if (appliance == Entity.Null || !em.Exists(appliance))
		{
			return BuffetKind.None;
		}
		return BuffetRules.KindOf(em.HasComponent<CProvidesBuffet>(appliance), em.HasComponent<CItemProvider>(appliance), em.HasComponent<CItemHolder>(appliance));
	}

	/// <summary>Why <paramref name="item"/> may not go onto <paramref name="destination"/> (null = allowed or not a buffet). L10n key.</summary>
	public static string RefuseReason(EntityManager em, Entity destination, CItem item)
	{
		BuffetKind kind = KindOf(em, destination);
		if (kind == BuffetKind.None)
		{
			return null;
		}
		return BuffetRules.RefuseReason(kind, item.ID, Arr(item.Items), IsSplittable(item.ID));
	}

	/// <summary>Units a buffet source can still give (provider: available; splittable held item: portions left; else 1).</summary>
	public static int Units(EntityManager em, Entity source)
	{
		if (em.HasComponent<CItemProvider>(source))
		{
			return BuffetRules.Units(true, em.GetComponentData<CItemProvider>(source).Available, false, 0);
		}
		if (em.HasComponent<CItemHolder>(source))
		{
			Entity held = em.GetComponentData<CItemHolder>(source).HeldItem;
			if (held != Entity.Null && em.Exists(held) && em.HasComponent<CSplittableItem>(held))
			{
				return BuffetRules.Units(false, 0, true, em.GetComponentData<CSplittableItem>(held).RemainingCount);
			}
			return held == Entity.Null ? 0 : 1;
		}
		return 0;
	}

	/// <summary>A plate stack of the whitelist (K-U3 / design K.0): vanilla stacks, the self-cleaning one by setting.</summary>
	public static bool IsStack(EntityManager em, Entity e, bool selfCleaning)
	{
		return e != Entity.Null && em.Exists(e) && em.HasComponent<CAppliance>(e) && em.HasComponent<CItemProvider>(e) && !em.HasComponent<CProvidesBuffet>(e)
			&& BuffetRules.IsPlateStack(em.GetComponentData<CAppliance>(e).ID, selfCleaning);
	}

	/// <summary>The table set of a proposal's destination (grab point part or the set itself), as vanilla <c>GetProposalTableSet</c>.</summary>
	public static Entity TableSetOf(EntityManager em, Entity destination)
	{
		if (destination == Entity.Null || !em.Exists(destination))
		{
			return Entity.Null;
		}
		if (em.HasComponent<CPartOfTableSet>(destination))
		{
			return em.GetComponentData<CPartOfTableSet>(destination).TableSet;
		}
		return em.HasComponent<CTableSet>(destination) ? destination : Entity.Null;
	}

	/// <summary>Position of a table set (its first part), for the room check.</summary>
	public static bool TablePosition(EntityManager em, Entity tableSet, out UnityEngine.Vector3 position)
	{
		position = default(UnityEngine.Vector3);
		if (tableSet == Entity.Null || !em.Exists(tableSet))
		{
			return false;
		}
		if (em.HasComponent<CTableSetParts>(tableSet))
		{
			DynamicBuffer<CTableSetParts> parts = em.GetBuffer<CTableSetParts>(tableSet);
			for (int i = 0; i < parts.Length; i++)
			{
				Entity p = parts[i].Entity;
				if (p != Entity.Null && em.Exists(p) && em.HasComponent<CPosition>(p))
				{
					position = em.GetComponentData<CPosition>(p).Position;
					return true;
				}
			}
		}
		if (em.HasComponent<CPosition>(tableSet))
		{
			position = em.GetComponentData<CPosition>(tableSet).Position;
			return true;
		}
		return false;
	}
}
