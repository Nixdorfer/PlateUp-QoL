using System;
using System.Collections.Generic;
using System.Linq;
using PlateUpQoL.Picker.Logic;
using Kitchen;
using Kitchen.Layouts;
using KitchenData;
using KitchenMods;
using Unity.Collections;
using Unity.Entities;
using UnityEngine;

namespace PlateUpQoL.Picker.Net;

/// <summary>
/// Host: where spawned blueprints / decor rolls go, one item per tile, like the game's own deliveries.
/// <list type="number">
/// <item>Door: the game's post tiles (GetPostTiles: the two rows in front of the restaurant, without the door lane
/// and the reroll / practice / nameplate tiles; inside near the players with the "letters inside" option), nearest
/// to the front door first.</item>
/// <item>Inside: free floor inside the restaurant, nearest to the front door first; never on a tile next to a door /
/// hatch (HasFeature), next to a table (like the shop's FindTile) or on the entrance tile, only where the players can
/// reach it from the entrance, never where it would cut off the door, a corridor or a room (FloorGraph.CanTake) and
/// never on the last free side of an appliance or chair (FloorGraph.CutsOffAccess).</item>
/// <item>Stacked: the door area and the inside are full (e.g. a big starting loadout): the items are stacked on the
/// post rows in front of the door, always on the lowest stack (even heights), only on tiles that hold nothing but
/// blueprint letters / blueprints / decor rolls (never a parcel: it turns into furniture where it lies), never on a
/// wall, furniture, the door lane or a player, only where the players can walk up (StackTiles). Nothing is ever
/// dropped; the players open / take a stack one item at a time.</item>
/// <item>Outside: safety net when not even one stack tile exists: stacked the same way on outdoor tiles around the
/// game's own fallback tile, away from the door lane, inside the area the game itself delivers to; with none of
/// those either, on the game's fallback tile itself.</item>
/// </list>
/// Without a restaurant door (HQ) the nearest free tile the player can walk to (same room graph) is used. A tile is
/// free when the game's tile manager has no occupant there, it has no wall feature, and no appliance / letter /
/// parcel / decor roll lies on it, on any layer (scanned directly, so items created earlier in the same frame count
/// too). For walking (reachability) only what the game itself treats as blocking counts: the Default layer, without
/// CAllowPlacingOver. Methods are called outside the system's update (from the F6 window, the request handler and the
/// starting loadout), so nothing here depends on OnUpdate having run.
/// </summary>
public partial class SpawnPlacer : GenericSystemBase, IModSystem
{
	public struct Spot
	{
		public Vector3 Position;

		public Placement Kind;
	}

	private const int OutsideRadius = 10;

	private const int PlayerRadius = 8;

	private EntityQuery _items;

	private EntityQuery _tables;

	private EntityQuery _kitchen;

	private EntityQuery _players;

	protected override void Initialise()
	{
		base.Initialise();
		// Everything that physically lies on a tile: appliances (incl. letters, parcels, rolls once created) and
		// entities that are still waiting to be created (CCreateAppliance), not items carried by a player.
		_items = GetEntityQuery(new EntityQueryDesc
		{
			All = new ComponentType[1] { ComponentType.ReadOnly<CPosition>() },
			Any = new ComponentType[2]
			{
				ComponentType.ReadOnly<CAppliance>(),
				ComponentType.ReadOnly<CCreateAppliance>()
			},
			None = new ComponentType[2]
			{
				ComponentType.ReadOnly<CHeldBy>(),
				ComponentType.ReadOnly<CDoesNotOccupy>()
			}
		});
		_tables = GetEntityQuery(new QueryHelper().All(typeof(CApplianceTable), typeof(CPosition)));
		_kitchen = GetEntityQuery(typeof(SKitchenMarker));
		_players = GetEntityQuery(typeof(CPlayer), typeof(CPosition));
	}

	protected override void OnUpdate()
	{
		if (!global::PlateUpQoL.Core.QolGate.Picker) return;
	}

