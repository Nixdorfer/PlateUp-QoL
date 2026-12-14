using System;
using System.Collections.Generic;
using System.Linq;
using HarmonyLib;
using Kitchen;
using Kitchen.Layouts;
using Kitchen.Layouts.Features;
using UnityEngine;

namespace PlateUpQoL.Builder;

public enum FurnitureMode
{
	Hidden,
	Ghost,
	Normal
}

public enum DraftMode
{
	Original,
	Compare,
	Draft
}

/// <summary>A room label to draw in screen space.</summary>
public struct RoomLabel
{
	public Vector3 World;

	public string Text;

	public Color Colour;
}

/// <summary>Index of the real layout geometry: children of the builder's parent by half-tile key.</summary>
public static class GeometryIndex
{
	/// <summary>Key of a tile (both even) or an edge (one odd) in half-tile units.</summary>
	public static (int, int) Key(Vector3 local) => (Mathf.RoundToInt(local.x * 2f), Mathf.RoundToInt(local.z * 2f));

	public static (int, int) Key(EditTarget t) => (t.A.x + t.B.x, t.A.y + t.B.y);

	public static Dictionary<(int, int), List<GameObject>> Build(LayoutView view)
	{
		Dictionary<(int, int), List<GameObject>> index = new Dictionary<(int, int), List<GameObject>>();
		Transform parent = view?.Builder?.Parent;
		if (parent == null)
		{
			return index;
		}
		foreach (Transform child in parent)
		{
			if (child == null || !child.gameObject.activeSelf || child.GetComponent<GenericObjectView>() != null)
			{
				continue;
			}
			(int, int) key = Key(child.localPosition);
			if (!index.TryGetValue(key, out List<GameObject> list))
			{
				list = new List<GameObject>();
				index[key] = list;
			}
			list.Add(child.gameObject);
		}
		return index;
	}

	/// <summary>Turns a half-tile key with exactly one odd component into an edge.</summary>
	public static EditTarget EdgeFromKey((int x, int z) key)
	{
		bool oddX = (key.x & 1) != 0;
		bool oddZ = (key.z & 1) != 0;
		if (oddX == oddZ)
		{
			return EditTarget.None;
		}
		if (oddX)
		{
			LayoutPosition a = new LayoutPosition(Mathf.FloorToInt(key.x / 2f), key.z / 2);
			return EditTarget.Edge(a, a + new LayoutPosition(1, 0));
		}
		LayoutPosition b = new LayoutPosition(key.x / 2, Mathf.FloorToInt(key.z / 2f));
		return EditTarget.Edge(b, b + new LayoutPosition(0, 1));
	}

	/// <summary>Top of the floor (renderer bounds) in the view's local space, for overlay height.</summary>
	public static float FloorTop(LayoutView view, Dictionary<(int, int), List<GameObject>> index)
	{
		foreach (KeyValuePair<(int, int), List<GameObject>> e in index)
		{
			if ((e.Key.Item1 & 1) != 0 || (e.Key.Item2 & 1) != 0)
			{
				continue;
			}
			foreach (GameObject go in e.Value)
			{
				Renderer r = go.GetComponentInChildren<Renderer>();
				if (r != null)
				{
					float top = view.transform.InverseTransformPoint(r.bounds.max).y;
					return Mathf.Clamp(top, -0.1f, 0.3f);
				}
			}
		}
		return 0f;
	}
}

/// <summary>Tile/edge picking from the mouse.</summary>
public static class EditPicker
{
	/// <summary>Pure: classify a point in layout space. Edge tools take the nearest edge of the tile.</summary>
	public static EditTarget Classify(float lx, float lz, TargetKind kind) => EditPickerMath.Classify(lx, lz, kind);

	public static bool Ground(Camera cam, Vector2 screen, LayoutView view, out Vector3 local)
	{
		local = default;
		Ray ray = cam.ScreenPointToRay(screen);
		Plane plane = new Plane(view.transform.up, view.transform.position);
		if (!plane.Raycast(ray, out float enter))
		{
			return false;
		}
		local = view.transform.InverseTransformPoint(ray.GetPoint(enter));
		return true;
	}

