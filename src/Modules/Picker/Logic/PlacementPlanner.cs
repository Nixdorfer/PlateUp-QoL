using System;
using System.Collections.Generic;
using System.Linq;

namespace PlateUpQoL.Picker.Logic;

/// <summary>Where a spawned blueprint / decor roll was put.</summary>
public enum Placement
{
	/// <summary>On the game's post tiles in front of the restaurant, nearest to the door first.</summary>
	Door = 0,
	/// <summary>On free floor inside the restaurant (the door area was full, or the game's "letters inside" option is on).</summary>
	Inside = 1,
	/// <summary>
	/// Safety net only: outdoor tiles within the game's delivery area away from the door lane (or the game's own
	/// fallback tile), used when not even one stack tile exists in front of the door.
	/// </summary>
	Outside = 2,
	/// <summary>No restaurant door (e.g. the HQ): the nearest free tile around the player.</summary>
	Player = 3,
	/// <summary>The game's "letters spawn inside" option is on: inside near the players, like the game's own letters.</summary>
	Indoors = 4,
	/// <summary>Starting loadout without blueprint mode: ready furniture placed in the restaurant (RoomPlanner).</summary>
	Placed = 5,
	/// <summary>
	/// Final fallback: the door area and the free floor inside are full, so the item is stacked on a post-row tile in
	/// front of the door that holds nothing but blueprint letters / blueprints / decor rolls (lowest stack first).
	/// Never lost, never on a wall, furniture or a parcel.
	/// </summary>
	Stacked = 6
}

/// <summary>
/// Picks one free tile per spawned item, never the same tile twice. Tiles come in stages (door area, then inside,
/// then outside / around the player); a later stage is only built when the earlier ones are used up, and every
/// tile handed out is remembered, so a batch never stacks on itself. Whether a tile is free (no appliance, letter,
/// parcel or decor item, no wall / door feature) is supplied by the caller. Pure, so it is tested offline.
/// Only when every stage is used up, the optional stack stage (<see cref="Stack" />) hands out tiles again: the
/// stack tiles in turn, always the one with the fewest items on it (ties: the earlier tile in its list), so the
/// stacks grow evenly and the planner never runs out while there is at least one stack tile.
/// </summary>
public sealed class PlacementPlanner
{
	private sealed class Stage
	{
		public Placement Kind;

		public Func<IEnumerable<(int x, int z)>> Source;

		public List<(int x, int z)> Tiles;

		public int Next;
	}

	private readonly List<Stage> _stages = new List<Stage>();

	private readonly Func<(int x, int z), bool> _isFree;

	private readonly HashSet<(int x, int z)> _used = new HashSet<(int x, int z)>();

	private int _stage;

	private readonly HashSet<(int x, int z)> _reserved = new HashSet<(int x, int z)>();

	/// <summary>Items this planner handed out per tile (stack heights include them).</summary>
	private readonly Dictionary<(int x, int z), int> _handed = new Dictionary<(int x, int z), int>();

	private Placement _stackKind = Placement.Stacked;

	/// <summary>Stack sources in order of preference; the first one with at least one usable tile is used.</summary>
	private readonly List<(Placement kind, Func<IEnumerable<((int x, int z) tile, int height)>> source)> _stackSources = new List<(Placement kind, Func<IEnumerable<((int x, int z) tile, int height)>> source)>();

	/// <summary>Stack tiles in order with the number of items already on them (before this planner).</summary>
	private List<((int x, int z) tile, int height)> _stack;

	public PlacementPlanner(Func<(int x, int z), bool> isFree)
	{
		_isFree = isFree ?? ((_) => true);
	}

	/// <summary>Number of stages whose tiles have been built so far (tests: later stages stay lazy).</summary>
	public int StagesOpened => _stages.Count((Stage s) => s.Tiles != null);

	/// <summary>Adds a stage. <paramref name="tiles" /> is called at most once, when the earlier stages are used up.</summary>
	public PlacementPlanner Add(Placement kind, Func<IEnumerable<(int x, int z)>> tiles)
	{
		_stages.Add(new Stage
		{
			Kind = kind,
			Source = tiles
		});
		return this;
	}

