using System.Linq;
using HarmonyLib;
using Kitchen;
using Kitchen.Layouts;
using Kitchen.Layouts.Features;

namespace RestaurantFreeBuild;

[HarmonyPatch(typeof(LayoutBuilder), "BuildFloor")]
public static class FloorRenderPatch
{
	public static void Prefix(LayoutBuilder __instance, LayoutPosition __0, ref Room __1)
	{
		if (!__instance.Blueprint.Features.Any((Feature f) => Floors.Marker(f) && f.Tile1 == __0))
		{
			return;
		}
		RoomType type = Floors.Get(__instance.Blueprint, __0);
		if (type != __1.Type)
		{
			Room room = __instance.Blueprint.Tiles.Values.FirstOrDefault((Room r) => r.Type == type);
			if (room.Type == type)
			{
				__1 = room;
			}
			else
			{
				__1 = new Room((type == RoomType.Dining) ? (-19003) : (-19004), type);
			}
		}
	}
}
