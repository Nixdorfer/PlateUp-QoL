using System;
using System.Collections.Generic;
using Kitchen;
using Kitchen.Layouts;

namespace RestaurantFreeBuild;

public static class LayoutViews
{
	public static bool SameTiles(LayoutBlueprint a, LayoutBlueprint b)
	{
		if (a == null || b == null || a.Tiles.Count != b.Tiles.Count)
		{
			return false;
		}
		foreach (KeyValuePair<LayoutPosition, Room> tile in a.Tiles)
		{
			if (!b.Tiles.TryGetValue(tile.Key, out var value) || value.ID != tile.Value.ID || value.Type != tile.Value.Type)
			{
				return false;
			}
		}
		return true;
	}

	public static bool SamePositions(LayoutBlueprint a, LayoutBlueprint b)
	{
		if (a == null || b == null || a.Tiles.Count != b.Tiles.Count)
		{
			return false;
		}
		foreach (KeyValuePair<LayoutPosition, Room> tile in a.Tiles)
		{
			if (!b.Tiles.TryGetValue(tile.Key, out var value) || Editing.Interior(value) != Editing.Interior(tile.Value))
			{
				return false;
			}
		}
		return true;
	}

	public static LayoutView Find(LayoutBlueprint original, IEnumerable<LayoutView> views)
	{
		LayoutView layoutView = null;
		foreach (LayoutView view in views)
		{
			if (!(view == null) && view.gameObject.activeInHierarchy && view.IsInitialised && view.Builder != null && SameTiles(original, view.Builder.Blueprint))
			{
				if (layoutView != null)
				{
					throw new InvalidOperationException("Найдено несколько ресторанов с одинаковой схемой. Открой панель заново.");
				}
				layoutView = view;
			}
		}
		return layoutView;
	}
}