	/// <summary>
	/// The final fallback after every stage: <paramref name="tiles" /> (called at most once, only when needed) lists
	/// the tiles items may be stacked on, with how many items already lie there. Duplicates and reserved tiles are
	/// ignored. Each item goes to the tile with the lowest stack (existing items plus this planner's), ties to the
	/// earlier tile, so heights never differ by more than one among the tiles this planner stacks on.
	/// May be called again to add a backup source: it is only built (and its <paramref name="kind" /> used) when every
	/// earlier stack source has no usable tile.
	/// </summary>
	public PlacementPlanner Stack(Placement kind, Func<IEnumerable<((int x, int z) tile, int height)>> tiles)
	{
		_stackSources.Add((kind, tiles));
		return this;
	}

	/// <summary>True once the stack tiles have been built (tests: the stack stage stays lazy).</summary>
	public bool StackOpened => _stack != null;

	/// <summary>Number of stack sources built so far (tests: backup sources stay lazy).</summary>
	public int StackSourcesOpened { get; private set; }

	/// <summary>Never hands out this tile (e.g. kept for the game's own Booking Desk letter).</summary>
	public void Reserve((int x, int z) tile)
	{
		_used.Add(tile);
		_reserved.Add(tile);
	}

	public bool IsTaken((int x, int z) tile)
	{
		return _used.Contains(tile);
	}

	public bool TryNext(out (int x, int z) tile, out Placement kind)
	{
		while (_stage < _stages.Count)
		{
			Stage stage = _stages[_stage];
			if (stage.Tiles == null)
			{
				IEnumerable<(int x, int z)> source = null;
				try
				{
					source = stage.Source?.Invoke();
				}
				catch (Exception)
				{
					source = null;
				}
				stage.Tiles = (source == null) ? new List<(int x, int z)>() : new List<(int x, int z)>(source);
			}
			while (stage.Next < stage.Tiles.Count)
			{
				(int x, int z) candidate = stage.Tiles[stage.Next++];
				if (_used.Contains(candidate) || !_isFree(candidate))
				{
					continue;
				}
				_used.Add(candidate);
				Count(candidate);
				tile = candidate;
				kind = stage.Kind;
				return true;
			}
			_stage++;
		}
		if (TryStack(out tile))
		{
			kind = _stackKind;
			return true;
		}
		tile = default((int x, int z));
		kind = Placement.Door;
		return false;
	}

	private void Count((int x, int z) tile)
	{
		_handed.TryGetValue(tile, out int n);
		_handed[tile] = n + 1;
	}

	private bool TryStack(out (int x, int z) tile)
	{
		tile = default((int x, int z));
		if (_stackSources.Count == 0)
		{
			return false;
		}
		if (_stack == null)
		{
			_stack = new List<((int x, int z) tile, int height)>();
			foreach ((Placement kind, Func<IEnumerable<((int x, int z) tile, int height)>> source) candidate in _stackSources)
			{
				StackSourcesOpened++;
				IEnumerable<((int x, int z) tile, int height)> source = null;
				try
				{
					source = candidate.source?.Invoke();
				}
				catch (Exception)
				{
					source = null;
				}
				HashSet<(int x, int z)> seen = new HashSet<(int x, int z)>();
				try
				{
					foreach (((int x, int z) tile, int height) entry in source ?? Enumerable.Empty<((int x, int z) tile, int height)>())
					{
						if (!_reserved.Contains(entry.tile) && seen.Add(entry.tile))
						{
							_stack.Add((entry.tile, Math.Max(0, entry.height)));
						}
					}
				}
				catch (Exception)
				{
					_stack.Clear();
				}
				if (_stack.Count > 0)
				{
					_stackKind = candidate.kind;
					break;
				}
			}
		}
		int best = -1;
		int bestHeight = int.MaxValue;
		for (int i = 0; i < _stack.Count; i++)
		{
			_handed.TryGetValue(_stack[i].tile, out int mine);
			int height = _stack[i].height + mine;
			if (height < bestHeight)
			{
				best = i;
				bestHeight = height;
			}
		}
		if (best < 0)
		{
			return false;
		}
		tile = _stack[best].tile;
		_used.Add(tile);
		Count(tile);
		return true;
	}

