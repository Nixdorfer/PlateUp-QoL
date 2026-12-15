using System;
using System.Collections.Generic;
using System.Linq;
using Kitchen.Layouts.Features;
using UnityEngine;
using Kitchen;
using Kitchen.Layouts;

namespace PlateUpQoL.Builder;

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
					throw new InvalidOperationException("srv.multipleRestaurants");
				}
				layoutView = view;
			}
		}
		return layoutView;
	}

	/// <summary>
	/// Active, initialised layout views showing exactly <paramref name="original"/>'s tiles. While a new restaurant is built
	/// two such views can exist for a few frames (batch test: the start padding job hit srv.multipleRestaurants and was lost).
	/// </summary>
	public static int CountMatching(LayoutBlueprint original)
	{
		int n = 0;
		foreach (LayoutView view in UnityEngine.Object.FindObjectsOfType<LayoutView>())
		{
			if (!(view == null) && view.gameObject.activeInHierarchy && view.IsInitialised && view.Builder != null && SameTiles(original, view.Builder.Blueprint))
			{
				n++;
			}
		}
		return n;
	}

	/// <summary>
	/// The local restaurant layout view (host and clients alike): an initialised, active view
	/// whose blueprint has an entrance, preferring the one closest to the world origin.
	/// </summary>
	public static LayoutView FindRestaurant()
	{
		LayoutView best = null;
		float bestDistance = float.MaxValue;
		foreach (LayoutView view in UnityEngine.Object.FindObjectsOfType<LayoutView>())
		{
			if (view == null || !view.gameObject.activeInHierarchy || !view.IsInitialised || view.Builder == null || view.Builder.Blueprint == null)
			{
				continue;
			}
			LayoutBlueprint bp = view.Builder.Blueprint;
			if (!bp.Features.Any((Feature f) => f.Type == FeatureType.FrontDoor) || !bp.Tiles.Values.Any(Editing.Interior))
			{
				continue;
			}
			float d = view.transform.position.sqrMagnitude;
			if (d < bestDistance)
			{
				best = view;
				bestDistance = d;
			}
		}
		return best;
	}
}
