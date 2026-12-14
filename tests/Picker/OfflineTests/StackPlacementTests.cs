using System;
using System.Collections.Generic;
using System.Linq;
using PlateUpQoL.Picker.Logic;

namespace OfflineTests;

/// <summary>
/// Final fallback of the placement planner: door area -> inside -> stacked on the tiles in front of the door
/// (lowest stack first, nothing ever lost).
/// </summary>
public static partial class Program
{
	private static void StackPlacementTests()
	{
		// A lot 0..10 wide, outside door tile (5, -1): post rows z = -1 / -2 without the door lane (x 5, 6).
		(int x, int z) outsideDoor = (5, -1);
		List<(int x, int z)> rows = PlacementPlanner.FrontRows(0f, 10f, outsideDoor, new[] { (8, -1) });
		Check("stack: front rows = both post rows without the door lane and the skipped tiles", rows.Count == 2 * 8 - 1 && rows.All((t) => (t.z == -1 || t.z == -2) && t.x != 5 && t.x != 6 && t.x >= 0 && t.x < 10) && !rows.Contains((8, -1)), string.Join(" ", rows));
		Check("stack: front rows nearest to the door first", rows[0] == (4, -1) && PlacementPlanner.DistanceSq(rows[0], 5f, -1f) <= PlacementPlanner.DistanceSq(rows[rows.Count - 1], 5f, -1f), rows[0].ToString());
		Check("stack: front rows distinct", rows.Distinct().Count() == rows.Count);

		// ---- slots: items sharing a tile never share a position
		List<int> slots = PlacementPlanner.AssignSlots(new List<(int x, int z)> { (1, -1), (2, -1), (1, -1), (1, -1), (2, -1) }, (t) => t == (1, -1) ? new[] { 0, 2 } : null);
		Check("stack slots: lowest free slot per tile, existing items' slots skipped", slots.SequenceEqual(new[] { 1, 0, 3, 4, 1 }), string.Join(",", slots));
		List<int> sixty = PlacementPlanner.AssignSlots(Enumerable.Repeat((0, 0), 60).ToList(), null);
		Check("stack slots: 60 on one tile all distinct", sixty.Distinct().Count() == 60 && sixty.Max() == 59);
		Check("stack slots: the offset stays on the tile", PlacementPlanner.Key(0f, -(PlacementPlanner.StackSlots - 1) * PlacementPlanner.StackStep).z == 0);
		Check("stack slots: SlotOf reads back the slot", Enumerable.Range(0, PlacementPlanner.StackSlots).All((k) => PlacementPlanner.SlotOf(-3f - k * PlacementPlanner.StackStep, -3) == k) && PlacementPlanner.SlotOf(-2.7f, -3) == -1);
		List<int> wrap = PlacementPlanner.AssignSlots(Enumerable.Repeat((0, 0), PlacementPlanner.StackSlots + 5).ToList(), null);
		Check("stack slots: more than StackSlots on one tile still get a slot (wrap)", wrap.Count == PlacementPlanner.StackSlots + 5 && wrap.All((k) => k >= 0 && k < PlacementPlanner.StackSlots));

		// ---- ordering: door -> inside -> stacked at the door
		List<(int x, int z)> door = new List<(int x, int z)> { (4, -1), (7, -1), (3, -1) };
		List<(int x, int z)> inside = new List<(int x, int z)> { (5, 2), (5, 3) };
		HashSet<(int x, int z)> occupied = new HashSet<(int x, int z)> { (3, -1) };
		int stackBuilt = 0;
		Func<PlacementPlanner> make = () => new PlacementPlanner((t) => !occupied.Contains(t))
			.Add(Placement.Door, () => door)
			.Add(Placement.Inside, () => inside)
			.Stack(Placement.Stacked, delegate
			{
				stackBuilt++;
				// Stack tiles = the door tiles (nearest first) with what already lies there: (3, -1) holds one letter.
				return door.Select((t) => (t, occupied.Contains(t) ? 1 : 0));
			});
		PlacementPlanner planner = make();
		List<((int x, int z) tile, Placement kind)> few = planner.Take(4);
		Check("stack: stack stage stays lazy while free tiles are left", few.Count == 4 && stackBuilt == 0 && !planner.StackOpened && few.All((p) => p.kind != Placement.Stacked), string.Join(" ", few));
		planner = make();
		const int many = 64;
		List<((int x, int z) tile, Placement kind)> plan = planner.Take(many);
		Check("stack: " + many + " requested, " + many + " placed (none lost)", plan.Count == many, plan.Count.ToString());
		List<Placement> kinds = plan.Select((p) => p.kind).ToList();
		Check("stack: door first, then inside, then stacked", kinds.Take(2).All((k) => k == Placement.Door) && kinds.Skip(2).Take(2).All((k) => k == Placement.Inside) && kinds.Skip(4).All((k) => k == Placement.Stacked), string.Join(",", PlacementPlanner.Summarise(kinds)));
		Check("stack: never on a free tile twice before stacking", plan.Take(4).Select((p) => p.tile).Distinct().Count() == 4);
		Check("stack: stacks only on the stack tiles (in front of the door)", plan.Skip(4).All((p) => door.Contains(p.tile)), string.Join(" ", plan.Skip(4).Select((p) => p.tile).Distinct()));
		Check("stack: stack source built once", stackBuilt == 1, stackBuilt.ToString());
		// Heights: existing + this planner's. (3,-1) had 1 already; (4,-1) / (7,-1) got one each from the door stage.
		Dictionary<(int x, int z), int> height = door.ToDictionary((t) => t, (t) => (occupied.Contains(t) ? 1 : 0) + plan.Count((p) => p.tile == t));
		int spread = height.Values.Max() - height.Values.Min();
		Check("stack: heights stay even (max - min <= 1)", spread <= 1, string.Join(" ", height.Select((p) => p.Key + "=" + p.Value)));
		Check("stack: every item counted (all but the inside ones on the door tiles)", height.Values.Sum() == many - inside.Count + 1, height.Values.Sum().ToString());
		Check("stack: HandedOut matches", door.All((t) => planner.HandedOut(t) == plan.Count((p) => p.tile == t)));
		// Round robin: after the free tiles are used up, the lowest stack (ties: nearest first) is next.
		List<(int x, int z)> firstStacked = plan.Skip(4).Take(3).Select((p) => p.tile).ToList();
		Check("stack: round robin over the stack tiles, nearest first on ties", firstStacked.SequenceEqual(new[] { (4, -1), (7, -1), (3, -1) }), string.Join(" ", firstStacked));

		// ---- deterministic: same input, same plan
		List<((int x, int z) tile, Placement kind)> again = make().Take(many);
		Check("stack: deterministic (same input, same plan)", again.SequenceEqual(plan));

		// ---- uneven existing stacks: the lowest is filled first
		PlacementPlanner uneven = new PlacementPlanner((_) => false).Stack(Placement.Stacked, () => new[] { ((0, 0), 3), ((1, 0), 0), ((2, 0), 1) });
		List<(int x, int z)> order = uneven.Take(5).Select((p) => p.tile).ToList();
		Check("stack: lowest existing stack filled first", order.SequenceEqual(new[] { (1, 0), (1, 0), (2, 0), (1, 0), (2, 0) }), string.Join(" ", order));

		// ---- reserved tiles (Booking Desk letter) and duplicates are never stacked on
		PlacementPlanner reserved = new PlacementPlanner((_) => false).Stack(Placement.Stacked, () => new[] { ((0, 0), 0), ((0, 0), 0), ((1, 0), 5) });
		reserved.Reserve((0, 0));
		List<(int x, int z)> res = reserved.Take(3).Select((p) => p.tile).ToList();
		Check("stack: never on a reserved tile, duplicates ignored", res.Count == 3 && res.All((t) => t == (1, 0)), string.Join(" ", res));

		// ---- no stack tile at all: the planner runs out (the caller's last-resort tile takes the rest)
		PlacementPlanner none = new PlacementPlanner((_) => true).Add(Placement.Door, () => new[] { (0, 0) }).Stack(Placement.Stacked, () => Enumerable.Empty<((int x, int z), int)>());
		Check("stack: no stack tile -> only the free tiles are handed out", none.Take(3).Count == 1);
		PlacementPlanner failing = new PlacementPlanner((_) => true).Stack(Placement.Stacked, () => throw new InvalidOperationException("boom"));
		Check("stack: a failing stack source is treated as empty", failing.Take(2).Count == 0);

		// ---- a big loadout (e.g. 100 blueprints) over a few tiles
		PlacementPlanner big = new PlacementPlanner((_) => false).Stack(Placement.Stacked, () => rows.Select((t) => (t, 0)));
		List<((int x, int z) tile, Placement kind)> hundred = big.Take(100);
		Dictionary<(int x, int z), int> h = rows.ToDictionary((t) => t, (t) => hundred.Count((p) => p.tile == t));
		Check("stack: 100 blueprints over " + rows.Count + " tiles, heights even", hundred.Count == 100 && h.Values.Max() - h.Values.Min() <= 1 && h.Values.Sum() == 100, string.Join(" ", h.Values));
		Check("stack: placement kind Stacked is its own value", (int)Placement.Stacked == 6 && Enum.GetValues(typeof(Placement)).Cast<Placement>().Count((p) => p == Placement.Stacked) == 1);

		// ---- backup stack source (no stack tile in front of the door): used only then, with its own kind
		int backupBuilt = 0;
		Func<IEnumerable<((int x, int z), int)>> backup = delegate
		{
			backupBuilt++;
			return new[] { ((20, 0), 0), ((21, 0), 0) };
		};
		PlacementPlanner preferred = new PlacementPlanner((_) => false).Stack(Placement.Stacked, () => new[] { ((1, -1), 0) }).Stack(Placement.Outside, backup);
		List<((int x, int z) tile, Placement kind)> pref = preferred.Take(5);
		Check("stack: with a stack tile in front of the door the backup source is never built", pref.Count == 5 && pref.All((p) => p.tile == (1, -1) && p.kind == Placement.Stacked) && backupBuilt == 0 && preferred.StackSourcesOpened == 1, backupBuilt + " backup builds");
		PlacementPlanner fallback = new PlacementPlanner((_) => false).Stack(Placement.Stacked, () => Enumerable.Empty<((int x, int z), int)>()).Stack(Placement.Outside, backup);
		List<((int x, int z) tile, Placement kind)> fb = fallback.Take(6);
		Check("stack: no stack tile in front of the door -> backup tiles, kind Outside, even", fb.Count == 6 && fb.All((p) => p.kind == Placement.Outside) && fb.Count((p) => p.tile == (20, 0)) == 3 && fb.Count((p) => p.tile == (21, 0)) == 3 && backupBuilt == 1, string.Join(" ", fb));
		PlacementPlanner reservedOnly = new PlacementPlanner((_) => false).Stack(Placement.Stacked, () => new[] { ((1, -1), 0) }).Stack(Placement.Outside, () => new[] { ((30, 0), 2) });
		reservedOnly.Reserve((1, -1));
		List<((int x, int z) tile, Placement kind)> ro = reservedOnly.Take(2);
		Check("stack: a source whose only tile is reserved counts as empty", ro.Count == 2 && ro.All((p) => p.tile == (30, 0) && p.kind == Placement.Outside), string.Join(" ", ro));
		PlacementPlanner throwsFirst = new PlacementPlanner((_) => false).Stack(Placement.Stacked, () => throw new InvalidOperationException("boom")).Stack(Placement.Outside, () => new[] { ((31, 0), 0) });
		Check("stack: a failing first source falls through to the backup", throwsFirst.TryNext(out var tb, out var kb) && tb == (31, 0) && kb == Placement.Outside);

		// ---- the real door stage list (SpawnPlacer.AddDoorStages): door -> inside -> stacked, no outside stage in between
		List<(int x, int z)> postTiles = new List<(int x, int z)> { (4, -1), (3, -1) };
		List<(int x, int z)> floorInside = new List<(int x, int z)> { (5, 1), (5, 2), (4, 2) };
		HashSet<(int x, int z)> taken = new HashSet<(int x, int z)> { (5, 2) };
		PlacementPlanner real = new PlacementPlanner((t) => !taken.Contains(t)).Add(Placement.Door, () => postTiles).Add(Placement.Inside, () => floorInside).Stack(Placement.Stacked, () => postTiles.Select((t) => (t, 0))).Stack(Placement.Outside, () => new[] { ((0, -3), 0) });
		List<Placement> realKinds = real.Take(70).Select((p) => p.kind).ToList();
		Check("stack: real stage list: 2 door, 2 inside, 66 stacked, nothing outside", realKinds.Count == 70 && realKinds.Take(2).All((k) => k == Placement.Door) && realKinds.Skip(2).Take(2).All((k) => k == Placement.Inside) && realKinds.Skip(4).All((k) => k == Placement.Stacked), string.Join(",", PlacementPlanner.Summarise(realKinds)));
	}
}
