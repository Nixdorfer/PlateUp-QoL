using System;
using Kitchen;
using Kitchen.Layouts;
using KitchenData;
using Unity.Collections;
using Unity.Entities;
using UnityEngine;

namespace RestaurantFreeBuild;

/// <summary>
/// Host-side world updates that the game derives from the layout only once, when the restaurant
/// is created, and that must follow a shape change:
/// <list type="bullet">
/// <item>Exterior decorations (setting decorators: fences, hedges, wall pieces around the lot) are
/// appliance entities placed relative to the lot bounds; they move with the edge they belong to.
/// Decorations on the street side (south of the lot) never move: the street is fixed.</item>
/// <item>Camera bound markers (<c>CMaintainInView</c> markers created by <c>CreateNewKitchen</c> from
/// <c>CBounds</c>) are moved to the corners of the new bounds. After a reload the game recreates them
/// from the saved <c>CBounds</c> anyway.</item>
/// <item>The nameplate follows the entrance (it sits next to the door's outside tile).</item>
/// </list>
/// <c>CBounds</c>, <c>CFrontDoorMarker</c> and <c>CRoadMarker</c> are rewritten by the game's own
/// <c>LayoutBlueprint.ToEntity</c>.
/// </summary>
public static class ShapeEffects
{
	public static void AfterApply(EntityManager em, TileManager tiles, LayoutBlueprint before, LayoutBlueprint after)
	{
		try
		{
			Lot lb = Shape.LotOf(before);
			Lot la = Shape.LotOf(after);
			if (lb != la && !lb.IsEmpty && !la.IsEmpty)
			{
				int moved = ShiftDecorations(em, lb, la);
				int markers = MoveBoundMarkers(em, before.GetWorldBounds(), after.GetWorldBounds());
				Debug.Log("[FreeBuild] Lot " + lb + " → " + la + "; decorations moved=" + moved + "; camera markers moved=" + markers);
			}
			if (Shape.TryEntrance(before, out LayoutPosition bi, out LayoutPosition bo) && Shape.TryEntrance(after, out LayoutPosition ai, out LayoutPosition ao) && (bi != ai || bo != ao))
			{
				bool plate = MoveNameplate(em, tiles, before, after);
				int border = (bo.y == bi.y - 1 && ao.y == ai.y - 1) ? MoveFrontBorder(em, Shape.LotOf(after), bi.x, ai.x) : 0;
				Debug.Log("[FreeBuild] Entrance moved " + bi + " → " + ai + "; nameplate moved=" + plate + "; front border pieces moved=" + border);
			}
		}
		catch (Exception ex)
		{
			Debug.LogWarning("[FreeBuild] Shape side effects failed: " + ex);
		}
	}

	/// <summary>Pure: where an exterior decoration at (x, z) goes when the lot changes from lb to la (null = stays).</summary>
	public static Vector3? Shift(Vector3 p, Lot lb, Lot la)
	{
		bool insideX = p.x >= lb.MinX - 0.55f && p.x <= lb.MaxX + 0.55f;
		bool insideZ = p.z >= lb.MinY - 0.55f && p.z <= lb.MaxY + 0.55f;
		if ((insideX && insideZ) || p.z < lb.MinY - 0.6f)
		{
			return null;
		}
		float dx = (p.x > lb.MaxX + 0.45f) ? (la.MaxX - lb.MaxX) : ((p.x < lb.MinX - 0.45f) ? (la.MinX - lb.MinX) : 0);
		float dz = (p.z > lb.MaxY + 0.45f) ? (la.MaxY - lb.MaxY) : 0;
		if (dx == 0f && dz == 0f)
		{
			return null;
		}
		return new Vector3(p.x + dx, p.y, p.z + dz);
	}

	private static int ShiftDecorations(EntityManager em, Lot lb, Lot la)
	{
		int moved = 0;
		using EntityQuery query = em.CreateEntityQuery(typeof(CAppliance), typeof(CPosition));
		using NativeArray<Entity> entities = query.ToEntityArray(Allocator.Temp);
		foreach (Entity e in entities)
		{
			CPosition pos = em.GetComponentData<CPosition>(e);
			Vector3? next = Shift(pos.Position, lb, la);
			if (next.HasValue)
			{
				pos.Position = next.Value;
				em.SetComponentData(e, pos);
				moved++;
			}
		}
		return moved;
	}

	/// <summary>The four camera bound points <c>CreateNewKitchen</c> derives from <c>CBounds</c>.</summary>
	public static Vector3[] BoundPoints(Bounds b)
	{
		b.Expand(1f);
		Vector3 c = b.center;
		Vector3 e = b.extents;
		return new Vector3[4]
		{
			c + new Vector3(e.x + 1f, 0f, e.z + 0.5f),
			c + new Vector3(e.x + 1f, 0f, 0f - e.z - 1f),
			c + new Vector3(0f - e.x - 1f, 0f, e.z + 0.5f),
			c + new Vector3(0f - e.x - 1f, 0f, 0f - e.z - 1f)
		};
	}