	/// <summary>The host world's placer, or null (client, menu, not created yet).</summary>
	public static SpawnPlacer For(World world)
	{
		if (!PickerNet.Simulates(world))
		{
			return null;
		}
		return world.GetExistingSystem<SpawnPlacer>();
	}

	/// <summary>True in a restaurant with a front door: items go to the door, not to the player.</summary>
	public bool HasDoor => !_kitchen.IsEmptyIgnoreFilter && TryGetSingletonEntity<SLayout>(out var layout) && base.EntityManager.HasComponent<CFrontDoorMarker>(layout);

	/// <summary>Front door (inside tile) or the zero vector.</summary>
	public Vector3 FrontDoor => GetFrontDoor();

	/// <summary>Up to <paramref name="count" /> distinct free tiles (fewer only if nothing at all is left).</summary>
	/// <param name="near">Player position, used when there is no restaurant door.</param>
	/// <param name="keepBookingDeskTile">Leave the post tile the game's Booking Desk letter takes next frame.</param>
	public List<Spot> Plan(int count, Vector3 near, bool keepBookingDeskTile = false)
	{
		List<Spot> spots = new List<Spot>();
		if (count <= 0)
		{
			return spots;
		}
		base.TileManager.InvalidateTileCache();
		Scan(out HashSet<(int x, int z)> occupied, out HashSet<(int x, int z)> blocking, out Dictionary<(int x, int z), int> portable, out HashSet<(int x, int z)> fixedItems);
		bool hasDoor = HasDoor;
		PlacementPlanner planner = null;
		Func<(int x, int z), bool> isFree = (t) => !occupied.Contains(t) && IsFreeTile(t);
		// The walkable graph: room tiles without anything blocking on them, walls from the layout's reachability.
		Dictionary<(int x, int z), CLayoutRoomTile> floor = Floor();
		Func<(int x, int z), bool> passable = (t) => floor.ContainsKey(t) && !blocking.Contains(t) && (planner == null || !planner.IsTaken(t));
		Func<(int x, int z), (int x, int z), bool> canStep = (a, b) => floor.TryGetValue(a, out var from) && from.Reachability[b.x - a.x, b.z - a.z];
		(int x, int z) origin = PlacementPlanner.Key(near.x, near.z);
		if (hasDoor)
		{
			// Inside the restaurant an item must be reachable, must not cut off the door, a corridor or a room, and
			// must not take the last free side of an appliance or a chair.
			Vector3 door = GetFrontDoor();
			(int x, int z) entrance = PlacementPlanner.Key(door.x, door.z);
			// Never on a tile a player stands on (an item there could trap them).
			HashSet<(int x, int z)> players = Occupied(_players);
			Func<(int x, int z), bool> isFreeOccupancy = isFree;
			isFree = (t) => isFreeOccupancy(t) && !players.Contains(t);
			Func<(int x, int z), bool> isFreeOutside = isFree;
			// Furniture, and the items this batch already placed (letters must stay reachable too).
			Func<(int x, int z), bool> isItem = (t) => blocking.Contains(t) || planner.IsTaken(t);
			// Without usable wall data (should not happen) fall back to the occupancy check alone.
			if (FloorGraph.Reachable(entrance, passable, canStep).Count > 1)
			{
				isFree = (t) => isFreeOutside(t) && (!floor.TryGetValue(t, out var tile) || !LayoutHelpers.IsInside(tile.Type) || (FloorGraph.CanTake(entrance, t, passable, canStep) && !FloorGraph.CutsOffAccess(t, isItem, passable, canStep)));
			}
			else
			{
				Debug.LogWarning("[Dory's Appliance Picker] No walkable floor found from the front door; placing without the reachability check");
			}
		}
		else if (floor.TryGetValue(origin, out var standing) && standing.Type != RoomType.NoRoom && FloorGraph.Reachable(origin, passable, canStep).Count > 1)
		{
			// HQ: only tiles the player can walk to from where they stand (never behind a wall or outside the
			// building), and never where an item would cut off a part of the room.
			Func<(int x, int z), bool> isFreeAnywhere = isFree;
			isFree = (t) => isFreeAnywhere(t) && (t == origin || FloorGraph.CanTake(origin, t, passable, canStep));
		}
		else if (floor.Count > 0)
		{
			// HQ, but the player is not on a room tile (should not happen): at least never outside the building.
			Func<(int x, int z), bool> isFreeAnywhere = isFree;
			isFree = (t) => isFreeAnywhere(t) && floor.ContainsKey(t);
		}
		planner = new PlacementPlanner(isFree);
		if (hasDoor)
		{
			AddDoorStages(planner, occupied, keepBookingDeskTile);
			// Door area and inside full: stack on the tiles in front of the door, lowest stack first. Backup (no
			// stack tile at all, e.g. parcels or furniture on every post tile): outdoor tiles in the delivery area.
			if (global::PlateUpQoL.Core.Settings.Registry.PickerSettings.DoorStack?.On ?? true)
			{
				planner.Stack(Placement.Stacked, () => StackTiles(portable, fixedItems, blocking, floor));
				planner.Stack(Placement.Outside, () => OutsideStackTiles(portable, fixedItems));
			}
		}
		else
		{
			planner.Add(Placement.Player, () => PlacementPlanner.Around(origin, PlayerRadius));
		}
		foreach (((int x, int z) tile, Placement kind) in planner.Take(count))
		{
			spots.Add(new Spot
			{
				Position = new Vector3(tile.x, 0f, tile.z),
				Kind = kind
			});
		}
		// No stack tile at all (every tile in front of the door and around it holds furniture; should not happen)
		// or no door: stack on the game's last-resort tile instead of losing the item.
		Vector3 last = hasDoor ? GetFallbackTile() : new Vector3(Mathf.Round(near.x), 0f, Mathf.Round(near.z));
		while (spots.Count < count)
		{
			spots.Add(new Spot
			{
				Position = last,
				Kind = hasDoor ? Placement.Outside : Placement.Player
			});
		}
		// Items sharing a tile get their own slot (a few thousandths of a tile apart), so the game's targeting always
		// picks the same one while a player holds act on a stack (PlacementPlanner.AssignSlots).
		Dictionary<(int x, int z), HashSet<int>> used = UsedSlots();
		List<int> slots = PlacementPlanner.AssignSlots(spots.Select((Spot s) => PlacementPlanner.Key(s.Position.x, s.Position.z)).ToList(), (t) => used.TryGetValue(t, out var set) ? set : null);
		for (int i = 0; i < spots.Count; i++)
		{
			if (slots[i] > 0)
			{
				Spot spot = spots[i];
				spot.Position.z -= slots[i] * PlacementPlanner.StackStep;
				spots[i] = spot;
			}
		}
		return spots;
	}

