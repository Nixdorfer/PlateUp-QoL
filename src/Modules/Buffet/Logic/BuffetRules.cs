using System;
using System.Collections.Generic;
using System.Globalization;
using System.Text;

namespace PlateUpQoL.Buffet.Logic;

/// <summary>Which of the vanilla buffet counters (K-U1: no new appliance, only the rules change).</summary>
public enum BuffetKind
{
	/// <summary>Not a buffet counter.</summary>
	None,

	/// <summary>Buffet Counter / Buffet Counter - Heated: one item holder; only food served in portions (splittable).</summary>
	Big,

	/// <summary>Buffet Platter (Prep Station): several portions of one food; only single portions (not splittable).</summary>
	Multi
}

/// <summary>Where one plated order of a customer stands (decided from the vanilla order item alone; no QoL component).</summary>
public enum PlatePhase
{
	/// <summary>The order has no plate (soup, sides, desserts): vanilla buffet rules.</summary>
	NotPlated,

	/// <summary>Plated order, plate not taken yet (K-U5: fetched only when the whole order can be taken).</summary>
	NeedsPlate,

	/// <summary>Plate taken (the order item lost its plate, vanilla <c>COriginalOrderBeforePiecemeal</c> keeps the full list).</summary>
	Holding,

	/// <summary>Nothing left to take.</summary>
	Done
}

/// <summary>One thing a buffet source can give a customer for one order: the source and the order components it covers.</summary>
public struct BuffetOffer
{
	public long Source;

	public int[] Gives;

	public BuffetOffer(long source, int[] gives)
	{
		Source = source;
		Gives = gives;
	}
}

/// <summary>A customer (group member) of the plate planner (<see cref="BuffetRules.PlanPlates"/>).</summary>
public sealed class PlateCandidate
{
	/// <summary>Stable key (group entity index × 16 + member index).</summary>
	public long Key;

	/// <summary>Room of the customer's table (K-U3).</summary>
	public int Room;

	/// <summary>Components still to take from the buffets (the plate excluded).</summary>
	public int[] Needs = new int[0];

	/// <summary>What the buffets offer this customer this frame.</summary>
	public List<BuffetOffer> Offers = new List<BuffetOffer>();

	/// <summary>Already holds a plate: reserves its food first, never gets a second plate.</summary>
	public bool Holding;

	/// <summary>Already walking to a plate stack: keeps its turn before customers who have not started.</summary>
	public bool Walking;
}

/// <summary>
/// The pure rules of the buffet override (WP18, design §2 K + user K-U1..K-U6): what may be put on which buffet counter, which plate
/// stacks count, the plated-order walk (plate → main portion → each extra → back to the seat) and the plate planner that sends a
/// customer to a plate stack only when the whole order can be taken. No Unity / game types: linked into tests/Buffet/OfflineTests and
/// repeated on Mono by the in-game self-test.
/// </summary>
public static class BuffetRules
{
	public const int Plate = 793377380;

	public const int PlateDirty = 1517992271;

	public const int PlateDirtyWithFood = -1527669626;

	public const int PlateDirtyWithBone = 348289471;

	public const int PlateDirtySoaked = 1882569246;

	public const int PlateStack = 1313469794;

	public const int PlateStackStarting = 380220741;

	public const int PlateStackWeak = -951016989;

	public const int PlateStackSelfCleaning = 540526865;

	public const int BuffetCounter = -773196462;

	public const int BuffetCounterHeated = 524986663;

	public const int BuffetPlatter = -1228506595;

	/// <summary>Portions of the vanilla Buffet Platter (CItemProvider.Maximum).</summary>
	public const int VanillaPlatterMax = 3;

	/// <summary>Host push period of <c>buffet.plates</c> while nothing changes (seconds).</summary>
	public const float PlatesPushPeriod = 1f;

	public const string PlatesTag = "BP1";

	private static readonly int[] PlateFamily = { Plate, PlateDirty, PlateDirtyWithFood, PlateDirtyWithBone, PlateDirtySoaked };

	private static readonly int[] Stacks = { PlateStack, PlateStackStarting, PlateStackWeak };

	// ---------------------------------------------------------------- R1 / R2: what goes on a counter

	/// <summary>A clean or dirty plate.</summary>
	public static bool IsPlateFamily(int id) => Array.IndexOf(PlateFamily, id) >= 0;

	/// <summary>The item is a plate, or food that contains a plate (plated dishes).</summary>
	public static bool HasPlate(int id, IList<int> components)
	{
		if (IsPlateFamily(id))
		{
			return true;
		}
		if (components == null)
		{
			return false;
		}
		foreach (int c in components)
		{
			if (IsPlateFamily(c))
			{
				return true;
			}
		}
		return false;
	}

