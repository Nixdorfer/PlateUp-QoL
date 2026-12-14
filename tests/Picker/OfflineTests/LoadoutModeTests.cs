using System.Collections.Generic;
using System.Linq;
using PlateUpQoL.Picker.Logic;

namespace OfflineTests;

/// <summary>Starting loadout modes: blueprint mode per entry, the original-furniture switch, the room planner.</summary>
public static partial class Program
{
	private static void LoadoutModeTests()
	{
		// ---- LoadoutList: blueprint mode and the original-furniture switch
		LoadoutList list = new LoadoutList();
		list.Add(5, 2);
		list.Add(7, 1);
		Check("loadout mode: blueprint mode off by default (placed in the restaurant)", !list.IsBlueprint(5) && !list.IsBlueprint(7) && list.OriginalFurniture);
		Check("loadout mode: blueprint mode only for entries in the list", !list.SetBlueprint(9, on: true) && !list.IsBlueprint(9));
		Check("loadout mode: switch on / off reports a change once", list.SetBlueprint(5, on: true) && !list.SetBlueprint(5, on: true) && list.IsBlueprint(5));
		Check("loadout mode: encoded after the counts", list.Encode() == "5:2,7:1,bp:5", list.Encode());
		list.OriginalFurniture = false;
		Check("loadout mode: original furniture off encoded", list.Encode() == "5:2,7:1,bp:5,orig:0", list.Encode());
		LoadoutList back = LoadoutList.Parse(list.Encode());
		Check("loadout mode: text round trip keeps both", back.SameAs(list) && back.IsBlueprint(5) && !back.IsBlueprint(7) && !back.OriginalFurniture && back.Total == 3, back.Encode());
		Check("loadout mode: old-format tokens are not entries", back.Items.Select((KeyValuePair<int, int> p) => p.Key).SequenceEqual(new[] { 5, 7 }) && back.Distinct == 2);
		Check("loadout mode: blueprint token for an unknown entry ignored", LoadoutList.Parse("5:1,bp:6,bp:x").Encode() == "5:1", LoadoutList.Parse("5:1,bp:6,bp:x").Encode());
		Check("loadout mode: only the switch, no entries", LoadoutList.Parse("orig:0").Encode() == "orig:0" && !LoadoutList.Parse("orig:0").OriginalFurniture && LoadoutList.Parse("orig:0").Total == 0 && LoadoutList.Parse("").OriginalFurniture);
		list.Set(5, 0);
		list.Add(5, 1);
		Check("loadout mode: removing an entry forgets its blueprint mode", !list.IsBlueprint(5), list.Encode());
		list.SetBlueprint(7, on: true);
		list.Clear();
		Check("loadout mode: clear removes entries and modes, keeps the switch", list.Total == 0 && !list.IsBlueprint(7) && !list.OriginalFurniture && list.Encode() == "orig:0", list.Encode());
		Check("codec: blueprint-mode and original-furniture ops are loadout ops", PickerRequest.IsLoadoutOp(PickerRequest.OpLoadoutBlueprint) && PickerRequest.IsLoadoutOp(PickerRequest.OpLoadoutOriginal)
			&& ChannelCodec.TryDecodeRequest(ChannelCodec.Encode(new PickerRequest { Op = PickerRequest.OpLoadoutOriginal, RequestId = "o", Count = 0 }), out var or) && or.Op == PickerRequest.OpLoadoutOriginal && or.Count == 0);

		// ---- LoadoutSync: replies to a client's loadout changes (an older host refuses lo_bp / lo_orig)
		LoadoutSync sync = new LoadoutSync();
		sync.Sent("a", PickerRequest.OpLoadoutBlueprint, 0f);
		Check("sync: another player's broadcast is held while own change is out", sync.OnReply("", hasLoadout: true, 1f, out _) == LoadoutSync.Reply.Hold && sync.Outstanding == 1);
		Check("sync: a refusal (no loadout) of own change -> Rejected with its op, nothing left outstanding", sync.OnReply("a", hasLoadout: false, 1f, out var rop) == LoadoutSync.Reply.Rejected && rop == PickerRequest.OpLoadoutBlueprint && sync.Outstanding == 0);
		Check("sync: after a refusal the next broadcast is adopted at once", sync.OnReply("", hasLoadout: true, 1.5f, out _) == LoadoutSync.Reply.Adopt);
		Check("sync: a result without loadout that is not ours is ignored", sync.OnReply("zzz", hasLoadout: false, 2f, out _) == LoadoutSync.Reply.Ignore && sync.OnReply("", hasLoadout: false, 2f, out _) == LoadoutSync.Reply.Ignore);
		sync.Sent("b", PickerRequest.OpLoadoutAdd, 0f);
		sync.Sent("c", PickerRequest.OpLoadoutAdd, 0f);
		Check("sync: own reply with others still out -> Hold, last one -> Adopt", sync.OnReply("b", hasLoadout: true, 1f, out _) == LoadoutSync.Reply.Hold && sync.OnReply("c", hasLoadout: true, 1f, out _) == LoadoutSync.Reply.Adopt);
		sync.Sent("d", PickerRequest.OpLoadoutOriginal, 0f);
		Check("sync: a change never answered stops holding back after the timeout", sync.OnReply("", hasLoadout: true, LoadoutSync.Timeout + 1f, out _) == LoadoutSync.Reply.Adopt && sync.Outstanding == 0);

		// ---- OriginalFurnitureRules
		const int Table = 1, Counter = 2, Hob = 3, Sink = 4, Bin = 5, Wall = 6, Nameplate = 7, Flour = 8, Belt = 9;
		Dictionary<int, int> needs = OriginalFurnitureRules.DishNeeds(new[] { (Hob, 1), (Counter, 2), (Hob, 1), (0, 3) }, new[] { Flour, Hob, 0 });
		Check("original furniture: dish needs = process enablers (count) + ingredient providers", needs.Count == 3 && needs[Hob] == 1 && needs[Counter] == 2 && needs[Flour] == 1, string.Join(" ", needs.Select((KeyValuePair<int, int> p) => p.Key + "x" + p.Value)));
		Dictionary<int, int> merged = new Dictionary<int, int> { { Counter, 1 } };
		OriginalFurnitureRules.Merge(merged, needs);
		Check("original furniture: merging two dishes keeps the larger count", merged[Counter] == 2 && merged[Hob] == 1 && merged[Flour] == 1);
		HashSet<int> generic = new HashSet<int> { Table, Counter, Hob, Sink, Bin };
		List<int> placements = new List<int> { Table, Table, Counter, Counter, Counter, Hob, Sink, Bin, Wall, Nameplate, Belt };
		List<OriginalFurnitureRules.Verdict> verdicts = OriginalFurnitureRules.Classify(placements, generic, needs);
		string shown = string.Join("", verdicts.Select((OriginalFurnitureRules.Verdict v) => v.ToString()[0]));
		Check("original furniture: generic removed, dish needs kept (first copies), scenery kept", shown == "RRDDRDRRSSS", shown);
		Check("original furniture: nothing generic -> everything kept", OriginalFurnitureRules.Classify(placements, new HashSet<int>(), needs).All((OriginalFurnitureRules.Verdict v) => v == OriginalFurnitureRules.Verdict.Scenery));
		Check("original furniture: no dish -> every generic piece removed", OriginalFurnitureRules.Classify(placements, generic, null).Count((OriginalFurnitureRules.Verdict v) => v == OriginalFurnitureRules.Verdict.Removed) == 8);

		// ---- RoomPlanner: a dining room (x 0..7, z 0..3) with the front door at (3,0), a kitchen (x 0..7, z 4..6)
		// behind a wall with a door at x=2 (door tiles (2,3) and (2,4) carry the feature).
		Dictionary<(int x, int z), RoomPlanner.Tile> floor = new Dictionary<(int x, int z), RoomPlanner.Tile>();
		for (int x = 0; x < 8; x++)
		{
			for (int z = 0; z < 7; z++)
			{
				bool kitchen = z >= 4;
				floor[(x, z)] = new RoomPlanner.Tile
				{
					Inside = true,
					HasFeature = (x == 2 && (z == 3 || z == 4)),
					Room = kitchen ? RoomPlanner.RoomKind.Kitchen : RoomPlanner.RoomKind.Dining,
					RoomId = kitchen ? 2 : 1
				};
			}
		}
		bool CanStep((int x, int z) a, (int x, int z) b) => floor.ContainsKey(a) && floor.ContainsKey(b) && (floor[a].RoomId == floor[b].RoomId || (a.x == 2 && b.x == 2));
		(int x, int z) entrance = (3, 0);
		HashSet<(int x, int z)> occupied = new HashSet<(int x, int z)> { (7, 6) };
		HashSet<(int x, int z)> blocking = new HashSet<(int x, int z)> { (7, 6) };
		RoomPlanner planner = new RoomPlanner(floor, CanStep, occupied, blocking, new HashSet<(int x, int z)>(), entrance);
		Check("room: furniture against a kitchen wall, nearest to the door, facing the wall", planner.TryPlace(table: false, out var first) && first.Tile == (3, 4) && first.Wall == (0, -1), first.Tile + " wall " + first.Wall);
		Check("room: table on open dining floor, nearest to the door, four free sides", planner.TryPlace(table: true, out var t1) && t1.Tile == (2, 1) && t1.Wall == (0, 0), t1.Tile.ToString());
		// The first table's chairs box the entrance in on two sides: no open floor keeps the room connected any more,
		// so the second table goes against a dining-room wall, not next to the first one, with a free chair side.
		Check("room: second table (no open floor left) against a dining wall, away from the first", planner.TryPlace(table: true, out var t2) && t2.Wall != (0, 0) && floor[t2.Tile].Room == RoomPlanner.RoomKind.Dining && System.Math.Max(System.Math.Abs(t2.Tile.x - t1.Tile.x), System.Math.Abs(t2.Tile.z - t1.Tile.z)) > 1, t2.Tile + " wall " + t2.Wall);
		HashSet<(int x, int z)> tables = new HashSet<(int x, int z)> { t1.Tile, t2.Tile };
		HashSet<(int x, int z)> chairs = new HashSet<(int x, int z)>(tables.SelectMany((t) => new[] { (t.x + 1, t.z), (t.x - 1, t.z), (t.x, t.z + 1), (t.x, t.z - 1) }).Where((t) => floor.ContainsKey(t) && !tables.Contains(t)));
		List<(int x, int z)> items = new List<(int x, int z)> { first.Tile };
		int guard = 0;
		while (guard++ < 100 && planner.TryPlace(table: false, out var more))
		{
			items.Add(more.Tile);
		}
		HashSet<(int x, int z)> taken = new HashSet<(int x, int z)>(planner.Taken);
		Check("room: never on the entrance, a door tile, next to a table or on an occupied tile", items.Count > 5 && !items.Any((t) => t == entrance || floor[t].HasFeature || chairs.Contains(t) || occupied.Contains(t)), items.Count + " items");
		HashSet<(int x, int z)> free = new HashSet<(int x, int z)>(floor.Keys.Where((t) => !taken.Contains(t) && !blocking.Contains(t) && !chairs.Contains(t)));
		// Chairs are walked to, not through: the free floor without them must stay connected.
		HashSet<(int x, int z)> reach = FloorGraph.Reachable(entrance, free.Contains, CanStep);
		Check("room: filled up, every free tile still reachable from the door", reach.SetEquals(free), free.Count + " free, " + reach.Count + " reachable");
		Check("room: kitchen reachable through its door after filling", reach.Contains((2, 4)) && reach.Contains((2, 3)));
		HashSet<(int x, int z)> chairSpots = new HashSet<(int x, int z)>(chairs.Where((c) => !taken.Contains(c)));
		Check("room: every table keeps a free chair side that customers can walk to", tables.All((t) => chairSpots.Any((c) => System.Math.Abs(c.x - t.x) + System.Math.Abs(c.z - t.z) == 1 && (c == entrance || new[] { (c.x + 1, c.z), (c.x - 1, c.z), (c.x, c.z + 1), (c.x, c.z - 1) }.Any((n) => reach.Contains(n) && CanStep(c, n))))));
		Check("room: no tile handed out twice", items.Distinct().Count() == items.Count && !items.Contains(t1.Tile) && !items.Contains(t2.Tile));
		Check("room: nothing left -> no place (caller falls back to a letter at the door)", !planner.TryPlace(table: false, out _) && !planner.TryPlace(table: true, out _));
		RoomPlanner outdoor = new RoomPlanner(new Dictionary<(int x, int z), RoomPlanner.Tile> { { (0, 0), new RoomPlanner.Tile { Inside = true, RoomId = 1 } }, { (0, 1), new RoomPlanner.Tile { Inside = false, RoomId = 3 } } }, (a, b) => true, null, null, null, (0, 0));
		Check("room: never outside the building", !outdoor.TryPlace(table: false, out _));
	}
}
