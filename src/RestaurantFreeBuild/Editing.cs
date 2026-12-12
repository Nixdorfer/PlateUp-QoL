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