	/// <summary>Picks the target under the cursor: walls/doors by collider first (edge tools), then the floor plane.</summary>
	public static EditTarget Pick(Camera cam, Vector2 screen, LayoutView view, TargetKind kind, bool useColliders)
	{
		if (cam == null || view == null)
		{
			return EditTarget.None;
		}
		if (kind == TargetKind.Edge && useColliders && view.Builder?.Parent != null)
		{
			Transform parent = view.Builder.Parent;
			RaycastHit[] hits = Physics.RaycastAll(cam.ScreenPointToRay(screen), 1000f, -1, QueryTriggerInteraction.Ignore);
			foreach (RaycastHit hit in hits.OrderBy(h => h.distance))
			{
				Transform t = hit.collider != null ? hit.collider.transform : null;
				while (t != null && t.parent != parent)
				{
					if (t.GetComponent<GenericObjectView>() != null)
					{
						t = null;
						break;
					}
					t = t.parent;
				}
				if (t == null)
				{
					continue;
				}
				EditTarget edge = GeometryIndex.EdgeFromKey(GeometryIndex.Key(t.localPosition));
				if (!edge.IsNone)
				{
					return edge;
				}
			}
		}
		if (!Ground(cam, screen, view, out Vector3 local))
		{
			return EditTarget.None;
		}
		return Classify(local.x, local.z, kind);
	}
}

/// <summary>Flat overlays on the floor: grid, rooms, draft differences and hover.</summary>
public sealed class MapOverlay
{
	public static readonly Color[] RoomPalette = new Color[8]
	{
		new Color(0.478f, 0.635f, 0.969f, 0.3f),
		new Color(0.969f, 0.463f, 0.557f, 0.3f),
		new Color(0.62f, 0.808f, 0.416f, 0.3f),
		new Color(0.878f, 0.686f, 0.408f, 0.3f),
		new Color(0.733f, 0.604f, 0.969f, 0.3f),
		new Color(0.49f, 0.812f, 1f, 0.3f),
		new Color(1f, 0.62f, 0.392f, 0.3f),
		new Color(0.753f, 0.792f, 0.961f, 0.3f)
	};

	public static readonly Color Valid = new Color(0.53f, 0.87f, 0.05f, 0.75f);

	public static readonly Color Invalid = new Color(0.9f, 0.28f, 0.3f, 0.75f);

	public static readonly Color Neutral = new Color(1f, 1f, 1f, 0.45f);

	public static readonly Color Added = new Color(0.24f, 0.86f, 0.52f, 0.7f);

	public static readonly Color Removed = new Color(1f, 0.35f, 0.37f, 0.7f);

	private readonly GameObject Root;

	private readonly QuadLayer Grid;

	private readonly QuadLayer Rooms;

	private readonly QuadLayer Diff;

	private readonly QuadLayer Hover;

	public readonly List<RoomLabel> Labels = new List<RoomLabel>();

	public int RoomCount { get; private set; }

	public float Height;

	public bool RoomsVisible => Rooms.Root.activeSelf;

	public int DiffMarks => Diff.Count;

	/// <summary>WP09: tiles of the last build whose floor the apply will unify (merged rooms), marked in Compare mode.</summary>
	public int UnifyMarks { get; private set; }

	public MapOverlay(LayoutView view, float floorTop)
	{
		Root = new GameObject("FreeBuild EditOverlay");
		Root.transform.position = view.transform.position;
		Root.transform.rotation = view.transform.rotation;
		Height = floorTop + 0.015f;
		Grid = new QuadLayer("Grid", Root.transform);
		Rooms = new QuadLayer("Rooms", Root.transform);
		Diff = new QuadLayer("Diff", Root.transform);
		Hover = new QuadLayer("Hover", Root.transform);
	}

	public void Destroy()
	{
		if (Root != null)
		{
			UnityEngine.Object.Destroy(Root);
		}
	}

