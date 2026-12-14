using System;
using System.Collections.Generic;

namespace PlateUpQoL.Desks.Logic;

/// <summary>One blueprint cabinet as the desks module sees it. Id is assigned by the module and only stable for this session.</summary>
public sealed class CabinetInfo
{
	public int Id;

	/// <summary>Tile position (rounded CPosition). Only used to re-bind cabinets after loading.</summary>
	public int PosX;

	public int PosZ;

	public int ApplianceId;

	public int Price;

	public CabFlags Flags;

	/// <summary>Chosen upgrade result (ApplianceID), 0 = random.</summary>
	public int ChosenUpgrade;

	/// <summary>Chosen enchantment result (ApplianceID), 0 = random.</summary>
	public int ChosenEnchant;

	/// <summary>The blueprint the choice was made for; a different blueprint in the cabinet drops the choice.</summary>
	public int ChosenFor;

	/// <summary>Bit mask of DeskKind: desks currently targeting this cabinet.</summary>
	public int TargetedBy;

	public bool Has(CabFlags flag)
	{
		return (Flags & flag) == flag;
	}

	public CabinetInfo Clone()
	{
		return (CabinetInfo)MemberwiseClone();
	}
}

/// <summary>
/// Pure desk / cabinet state (no game types): one total order per desk kind over every cabinet, plus a disabled set
/// ("0 = ignore"). Hidden cabinets keep their place in the order; disabling never changes the order (decision 4).
/// The host owns the authoritative copy; clients hold a copy decoded from the host's snapshot.
/// </summary>
public sealed class DeskModel
{
	public readonly Dictionary<int, CabinetInfo> Cabinets = new Dictionary<int, CabinetInfo>();

	public readonly List<int>[] Order = new List<int>[DeskKinds.Count];

	public readonly HashSet<int>[] Disabled = new HashSet<int>[DeskKinds.Count];

	/// <summary>Bumped on every change; the host broadcasts when it moves.</summary>
	public int Version;

	public int NextId = 1;

	/// <summary>Bit mask of DeskKind: kinds that have at least one desk in the restaurant.</summary>
	public int DesksPresent;

	public DeskModel()
	{
		for (int i = 0; i < DeskKinds.Count; i++)
		{
			Order[i] = new List<int>();
			Disabled[i] = new HashSet<int>();
		}
	}

	public void Touch()
	{
		Version++;
	}

	public CabinetInfo Get(int id)
	{
		return Cabinets.TryGetValue(id, out var cab) ? cab : null;
	}

	public List<int> OrderOf(DeskKind kind)
	{
		return Order[(int)kind];
	}

	public HashSet<int> DisabledOf(DeskKind kind)
	{
		return Disabled[(int)kind];
	}

	public bool IsEnabled(DeskKind kind, int cab)
	{
		return !Disabled[(int)kind].Contains(cab);
	}

	// ------------------------------------------------------------------ cabinets come and go

	public int AddCabinet(int posX, int posZ, NewCabinetPolicy policy)
	{
		int id = NextId++;
		Cabinets[id] = new CabinetInfo { Id = id, PosX = posX, PosZ = posZ };
		for (int k = 0; k < DeskKinds.Count; k++)
		{
			if (policy == NewCabinetPolicy.Top)
			{
				Order[k].Insert(0, id);
			}
			else
			{
				Order[k].Add(id);
			}
			if (policy == NewCabinetPolicy.AppendDisabled)
			{
				Disabled[k].Add(id);
			}
		}
		Touch();
		return id;
	}

	public bool RemoveCabinet(int id)
	{
		if (!Cabinets.Remove(id))
		{
			return false;
		}
		for (int k = 0; k < DeskKinds.Count; k++)
		{
			Order[k].Remove(id);
			Disabled[k].Remove(id);
		}
		Touch();
		return true;
	}

	/// <summary>
	/// Host: what the game shows for a cabinet now. A different blueprint than the one a choice was made for drops
	/// the choice (the priority stays: it belongs to the cabinet). Returns true when anything changed.
	/// </summary>
	public bool Observe(int id, int posX, int posZ, int applianceId, int price, CabFlags flags, int targetedBy)
	{
		CabinetInfo cab = Get(id);
		if (cab == null)
		{
			return false;
		}
		bool changed = cab.PosX != posX || cab.PosZ != posZ || cab.ApplianceId != applianceId || cab.Price != price || cab.Flags != flags || cab.TargetedBy != targetedBy;
		cab.PosX = posX;
		cab.PosZ = posZ;
		cab.ApplianceId = applianceId;
		cab.Price = price;
		cab.Flags = flags;
		cab.TargetedBy = targetedBy;
		if ((cab.ChosenUpgrade != 0 || cab.ChosenEnchant != 0) && cab.ChosenFor != applianceId)
		{
			cab.ChosenUpgrade = 0;
			cab.ChosenEnchant = 0;
			cab.ChosenFor = 0;
			changed = true;
		}
		if (changed)
		{
			Touch();
		}
		return changed;
	}

