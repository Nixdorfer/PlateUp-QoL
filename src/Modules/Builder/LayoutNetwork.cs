using System;
using System.Linq;
using Kitchen;
using Kitchen.Layouts;
using Kitchen.Layouts.Features;
using Unity.Collections;
using Unity.Entities;
using UnityEngine;

namespace RestaurantFreeBuild;

public static class LayoutNetwork
{
	public static bool SamePlan(LayoutBlueprint a, LayoutBlueprint b)
	{
		if (LayoutViews.SameTiles(a, b) && a.Features.Count == b.Features.Count)
		{
			return a.Features.All((Feature f) => b.Features.Any((Feature g) => g.Type == f.Type && Editing.Matches(g, f.Tile1, f.Tile2)));
		}
		return false;
	}

	public static void Broadcast(EntityManager em, Entity layout, LayoutBlueprint blueprint, IViewRouter router)
	{
		if (!NetworkRole.IsHost)
		{
			throw new InvalidOperationException("Изменять ресторан может только хост.");
		}
		if (router == null)
		{
			throw new InvalidOperationException("Сетевой канал ресторана ещё не готов.");
		}
		EntityQuery entityQuery = em.CreateEntityQuery(typeof(CLayoutView), typeof(CLinkedView));
		int num = 0;
		try
		{
			using NativeArray<Entity> nativeArray = entityQuery.ToEntityArray(Allocator.Temp);
			foreach (Entity item in nativeArray)
			{
				if (!(em.GetComponentData<CLayoutView>(item).Layout != layout))
				{
					CLinkedView componentData = em.GetComponentData<CLinkedView>(item);
					router.BroadcastUpdate(componentData, new LayoutView.InitialViewData
					{
						Floorplan = new LayoutBlueprint(blueprint)
					});
					num++;
				}
			}
		}
		finally
		{
			entityQuery.Dispose();
		}
		if (num == 0)
		{
			throw new InvalidOperationException("Не найден сетевой вид ресторана. Открой панель заново.");
		}
		Debug.Log("[FreeBuild] Layout broadcast queued; views=" + num);
	}
}