	public void Rebuild(EditSession s, DraftMode mode, bool showRooms)
	{
		LayoutBlueprint draft = s.Draft;
		List<LayoutPosition> tiles = EditOps.InteriorTiles(draft).ToList();
		HashSet<LayoutPosition> inside = new HashSet<LayoutPosition>(tiles);
		Grid.Clear();
		const float w = 0.035f;
		foreach (LayoutPosition p in tiles)
		{
			Grid.Add(p.x - 0.5f, p.y, w, 1f, Height, new Color(1f, 1f, 1f, 0.22f));
			Grid.Add(p.x, p.y - 0.5f, 1f, w, Height, new Color(1f, 1f, 1f, 0.22f));
			if (!inside.Contains(p + new LayoutPosition(1, 0)))
			{
				Grid.Add(p.x + 0.5f, p.y, w, 1f, Height, new Color(1f, 1f, 1f, 0.22f));
			}
			if (!inside.Contains(p + new LayoutPosition(0, 1)))
			{
				Grid.Add(p.x, p.y + 0.5f, 1f, w, Height, new Color(1f, 1f, 1f, 0.22f));
			}
		}
		// Outdoor ground is snow, grass or paving: a dark line reads on all of them (white vanished on snow).
		const float o = 0.03f;
		Color outdoorGrid = new Color(0.12f, 0.14f, 0.26f, 0.3f);
		foreach (KeyValuePair<LayoutPosition, Room> t in draft.Tiles)
		{
			if (inside.Contains(t.Key))
			{
				continue;
			}
			LayoutPosition p = t.Key;
			if (!inside.Contains(p + new LayoutPosition(-1, 0)))
			{
				Grid.Add(p.x - 0.5f, p.y, o, 1f, Height, outdoorGrid);
			}
			if (!inside.Contains(p + new LayoutPosition(0, -1)))
			{
				Grid.Add(p.x, p.y - 0.5f, 1f, o, Height, outdoorGrid);
			}
		}
		Lot lot = Shape.LotOf(draft);
		if (!lot.IsEmpty)
		{
			Outline(Grid, lot, 0.07f, Height + 0.004f, LotColour);
		}
		if (Shape.TryEntrance(draft, out LayoutPosition din, out LayoutPosition dout))
		{
			Bar(Grid, din, dout, 0.2f, Height + 0.012f, EntranceMark);
		}
		Grid.Commit();
		LayoutBlueprint preview = RoomPartition.Preview(draft);
		BuildRooms(draft, tiles, preview);
		Rooms.SetActive(showRooms);
		Diff.Clear();
		UnifyMarks = 0;
		if (mode == DraftMode.Compare)
		{
			foreach (EditTarget e in s.ChangedEdges())
			{
				bool was = Editing.Blocking(Editing.EdgeType(s.Baseline, e.A, e.B));
				bool now = Editing.Blocking(Editing.EdgeType(draft, e.A, e.B));
				Color c = (now ? Added : Removed);
				Vector2 m = e.Centre;
				if (e.Vertical)
				{
					Diff.Add(m.x, m.y, 0.16f, 0.9f, Height + 0.01f, c);
				}
				else
				{
					Diff.Add(m.x, m.y, 0.9f, 0.16f, Height + 0.01f, c);
				}
				_ = was;
			}
			foreach ((LayoutPosition tile, bool indoor) c in s.ChangedShape())
			{
				Color fill = c.indoor ? EditTools.IndoorColour : EditTools.OutdoorColour;
				Diff.Add(c.tile.x, c.tile.y, 0.8f, 0.8f, Height + 0.008f, new Color(fill.r, fill.g, fill.b, 0.45f));
				Diff.Frame(c.tile.x, c.tile.y, 0.94f, 0.94f, 0.06f, Height + 0.01f, c.indoor ? Added : Removed);
			}
			Lot before = Shape.LotOf(s.Baseline);
			if (before != Shape.LotOf(draft) && !before.IsEmpty)
			{
				Outline(Diff, before, 0.05f, Height + 0.01f, Removed);
			}
			if (Shape.TryEntrance(s.Baseline, out LayoutPosition bin, out LayoutPosition bout) && (!Shape.TryEntrance(draft, out LayoutPosition nin, out LayoutPosition nout) || nin != bin || nout != bout))
			{
				Bar(Diff, bin, bout, 0.16f, Height + 0.011f, Removed);
			}
			HashSet<LayoutPosition> painted = new HashSet<LayoutPosition>();
			foreach (LayoutPosition p in s.ChangedTiles())
			{
				painted.Add(p);
				Color floor = (Floors.Get(draft, p) == RoomType.Kitchen) ? EditTools.KitchenColour : EditTools.DiningColour;
				Diff.Add(p.x, p.y, 0.8f, 0.8f, Height + 0.008f, new Color(floor.r, floor.g, floor.b, 0.55f));
				Diff.Frame(p.x, p.y, 0.94f, 0.94f, 0.06f, Height + 0.01f, Added);
			}
			// WP09: rooms opened into one take the largest room's floor on apply: show that floor on the tiles it repaints.
			foreach (LayoutPosition p in RoomPartition.UnifiedTiles(draft, preview))
			{
				Color floor = (Floors.Get(preview, p) == RoomType.Kitchen) ? EditTools.KitchenColour : EditTools.DiningColour;
				if (!painted.Contains(p))
				{
					Diff.Add(p.x, p.y, 0.8f, 0.8f, Height + 0.008f, new Color(floor.r, floor.g, floor.b, 0.55f));
				}
				Diff.Frame(p.x, p.y, 0.7f, 0.7f, 0.05f, Height + 0.011f, new Color(floor.r, floor.g, floor.b, 0.95f));
				UnifyMarks++;
			}
		}
		Diff.Commit();
	}

