using System;
using System.Linq;
using Kitchen.Layouts;
using Kitchen.Layouts.Features;

namespace RestaurantFreeBuild;

public static class Floors
{
	public const FeatureType Wood = (FeatureType)19003;

	public const FeatureType Tile = (FeatureType)19004;

	public static bool Marker(Feature f)
	{
		if (f.Type != (FeatureType)19003)
		{
			return f.Type == (FeatureType)19004;
		}
		return true;
	}

	public static RoomType Get(LayoutBlueprint bp, LayoutPosition p)
	{
		Feature feature = bp.Features.FirstOrDefault((Feature x) => Marker(x) && x.Tile1 == p);
		if (feature != null)
		{
			if (feature.Type != (FeatureType)19003)
			{
				return RoomType.Kitchen;
			}
			return RoomType.Dining;
		}
		return Natural(bp[p]);
	}

	public static RoomType Natural(Room room)
	{
		if (room.Type != RoomType.Kitchen)
		{
			return RoomType.Dining;
		}
		return RoomType.Kitchen;
	}

	public static void Set(LayoutBlueprint bp, LayoutPosition p, RoomType type)
	{
		if (!bp.Tiles.ContainsKey(p) || !Editing.Interior(bp[p]))
		{
			throw new InvalidOperationException("Пол меняется только внутри ресторана.");
		}
		if (type != RoomType.Kitchen && type != RoomType.Dining)
		{
			throw new ArgumentOutOfRangeException("type");
		}
		bp.Features.RemoveAll((Feature f) => Marker(f) && f.Tile1 == p);
		if (type != Natural(bp[p]))
		{
			bp.Features.Add(new Feature(p, p, (type == RoomType.Kitchen) ? ((FeatureType)19004) : ((FeatureType)19003)));
		}
	}
}
