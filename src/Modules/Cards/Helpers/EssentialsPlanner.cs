using System.Collections.Generic;

namespace KitchenCardsManager.Helpers;

/// <summary>
/// Decides which appliances a card that was just added to the run cannot work without and the kitchen
/// does not have yet. Pure (plain ids), so it is checked offline; the game side collects the ids
/// (CardsManagerController) and delivers the result as parcels at the front door.
///
/// The rules are the game's own:
/// <list type="bullet">
/// <item>HandleNewDish: every required process nobody provides gets its basic enabling appliance
/// (times its enabling count); every minimum ingredient nobody provides (and that is not blocked) gets an
/// ingredient parcel, one per dedicated provider.</item>
/// <item>GrantNecessaryAppliances (night only in the game): a dish that needs cleaning gets a sink when
/// there is no cleaning process; plates (mains that need them) and per-customer items get their provider
/// when the kitchen has none; a bigger group size gets a table when no table setup can seat it.</item>
/// </list>
/// Anything already in the kitchen, in a parcel or pending creation counts as present, so running the
/// plan after the game's own delivery never duplicates it.
/// </summary>
internal static class EssentialsPlanner
{
	internal enum DeliveryKind
	{
		Appliance,
		Ingredient
	}

	internal readonly struct Delivery
	{
		internal readonly DeliveryKind Kind;

		/// <summary>Appliance id, or the ingredient (item) id for an ingredient parcel.</summary>
		internal readonly int Id;

		/// <summary>Appliance that will appear (the provider for an ingredient parcel).</summary>
		internal readonly int ApplianceId;

		internal Delivery(DeliveryKind kind, int id, int applianceId)
		{
			Kind = kind;
			Id = id;
			ApplianceId = applianceId;
		}

		public override string ToString()
		{
			return ((Kind == DeliveryKind.Appliance) ? "appliance:" : "ingredient:") + Id;
		}
	}

	internal readonly struct ProcessNeed
	{
		internal readonly int ProcessId;

		/// <summary>The process' basic enabling appliance (weak variant already chosen), 0 when it has none.</summary>
		internal readonly int ApplianceId;

		internal readonly int Count;

		internal ProcessNeed(int processId, int applianceId, int count)
		{
			ProcessId = processId;
			ApplianceId = applianceId;
			Count = count;
		}
	}

	internal readonly struct ItemNeed
	{
		internal readonly int ItemId;

		/// <summary>Provider appliance (the item's dedicated provider, else the game's default provider), 0 when unknown.</summary>
		internal readonly int ProviderId;

		internal readonly bool Dedicated;

		internal ItemNeed(int itemId, int providerId, bool dedicated)
		{
			ItemId = itemId;
			ProviderId = providerId;
			Dedicated = dedicated;
		}
	}

	/// <summary>What one card needs.</summary>
	internal sealed class Needs
	{
		internal readonly List<ProcessNeed> Processes = new List<ProcessNeed>();

		internal readonly List<ItemNeed> Ingredients = new List<ItemNeed>();

		internal bool NeedsCleaning;

		internal int CleaningApplianceId;

		/// <summary>Items every customer needs (plates, per-customer items); only their provider matters.</summary>
		internal readonly List<ItemNeed> PerCustomer = new List<ItemNeed>();

		/// <summary>Largest group the card makes possible, 0 when the card does not change group sizes.</summary>
		internal int GroupSize;

		internal int TableApplianceId;

		internal bool IsEmpty => Processes.Count == 0 && Ingredients.Count == 0 && !NeedsCleaning && PerCustomer.Count == 0 && GroupSize <= 0;
	}

	/// <summary>What the kitchen already has (appliances, parcels and appliances still being created).</summary>
	internal sealed class KitchenState
	{
		internal readonly HashSet<int> Processes = new HashSet<int>();

		/// <summary>Items an ingredient provider, variable provider, ingredient parcel or pending request supplies.</summary>
		internal readonly HashSet<int> Items = new HashSet<int>();

		internal readonly HashSet<int> BlockedItems = new HashSet<int>();

		/// <summary>Items some appliance or parcel provides as its default item (plates, cups…).</summary>
		internal readonly HashSet<int> ProvidedItems = new HashSet<int>();

		internal bool HasCleaning;

		internal int MaxTableSeats;
	}

	internal static List<Delivery> Plan(Needs needs, KitchenState kitchen)
	{
		List<Delivery> plan = new List<Delivery>();
		if (needs == null || kitchen == null)
		{
			return plan;
		}
		// Appliances already chosen for this card (vanilla: one per dedicated provider / enabling appliance).
		HashSet<int> chosen = new HashSet<int>();
		HashSet<int> items = new HashSet<int>();
		foreach (ItemNeed need in needs.Ingredients)
		{
			if (need.ItemId == 0 || kitchen.Items.Contains(need.ItemId) || kitchen.BlockedItems.Contains(need.ItemId) || !items.Add(need.ItemId))
			{
				continue;
			}
			if (need.Dedicated && need.ProviderId != 0 && !chosen.Add(need.ProviderId))
			{
				continue;
			}
			plan.Add(new Delivery(DeliveryKind.Ingredient, need.ItemId, need.ProviderId));
		}
		foreach (ProcessNeed need2 in needs.Processes)
		{
			if (need2.ApplianceId == 0 || kitchen.Processes.Contains(need2.ProcessId) || !chosen.Add(need2.ApplianceId))
			{
				continue;
			}
			int count = (need2.Count < 1) ? 1 : need2.Count;
			for (int i = 0; i < count; i++)
			{
				plan.Add(new Delivery(DeliveryKind.Appliance, need2.ApplianceId, need2.ApplianceId));
			}
		}
		if (needs.NeedsCleaning && !kitchen.HasCleaning && needs.CleaningApplianceId != 0 && chosen.Add(needs.CleaningApplianceId))
		{
			plan.Add(new Delivery(DeliveryKind.Appliance, needs.CleaningApplianceId, needs.CleaningApplianceId));
		}
		foreach (ItemNeed need3 in needs.PerCustomer)
		{
			if (need3.ItemId == 0 || need3.ProviderId == 0 || kitchen.ProvidedItems.Contains(need3.ItemId) || !chosen.Add(need3.ProviderId))
			{
				continue;
			}
			plan.Add(new Delivery(DeliveryKind.Appliance, need3.ProviderId, need3.ProviderId));
		}
		if (needs.GroupSize > 0 && kitchen.MaxTableSeats < needs.GroupSize && needs.TableApplianceId != 0 && chosen.Add(needs.TableApplianceId))
		{
			plan.Add(new Delivery(DeliveryKind.Appliance, needs.TableApplianceId, needs.TableApplianceId));
		}
		return plan;
	}

	/// <summary>Seats a set of tables of one type offers (the game's GrantNecessaryAppliances.GetMaxSeats).</summary>
	internal static int MaxSeats(int perTable, int tableCount, bool canCombine)
	{
		if (tableCount <= 0)
		{
			return 0;
		}
		if (canCombine)
		{
			if (tableCount == 2)
			{
				return Clamp(perTable, 0, 3) * 2;
			}
			if (tableCount > 2)
			{
				return Clamp(perTable, 0, 3) * 2 + Clamp(perTable, 0, 2) * (tableCount - 2);
			}
		}
		return perTable;
	}

	private static int Clamp(int value, int min, int max)
	{
		return (value < min) ? min : ((value > max) ? max : value);
	}
}