	private void BuildRooms(LayoutBlueprint draft, List<LayoutPosition> tiles, LayoutBlueprint preview)
	{
		Rooms.Clear();
		Labels.Clear();
		List<IGrouping<int, LayoutPosition>> groups = (from p in tiles
			group p by preview[p].ID into g
			orderby g.Min(p => p.x), g.Min(p => p.y)
			select g).ToList();
		RoomCount = groups.Count;
		Dictionary<RoomType, int> perType = new Dictionary<RoomType, int>();
		for (int i = 0; i < groups.Count; i++)
		{
			Color c = RoomPalette[i % RoomPalette.Length];
			foreach (LayoutPosition p in groups[i])
			{
				Rooms.Add(p.x, p.y, 0.92f, 0.92f, Height - 0.005f, c);
			}
			RoomType type = preview[groups[i].First()].Type;
			perType.TryGetValue(type, out int n);
			perType[type] = ++n;
			float cx = (float)groups[i].Average(p => p.x);
			float cz = (float)groups[i].Average(p => p.y);
			LayoutPosition centre = groups[i].OrderBy(p => (p.x - cx) * (p.x - cx) + (p.y - cz) * (p.y - cz)).First();
			string key = (type == RoomType.Kitchen) ? "room.kitchen" : ((type == RoomType.Dining) ? "room.dining" : "room.other");
			Labels.Add(new RoomLabel
			{
				World = Root.transform.TransformPoint(new Vector3(centre.x, Height, centre.y)),
				Text = UiText.Format(key, n),
				Colour = new Color(c.r, c.g, c.b, 1f)
			});
		}
		Rooms.Commit();
	}

	public static readonly Color LotColour = new Color(0.12f, 0.14f, 0.26f, 0.6f);

	public static readonly Color EntranceMark = new Color(0.24f, 0.86f, 0.82f, 0.9f);

	/// <summary>Draws the outer border of a lot.</summary>
	private static void Outline(QuadLayer layer, Lot lot, float w, float y, Color c)
	{
		float cx = (lot.MinX + lot.MaxX) * 0.5f;
		float cz = (lot.MinY + lot.MaxY) * 0.5f;
		layer.Add(cx, lot.MinY - 0.5f, lot.Width + w, w, y, c);
		layer.Add(cx, lot.MaxY + 0.5f, lot.Width + w, w, y, c);
		layer.Add(lot.MinX - 0.5f, cz, w, lot.Height, y, c);
		layer.Add(lot.MaxX + 0.5f, cz, w, lot.Height, y, c);
	}

	/// <summary>Draws a bar on the edge between two adjacent tiles.</summary>
	private static void Bar(QuadLayer layer, LayoutPosition a, LayoutPosition b, float w, float y, Color c)
	{
		EditTarget e = EditTarget.Edge(a, b);
		Vector2 m = e.Centre;
		if (e.Vertical)
		{
			layer.Add(m.x, m.y, w, 0.9f, y, c);
		}
		else
		{
			layer.Add(m.x, m.y, 0.9f, w, y, c);
		}
	}

