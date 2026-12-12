using System;
using System.Collections.Generic;
using Kitchen;
using Kitchen.Layouts;
using UnityEngine;

namespace RestaurantFreeBuild;

public static class LayoutGeometry
{
	private static readonly Dictionary<LayoutBuilder, List<GameObject>> Owned = new Dictionary<LayoutBuilder, List<GameObject>>();

	public static void Record(LayoutBuilder builder, HashSet<int> before)
	{
		if (!Owned.TryGetValue(builder, out var value))
		{
			value = new List<GameObject>();
			Owned[builder] = value;
		}
		foreach (Transform item in builder.Parent)
		{
			if (!before.Contains(item.gameObject.GetInstanceID()) && item.GetComponent<GenericObjectView>() == null)
			{
				value.Add(item.gameObject);
			}
		}
	}

	public static void Forget(LayoutBuilder builder)
	{
		if (builder != null)
		{
			Owned.Remove(builder);
		}
	}

	private static void PreserveViews(GameObject root, LayoutView restaurant)
	{
		GenericObjectView[] componentsInChildren = root.GetComponentsInChildren<GenericObjectView>(includeInactive: true);
		foreach (GenericObjectView genericObjectView in componentsInChildren)
		{
			if (genericObjectView == restaurant)
			{
				continue;
			}
			Transform parent = genericObjectView.transform.parent;
			bool flag = false;
			while (parent != null && parent != restaurant.transform)
			{
				if (parent.GetComponent<GenericObjectView>() != null)
				{
					flag = true;
					break;
				}
				parent = parent.parent;
			}
			if (!flag)
			{
				genericObjectView.transform.SetParent(restaurant.transform, worldPositionStays: true);
			}
		}
	}

	public static void Rebuild(LayoutBlueprint bp, LayoutView view, ref GameObject geometry)
	{
		LayoutBuilder builder = view.Builder;
		if (!Owned.TryGetValue(builder, out var value))
		{
			throw new InvalidOperationException("Перезапусти игру перед перестройкой ресторана.");
		}
		GameObject gameObject = new GameObject("FreeBuildGeometry");
		gameObject.transform.SetParent(view.transform, worldPositionStays: false);
		LayoutBuilder layoutBuilder = new LayoutBuilder(bp, view.Builder.Prefabs, gameObject.transform);
		layoutBuilder.Materials.Dispose();
		layoutBuilder.Materials = view.Builder.Materials;
		RoomPartition.PrepareMaterials(bp, layoutBuilder);
		try
		{
			layoutBuilder.Build();
			layoutBuilder.SetOpenTime(is_open: true);
		}
		catch
		{
			UnityEngine.Object.Destroy(gameObject);
			throw;
		}
		if (geometry != null && geometry.transform.parent == view.transform)
		{
			PreserveViews(geometry, view);
			geometry.SetActive(value: false);
			UnityEngine.Object.Destroy(geometry);
		}
		else
		{
			foreach (GameObject item in value)
			{
				if (item != null)
				{
					PreserveViews(item, view);
					item.SetActive(value: false);
					UnityEngine.Object.Destroy(item);
				}
			}
		}
		Forget(builder);
		view.Builder = layoutBuilder;
		geometry = gameObject;
	}
}