	/// <summary>Items this planner handed out on <paramref name="tile" /> (more than one only on a stack tile).</summary>
	public int HandedOut((int x, int z) tile)
	{
		return _handed.TryGetValue(tile, out int n) ? n : 0;
	}

	/// <summary>Up to <paramref name="count" /> tiles; fewer only when every stage is used up and there is no stack tile.</summary>
	public List<((int x, int z) tile, Placement kind)> Take(int count)
	{
		List<((int x, int z) tile, Placement kind)> list = new List<((int x, int z) tile, Placement kind)>();
		for (int i = 0; i < count; i++)
		{
			if (!TryNext(out var tile, out var kind))
			{
				break;
			}
			list.Add((tile, kind));
		}
		return list;
	}

	// ---------------------------------------------------------------- tile order helpers

	/// <summary>Tile key of a world position (same rounding as Unity's Mathf.RoundToInt).</summary>
	public static (int x, int z) Key(float x, float z)
	{
		return ((int)Math.Round(x), (int)Math.Round(z));
	}

	/// <summary>Distinct tiles, nearest to (ox, oz) first; equal distances keep their original order.</summary>
	public static List<(int x, int z)> ByDistance(IEnumerable<(int x, int z)> tiles, float ox, float oz)
	{
		if (tiles == null)
		{
			return new List<(int x, int z)>();
		}
		HashSet<(int x, int z)> seen = new HashSet<(int x, int z)>();
		return tiles.Where((tile) => seen.Add(tile)).Select((tile, index) => (tile, index)).OrderBy((p) => DistanceSq(p.tile, ox, oz)).ThenBy((p) => p.index).Select((p) => p.tile).ToList();
	}

	/// <summary>Every tile within <paramref name="radius" /> (square) of the origin, nearest first (origin itself first).</summary>
	public static List<(int x, int z)> Around((int x, int z) origin, int radius)
	{
		List<(int x, int z)> tiles = new List<(int x, int z)>();
		for (int dz = -radius; dz <= radius; dz++)
		{
			for (int dx = -radius; dx <= radius; dx++)
			{
				tiles.Add((origin.x + dx, origin.z + dz));
			}
		}
		return ByDistance(tiles, origin.x, origin.z);
	}

	/// <summary>
	/// The area the game itself delivers to (TileManager.IsSuitableEmptyTile without allow_oob): the restaurant's
	/// bounds grown by 0.1, plus two rows in front of it. Outdoor fallback tiles never go beyond it (no road, no
	/// unreachable outskirts).
	/// </summary>
	public static bool InDeliveryBounds((int x, int z) tile, float minX, float minZ, float maxX, float maxZ)
	{
		return tile.x >= minX - 0.1f && tile.x <= maxX + 0.1f && tile.z >= minZ - 2.1f && tile.z <= maxZ + 0.1f;
	}

	/// <summary>
	/// The game's two post rows in front of the restaurant (GetPostTiles with letters outside, but without its "no
	/// occupant" filter): every column of the lot except the door's column and the one beside it, rows
	/// <c>outsideDoor.z</c> and <c>outsideDoor.z - 1</c>, without the <paramref name="skip" /> tiles (reroll / practice /
	/// nameplate), nearest to the outside door tile first. Stack tiles are picked from these.
	/// </summary>
	public static List<(int x, int z)> FrontRows(float minX, float maxX, (int x, int z) outsideDoor, IEnumerable<(int x, int z)> skip)
	{
		HashSet<(int x, int z)> skipped = new HashSet<(int x, int z)>(skip ?? Enumerable.Empty<(int x, int z)>());
		List<(int x, int z)> tiles = new List<(int x, int z)>();
		for (float x = minX; x < maxX; x += 1f)
		{
			if (Math.Abs(x - outsideDoor.x) <= 0.1f || Math.Abs(x - (outsideDoor.x + 1f)) <= 0.1f)
			{
				continue;
			}
			foreach (int z in new int[2] { outsideDoor.z - 1, outsideDoor.z })
			{
				(int x, int z) key = Key(x, z);
				if (!skipped.Contains(key))
				{
					tiles.Add(key);
				}
			}
		}
		return ByDistance(tiles, outsideDoor.x, outsideDoor.z);
	}