	/// <summary>Slots (PlacementPlanner.SlotOf) taken by the items lying on each tile now.</summary>
	private Dictionary<(int x, int z), HashSet<int>> UsedSlots()
	{
		Dictionary<(int x, int z), HashSet<int>> used = new Dictionary<(int x, int z), HashSet<int>>();
		using NativeArray<Entity> entities = _items.ToEntityArray(Allocator.Temp);
		foreach (Entity entity in entities)
		{
			Vector3 position = base.EntityManager.GetComponentData<CPosition>(entity).Position;
			(int x, int z) key = PlacementPlanner.Key(position.x, position.z);
			int slot = PlacementPlanner.SlotOf(position.z, key.z);
			if (slot < 0)
			{
				continue;
			}
			if (!used.TryGetValue(key, out HashSet<int> set))
			{
				set = new HashSet<int>();
				used[key] = set;
			}
			set.Add(slot);
		}
		return used;
	}

	/// <summary>
	/// Tiles a blueprint may be stacked on once the door area and the inside are full: the game's two post rows in
	/// front of the restaurant (without the door lane and the reroll / practice / nameplate tiles), nearest to the
	/// door first, each with the number of blueprint letters / blueprints / decor rolls already on it. Never a tile with a wall /
	/// door feature, never one with anything else on it (furniture, markers, the game's place-over tiles), and only
	/// tiles the players can walk up to from the front door (a free outdoor neighbour reachable from the door).
	/// Never a tile a player stands on. A stack only grows where letters already lie, so it cannot block a path.
	/// </summary>
	private List<((int x, int z) tile, int height)> StackTiles(Dictionary<(int x, int z), int> portable, HashSet<(int x, int z)> fixedItems, HashSet<(int x, int z)> blocking, Dictionary<(int x, int z), CLayoutRoomTile> floor)
	{
		List<((int x, int z) tile, int height)> result = new List<((int x, int z) tile, int height)>();
		Bounds bounds = base.Bounds;
		if (bounds.size.x < 0.5f)
		{
			return result;
		}
		Vector3 outside = GetFrontDoor(get_external_tile: true);
		(int x, int z) outsideKey = PlacementPlanner.Key(outside.x, outside.z);
		(int x, int z)[] skip = new (int x, int z)[3]
		{
			PlacementPlanner.Key(GetRerollTile().x, GetRerollTile().z),
			PlacementPlanner.Key(GetPracticeTile().x, GetPracticeTile().z),
			PlacementPlanner.Key(GetNameplateTile().x, GetNameplateTile().z)
		};
		// Blueprint letters / blueprints can be opened and carried away, so only furniture and parcels block the way.
		HashSet<(int x, int z)> fixedBlocking = new HashSet<(int x, int z)>(blocking.Where(fixedItems.Contains));
		HashSet<(int x, int z)> reach = OutdoorReachable(outsideKey, bounds, fixedBlocking, floor);
		// Never where a player stands (an empty post tile could still be one).
		HashSet<(int x, int z)> players = Occupied(_players);
		foreach ((int x, int z) key in PlacementPlanner.FrontRows(bounds.min.x, bounds.max.x, outsideKey, skip))
		{
			Vector3 position = new Vector3(key.x, 0f, key.z);
			CLayoutRoomTile tile = base.TileManager.GetTile(position);
			if (tile.HasFeature || LayoutHelpers.IsInside(tile.Type) || fixedItems.Contains(key) || players.Contains(key))
			{
				continue;
			}
			Entity occupant = base.TileManager.GetOccupant(position);
			if (occupant != default(Entity) && !IsStackable(base.EntityManager, occupant))
			{
				continue;
			}
			bool reachable = reach.Count <= 1;
			for (int i = 0; i < Steps.Length && !reachable; i++)
			{
				(int x, int z) from = (key.x + Steps[i].x, key.z + Steps[i].z);
				reachable = reach.Contains(from) && OutdoorStep(floor, from, key);
			}
			if (!reachable)
			{
				continue;
			}
			portable.TryGetValue(key, out int height);
			result.Add((key, height));
		}
		return result;
	}

