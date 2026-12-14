using System;
using System.Collections.Generic;
using System.Linq;

namespace PlateUpQoL.Picker.Logic;

/// <summary>
/// Starting loadout entries without blueprint mode are placed in the restaurant as ready furniture. This picks one
/// tile per item (pure, tested offline):
/// <list type="bullet">
/// <item>only inside floor that is free, not the entrance tile, not a tile with a door / hatch (feature), not next
/// to a table;</item>
/// <item>only where the players can reach it, never where it cuts off the door, a corridor or a room, never on the
/// last free side of an appliance (same rules as the door placement's inside stage, FloorGraph);</item>
/// <item>tables: in a dining room first, on open floor (all four sides free for the chairs, no other table within two
/// tiles); the chair sides are kept free for later items;</item>
/// <item>other furniture: against a wall first (facing it, like the game's own kitchen layout), in the kitchen first
/// (a table without open floor left: against a wall, in a dining room first);</item>
/// <item>within each preference: nearest to the front door first.</item>
/// </list>
/// </summary>
public sealed class RoomPlanner
{
	public enum RoomKind
	{
		Other,
		Kitchen,
		Dining
	}

	public sealed class Tile
	{
		/// <summary>Inside the restaurant (not the street / garden / front).</summary>
		public bool Inside;

		/// <summary>Door or hatch on this tile.</summary>
		public bool HasFeature;

		public RoomKind Room;

		/// <summary>Room ID (two tiles of different rooms are separated by a wall, a door or a hatch).</summary>
		public int RoomId;
	}

	public struct Result
	{
		public (int x, int z) Tile;

		/// <summary>Direction of the wall the item stands against ((0,0) = free standing).</summary>
		public (int x, int z) Wall;
	}

	private static readonly (int x, int z)[] Steps = new (int x, int z)[4]
	{
		(0, 1),
		(1, 0),
		(0, -1),
		(-1, 0)
	};

	private readonly Dictionary<(int x, int z), Tile> _floor;

	private readonly Func<(int x, int z), (int x, int z), bool> _canStep;

	private readonly HashSet<(int x, int z)> _occupied;

	private readonly HashSet<(int x, int z)> _blocking;

	private readonly HashSet<(int x, int z)> _tables;

	private readonly (int x, int z) _entrance;

	/// <summary>Tiles this planner handed out.</summary>
	private readonly HashSet<(int x, int z)> _taken = new HashSet<(int x, int z)>();

	/// <summary>Sides of planned tables (the chairs go there): never used for later items, not walkable.</summary>
	private readonly HashSet<(int x, int z)> _chairs = new HashSet<(int x, int z)>();

	/// <param name="floor">Every floor tile of the restaurant's rooms.</param>
	/// <param name="canStep">No wall between two neighbouring tiles.</param>
	/// <param name="occupied">Tiles something lies on (any layer).</param>
	/// <param name="blocking">Tiles that block walking.</param>
	/// <param name="tables">Tiles with a table.</param>
	/// <param name="entrance">Inside front door tile.</param>
	public RoomPlanner(Dictionary<(int x, int z), Tile> floor, Func<(int x, int z), (int x, int z), bool> canStep, HashSet<(int x, int z)> occupied, HashSet<(int x, int z)> blocking, HashSet<(int x, int z)> tables, (int x, int z) entrance)
	{
		_floor = floor ?? new Dictionary<(int x, int z), Tile>();
		_canStep = canStep ?? ((_, _) => true);
		_occupied = occupied ?? new HashSet<(int x, int z)>();
		_blocking = blocking ?? new HashSet<(int x, int z)>();
		_tables = new HashSet<(int x, int z)>(tables ?? new HashSet<(int x, int z)>());
		_entrance = entrance;
	}

	public IEnumerable<(int x, int z)> Taken => _taken;

	private bool Passable((int x, int z) t)
	{
		return _floor.ContainsKey(t) && !_blocking.Contains(t) && !_taken.Contains(t) && !_chairs.Contains(t);
	}

	private bool IsItem((int x, int z) t)
	{
		return _blocking.Contains(t) || _taken.Contains(t);
	}

	private bool NextToTable((int x, int z) t)
	{
		foreach ((int x, int z) s in Steps)
		{
			if (_tables.Contains((t.x + s.x, t.z + s.z)))
			{
				return true;
			}
		}
		return false;
	}

	/// <summary>Tiles an item may stand on at all (before the reachability rules).</summary>
	private bool Candidate((int x, int z) t)
	{
		return _floor.TryGetValue(t, out var tile) && tile.Inside && !tile.HasFeature && t != _entrance && !_occupied.Contains(t) && !_taken.Contains(t) && !_chairs.Contains(t) && !NextToTable(t);
	}

	/// <summary>The side the item stands against: a wall, a different room or no floor ((0,0) = none).</summary>
	public (int x, int z) WallOf((int x, int z) t)
	{
		if (!_floor.TryGetValue(t, out var tile))
		{
			return (0, 0);
		}
		foreach ((int x, int z) s in Steps)
		{
			(int x, int z) n = (t.x + s.x, t.z + s.z);
			if (!_floor.TryGetValue(n, out var other) || other.RoomId != tile.RoomId || !_canStep(t, n))
			{
				return s;
			}
		}
		return (0, 0);
	}