	/// <summary>
	/// The lane the players walk in and out through: the door's column and the one beside it, the 4 rows in front of
	/// the door (DOOR is the inside door tile). Spawned items never go there (starting loadout included).
	/// </summary>
	public static bool InDoorLane((int x, int z) tile, (int x, int z) door)
	{
		return (tile.x == door.x || tile.x == door.x + 1) && tile.z < door.z && tile.z >= door.z - 4;
	}

	public static float DistanceSq((int x, int z) tile, float ox, float oz)
	{
		float dx = tile.x - ox;
		float dz = tile.z - oz;
		return dx * dx + dz * dz;
	}

	/// <summary>Distance between two neighbouring slots of a stack (tile units, along -z, towards the street).</summary>
	public const float StackStep = 0.004f;

	/// <summary>Slots per tile (0 = the tile's centre); a higher index wraps (then two items may share a slot).</summary>
	public const int StackSlots = 100;

	/// <summary>The slot an item at <paramref name="z" /> on a tile with centre <paramref name="tileZ" /> lies in.</summary>
	public static int SlotOf(float z, int tileZ)
	{
		int slot = (int)Math.Round((tileZ - z) / StackStep);
		return (slot >= 0 && slot < StackSlots) ? slot : -1;
	}

	/// <summary>
	/// Items on one tile must not share the exact same position: the game targets the nearest interactive, and with
	/// equal distances which one wins depends on the entity order, which changes every frame once one of them is
	/// being acted on (pointer-targeting mods such as FreeBuild pick the first of equals) - holding act on a stack then
	/// switches between two blueprints every frame and the purchase never completes. So every item gets its own
	/// slot: for each planned tile in order, the lowest slot neither taken by an item already lying there
	/// (<paramref name="used" />) nor handed out earlier in this batch. The z offset is <c>-slot * StackStep</c>.
	/// </summary>
	public static List<int> AssignSlots(IList<(int x, int z)> tiles, Func<(int x, int z), ICollection<int>> used)
	{
		List<int> slots = new List<int>(tiles.Count);
		Dictionary<(int x, int z), HashSet<int>> taken = new Dictionary<(int x, int z), HashSet<int>>();
		foreach ((int x, int z) tile in tiles)
		{
			if (!taken.TryGetValue(tile, out HashSet<int> set))
			{
				set = new HashSet<int>(used?.Invoke(tile) ?? (ICollection<int>)Array.Empty<int>());
				taken[tile] = set;
			}
			int slot = 0;
			while (slot < StackSlots && set.Contains(slot))
			{
				slot++;
			}
			if (slot == StackSlots)
			{
				// Every slot taken (more than StackSlots items on one tile): wrap round.
				slot = set.Count % StackSlots;
			}
			set.Add(slot);
			slots.Add(slot);
		}
		return slots;
	}

	/// <summary>How many items went to each kind of place, in the order the kinds first occurred.</summary>
	public static List<(Placement kind, int count)> Summarise(IEnumerable<Placement> kinds)
	{
		List<(Placement kind, int count)> list = new List<(Placement kind, int count)>();
		if (kinds == null)
		{
			return list;
		}
		foreach (Placement kind in kinds)
		{
			int i = list.FindIndex((p) => p.kind == kind);
			if (i < 0)
			{
				list.Add((kind, 1));
			}
			else
			{
				list[i] = (kind, list[i].count + 1);
			}
		}
		return list;
	}
}

/// <summary>
/// Walkable floor inside the restaurant as a graph (pure, tested offline). An item may only go where the players can
/// reach it and where it does not cut anything off: after placing it, every free tile that could be reached from the
/// entrance before must still be reachable (so letters never wall off the door, a corridor or a room).
/// </summary>
public static class FloorGraph
{
	private static readonly (int x, int z)[] Steps = new (int x, int z)[4]
	{
		(1, 0),
		(-1, 0),
		(0, 1),
		(0, -1)
	};

