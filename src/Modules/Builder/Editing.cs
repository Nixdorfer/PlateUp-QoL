using System;
using System.Collections.Generic;
using System.Linq;
using Kitchen.Layouts;
using Kitchen.Layouts.Features;

namespace RestaurantFreeBuild;

public static class Editing
{
	public const FeatureType Solid = (FeatureType)19001;

	public const FeatureType Passage = (FeatureType)19002;

	public static bool Interior(Room room)
	{
		return LayoutHelpers.IsInside(room);
	}

	public static bool Matches(Feature f, LayoutPosition a, LayoutPosition b)
	{
		if (!(f.Tile1 == a) || !(f.Tile2 == b))
		{
			if (f.Tile1 == b)
			{
				return f.Tile2 == a;
			}
			return false;
		}
		return true;
	}

	public static Feature Find(LayoutBlueprint bp, LayoutPosition a, LayoutPosition b)
	{
		return bp.Features.FirstOrDefault((Feature f) => Matches(f, a, b));
	}

	public static void Set(LayoutBlueprint bp, LayoutPosition a, LayoutPosition b, FeatureType mode)
	{
		if (Math.Abs(a.x - b.x) + Math.Abs(a.y - b.y) != 1 || !bp.Tiles.ContainsKey(a) || !bp.Tiles.ContainsKey(b) || !Interior(bp[a]) || !Interior(bp[b]))
		{
			throw new InvalidOperationException("Менять можно внутренние границы соседних клеток.");
		}
		bp.Features.RemoveAll((Feature f) => Matches(f, a, b));
		bp.Features.Add(new Feature(a, b, mode));
	}

	/// <summary>True when a and b are adjacent interior tiles, i.e. the edge between them can be edited.</summary>
	public static bool EditableEdge(LayoutBlueprint bp, LayoutPosition a, LayoutPosition b)
	{
		return Math.Abs(a.x - b.x) + Math.Abs(a.y - b.y) == 1 && bp.Tiles.TryGetValue(a, out Room ra) && bp.Tiles.TryGetValue(b, out Room rb) && Interior(ra) && Interior(rb);
	}

	/// <summary>Effective type of an edge: its feature, otherwise Solid between rooms and Passage inside a room.</summary>
	public static FeatureType EdgeType(LayoutBlueprint bp, LayoutPosition a, LayoutPosition b)
	{
		Feature feature = Find(bp, a, b);
		if (feature != null)
		{
			return feature.Type;
		}
		return (bp[a].ID != bp[b].ID) ? Solid : Passage;
	}

	/// <summary>True if the edge type blocks movement or sight (anything but a passage).</summary>
	public static bool Blocking(FeatureType type)
	{
		return type != Passage;
	}

	/// <summary>
	/// "Clear layout": removes every interior wall, door and hatch and paints every interior tile
	/// with dining floor. After room normalisation the restaurant is one big dining room.
	/// Exterior walls and the entrance are untouched.
	/// </summary>
	public static void ClearLayout(LayoutBlueprint bp)
	{
		List<LayoutPosition> inner = (from t in bp.Tiles
			where Interior(t.Value)
			select t.Key).ToList();
		foreach (LayoutPosition p in inner)
		{
			foreach (LayoutPosition d in EditOps.Forward)
			{
				LayoutPosition n = p + d;
				if (bp.Tiles.TryGetValue(n, out Room r) && Interior(r) && EdgeType(bp, p, n) != Passage)
				{
					Set(bp, p, n, Passage);
				}
			}
			Floors.Set(bp, p, RoomType.Dining);
		}
	}

	public static bool Walks(LayoutBlueprint bp, LayoutPosition a, LayoutPosition b)
	{
		Feature feature = Find(bp, a, b);
		if (feature != null)
		{
			if (feature.Type != (FeatureType)19002)
			{
				return feature.Type.IsDoor();
			}
			return true;
		}
		return bp[a].ID == bp[b].ID;
	}

	public static void Validate(LayoutBlueprint bp)
	{
		Feature feature = bp.Features.FirstOrDefault((Feature f) => f.Type == FeatureType.FrontDoor);
		if (feature == null)
		{
			throw new InvalidOperationException("Не найден вход ресторана.");
		}
		if (!Shape.EntrancesOnOuterWall(bp))
		{
			throw new InvalidOperationException("why.entranceWall");
		}
		LayoutPosition item = (Interior(bp[feature.Tile1]) ? feature.Tile1 : feature.Tile2);
		HashSet<LayoutPosition> seen = new HashSet<LayoutPosition>();
		Queue<LayoutPosition> queue = new Queue<LayoutPosition>();
		queue.Enqueue(item);
		seen.Add(item);
		LayoutPosition[] array = new LayoutPosition[4]
		{
			new LayoutPosition(1, 0),
			new LayoutPosition(-1, 0),
			new LayoutPosition(0, 1),
			new LayoutPosition(0, -1)
		};
		while (queue.Count > 0)
		{
			LayoutPosition layoutPosition = queue.Dequeue();
			LayoutPosition[] array2 = array;
			foreach (LayoutPosition layoutPosition2 in array2)
			{
				LayoutPosition layoutPosition3 = layoutPosition + layoutPosition2;
				if (bp.Tiles.ContainsKey(layoutPosition3) && Interior(bp[layoutPosition3]) && !seen.Contains(layoutPosition3) && Walks(bp, layoutPosition, layoutPosition3))
				{
					seen.Add(layoutPosition3);
					queue.Enqueue(layoutPosition3);
				}
			}
		}
		if (bp.Tiles.Any((KeyValuePair<LayoutPosition, Room> t) => Interior(t.Value) && !seen.Contains(t.Key)))
		{
			throw new InvalidOperationException("Комната отрезана от входа. Добавь дверь или проход.");
		}
	}
}
