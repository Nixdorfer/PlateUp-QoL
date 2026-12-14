using System.Collections.Generic;
using PlateUpQoL.Picker.Logic;
using Kitchen;
using Kitchen.Layouts;
using KitchenData;
using Unity.Collections;
using Unity.Entities;
using UnityEngine;

namespace PlateUpQoL.Picker.Net;

/// <summary>Starting loadout without blueprint mode: ready furniture placed inside the restaurant (see RoomPlanner).</summary>
public partial class SpawnPlacer
{
	public struct RoomSpot
	{
		public Vector3 Position;

		public Quaternion Rotation;
	}

	/// <summary>
	/// One tile per appliance (in order), or null where the restaurant has no suitable free tile left (the caller
	/// then hands that item out as a blueprint at the door instead). Only in a restaurant with a front door.
	/// </summary>
	public List<RoomSpot?> PlanRoom(IList<int> applianceIds)
	{
		List<RoomSpot?> spots = new List<RoomSpot?>();
		if (!HasDoor)
		{
			for (int i = 0; i < applianceIds.Count; i++)
			{
				spots.Add(null);
			}
			return spots;
		}
		base.TileManager.InvalidateTileCache();
		Scan(out HashSet<(int x, int z)> occupied, out HashSet<(int x, int z)> blocking);
		Dictionary<(int x, int z), CLayoutRoomTile> layoutFloor = Floor();
		Dictionary<(int x, int z), RoomPlanner.Tile> floor = new Dictionary<(int x, int z), RoomPlanner.Tile>();
		foreach (KeyValuePair<(int x, int z), CLayoutRoomTile> pair in layoutFloor)
		{
			floor[pair.Key] = new RoomPlanner.Tile
			{
				Inside = LayoutHelpers.IsInside(pair.Value.Type),
				HasFeature = pair.Value.HasFeature,
				Room = (pair.Value.Type == RoomType.Kitchen) ? RoomPlanner.RoomKind.Kitchen : ((pair.Value.Type == RoomType.Dining) ? RoomPlanner.RoomKind.Dining : RoomPlanner.RoomKind.Other),
				RoomId = pair.Value.RoomID
			};
		}
		Vector3 door = GetFrontDoor();
		RoomPlanner planner = new RoomPlanner(floor, (a, b) => layoutFloor.TryGetValue(a, out var from) && from.Reachability[b.x - a.x, b.z - a.z], occupied, blocking, TableTiles(), PlacementPlanner.Key(door.x, door.z));
		foreach (int id in applianceIds)
		{
			if (planner.TryPlace(IsTable(id), out var result))
			{
				spots.Add(new RoomSpot
				{
					Position = new Vector3(result.Tile.x, 0f, result.Tile.z),
					Rotation = (result.Wall == (0, 0) || global::PlateUpQoL.Tables.Ecs.TablesGame.SpawnWithIdentity(id)) ? Quaternion.identity : Quaternion.LookRotation(new Vector3(result.Wall.x, 0f, result.Wall.z), Vector3.up)
				});
			}
			else
			{
				spots.Add(null);
			}
		}
		return spots;
	}

	/// <summary>Ready furniture, the way the game creates its own starting kitchen (CreateNewKitchen).</summary>
	public Entity CreatePlaced(int applianceId, RoomSpot spot)
	{
		Entity entity = base.EntityManager.CreateEntity();
		base.EntityManager.AddComponentData(entity, new CCreateAppliance
		{
			ID = applianceId
		});
		base.EntityManager.AddComponentData(entity, new CPosition(spot.Position, spot.Rotation));
		base.TileManager.SetOccupant(spot.Position, entity);
		return entity;
	}

	/// <summary>The game's post tiles right now (GetPostTiles: where its own letters and parcels go; self-test).</summary>
	public HashSet<(int x, int z)> PostTileKeys()
	{
		HashSet<(int x, int z)> keys = new HashSet<(int x, int z)>();
		if (HasDoor)
		{
			foreach (Vector3 tile in GetPostTiles())
			{
				keys.Add(PlacementPlanner.Key(tile.x, tile.z));
			}
		}
		return keys;
	}

	public static bool IsTable(int applianceId)
	{
		if (GameData.Main == null || !GameData.Main.TryGet<Appliance>(applianceId, out var appliance, warn_if_fail: false) || appliance?.Properties == null)
		{
			return false;
		}
		foreach (IApplianceProperty property in appliance.Properties)
		{
			if (property is CApplianceTable)
			{
				return true;
			}
		}
		return false;
	}

	/// <summary>Tables, created or still waiting to be created this frame (the game's own layout tables are, on the first frame).</summary>
	private HashSet<(int x, int z)> TableTiles()
	{
		HashSet<(int x, int z)> tiles = Occupied(_tables);
		EntityManager em = base.EntityManager;
		using (NativeArray<Entity> entities = _items.ToEntityArray(Allocator.Temp))
		{
			foreach (Entity entity in entities)
			{
				if (em.HasComponent<CCreateAppliance>(entity) && IsTable(em.GetComponentData<CCreateAppliance>(entity).ID))
				{
					Vector3 position = em.GetComponentData<CPosition>(entity).Position;
					tiles.Add(PlacementPlanner.Key(position.x, position.z));
				}
			}
		}
		return tiles;
	}
}