	public void SetRoomsVisible(bool visible) => Rooms.SetActive(visible);

	/// <summary>Number of tiles highlighted by the last hover (paint bucket area etc.).</summary>
	public int HoverTiles { get; private set; }

	public void SetHover(EditTarget t, CheckResult r, IEnumerable<LayoutPosition> area = null)
	{
		Hover.Clear();
		HoverTiles = 0;
		if (!t.IsNone)
		{
			Color c = (r == CheckResult.Valid) ? Valid : ((r == CheckResult.Invalid) ? Invalid : Neutral);
			Vector2 m = t.Centre;
			List<LayoutPosition> tiles = (area != null) ? area.ToList() : new List<LayoutPosition>();
			if (tiles.Count > 0)
			{
				foreach (LayoutPosition p in tiles)
				{
					Hover.Add(p.x, p.y, 0.94f, 0.94f, Height + 0.02f, new Color(c.r, c.g, c.b, 0.26f));
				}
				HoverTiles = tiles.Count;
			}
			if (t.Kind == TargetKind.Tile)
			{
				Hover.Add(m.x, m.y, 0.9f, 0.9f, Height + 0.02f, new Color(c.r, c.g, c.b, 0.3f));
				Hover.Frame(m.x, m.y, 0.98f, 0.98f, 0.07f, Height + 0.021f, c);
			}
			else if (t.Vertical)
			{
				Hover.Add(m.x, m.y, 0.22f, 1.04f, Height + 0.02f, c);
			}
			else
			{
				Hover.Add(m.x, m.y, 1.04f, 0.22f, Height + 0.02f, c);
			}
		}
		Hover.Commit();
	}
}

/// <summary>Furniture layer: normal, translucent (ghost copies) or hidden. Restores everything on Clear.</summary>
public sealed class FurnitureLayer
{
	public static readonly Color GhostColour = new Color(0.75f, 0.86f, 1f, 0.32f);

	private readonly HashSet<Renderer> Hidden = new HashSet<Renderer>();

	private readonly Dictionary<ApplianceView, (GameObject ghost, Vector3 pos, Quaternion rot)> GhostByView = new Dictionary<ApplianceView, (GameObject, Vector3, Quaternion)>();

	private GameObject Root;

	private float LastScan = -100f;

	public FurnitureMode Mode { get; private set; } = FurnitureMode.Normal;

	public int HiddenRenderers => Hidden.Count;

	public int GhostCount => GhostByView.Count;

	public void Set(FurnitureMode mode)
	{
		if (mode == Mode)
		{
			return;
		}
		Clear();
		Mode = mode;
		LastScan = -100f;
		Tick();
	}

	public void Tick()
	{
		if (Mode == FurnitureMode.Normal || Time.unscaledTime - LastScan < 0.5f)
		{
			return;
		}
		LastScan = Time.unscaledTime;
		if (Root == null)
		{
			Root = new GameObject("FreeBuild FurnitureGhosts");
		}
		ApplianceView[] views = UnityEngine.Object.FindObjectsOfType<ApplianceView>();
		HashSet<ApplianceView> live = new HashSet<ApplianceView>(views);
		foreach (ApplianceView view in views)
		{
			foreach (Renderer r in view.GetComponentsInChildren<Renderer>(includeInactive: true))
			{
				RendererHider.Hide(r, Hidden);
			}
			if (Mode != FurnitureMode.Ghost)
			{
				continue;
			}
			Transform t = view.transform;
			if (GhostByView.TryGetValue(view, out (GameObject ghost, Vector3 pos, Quaternion rot) g) && g.ghost != null && (g.pos - t.position).sqrMagnitude < 0.0001f && Quaternion.Angle(g.rot, t.rotation) < 0.5f)
			{
				continue;
			}
			if (g.ghost != null)
			{
				UnityEngine.Object.Destroy(g.ghost);
			}
			GameObject holder = new GameObject("Ghost " + view.name);
			holder.transform.SetParent(Root.transform, worldPositionStays: false);
			Ghosts.Copy(t, holder.transform, OverlayMaterials.Get(GhostColour), requireActive: true);
			GhostByView[view] = (holder, t.position, t.rotation);
		}
		foreach (ApplianceView dead in GhostByView.Keys.Where(v => v == null || !live.Contains(v)).ToList())
		{
			if (GhostByView[dead].ghost != null)
			{
				UnityEngine.Object.Destroy(GhostByView[dead].ghost);
			}
			GhostByView.Remove(dead);
		}
	}