	private static readonly (int x, int z)[] Steps = new (int x, int z)[4]
	{
		(1, 0),
		(-1, 0),
		(0, 1),
		(0, -1)
	};

	/// <summary>
	/// Outdoor tiles the players can walk to from the outside door tile without moving furniture (letters and
	/// blueprints on the way can be picked up), only inside the area the game lets players stand in (PlayerBounds:
	/// the game's EnforcePlayerBounds puts a player beyond it back at the door, so the street beyond the post rows
	/// is no way to a stack). Walls only exist between room tiles (garden fences); plain outdoor tiles are open.
	/// </summary>
	private HashSet<(int x, int z)> OutdoorReachable((int x, int z) start, Bounds bounds, HashSet<(int x, int z)> blocking, Dictionary<(int x, int z), CLayoutRoomTile> floor)
	{
		Bounds play = PlayerArea(bounds, GetFrontDoor());
		int minX = Mathf.CeilToInt(play.min.x - 0.001f);
		int maxX = Mathf.FloorToInt(play.max.x + 0.001f);
		int minZ = Mathf.CeilToInt(play.min.z - 0.001f);
		int maxZ = start.z;
		HashSet<(int x, int z)> seen = new HashSet<(int x, int z)> { start };
		Queue<(int x, int z)> queue = new Queue<(int x, int z)>();
		queue.Enqueue(start);
		while (queue.Count > 0)
		{
			(int x, int z) tile = queue.Dequeue();
			foreach ((int x, int z) step in Steps)
			{
				(int x, int z) next = (tile.x + step.x, tile.z + step.z);
				if (next.x < minX || next.x > maxX || next.z < minZ || next.z > maxZ || seen.Contains(next) || blocking.Contains(next))
				{
					continue;
				}
				CLayoutRoomTile room = base.TileManager.GetTile(new Vector3(next.x, 0f, next.z));
				if (LayoutHelpers.IsInside(room.Type) || room.HasFeature || !OutdoorStep(floor, tile, next))
				{
					continue;
				}
				seen.Add(next);
				queue.Enqueue(next);
			}
		}
		return seen;
	}

