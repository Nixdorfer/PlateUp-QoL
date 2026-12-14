using System;
using System.Collections.Generic;
using Kitchen;
using Kitchen.Layouts;
using Kitchen.Layouts.Features;
using PlateUpQoL.Builder;
using Unity.Entities;
using UnityEngine;

namespace PlateUpQoL.Sushi.Geometry.Game;

/// <summary>
/// Game adapter of the pure geometry: reads a <see cref="SushiSite" /> from a layout blueprint (the live SLayout entity
/// or an editor draft) and converts between geometry and Unity / layout coordinates. Edges follow the Builder's
/// effective edge type (<see cref="Editing.EdgeType" />): a feature first, otherwise wall between rooms and open
/// inside one. Not a system: callers (the sushi systems, the editor, the self-test) gate themselves.
/// </summary>
public static class SushiSiteReader
{
	/// <summary>The occupancy layer whose occupants block a belt tile (and walking).</summary>
	public const KitchenData.OccupancyLayer BlockingLayer = KitchenData.OccupancyLayer.Default;

	public static SushiTile Tile(LayoutPosition p) => new SushiTile(p.x, p.y);

	public static LayoutPosition Position(SushiTile t) => new LayoutPosition(t.X, t.Y);

	public static Vector3 World(SushiVec2 v, float y = 0f) => new Vector3(v.X, y, v.Y);

	public static SushiVec2 Floor(Vector3 world) => new SushiVec2(world.x, world.z);

	public static Quaternion Rotation(SushiPose pose) => Quaternion.LookRotation(new Vector3(pose.Heading.X, 0f, pose.Heading.Y), Vector3.up);

	/// <summary>Belt view of a layout feature type.</summary>
	public static SushiEdgeKind KindOf(FeatureType type)
	{
		if (type == FeatureType.FrontDoor)
		{
			return SushiEdgeKind.FrontDoor;
		}
		if (type == FeatureType.Hatch)
		{
			return SushiEdgeKind.Hatch;
		}
		if (type == Editing.Passage)
		{
			return SushiEdgeKind.Open;
		}
		if (type.IsDoor())
		{
			return SushiEdgeKind.Door;
		}
		return SushiEdgeKind.Wall;
	}

	/// <summary>
	/// Site of a blueprint. <paramref name="occupied" /> tells which tiles hold an appliance (null = none); the sushi
	/// systems pass a predicate that ignores their own track proxies.
	/// </summary>
	public static SushiSite FromBlueprint(LayoutBlueprint bp, Func<LayoutPosition, bool> occupied)
	{
		SushiSite site = new SushiSite();
		if (bp == null)
		{
			return site;
		}
		foreach (KeyValuePair<LayoutPosition, Room> t in bp.Tiles)
		{
			bool occ = false;
			try
			{
				occ = occupied != null && occupied(t.Key);
			}
			catch (Exception)
			{
				occ = false;
			}
			site.SetTile(Tile(t.Key), Editing.Interior(t.Value), t.Value.ID, occ);
		}
		foreach (Feature f in bp.Features)
		{
			if (Math.Abs(f.Tile1.x - f.Tile2.x) + Math.Abs(f.Tile1.y - f.Tile2.y) != 1)
			{
				continue;
			}
			site.SetEdge(Tile(f.Tile1), Tile(f.Tile2), KindOf(f.Type));
		}
		if (Shape.TryEntrance(bp, out LayoutPosition inside, out LayoutPosition outside))
		{
			site.SetEntrance(Tile(inside), Tile(outside));
			foreach (LayoutPosition p in bp.Tiles.Keys)
			{
				if (Shape.OnStreetPath(bp, p))
				{
					site.StreetPath.Add(Tile(p));
				}
			}
		}
		return site;
	}

	/// <summary>The live restaurant layout of a world (null when there is none).</summary>
	public static LayoutBlueprint ReadLayout(EntityManager em)
	{
		using EntityQuery q = em.CreateEntityQuery(typeof(SLayout));
		if (q.CalculateEntityCount() == 0)
		{
			return null;
		}
		Entity layout = q.GetSingletonEntity();
		LayoutBlueprint bp = new LayoutBlueprint();
		bp.FromEntity(em, layout);
		return bp;
	}

	/// <summary>
	/// Site of the live layout; occupancy from the TileManager's default layer, minus <paramref name="ignore" />. Wall,
	/// floor and ceiling occupants (paintings, rugs, ceiling lights) block neither walking nor appliances in vanilla, so
	/// they do not block a belt either.
	/// </summary>
	public static SushiSite ReadLive(EntityManager em, TileManager tiles, Func<Entity, bool> ignore = null)
	{
		LayoutBlueprint bp = ReadLayout(em);
		return FromBlueprint(bp, delegate(LayoutPosition p)
		{
			if (tiles == null)
			{
				return false;
			}
			Entity e = tiles.GetOccupant(new IntVector3(p.x, 0, p.y), BlockingLayer);
			return e != default(Entity) && (ignore == null || !ignore(e));
		});
	}
}