	public void Clear()
	{
		RendererHider.ShowAll(Hidden);
		foreach ((GameObject ghost, Vector3, Quaternion) g in GhostByView.Values)
		{
			if (g.ghost != null)
			{
				UnityEngine.Object.Destroy(g.ghost);
			}
		}
		GhostByView.Clear();
		if (Root != null)
		{
			UnityEngine.Object.Destroy(Root);
		}
		Root = null;
		Mode = FurnitureMode.Normal;
	}
}

/// <summary>
/// Draft layer: Original (applied layout as is), Compare (green ghosts for added walls/doors,
/// red for removed ones) or Draft (real geometry hidden, preview of the draft built with the
/// game's own LayoutBuilder and stripped to renderers).
/// </summary>
public sealed class DraftLayer
{
	public static readonly Color AddedGhost = new Color(0.24f, 0.86f, 0.52f, 0.5f);

	public static readonly Color RemovedGhost = new Color(1f, 0.35f, 0.37f, 0.5f);

	private readonly HashSet<Renderer> Hidden = new HashSet<Renderer>();

	private GameObject Root;

	private int BuiltVersion = -1;

	private DraftMode BuiltMode = (DraftMode)(-1);

	private LayoutBuilder BuiltBuilder;

	private int SeenVersion = -1;

	private float SeenAt;

	public int AddedGhosts { get; private set; }

	public int RemovedGhosts { get; private set; }

	public int PreviewRenderers { get; private set; }

	public int HiddenRenderers => Hidden.Count;

	public DraftMode Mode => BuiltMode;

	/// <summary>Rebuilds when the draft, the mode or the real geometry changed (debounced while painting).</summary>
	public void Update(EditSession s, LayoutView view, DraftMode mode, bool immediate)
	{
		if (s == null || view == null || view.Builder == null)
		{
			return;
		}
		if (s.Version != SeenVersion)
		{
			SeenVersion = s.Version;
			SeenAt = Time.unscaledTime;
		}
		if (mode == BuiltMode && s.Version == BuiltVersion && view.Builder == BuiltBuilder)
		{
			return;
		}
		if (!immediate && mode == BuiltMode && view.Builder == BuiltBuilder && Time.unscaledTime - SeenAt < 0.12f)
		{
			return;
		}
		Rebuild(s, view, mode);
	}

	private void Rebuild(EditSession s, LayoutView view, DraftMode mode)
	{
		Clear();
		BuiltVersion = s.Version;
		BuiltMode = mode;
		BuiltBuilder = view.Builder;
		if (mode == DraftMode.Original)
		{
			return;
		}
		Transform parent = view.Builder.Parent;
		Root = new GameObject("FreeBuild DraftPreview");
		Root.transform.position = parent.position;
		Root.transform.rotation = parent.rotation;
		Dictionary<(int, int), List<GameObject>> index = GeometryIndex.Build(view);
		try
		{
			if (mode == DraftMode.Compare)
			{
				BuildCompare(s, view, index);
			}
			else
			{
				BuildDraft(s, view, index);
			}
		}
		catch (Exception ex)
		{
			Debug.LogError("[FreeBuild] Draft layer failed: " + ex);
		}
	}