	/// <summary>No wall between two neighbouring outdoor tiles: room tiles (garden) know their walls, plain ground has none.</summary>
	private static bool OutdoorStep(Dictionary<(int x, int z), CLayoutRoomTile> floor, (int x, int z) a, (int x, int z) b)
	{
		if (floor.TryGetValue(a, out var from))
		{
			return from.Reachability[b.x - a.x, b.z - a.z];
		}
		if (floor.TryGetValue(b, out var to))
		{
			return to.Reachability[a.x - b.x, a.z - b.z];
		}
		return true;
	}

	/// <summary>
	/// Blueprint letters, opened blueprints and decor rolls: several may share a tile, opening / buying / taking one
	/// never puts furniture there (a bought blueprint goes into the buyer's hands). Not parcels (CLetterAppliance /
	/// CLetterIngredient): opening one creates its appliance on its own tile, so nothing may be stacked with it.
	/// </summary>
	public static bool IsStackable(EntityManager em, Entity entity)
	{
		return em.HasComponent<CLetterBlueprint>(entity) || em.HasComponent<CApplianceBlueprint>(entity) || em.HasComponent<CApplyDecor>(entity);
	}

	/// <summary>
	/// Backup stack tiles (only used when StackTiles has none): outdoor tiles around the game's fallback tile in the
	/// delivery area, away from the door lane (OutsideTiles), without a wall / door feature, furniture, a parcel or a
	/// player, nearest first, each with its current stack height.
	/// </summary>
	private List<((int x, int z) tile, int height)> OutsideStackTiles(Dictionary<(int x, int z), int> portable, HashSet<(int x, int z)> fixedItems)
	{
		List<((int x, int z) tile, int height)> result = new List<((int x, int z) tile, int height)>();
		HashSet<(int x, int z)> players = Occupied(_players);
		foreach ((int x, int z) key in OutsideTiles(GetFrontDoor()))
		{
			Vector3 position = new Vector3(key.x, 0f, key.z);
			if (fixedItems.Contains(key) || players.Contains(key) || base.TileManager.GetTile(position).HasFeature)
			{
				continue;
			}
			Entity occupant = base.TileManager.GetOccupant(position);
			if (occupant != default(Entity) && !IsStackable(base.EntityManager, occupant))
			{
				continue;
			}
			portable.TryGetValue(key, out int height);
			result.Add((key, height));
		}
		return result;
	}

	/// <summary>Self-test: the tiles blueprints would be stacked on right now, with their current heights.</summary>
	public List<((int x, int z) tile, int height)> CurrentStackTiles()
	{
		base.TileManager.InvalidateTileCache();
		Scan(out _, out HashSet<(int x, int z)> blocking, out Dictionary<(int x, int z), int> portable, out HashSet<(int x, int z)> fixedItems);
		return HasDoor ? StackTiles(portable, fixedItems, blocking, Floor()) : new List<((int x, int z) tile, int height)>();
	}