	private float Distance((int x, int z) t)
	{
		return PlacementPlanner.DistanceSq(t, _entrance.x, _entrance.z);
	}

	/// <summary>The four sides of a table spot: inside floor of the same room, free, walkable to.</summary>
	private bool OpenForTable((int x, int z) t)
	{
		Tile tile = _floor[t];
		foreach ((int x, int z) s in Steps)
		{
			(int x, int z) n = (t.x + s.x, t.z + s.z);
			if (!Candidate(n) || !_floor.TryGetValue(n, out var side) || side.RoomId != tile.RoomId || !_canStep(t, n) || _blocking.Contains(n))
			{
				return false;
			}
		}
		foreach ((int x, int z) other in _tables)
		{
			if (Math.Abs(other.x - t.x) <= 2 && Math.Abs(other.z - t.z) <= 2)
			{
				return false;
			}
		}
		return true;
	}

	/// <summary>Sides of T where a chair can stand: free candidate floor of the same room, no wall in between.</summary>
	private List<(int x, int z)> ChairSides((int x, int z) t)
	{
		Tile tile = _floor[t];
		List<(int x, int z)> sides = new List<(int x, int z)>();
		foreach ((int x, int z) s in Steps)
		{
			(int x, int z) n = (t.x + s.x, t.z + s.z);
			if (Candidate(n) && _floor[n].RoomId == tile.RoomId && _canStep(t, n) && !_blocking.Contains(n))
			{
				sides.Add(n);
			}
		}
		return sides;
	}

	/// <summary>Placing on T (and, for a table, its chair sides) keeps every other free tile reachable.</summary>
	private bool KeepsFloorConnected((int x, int z) t, IEnumerable<(int x, int z)> alsoBlocked)
	{
		if (!FloorGraph.CanTake(_entrance, t, Passable, _canStep) || FloorGraph.CutsOffAccess(t, IsItem, Passable, _canStep))
		{
			return false;
		}
		List<(int x, int z)> extra = alsoBlocked?.ToList() ?? new List<(int x, int z)>();
		if (extra.Count == 0)
		{
			return true;
		}
		HashSet<(int x, int z)> before = FloorGraph.Reachable(_entrance, Passable, _canStep);
		HashSet<(int x, int z)> blocked = new HashSet<(int x, int z)>(extra) { t };
		if (blocked.Contains(_entrance) || !blocked.All(before.Contains))
		{
			return false;
		}
		HashSet<(int x, int z)> after = FloorGraph.Reachable(_entrance, (p) => Passable(p) && !blocked.Contains(p), _canStep);
		return after.Count == before.Count - blocked.Count;
	}

	/// <summary>Picks the tile for one item; false when the restaurant has no suitable free tile left.</summary>
	public bool TryPlace(bool table, out Result result)
	{
		result = default(Result);
		List<(int x, int z)> candidates = _floor.Keys.Where(Candidate).ToList();
		if (table)
		{
			foreach ((int x, int z) t in candidates.OrderBy((p) => (_floor[p].Room == RoomKind.Dining) ? 0 : 1).ThenBy(Distance).ThenBy((p) => p.x).ThenBy((p) => p.z))
			{
				if (!OpenForTable(t))
				{
					continue;
				}
				List<(int x, int z)> sides = Steps.Select((s) => (t.x + s.x, t.z + s.z)).ToList();
				if (!KeepsFloorConnected(t, sides))
				{
					continue;
				}
				_taken.Add(t);
				_tables.Add(t);
				foreach ((int x, int z) side in sides)
				{
					_chairs.Add(side);
				}
				result = new Result
				{
					Tile = t,
					Wall = (0, 0)
				};
				return true;
			}
			// No open floor left: a table against a wall still gets chairs on its free sides.
		}
		// Against a wall first; furniture in the kitchen first, tables (no open floor left) in a dining room first.
		RoomKind preferred = table ? RoomKind.Dining : RoomKind.Kitchen;
		foreach ((int x, int z) t in candidates.OrderBy((p) => ((WallOf(p) == (0, 0)) ? 2 : 0) + ((_floor[p].Room == preferred) ? 0 : 1)).ThenBy(Distance).ThenBy((p) => p.x).ThenBy((p) => p.z))
		{
			// A table needs at least one free side of its own room for a chair; those sides stay free.
			// Never diagonally next to another table either (their chairs would touch).
			List<(int x, int z)> sides = table ? ChairSides(t) : null;
			if ((table && (sides.Count == 0 || _tables.Any((o) => Math.Abs(o.x - t.x) <= 1 && Math.Abs(o.z - t.z) <= 1))) || !KeepsFloorConnected(t, sides))
			{
				continue;
			}
			_taken.Add(t);
			if (table)
			{
				_tables.Add(t);
				foreach ((int x, int z) side in sides)
				{
					_chairs.Add(side);
				}
			}
			result = new Result
			{
				Tile = t,
				Wall = WallOf(t)
			};
			return true;
		}
		return false;
	}
}
