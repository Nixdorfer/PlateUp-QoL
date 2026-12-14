using System;
using System.Collections.Generic;
using System.Linq;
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
		Built[view] = (gameObject, layoutBuilder);
		foreach (LayoutView dead in Built.Keys.Where(v => v == null).ToList())
		{
			Built.Remove(dead);
		}
		if (IsRestaurant(view))
		{
			RefreshRoomMap(bp);
			FitNavSurface(view, bp);
			BuildingInfo.Update(bp);
		}
	}

	/// <summary>Geometry FreeBuild built per view, with the builder that built it.</summary>
	private static readonly Dictionary<LayoutView, (GameObject geometry, LayoutBuilder builder)> Built = new Dictionary<LayoutView, (GameObject, LayoutBuilder)>();

	/// <summary>
	/// Another mod (e.g. FriendOS "expansion") may rebuild the view on a layout update with a
	/// fresh vanilla builder and dispose the previous builder, whose material set FreeBuild's
	/// geometry shares: our walls would then render with destroyed materials (magenta) next to
	/// the other mod's complete copy. When the view's builder is no longer ours, our geometry is
	/// redundant: remove it, refresh decor on the new materials and rebuild the navmesh.
	/// Returns true when something was removed.
	/// </summary>
	public static bool DropIfReplaced(LayoutView view)
	{
		if (view == null || !Built.TryGetValue(view, out var entry) || view.Builder == null || view.Builder == entry.builder)
		{
			return false;
		}
		Built.Remove(view);
		if (entry.geometry == null)
		{
			return false;
		}
		PreserveViews(entry.geometry, view);
		entry.geometry.SetActive(value: false);
		UnityEngine.Object.Destroy(entry.geometry);
		try
		{
			RoomPartition.RefreshDecor(view);
			if (IsRestaurant(view))
			{
				RefreshRoomMap(view.Builder.Blueprint);
				FitNavSurface(view, view.Builder.Blueprint);
			}
			Physics.SyncTransforms();
			view.UpdateNavmesh();
		}
		catch (Exception ex)
		{
			Debug.LogWarning("[FreeBuild] Refresh after a foreign layout rebuild failed: " + ex.Message);
		}
		Debug.Log("[FreeBuild] Another mod rebuilt the layout view; FreeBuild's copy of the geometry was removed");
		return true;
	}

	/// <summary>The real restaurant view sits at the world origin (isolated test views do not).</summary>
	public static bool IsRestaurant(LayoutView view) => view != null && view.transform.position.sqrMagnitude < 1f;

	private static Texture2D RoomMap;

	/// <summary>Regenerates the global "_RoomLayout" texture (indoor/outdoor map used by shaders).</summary>
	public static void RefreshRoomMap(LayoutBlueprint bp)
	{
		try
		{
			Texture2D next = LayoutMapGenerator.GenerateFor(bp);
			if (RoomMap != null && RoomMap != next)
			{
				UnityEngine.Object.Destroy(RoomMap);
			}
			RoomMap = next;
		}
		catch (Exception ex)
		{
			Debug.LogWarning("[FreeBuild] Room map refresh failed: " + ex.Message);
		}
	}

	/// <summary>
	/// The restaurant's navigation floor is a flat box collider on the LayoutView (vanilla: centre
	/// (-10, 0, 0), size 40 × 20, i.e. x −30..10, z −10..10). An enlarged lot must stay inside it or
	/// customers cannot walk there, so the box grows to cover the lot plus a margin (never shrinks
	/// below the vanilla box). Pure part: <see cref="NavBox"/>.
	/// </summary>
	public static void FitNavSurface(LayoutView view, LayoutBlueprint bp)
	{
		if (view == null || bp == null)
		{
			return;
		}
		foreach (BoxCollider box in view.GetComponents<BoxCollider>())
		{
			if (box.size.y > 0.05f)
			{
				continue;
			}
			Bounds next = NavBox(new Bounds(box.center, box.size), Shape.LotOf(bp));
			if ((next.center - box.center).sqrMagnitude > 0.0001f || (next.size - box.size).sqrMagnitude > 0.0001f)
			{
				box.center = next.center;
				box.size = next.size;
				Debug.Log("[FreeBuild] Navigation floor resized to centre " + next.center + " size " + next.size);
			}
		}
	}

	public static readonly Bounds VanillaNavBox = new Bounds(new Vector3(-10f, 0f, 0f), new Vector3(40f, 0.01f, 20f));

	/// <summary>Pure: navigation box covering the vanilla box and the lot with a 2.5-tile margin.</summary>
	public static Bounds NavBox(Bounds current, Lot lot)
	{
		Bounds b = VanillaNavBox;
		if (!lot.IsEmpty)
		{
			b.Encapsulate(new Vector3(lot.MinX - 2.5f, 0f, lot.MinY - 2.5f));
			b.Encapsulate(new Vector3(lot.MaxX + 2.5f, 0f, lot.MaxY + 2.5f));
		}
		b.size = new Vector3(b.size.x, current.size.y, b.size.z);
		b.center = new Vector3(b.center.x, current.center.y, b.center.z);
		return b;
	}
}