	// ------------------------------------------------------------------ edits (all go through DeskOps on the host)

	/// <summary>Moves cab right before <paramref name="before" /> (0 or unknown = to the end). Hidden cabinets keep their places.</summary>
	public bool Move(DeskKind kind, int cab, int before)
	{
		List<int> order = Order[(int)kind];
		int from = order.IndexOf(cab);
		if (from < 0 || cab == before)
		{
			return false;
		}
		order.RemoveAt(from);
		int to = (before == 0) ? -1 : order.IndexOf(before);
		if (to < 0)
		{
			order.Add(cab);
		}
		else
		{
			order.Insert(to, cab);
		}
		if (order.IndexOf(cab) == from)
		{
			return false;
		}
		Touch();
		return true;
	}

	public bool SetEnabled(DeskKind kind, int cab, bool on)
	{
		if (!Cabinets.ContainsKey(cab))
		{
			return false;
		}
		bool changed = on ? Disabled[(int)kind].Remove(cab) : Disabled[(int)kind].Add(cab);
		if (changed)
		{
			Touch();
		}
		return changed;
	}

	/// <summary>Enables / disables every cabinet the page shows; hidden ones are left alone.</summary>
	public bool SetAll(DeskKind kind, bool on)
	{
		bool changed = false;
		foreach (CabinetInfo cab in Cabinets.Values)
		{
			if (DeskRules.Visible(kind, cab))
			{
				changed |= on ? Disabled[(int)kind].Remove(cab.Id) : Disabled[(int)kind].Add(cab.Id);
			}
		}
		if (changed)
		{
			Touch();
		}
		return changed;
	}

	/// <summary>Default order for a kind: by tile position (front row first, then left to right), all enabled.</summary>
	public void Reset(DeskKind kind)
	{
		List<int> order = Order[(int)kind];
		order.Sort(delegate(int a, int b)
		{
			CabinetInfo ca = Cabinets[a];
			CabinetInfo cb = Cabinets[b];
			int c = ca.PosZ.CompareTo(cb.PosZ);
			if (c == 0)
			{
				c = ca.PosX.CompareTo(cb.PosX);
			}
			return (c == 0) ? a.CompareTo(b) : c;
		});
		Disabled[(int)kind].Clear();
		Touch();
	}

	/// <summary>Chooses the upgrade / enchantment result for a cabinet (0 = random) for the blueprint it holds now.</summary>
	public bool Choose(int cab, bool enchant, int applianceId)
	{
		CabinetInfo info = Get(cab);
		if (info == null)
		{
			return false;
		}
		if (enchant)
		{
			info.ChosenEnchant = applianceId;
		}
		else
		{
			info.ChosenUpgrade = applianceId;
		}
		info.ChosenFor = (info.ChosenUpgrade != 0 || info.ChosenEnchant != 0) ? info.ApplianceId : 0;
		Touch();
		return true;
	}

	/// <summary>
	/// A chosen result was just applied (decision 1): the choice is one-shot and the cabinet is greyed for research
	/// and enchanting desks so a second improvement can't overwrite it. The player can re-enable it.
	/// </summary>
	public void OnChosenApplied(int cab)
	{
		CabinetInfo info = Get(cab);
		if (info == null)
		{
			return;
		}
		info.ChosenUpgrade = 0;
		info.ChosenEnchant = 0;
		info.ChosenFor = 0;
		Disabled[(int)DeskKind.Research].Add(cab);
		Disabled[(int)DeskKind.Enchant].Add(cab);
		Touch();
	}

	// ------------------------------------------------------------------ views

	/// <summary>Cabinets the page shows, in priority order.</summary>
	public List<CabinetInfo> VisibleInOrder(DeskKind kind)
	{
		List<CabinetInfo> list = new List<CabinetInfo>();
		foreach (int id in Order[(int)kind])
		{
			CabinetInfo cab = Get(id);
			if (cab != null && DeskRules.Visible(kind, cab))
			{
				list.Add(cab);
			}
		}
		return list;
	}