	private static int MoveBoundMarkers(EntityManager em, Bounds before, Bounds after)
	{
		Vector3[] from = BoundPoints(before);
		Vector3[] to = BoundPoints(after);
		int moved = 0;
		using EntityQuery query = em.CreateEntityQuery(typeof(CMaintainInView), typeof(CPosition), typeof(CRequiresView));
		using NativeArray<Entity> entities = query.ToEntityArray(Allocator.Temp);
		foreach (Entity e in entities)
		{
			if (em.GetComponentData<CRequiresView>(e).Type != ViewType.Marker)
			{
				continue;
			}
			CPosition pos = em.GetComponentData<CPosition>(e);
			for (int i = 0; i < 4; i++)
			{
				if ((pos.Position - from[i]).sqrMagnitude < 0.05f)
				{
					pos.Position = to[i];
					em.SetComponentData(e, pos);
					moved++;
					break;
				}
			}
		}
		return moved;
	}

	public static int CountBoundMarkers(EntityManager em, Bounds b)
	{
		Vector3[] points = BoundPoints(b);
		int n = 0;
		using EntityQuery query = em.CreateEntityQuery(typeof(CMaintainInView), typeof(CPosition), typeof(CRequiresView));
		using NativeArray<Entity> entities = query.ToEntityArray(Allocator.Temp);
		foreach (Entity e in entities)
		{
			if (em.GetComponentData<CRequiresView>(e).Type != ViewType.Marker)
			{
				continue;
			}
			Vector3 p = em.GetComponentData<CPosition>(e).Position;
			foreach (Vector3 q in points)
			{
				if ((p - q).sqrMagnitude < 0.05f)
				{
					n++;
					break;
				}
			}
		}
		return n;
	}

	/// <summary>
	/// The street-front border (hedges / fence row at z = MinY − 0.7, <c>CountrysideDecorator</c>
	/// FrontBorder) leaves a gap in front of the door. Scenery pieces standing in front of the new
	/// door are moved into the old door's gap. Returns the number of pieces moved.
	/// </summary>
	private static int MoveFrontBorder(EntityManager em, Lot lot, int oldX, int newX)
	{
		if (lot.IsEmpty || oldX == newX)
		{
			return 0;
		}
		float z = lot.MinY - 0.7f;
		int moved = 0;
		using EntityQuery query = em.CreateEntityQuery(typeof(CAppliance), typeof(CPosition));
		using NativeArray<Entity> entities = query.ToEntityArray(Allocator.Temp);
		foreach (Entity e in entities)
		{
			CPosition pos = em.GetComponentData<CPosition>(e);
			if (Mathf.Abs(pos.Position.z - z) > 0.2f || Mathf.Abs(pos.Position.x - newX) >= 0.7f)
			{
				continue;
			}
			int id = em.GetComponentData<CAppliance>(e).ID;
			if (id == AssetReference.Nameplate || GameData.Main == null || !GameData.Main.TryGet<Appliance>(id, out Appliance appliance) || appliance == null || !appliance.IsNonInteractive)
			{
				continue;
			}
			pos.Position = new Vector3(oldX + (pos.Position.x - newX), pos.Position.y, pos.Position.z);
			em.SetComponentData(e, pos);
			moved++;
		}
		return moved;
	}

	private static bool MoveNameplate(EntityManager em, TileManager tiles, LayoutBlueprint before, LayoutBlueprint after)
	{
		Vector3 from = Decorator.GetNameplateTile(before.GetFrontDoor());
		Vector3 to = Decorator.GetNameplateTile(after.GetFrontDoor());
		LayoutPosition target = new LayoutPosition(Mathf.RoundToInt(to.x), Mathf.RoundToInt(to.z));
		if (Shape.Indoor(after, target) || (after.Tiles.TryGetValue(target, out Room r) && !Shape.PlainOutdoor(r)))
		{
			return false;
		}
		if (tiles != null && tiles.GetPrimaryOccupant(new IntVector3(target.x, 0, target.y)) != default(Entity))
		{
			return false;
		}
		using EntityQuery query = em.CreateEntityQuery(typeof(CAppliance), typeof(CPosition));
		using NativeArray<Entity> entities = query.ToEntityArray(Allocator.Temp);
		foreach (Entity e in entities)
		{
			if (em.GetComponentData<CAppliance>(e).ID != AssetReference.Nameplate)
			{
				continue;
			}
			CPosition pos = em.GetComponentData<CPosition>(e);
			if (Mathf.Abs(pos.Position.x - from.x) > 0.3f || Mathf.Abs(pos.Position.z - from.z) > 0.3f)
			{
				continue;
			}
			pos.Position = new Vector3(to.x, pos.Position.y, to.z);
			em.SetComponentData(e, pos);
			return true;
		}
		return false;
	}
}