	/// <summary>Free door-area tiles right now (self-test: how many spawns it takes to overflow inside).</summary>
	public int FreeDoorTiles()
	{
		if (!HasDoor)
		{
			return 0;
		}
		Scan(out HashSet<(int x, int z)> occupied, out _);
		int free = 0;
		HashSet<(int x, int z)> seen = new HashSet<(int x, int z)>();
		foreach (Vector3 tile in GetPostTiles())
		{
			(int x, int z) key = PlacementPlanner.Key(tile.x, tile.z);
			if (seen.Add(key) && !occupied.Contains(key) && IsFreeTile(key))
			{
				free++;
			}
		}
		return free;
	}

	/// <summary>The game's own tile manager (self-test: checks independent of this placer).</summary>
	public TileManager GameTiles => base.TileManager;

	/// <summary>The lot's bounds, as the game's deliveries use them (self-test).</summary>
	public Bounds LotBounds => base.Bounds;

	/// <summary>
	/// Where players may stand (vanilla EnforcePlayerBounds / PickUpAndDropAppliance): the lot's bounds plus the two
	/// rows in front of the front door, expanded by half a tile. A player beyond it is put back at the door.
	/// </summary>
	public static Bounds PlayerArea(Bounds lot, Vector3 frontDoor)
	{
		Bounds play = lot;
		play.Encapsulate(frontDoor + new Vector3(0f, 0f, -2f));
		play.Expand(0.5f);
		return play;
	}

	/// <summary>Self-test: the area players may stand in (PlayerArea of this lot).</summary>
	public Bounds PlayerBounds => PlayerArea(base.Bounds, GetFrontDoor());

	/// <summary>Self-test: tiles nothing may be put down on (vanilla PerformDrop): reroll / practice / nameplate tiles, the door and the tile outside it.</summary>
	public HashSet<(int x, int z)> NoDropTiles()
	{
		Vector3 door = GetFrontDoor();
		Vector3 outside = GetFrontDoor(get_external_tile: true);
		return new HashSet<(int x, int z)>
		{
			PlacementPlanner.Key(GetRerollTile().x, GetRerollTile().z),
			PlacementPlanner.Key(GetPracticeTile().x, GetPracticeTile().z),
			PlacementPlanner.Key(GetNameplateTile().x, GetNameplateTile().z),
			PlacementPlanner.Key(door.x, door.z),
			PlacementPlanner.Key(outside.x, outside.z)
		};
	}

	/// <summary>Tiles something lies on (self-test: compare before / after).</summary>
	public HashSet<(int x, int z)> OccupiedTiles()
	{
		Scan(out HashSet<(int x, int z)> occupied, out _);
		return occupied;
	}

	/// <summary>The game's own tile manager: what it has registered on the tile (Default layer), or Entity.Null (self-test).</summary>
	public Entity GameOccupant(Vector3 position)
	{
		return base.TileManager.GetOccupant(position);
	}

	/// <summary>True when the tile is a floor tile inside the restaurant.</summary>
	public bool IsInsideTile(Vector3 position)
	{
		return LayoutHelpers.IsInside(base.TileManager.GetTile(position).Type);
	}