	private void BuildCompare(EditSession s, LayoutView view, Dictionary<(int, int), List<GameObject>> index)
	{
		LayoutPrefabSet prefabs = view.Builder.Prefabs;
		Material red = OverlayMaterials.Get(RemovedGhost);
		Material green = OverlayMaterials.Get(AddedGhost);
		foreach (EditTarget e in s.ChangedEdges())
		{
			FeatureType before = Editing.EdgeType(s.Baseline, e.A, e.B);
			FeatureType after = Editing.EdgeType(s.Draft, e.A, e.B);
			if (Editing.Blocking(before) && index.TryGetValue(GeometryIndex.Key(e), out List<GameObject> objects))
			{
				foreach (GameObject go in objects)
				{
					foreach (Renderer r in go.GetComponentsInChildren<Renderer>(includeInactive: true))
					{
						RendererHider.Hide(r, Hidden);
					}
					RemovedGhosts += Ghosts.Copy(go.transform, Root.transform, red, requireActive: true);
				}
			}
			if (Editing.Blocking(after))
			{
				GameObject prefab = (after == Editing.Solid) ? prefabs.WallPrefab : ((after == FeatureType.Hatch) ? prefabs.HatchPrefab : prefabs.DoorPrefab);
				Vector2 m = e.Centre;
				Quaternion rot = Quaternion.LookRotation(new Vector3(e.A.x - e.B.x, 0f, e.A.y - e.B.y), Vector3.up);
				AddedGhosts += Ghosts.FromPrefab(prefab, Root.transform, new Vector3(m.x, 0f, m.y), rot, green);
			}
		}
		// Moved entrance: the floor mark of the new door lies under the existing outer wall, so
		// show the change like an edge change: hide the wall there (red copy) + green door, and a
		// green wall where the old door gets closed.
		bool hadDoor = Shape.TryEntrance(s.Baseline, out LayoutPosition bi, out LayoutPosition bo);
		bool hasDoor = Shape.TryEntrance(s.Draft, out LayoutPosition di, out LayoutPosition dout);
		if (hadDoor && hasDoor && (bi != di || bo != dout))
		{
			EditTarget now = EditTarget.Edge(di, dout);
			EditTarget old = EditTarget.Edge(bi, bo);
			if (index.TryGetValue(GeometryIndex.Key(now), out List<GameObject> wallObjects))
			{
				foreach (GameObject go in wallObjects)
				{
					foreach (Renderer r in go.GetComponentsInChildren<Renderer>(includeInactive: true))
					{
						RendererHider.Hide(r, Hidden);
					}
					RemovedGhosts += Ghosts.Copy(go.transform, Root.transform, red, requireActive: true);
				}
			}
			Vector2 nm = now.Centre;
			AddedGhosts += Ghosts.FromPrefab(prefabs.DoorPrefab, Root.transform, new Vector3(nm.x, 0f, nm.y), Quaternion.LookRotation(new Vector3(di.x - dout.x, 0f, di.y - dout.y), Vector3.up), green);
			if (Shape.Indoor(s.Draft, bi))
			{
				Vector2 om = old.Centre;
				AddedGhosts += Ghosts.FromPrefab(prefabs.WallPrefab, Root.transform, new Vector3(om.x, 0f, om.y), Quaternion.LookRotation(new Vector3(bi.x - bo.x, 0f, bi.y - bo.y), Vector3.up), green);
			}
		}
	}

	private void BuildDraft(EditSession s, LayoutView view, Dictionary<(int, int), List<GameObject>> index)
	{
		foreach (List<GameObject> list in index.Values)
		{
			foreach (GameObject go in list)
			{
				foreach (Renderer r in go.GetComponentsInChildren<Renderer>(includeInactive: true))
				{
					RendererHider.Hide(r, Hidden);
				}
			}
		}
		GameObject holder = new GameObject("FreeBuild preview build");
		holder.SetActive(value: false);
		holder.transform.SetParent(Root.transform, worldPositionStays: false);
		// WP09: the draft as it will look after apply (merged rooms with one floor); room ids unchanged so the materials still fit.
		LayoutBuilder builder = new LayoutBuilder(new LayoutBlueprint(RoomPartition.FloorPreview(s.Draft)), view.Builder.Prefabs, holder.transform);
		try
		{
			builder.Materials.Dispose();
			builder.Materials = view.Builder.Materials;
			builder.Build();
			PreviewRenderers = Ghosts.Copy(holder.transform, Root.transform, null, requireActive: true);
		}
		finally
		{
			LayoutGeometry.Forget(builder);
			UnityEngine.Object.Destroy(holder);
		}
	}

	public void Clear()
	{
		RendererHider.ShowAll(Hidden);
		if (Root != null)
		{
			UnityEngine.Object.Destroy(Root);
		}
		Root = null;
		AddedGhosts = 0;
		RemovedGhosts = 0;
		PreviewRenderers = 0;
		BuiltVersion = -1;
		BuiltMode = (DraftMode)(-1);
		BuiltBuilder = null;
	}
}