	/// <summary>The order needs a plate (its runtime item list contains Plate).</summary>
	public static bool NeedsPlate(IList<int> orderComponents) => orderComponents != null && orderComponents.Contains(Plate);

	/// <summary>Kind of a counter: holder = Big, provider = Multi (a buffet with both counts as Multi, like the vanilla platter's provider).</summary>
	public static BuffetKind KindOf(bool providesBuffet, bool hasProvider, bool hasHolder)
	{
		if (!providesBuffet)
		{
			return BuffetKind.None;
		}
		if (hasProvider)
		{
			return BuffetKind.Multi;
		}
		return hasHolder ? BuffetKind.Big : BuffetKind.None;
	}

	/// <summary>Why <paramref name="id"/> may not be put on a counter of <paramref name="kind"/> (null = allowed). Keys are L10n keys.</summary>
	public static string RefuseReason(BuffetKind kind, int id, IList<int> components, bool splittable)
	{
		if (kind == BuffetKind.None)
		{
			return null;
		}
		if (HasPlate(id, components))
		{
			return "buffet.refuse.plate";
		}
		if (kind == BuffetKind.Big && !splittable)
		{
			return "buffet.refuse.big";
		}
		if (kind == BuffetKind.Multi && splittable)
		{
			return "buffet.refuse.multi";
		}
		return null;
	}

	public static bool CanPlace(BuffetKind kind, int id, IList<int> components, bool splittable) => RefuseReason(kind, id, components, splittable) == null;

	// ---------------------------------------------------------------- plate stacks (K-U3)

	/// <summary>The appliance counts as a plate stack: the 3 vanilla stacks, the Self-Cleaning one when the setting allows it.</summary>
	public static bool IsPlateStack(int applianceId, bool selfCleaningCounts)
	{
		if (Array.IndexOf(Stacks, applianceId) >= 0)
		{
			return true;
		}
		return selfCleaningCounts && applianceId == PlateStackSelfCleaning;
	}

	/// <summary>A stack may be used by a customer of <paramref name="customerRoom"/>: same room, the stack's front tile is in that room and free.</summary>
	public static bool StackUsable(int stackRoom, int frontRoom, int customerRoom, bool frontFree, bool reachable, int available)
	{
		return customerRoom != 0 && stackRoom == customerRoom && frontRoom == customerRoom && frontFree && reachable && available > 0;
	}

	// ---------------------------------------------------------------- the plated order walk (K-U2, K-U5, K-U6)

	/// <summary>Phase of a plated order from its full list (<paramref name="original"/>) and what is still to take (<paramref name="current"/>).</summary>
	public static PlatePhase PhaseOf(IList<int> original, IList<int> current, bool satisfied)
	{
		if (satisfied)
		{
			return PlatePhase.Done;
		}
		if (!NeedsPlate(original))
		{
			return PlatePhase.NotPlated;
		}
		if (current == null || current.Count == 0)
		{
			return PlatePhase.Done;
		}
		return NeedsPlate(current) ? PlatePhase.NeedsPlate : PlatePhase.Holding;
	}

	/// <summary>Walk order: 0 = the plate, 1 = a component of a mandatory set (the main portion), 2 = an optional extra (sauce, stuffing…).</summary>
	public static int Rank(int component, ICollection<int> mandatory)
	{
		if (component == Plate)
		{
			return 0;
		}
		return mandatory != null && mandatory.Contains(component) ? 1 : 2;
	}

	/// <summary>The mandatory components of an item group: items of every set with Min &gt; 0 or flagged mandatory.</summary>
	public static HashSet<int> Mandatory(IEnumerable<(IList<int> items, int min, bool mandatory)> sets)
	{
		HashSet<int> result = new HashSet<int>();
		if (sets == null)
		{
			return result;
		}
		foreach ((IList<int> items, int min, bool mandatory) in sets)
		{
			if (items == null || (min <= 0 && !mandatory))
			{
				continue;
			}
			foreach (int i in items)
			{
				result.Add(i);
			}
		}
		return result;
	}

	/// <summary>Lowest rank among <paramref name="remaining"/>; -1 when empty.</summary>
	public static int LowestRank(IList<int> remaining, ICollection<int> mandatory)
	{
		int best = -1;
		if (remaining == null)
		{
			return best;
		}
		foreach (int c in remaining)
		{
			int r = Rank(c, mandatory);
			if (best < 0 || r < best)
			{
				best = r;
			}
		}
		return best;
	}