	/// <summary>Free tiles reachable from <paramref name="start" /> (start included), not stepping on <paramref name="blocked" />.</summary>
	/// <param name="passable">Free floor (no wall, appliance or item).</param>
	/// <param name="canStep">No wall between two neighbouring tiles.</param>
	public static HashSet<(int x, int z)> Reachable((int x, int z) start, Func<(int x, int z), bool> passable, Func<(int x, int z), (int x, int z), bool> canStep, (int x, int z)? blocked = null)
	{
		HashSet<(int x, int z)> seen = new HashSet<(int x, int z)> { start };
		Queue<(int x, int z)> queue = new Queue<(int x, int z)>();
		queue.Enqueue(start);
		while (queue.Count > 0)
		{
			(int x, int z) tile = queue.Dequeue();
			foreach ((int x, int z) step in Steps)
			{
				(int x, int z) next = (tile.x + step.x, tile.z + step.z);
				if (seen.Contains(next) || (blocked.HasValue && blocked.Value == next) || !passable(next) || !canStep(tile, next))
				{
					continue;
				}
				seen.Add(next);
				queue.Enqueue(next);
			}
		}
		return seen;
	}

	/// <summary>True when <paramref name="tile" /> is reachable from the entrance and blocking it cuts nothing else off.</summary>
	public static bool CanTake((int x, int z) entrance, (int x, int z) tile, Func<(int x, int z), bool> passable, Func<(int x, int z), (int x, int z), bool> canStep)
	{
		if (tile == entrance)
		{
			return false;
		}
		HashSet<(int x, int z)> before = Reachable(entrance, passable, canStep);
		if (!before.Contains(tile))
		{
			return false;
		}
		return Reachable(entrance, passable, canStep, tile).Count == before.Count - 1;
	}

	/// <summary>
	/// True when an item on <paramref name="tile" /> would take away the last free side of a neighbouring appliance
	/// (a hob's or a chair's only reachable face): the players / customers could no longer use it.
	/// </summary>
	/// <param name="isAppliance">Tile holds furniture that is used from a neighbouring tile.</param>
	/// <param name="passable">Free floor (no wall, appliance or item).</param>
	public static bool CutsOffAccess((int x, int z) tile, Func<(int x, int z), bool> isAppliance, Func<(int x, int z), bool> passable, Func<(int x, int z), (int x, int z), bool> canStep)
	{
		foreach ((int x, int z) step in Steps)
		{
			(int x, int z) appliance = (tile.x + step.x, tile.z + step.z);
			if (!isAppliance(appliance) || !canStep(appliance, tile))
			{
				continue;
			}
			bool otherSide = false;
			foreach ((int x, int z) side in Steps)
			{
				(int x, int z) face = (appliance.x + side.x, appliance.z + side.z);
				if (face != tile && passable(face) && canStep(appliance, face))
				{
					otherSide = true;
					break;
				}
			}
			if (!otherSide)
			{
				return true;
			}
		}
		return false;
	}
}

/// <summary>Toast timing (pure, tested offline): shown at full opacity at once, then fades out, gone after <see cref="Lifetime" />.</summary>
public static class ToastTiming
{
	/// <summary>Seconds from appearing to gone.</summary>
	public static float Lifetime = 3f;

	/// <summary>Length of the fade at the end.</summary>
	public const float Fade = 0.6f;

	/// <summary>Opacity <paramref name="age" /> seconds after the toast appeared: 1 until the fade starts, 0 once it is over.</summary>
	public static float Alpha(float age)
	{
		if (age < 0f)
		{
			return 1f;
		}
		float fadeStart = Lifetime - Fade;
		if (age <= fadeStart)
		{
			return 1f;
		}
		if (age >= Lifetime)
		{
			return 0f;
		}
		return 1f - (age - fadeStart) / Fade;
	}

	public static bool Expired(float age)
	{
		return age >= Lifetime;
	}

	/// <summary>Eases a toast's slot position towards its target (the list scrolls instead of jumping).</summary>
	public static float Approach(float current, float target, float deltaTime, float speed = 14f)
	{
		if (deltaTime <= 0f)
		{
			return current;
		}
		float t = 1f - (float)Math.Exp(-speed * deltaTime);
		float next = current + (target - current) * t;
		return (Math.Abs(target - next) < 0.5f) ? target : next;
	}
}
