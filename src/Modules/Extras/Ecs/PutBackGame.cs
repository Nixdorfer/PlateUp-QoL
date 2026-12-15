using Kitchen;
using KitchenData;
using PlateUpQoL.Core;
using PlateUpQoL.Core.Settings.Registry;
using PlateUpQoL.Extras.Logic;
using Unity.Entities;

namespace PlateUpQoL.Extras.Ecs;

/// <summary>Reads the <see cref="PutBackFacts"/> of one chef / target pair from the host world (shared by the interaction and the item swap).</summary>
public static class PutBackGame
{
	/// <summary>Module gate open and F1 "put it back" on (host value).</summary>
	public static bool FeatureOn => QolGate.Extras && ExtrasSettings.PutBackOn;

	/// <summary>The facts; <paramref name="targetItem"/> = the splittable item in the target's slot (or Null).</summary>
	public static PutBackFacts Facts(EntityManager em, Entity chef, Entity target, out Entity held, out Entity targetItem)
	{
		held = Entity.Null;
		targetItem = Entity.Null;
		PutBackFacts f = new PutBackFacts
		{
			FeatureOn = FeatureOn,
			IsPlayer = em.HasComponent<CPlayer>(chef) && !em.HasComponent<CAutomatedInteractor>(chef)
		};
		if (!f.FeatureOn || chef == Entity.Null || !em.Exists(chef))
		{
			return f;
		}
		if (em.HasComponent<CToolUser>(chef))
		{
			Entity tool = em.GetComponentData<CToolUser>(chef).CurrentTool;
			f.TrayEquipped = tool != Entity.Null && em.Exists(tool) && em.HasComponent<CToolStorage>(tool);
		}
		if (em.HasComponent<CItemHolder>(chef))
		{
			held = em.GetComponentData<CItemHolder>(chef).HeldItem;
		}
		f.HoldsItem = held != Entity.Null && em.Exists(held) && em.HasComponent<CItem>(held);
		if (f.HoldsItem)
		{
			CItem item = em.GetComponentData<CItem>(held);
			f.HeldId = item.ID;
			f.HeldChanged = item.IsPartial || em.HasComponent<CItemUndergoingProcess>(held);
			f.HeldHasComponents = item.Items.Count > 1 || (item.Items.Count == 1 && item.Items[0] != item.ID);
			if (em.HasComponent<CSplittableItem>(held))
			{
				CSplittableItem own = em.GetComponentData<CSplittableItem>(held);
				f.HeldPartlySplit = own.RemainingCount < own.TotalCount;
			}
			f.HeldChanged |= em.HasComponent<CEquippableTool>(held) || em.HasComponent<CToolStorage>(held);
		}
		if (target == Entity.Null || !em.Exists(target))
		{
			return f;
		}
		f.TargetIsPlayer = em.HasComponent<CPlayer>(target) || target == chef;
		f.TargetBlocked = em.HasComponent<CPreventItemTransfer>(target) || em.HasComponent<CPreventUse>(target) || em.HasComponent<CIsOnFire>(target) || em.HasComponent<CCrateInbox>(target);
		if (em.HasComponent<CItemHolderPreventTransfer>(target))
		{
			CItemHolderPreventTransfer pt = em.GetComponentData<CItemHolderPreventTransfer>(target);
			f.TargetBlocked |= pt.PreventTakingFrom || pt.PreventInsertingInto;
		}
		if (!em.HasComponent<CItemHolder>(target))
		{
			return f;
		}
		Entity slot = em.GetComponentData<CItemHolder>(target).HeldItem;
		if (slot == Entity.Null || slot == held || !em.Exists(slot) || !em.HasComponent<CSplittableItem>(slot))
		{
			return f;
		}
		targetItem = slot;
		CSplittableItem split = em.GetComponentData<CSplittableItem>(slot);
		f.TargetSplittable = true;
		f.SubItem = split.SubItem;
		f.Remaining = split.RemainingCount;
		f.Total = split.TotalCount;
		f.SplitByComponents = split.SplitByComponents;
		f.CopySplit = split.CopySplit;
		return f;
	}

	/// <summary>The chef's hand portion would go back into the target's item right now.</summary>
	public static bool CanPutBack(EntityManager em, Entity chef, Entity target)
	{
		if (!FeatureOn)
		{
			return false;
		}
		PutBackFacts f = Facts(em, chef, target, out _, out _);
		return PutBackRules.Can(in f);
	}

	/// <summary>Name of an item for logs.</summary>
	public static string Name(int itemId)
	{
		return GameData.Main != null && GameData.Main.TryGet<Item>(itemId, out Item item, warn_if_fail: false) ? item.name + "#" + itemId : "#" + itemId;
	}
}