	/// <summary>
	/// What a candidate item gives towards <paramref name="remaining"/>: its own id when the order lists it (a turkey slice, a sauce
	/// portion), else its components when every one is still needed (a pizza slice = crust + sauce + cheese + topping). Null = nothing
	/// (or something the order does not want, which must not be taken).
	/// </summary>
	public static int[] Contribution(int candidateId, IList<int> candidateComponents, IList<int> remaining)
	{
		if (remaining == null || remaining.Count == 0 || candidateId == 0)
		{
			return null;
		}
		if (remaining.Contains(candidateId))
		{
			return new[] { candidateId };
		}
		if (candidateComponents == null || candidateComponents.Count == 0 || (candidateComponents.Count == 1 && candidateComponents[0] == candidateId))
		{
			return null;
		}
		return IsSubMultiset(candidateComponents, remaining) ? ToArray(candidateComponents) : null;
	}

	/// <summary>
	/// A buffet piece may be taken for an order that already holds its plate: it gives something the order still needs, no plate, and
	/// at least one component of the lowest remaining rank (main portion before the extras, K-U2).
	/// </summary>
	public static bool AcceptsPiece(IList<int> remaining, int[] contribution, ICollection<int> mandatory)
	{
		if (contribution == null || contribution.Length == 0 || remaining == null || NeedsPlate(remaining) || !IsSubMultiset(contribution, remaining))
		{
			return false;
		}
		if (Array.IndexOf(contribution, Plate) >= 0)
		{
			return false;
		}
		int lowest = LowestRank(remaining, mandatory);
		foreach (int c in contribution)
		{
			if (Rank(c, mandatory) == lowest)
			{
				return true;
			}
		}
		return false;
	}

	/// <summary><paramref name="remaining"/> without one of each of <paramref name="taken"/> (multiset).</summary>
	public static List<int> Strip(IList<int> remaining, IList<int> taken)
	{
		List<int> left = remaining == null ? new List<int>() : new List<int>(remaining);
		if (taken == null)
		{
			return left;
		}
		foreach (int t in taken)
		{
			left.Remove(t);
		}
		return left;
	}

	/// <summary>The order list without its plate: what the buffets must cover before the plate is fetched.</summary>
	public static int[] NeedsWithoutPlate(IList<int> remaining) => ToArray(Strip(remaining, new[] { Plate }));

	/// <summary>Units a source can still give: a provider its available count, a splittable item its portions left, anything else 1.</summary>
	public static int Units(bool isProvider, int available, bool isSplittable, int portionsLeft)
	{
		if (isProvider)
		{
			return Math.Max(0, available);
		}
		if (isSplittable)
		{
			return Math.Max(0, portionsLeft);
		}
		return 1;
	}

	/// <summary>
	/// Greedy cover of <paramref name="needs"/> by <paramref name="offers"/> (each use of an offer takes one unit of its source): the
	/// main components first, an offer only when everything it gives is still uncovered. With <paramref name="commit"/> the units are
	/// taken from <paramref name="units"/> on success (never on failure).
	/// </summary>
	public static bool TryAllocate(IList<int> needs, IList<BuffetOffer> offers, Dictionary<long, int> units, bool commit)
	{
		List<int> open = needs == null ? new List<int>() : new List<int>(needs);
		if (open.Count == 0)
		{
			return true;
		}
		Dictionary<long, int> used = new Dictionary<long, int>();
		bool progress = true;
		while (open.Count > 0 && progress)
		{
			progress = false;
			if (offers == null)
			{
				break;
			}
			foreach (BuffetOffer o in offers)
			{
				if (o.Gives == null || o.Gives.Length == 0 || !IsSubMultiset(o.Gives, open))
				{
					continue;
				}
				int have = units != null && units.TryGetValue(o.Source, out int u) ? u : 0;
				int already = used.TryGetValue(o.Source, out int x) ? x : 0;
				if (have - already <= 0)
				{
					continue;
				}
				used[o.Source] = already + 1;
				open = Strip(open, o.Gives);
				progress = true;
				break;
			}
		}
		if (open.Count > 0)
		{
			return false;
		}
		if (commit && units != null)
		{
			foreach (KeyValuePair<long, int> kv in used)
			{
				units[kv.Key] = units[kv.Key] - kv.Value;
			}
		}
		return true;
	}