	/// <summary>Displayed priority: 1..k over the visible, enabled cabinets; 0 for disabled or hidden ones (decision 4: greyed cells are skipped).</summary>
	public int Number(DeskKind kind, int cab)
	{
		if (!IsEnabled(kind, cab))
		{
			return 0;
		}
		int n = 0;
		foreach (CabinetInfo c in VisibleInOrder(kind))
		{
			if (IsEnabled(kind, c.Id))
			{
				n++;
				if (c.Id == cab)
				{
					return n;
				}
			}
		}
		return 0;
	}

	/// <summary>UI drag: the cabinet that ends up right after <paramref name="cab" /> when it is dropped at visible index <paramref name="index" /> (0 = end).</summary>
	public int BeforeForVisibleIndex(DeskKind kind, int cab, int index)
	{
		List<CabinetInfo> visible = VisibleInOrder(kind);
		visible.RemoveAll((CabinetInfo c) => c.Id == cab);
		if (index < 0)
		{
			index = 0;
		}
		return (index >= visible.Count) ? 0 : visible[index].Id;
	}

	public DeskModel Clone()
	{
		DeskModel copy = new DeskModel
		{
			Version = Version,
			NextId = NextId,
			DesksPresent = DesksPresent
		};
		foreach (KeyValuePair<int, CabinetInfo> pair in Cabinets)
		{
			copy.Cabinets[pair.Key] = pair.Value.Clone();
		}
		for (int k = 0; k < DeskKinds.Count; k++)
		{
			copy.Order[k].AddRange(Order[k]);
			copy.Disabled[k].UnionWith(Disabled[k]);
		}
		return copy;
	}
}

/// <summary>Which cabinets each page shows and how they look. Pure, shared by host and clients.</summary>
public static class DeskRules
{
	public static bool Visible(DeskKind kind, CabinetInfo cab)
	{
		if (!cab.Has(CabFlags.InUse))
		{
			return false;
		}
		switch (kind)
		{
		case DeskKind.Research:
			return cab.Has(CabFlags.CanUpgrade);
		case DeskKind.Enchant:
			return cab.Has(CabFlags.CanEnchant);
		case DeskKind.Discount:
			return cab.Price > 1 || cab.Has(CabFlags.MadeFree);
		default:
			return true;
		}
	}

	/// <summary>The "Upgrade" page: every cabinet whose blueprint has an upgrade or an enchantment.</summary>
	public static bool UpgradePageVisible(CabinetInfo cab)
	{
		return cab.Has(CabFlags.InUse) && (cab.Has(CabFlags.CanUpgrade) || cab.Has(CabFlags.CanEnchant));
	}

	public static CopyState CopyStateOf(CabinetInfo cab)
	{
		if (cab.Has(CabFlags.Copied))
		{
			return CopyState.Full;
		}
		return cab.Has(CabFlags.OrigIsCopy) ? CopyState.OriginalIsCopy : CopyState.Normal;
	}

	/// <summary>
	/// Choice rule (decisions 2026-12-14, #9): research and enchanting desks share one improvement per cabinet per
	/// night (vanilla <c>HasBeenUpgraded</c>), so whichever desk finishes first wins. A cabinet whose upgrade result
	/// is chosen while its enchantment is left random is left to research desks: an enchanting desk must not take it
	/// (its random enchantment would replace the chosen upgrade), and the same the other way round. With both chosen
	/// either desk may take it; with neither chosen both may.
	/// </summary>
	public static bool LeftForOtherDesk(DeskKind kind, CabinetInfo cab)
	{
		if (cab == null || cab.ChosenFor == 0 || cab.ChosenFor != cab.ApplianceId)
		{
			return false;
		}
		bool upgrade = cab.ChosenUpgrade != 0;
		bool enchant = cab.ChosenEnchant != 0;
		switch (kind)
		{
		case DeskKind.Research:
			return enchant && !upgrade;
		case DeskKind.Enchant:
			return upgrade && !enchant;
		default:
			return false;
		}
	}

	/// <summary>Done for tonight (vanilla resets these flags at the start of each night).</summary>
	public static bool DoneTonight(DeskKind kind, CabinetInfo cab)
	{
		switch (kind)
		{
		case DeskKind.Research:
		case DeskKind.Enchant:
			return cab.Has(CabFlags.Upgraded);
		case DeskKind.Discount:
			return cab.Has(CabFlags.MadeFree);
		default:
			return false;
		}
	}

	/// <summary>Price after a discount desk: vanilla halves (rounding up); with the desk-nerf status not below a quarter of the purchase cost.</summary>
	public static int DiscountedPrice(int price, int purchaseCost, bool deskNerfs)
	{
		int halved = (int)Math.Ceiling(price / 2.0);
		if (deskNerfs)
		{
			halved = (int)Math.Ceiling(Math.Max(halved, purchaseCost / 4.0));
		}
		return halved;
	}
}
