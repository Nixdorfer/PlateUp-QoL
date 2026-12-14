using System.Collections.Generic;
using Kitchen;
using Kitchen.Layouts;
using PlateUpQoL.Takeout.Logic;
using Unity.Entities;
using Unity.Mathematics;
using UnityEngine;

namespace PlateUpQoL.Takeout.Ecs;

/// <summary>Game-side helpers of the takeout module: tile facts for <see cref="TakeoutRules"/>, sides ↔ vanilla orientations.</summary>
public static class TakeoutGame
{
	/// <summary>Vanilla Countertop: the save stand-in of the shelf (design §2 G "存档 swap 成原版 Counter").</summary>
	public const int CountertopId = -1248669347;

	/// <summary>Vanilla Leftovers Bag Station (user U7: the "vanilla takeout counter", removed from the shop pool).</summary>
	public const int LeftoversBagStationId = -940358190;

	public static Orientation ToOrientation(TakeoutSide side)
	{
		switch (side)
		{
		case TakeoutSide.Up:
			return Orientation.Up;
		case TakeoutSide.Right:
			return Orientation.Right;
		case TakeoutSide.Left:
			return Orientation.Left;
		default:
			return Orientation.Down;
		}
	}

	public static TakeoutSide FromOrientation(Orientation o)
	{
		switch (o)
		{
		case Orientation.Right:
			return TakeoutSide.Right;
		case Orientation.Left:
			return TakeoutSide.Left;
		case Orientation.Down:
			return TakeoutSide.Down;
		default:
			return TakeoutSide.Up;
		}
	}

	/// <summary>The rotation of a shelf facing <paramref name="side"/> (vanilla "back to the wall": local +Z towards the wall).</summary>
	public static quaternion RotationOf(TakeoutSide side) => ToOrientation(side).ToRotation();

	/// <summary>The side a rotation faces (its local +Z).</summary>
	public static TakeoutSide SideOf(quaternion rotation)
	{
		float3 f = math.mul(rotation, new float3(0f, 0f, 1f));
		return TakeoutRules.SideOf(f.x, f.z) ?? TakeoutSide.Up;
	}

	/// <summary>What the rules need about <paramref name="tile"/> (rounded): inside, and per side: outside neighbour + solid wall.</summary>
	public static TakeoutTileFacts Facts(TileManager tiles, Vector3 tile)
	{
		Vector3 at = tile.Rounded();
		CLayoutRoomTile t = tiles.GetTile(at);
		TakeoutTileFacts facts = new TakeoutTileFacts
		{
			Inside = t.RoomID != 0 && LayoutHelpers.IsInside(t.Type)
		};
		foreach (TakeoutSide side in TakeoutRules.PreferredOrder)
		{
			(int dx, int dz) = TakeoutRules.Offset(side);
			CLayoutRoomTile n = tiles.GetTile(at + new Vector3(dx, 0f, dz));
			facts.SetEdge(side, new TakeoutEdge
			{
				NeighbourOutside = n.Type == RoomType.NoRoom && n.RoomID != t.RoomID,
				Wall = !t.CanReach(ToOrientation(side))
			});
		}
		return facts;
	}

	public static List<TakeoutSide> ValidSides(TileManager tiles, Vector3 tile) => TakeoutRules.ValidSides(Facts(tiles, tile));

	/// <summary>A standing shelf that takes orders: inside, facing a real outer wall (<see cref="TakeoutRules.Serves"/>), not hidden.</summary>
	public static bool IsServing(TileManager tiles, CPosition pos)
	{
		return tiles != null && pos.Position.y > -100f && TakeoutRules.Serves(Facts(tiles, pos.Position), SideOf(pos.Rotation));
	}

	/// <summary><see cref="IsServing(TileManager, CPosition)"/> of a shelf entity (false when it has no position).</summary>
	public static bool IsServing(EntityManager em, TileManager tiles, Entity shelf)
	{
		return shelf != Entity.Null && em.Exists(shelf) && em.HasComponent<CPosition>(shelf) && IsServing(tiles, em.GetComponentData<CPosition>(shelf));
	}

	/// <summary>A placed shelf (not held, not a blueprint, has a position).</summary>
	public static bool IsPlacedShelf(EntityManager em, Entity e)
	{
		return e != Entity.Null && em.Exists(e) && em.HasComponent<CTakeoutShelf>(e) && em.HasComponent<CAppliance>(e) && em.HasComponent<CPosition>(e) && !em.HasComponent<CHeldBy>(e) && !em.HasComponent<CHeldAppliance>(e) && !em.HasComponent<CApplianceBlueprint>(e);
	}

	/// <summary>Tile coordinates of a world position.</summary>
	public static (int x, int z) TileOf(Vector3 p) => (Mathf.RoundToInt(p.x), Mathf.RoundToInt(p.z));

	/// <summary>Order id on the wire.</summary>
	public static string OrderId(int serial) => "t" + serial.ToString(System.Globalization.CultureInfo.InvariantCulture);
}