	/// <summary>
	/// Who may fetch a plate now (K-U5): customers holding a plate reserve their food first; then customers already walking to a stack,
	/// then the others (by key), each only when a plate is left in their room and the buffets still cover their whole order after the
	/// reservations. <paramref name="units"/> and <paramref name="platesPerRoom"/> are consumed.
	/// </summary>
	public static HashSet<long> PlanPlates(IList<PlateCandidate> candidates, Dictionary<long, int> units, Dictionary<int, int> platesPerRoom)
	{
		HashSet<long> allowed = new HashSet<long>();
		if (candidates == null)
		{
			return allowed;
		}
		foreach (PlateCandidate c in candidates)
		{
			if (c.Holding)
			{
				TryAllocate(c.Needs, c.Offers, units, commit: true);
			}
		}
		List<PlateCandidate> waiting = new List<PlateCandidate>();
		foreach (PlateCandidate c in candidates)
		{
			if (!c.Holding)
			{
				waiting.Add(c);
			}
		}
		waiting.Sort((a, b) => a.Walking != b.Walking ? (a.Walking ? -1 : 1) : a.Key.CompareTo(b.Key));
		foreach (PlateCandidate c in waiting)
		{
			int plates = platesPerRoom != null && platesPerRoom.TryGetValue(c.Room, out int p) ? p : 0;
			if (plates <= 0 || c.Needs == null || c.Needs.Length == 0)
			{
				continue;
			}
			if (!TryAllocate(c.Needs, c.Offers, units, commit: true))
			{
				continue;
			}
			platesPerRoom[c.Room] = plates - 1;
			allowed.Add(c.Key);
		}
		return allowed;
	}

	/// <summary>Dirty plates a leaving group leaves on its table: one per order whose plate was taken but that was never completed (R5).</summary>
	public static int PlatesLeftBehind(IEnumerable<PlatePhase> phases)
	{
		int n = 0;
		if (phases == null)
		{
			return n;
		}
		foreach (PlatePhase p in phases)
		{
			if (p == PlatePhase.Holding)
			{
				n++;
			}
		}
		return n;
	}

	/// <summary>Platter capacity from the F1 value (clamped 3–8); <paramref name="moduleOn"/> false = vanilla 3.</summary>
	public static int PlatterMaximum(bool moduleOn, int setting)
	{
		if (!moduleOn)
		{
			return VanillaPlatterMax;
		}
		return Math.Max(3, Math.Min(8, setting));
	}

	/// <summary>Portions a platter holds in a save: at most the vanilla 3 (the rest is held back and given back after the save).</summary>
	public static int SavedPortions(int available) => Math.Max(0, Math.Min(VanillaPlatterMax, available));

	/// <summary>
	/// Portions given back after a save: all held-back ones while the platter still holds its food (<paramref name="available"/> &gt; 0);
	/// an emptied platter may hold another food by then, so nothing.
	/// </summary>
	public static int PortionsGivenBack(int available, int heldBack) => available > 0 ? Math.Max(0, heldBack) : 0;

	/// <summary>The member key of the planner.</summary>
	public static long MemberKey(int groupIndex, int memberIndex) => (long)groupIndex * 16L + Math.Max(0, Math.Min(15, memberIndex));

	// ---------------------------------------------------------------- buffet.plates codec

	/// <summary>"BP1|id,id,…": the view ids of customers holding a plate (sorted, distinct).</summary>
	public static string EncodePlates(IEnumerable<int> viewIds)
	{
		SortedSet<int> ids = new SortedSet<int>();
		if (viewIds != null)
		{
			foreach (int id in viewIds)
			{
				if (id != 0)
				{
					ids.Add(id);
				}
			}
		}
		StringBuilder sb = new StringBuilder(PlatesTag).Append('|');
		bool first = true;
		foreach (int id in ids)
		{
			if (!first)
			{
				sb.Append(',');
			}
			sb.Append(id.ToString(CultureInfo.InvariantCulture));
			first = false;
		}
		return sb.ToString();
	}

	public static bool TryDecodePlates(string payload, out HashSet<int> ids)
	{
		ids = new HashSet<int>();
		if (string.IsNullOrEmpty(payload))
		{
			return false;
		}
		int bar = payload.IndexOf('|');
		if (bar < 0 || payload.Substring(0, bar) != PlatesTag)
		{
			return false;
		}
		string body = payload.Substring(bar + 1);
		if (body.Length == 0)
		{
			return true;
		}
		foreach (string part in body.Split(','))
		{
			if (!int.TryParse(part, NumberStyles.Integer, CultureInfo.InvariantCulture, out int id) || id == 0)
			{
				ids.Clear();
				return false;
			}
			ids.Add(id);
		}
		return true;
	}

	// ---------------------------------------------------------------- helpers

	/// <summary>Every element of <paramref name="part"/> is in <paramref name="whole"/> (counting repeats).</summary>
	public static bool IsSubMultiset(IList<int> part, IList<int> whole)
	{
		if (part == null)
		{
			return true;
		}
		if (whole == null)
		{
			return part.Count == 0;
		}
		List<int> pool = new List<int>(whole);
		foreach (int p in part)
		{
			if (!pool.Remove(p))
			{
				return false;
			}
		}
		return true;
	}

	private static int[] ToArray(IList<int> list)
	{
		int[] a = new int[list.Count];
		list.CopyTo(a, 0);
		return a;
	}
}