	private void AddDoorStages(PlacementPlanner planner, HashSet<(int x, int z)> occupied, bool keepBookingDeskTile)
	{
		Vector3 door = GetFrontDoor();
		Vector3 outsideDoor = GetFrontDoor(get_external_tile: true);
		bool lettersInside = Preferences.Get<bool>(Pref.LettersSpawnInside);
		List<Vector3> post = GetPostTiles();
		if (keepBookingDeskTile)
		{
			// Same choice as ProvideStartingEnvelopes.FindTile: the first post tile without an occupant.
			foreach (Vector3 tile in post)
			{
				(int x, int z) key = PlacementPlanner.Key(tile.x, tile.z);
				if (base.TileManager.GetOccupant(tile) == default(Entity) && !occupied.Contains(key))
				{
					planner.Reserve(key);
					break;
				}
			}
		}
		List<(int x, int z)> postKeys = new List<(int x, int z)>(post.Count);
		foreach (Vector3 tile in post)
		{
			postKeys.Add(PlacementPlanner.Key(tile.x, tile.z));
		}
		// With "letters inside" the game's own list is near the players and shuffled: keep its order.
		planner.Add(lettersInside ? Placement.Indoors : Placement.Door, () => lettersInside ? postKeys : PlacementPlanner.ByDistance(postKeys, outsideDoor.x, outsideDoor.z));
		planner.Add(Placement.Inside, () => InsideTiles(door));
		// No separate "outside" stage: once the door area and the inside are full, items are stacked at the door.
	}

	/// <summary>Every tile of the restaurant's rooms (inside, entrance, garden): the walkable graph.</summary>
	private Dictionary<(int x, int z), CLayoutRoomTile> Floor()
	{
		Dictionary<(int x, int z), CLayoutRoomTile> floor = new Dictionary<(int x, int z), CLayoutRoomTile>();
		if (!TryGetSingletonEntity<SLayout>(out var layout) || !base.EntityManager.HasComponent<CLayoutRoomTile>(layout))
		{
			return floor;
		}
		using NativeArray<CLayoutRoomTile> layoutTiles = base.EntityManager.GetBuffer<CLayoutRoomTile>(layout).ToNativeArray(Allocator.Temp);
		foreach (CLayoutRoomTile tile in layoutTiles)
		{
			if (tile.Type != RoomType.NoRoom)
			{
				floor[PlacementPlanner.Key(tile.Position.x, tile.Position.z)] = tile;
			}
		}
		return floor;
	}

	/// <summary>Floor tiles inside the restaurant, nearest to the front door first; not next to a table or a door.</summary>
	private List<(int x, int z)> InsideTiles(Vector3 door)
	{
		HashSet<(int x, int z)> tables = Occupied(_tables);
		(int x, int z) entrance = PlacementPlanner.Key(door.x, door.z);
		List<(int x, int z)> tiles = new List<(int x, int z)>();
		foreach (KeyValuePair<(int x, int z), CLayoutRoomTile> pair in Floor())
		{
			if (!LayoutHelpers.IsInside(pair.Value.Type) || pair.Value.HasFeature)
			{
				continue;
			}
			(int x, int z) key = pair.Key;
			if (key == entrance || tables.Contains((key.x + 1, key.z)) || tables.Contains((key.x - 1, key.z)) || tables.Contains((key.x, key.z + 1)) || tables.Contains((key.x, key.z - 1)))
			{
				continue;
			}
			tiles.Add(key);
		}
		return PlacementPlanner.ByDistance(tiles, door.x, door.z);
	}

	/// <summary>
	/// Outdoor tiles around the game's fallback tile, never inside, never in the lane in front of the door, and only
	/// inside the area the game delivers to (IsSuitableEmptyTile: bounds plus the two rows in front).
	/// </summary>
	private List<(int x, int z)> OutsideTiles(Vector3 door)
	{
		Vector3 fallback = GetFallbackTile();
		Bounds bounds = base.Bounds;
		bool hasBounds = bounds.size.x > 0.5f && bounds.size.z > 0.5f;
		(int x, int z) doorKey = PlacementPlanner.Key(door.x, door.z);
		(int x, int z) reroll = PlacementPlanner.Key(GetRerollTile().x, GetRerollTile().z);
		(int x, int z) practice = PlacementPlanner.Key(GetPracticeTile().x, GetPracticeTile().z);
		(int x, int z) nameplate = PlacementPlanner.Key(GetNameplateTile().x, GetNameplateTile().z);
		List<(int x, int z)> tiles = new List<(int x, int z)>();
		foreach ((int x, int z) key in PlacementPlanner.Around(PlacementPlanner.Key(fallback.x, fallback.z), OutsideRadius))
		{
			bool lane = PlacementPlanner.InDoorLane(key, doorKey);
			if (key.z >= doorKey.z || lane || key == reroll || key == practice || key == nameplate)
			{
				continue;
			}
			if (hasBounds && !PlacementPlanner.InDeliveryBounds(key, bounds.min.x, bounds.min.z, bounds.max.x, bounds.max.z))
			{
				continue;
			}
			if (LayoutHelpers.IsInside(base.TileManager.GetTile(new Vector3(key.x, 0f, key.z)).Type))
			{
				continue;
			}
			tiles.Add(key);
		}
		return tiles;
	}

	private bool IsFreeTile((int x, int z) key)
	{
		Vector3 position = new Vector3(key.x, 0f, key.z);
		return base.TileManager.GetOccupant(position) == default(Entity) && !base.TileManager.GetTile(position).HasFeature;
	}

	/// <summary>
	/// Every tile something lies on (any layer: never place on it), and the tiles that block walking the way the game
	/// sees it (TileManager: Default layer, without CAllowPlacingOver; wall / floor / ceiling items and mess do not).
	/// </summary>
	private void Scan(out HashSet<(int x, int z)> occupied, out HashSet<(int x, int z)> blocking)
	{
		Scan(out occupied, out blocking, out _, out _);
	}

	/// <param name="portable">Per tile: how many blueprint letters / blueprints / decor rolls lie there (stack heights).</param>
	/// <param name="fixedItems">Tiles with anything else on them (furniture, parcels, markers): never stacked on, and
	/// they block the way to a stack.</param>
	private void Scan(out HashSet<(int x, int z)> occupied, out HashSet<(int x, int z)> blocking, out Dictionary<(int x, int z), int> portable, out HashSet<(int x, int z)> fixedItems)
	{
		occupied = new HashSet<(int x, int z)>();
		blocking = new HashSet<(int x, int z)>();
		portable = new Dictionary<(int x, int z), int>();
		fixedItems = new HashSet<(int x, int z)>();
		EntityManager em = base.EntityManager;
		using NativeArray<Entity> entities = _items.ToEntityArray(Allocator.Temp);
		foreach (Entity entity in entities)
		{
			Vector3 position = em.GetComponentData<CPosition>(entity).Position;
			(int x, int z) key = PlacementPlanner.Key(position.x, position.z);
			occupied.Add(key);
			if (!em.HasComponent<CAllowPlacingOver>(entity) && LayerOf(em, entity) == OccupancyLayer.Default)
			{
				blocking.Add(key);
			}
			if (IsStackable(em, entity))
			{
				portable.TryGetValue(key, out int n);
				portable[key] = n + 1;
			}
			else
			{
				fixedItems.Add(key);
			}
		}
	}

	private static OccupancyLayer LayerOf(EntityManager em, Entity entity)
	{
		if (em.HasComponent<CAppliance>(entity))
		{
			return em.GetComponentData<CAppliance>(entity).Layer;
		}
		// Not created yet: the layer it is forced to, else the layer the appliance will get.
		CCreateAppliance create = em.GetComponentData<CCreateAppliance>(entity);
		if (create.ForceLayer != OccupancyLayer.Default)
		{
			return create.ForceLayer;
		}
		if (GameData.Main != null && GameData.Main.TryGet<Appliance>(create.ID, out var appliance, warn_if_fail: false) && appliance != null)
		{
			return appliance.Layer;
		}
		return OccupancyLayer.Default;
	}

	private static HashSet<(int x, int z)> Occupied(EntityQuery query)
	{
		HashSet<(int x, int z)> tiles = new HashSet<(int x, int z)>();
		using (NativeArray<CPosition> positions = query.ToComponentDataArray<CPosition>(Allocator.Temp))
		{
			foreach (CPosition position in positions)
			{
				tiles.Add(PlacementPlanner.Key(position.Position.x, position.Position.z));
			}
		}
		return tiles;
	}
}
