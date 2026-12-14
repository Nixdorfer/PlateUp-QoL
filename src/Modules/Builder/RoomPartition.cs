using System;
using System.Collections.Generic;
using System.Linq;
using HarmonyLib;
using Kitchen;
using Kitchen.Layouts;
using Kitchen.Layouts.Features;
using KitchenData;
using Unity.Collections;
using Unity.Entities;
using UnityEngine;

namespace PlateUpQoL.Builder;

/// <summary>
/// Re-derives the restaurant's rooms from the enclosed areas of the edited layout.
/// Walls, doors and hatches separate rooms; open tiles and passages join them.
/// </summary>
public static class RoomPartition
{
	private static readonly LayoutPosition[] Dirs = new LayoutPosition[4]
	{
		new LayoutPosition(1, 0),
		new LayoutPosition(-1, 0),
		new LayoutPosition(0, 1),
		new LayoutPosition(0, -1)
	};

	private static readonly System.Random Rng = new System.Random();

	/// <summary>
	/// WP09 (design §I2): rooms opened into one take the floor (and wallpaper / floor decor) of the largest old room. F1 Build ›
	/// Layout editor › "Connected rooms share one floor" (host value); off = the old behaviour (every tile keeps its floor).
	/// </summary>
	public static bool UnifyFloors => global::PlateUpQoL.Core.Settings.Registry.BuilderMapSettings.UnifyFloorOn;

	/// <summary>Self-test / overlay: regions <see cref="Normalize"/> unified in its last run (dominant old id per region).</summary>
	public static int LastUnifiedRegions { get; private set; }

	/// <summary>True when tiles a and b belong to the same enclosed area.</summary>
	public static bool Open(LayoutBlueprint bp, LayoutPosition a, LayoutPosition b)
	{
		Feature feature = Editing.Find(bp, a, b);
		if (feature != null)
		{
			return feature.Type == Editing.Passage;
		}
		return bp[a].ID == bp[b].ID;
	}

	/// <summary>Visual floor of a tile, keeping non-kitchen/dining room types.</summary>
	private static RoomType Effective(LayoutBlueprint bp, LayoutPosition p)
	{
		Feature marker = bp.Features.FirstOrDefault((Feature f) => Floors.Marker(f) && f.Tile1 == p);
		if (marker != null)
		{
			return (marker.Type == Floors.Tile) ? RoomType.Kitchen : RoomType.Dining;
		}
		return bp[p].Type;
	}

	/// <summary>The enclosed area (room as it will be after normalisation) containing an indoor tile.</summary>
	public static List<LayoutPosition> RegionOf(LayoutBlueprint bp, LayoutPosition start)
	{
		List<LayoutPosition> region = new List<LayoutPosition>();
		if (!bp.Tiles.TryGetValue(start, out Room room) || !Editing.Interior(room))
		{
			return region;
		}
		HashSet<LayoutPosition> seen = new HashSet<LayoutPosition> { start };
		Queue<LayoutPosition> queue = new Queue<LayoutPosition>();
		queue.Enqueue(start);
		while (queue.Count > 0)
		{
			LayoutPosition p = queue.Dequeue();
			region.Add(p);
			foreach (LayoutPosition d in Dirs)
			{
				LayoutPosition n = p + d;
				if (!seen.Contains(n) && bp.Tiles.TryGetValue(n, out Room r) && Editing.Interior(r) && Open(bp, p, n))
				{
					seen.Add(n);
					queue.Enqueue(n);
				}
			}
		}
		return region;
	}

	public static List<List<LayoutPosition>> Regions(LayoutBlueprint bp)
	{
		List<LayoutPosition> interior = (from t in bp.Tiles
			where Editing.Interior(t.Value)
			orderby t.Key.x, t.Key.y
			select t.Key).ToList();
		HashSet<LayoutPosition> seen = new HashSet<LayoutPosition>();
		List<List<LayoutPosition>> regions = new List<List<LayoutPosition>>();
		foreach (LayoutPosition start in interior)
		{
			if (!seen.Add(start))
			{
				continue;
			}
			List<LayoutPosition> region = new List<LayoutPosition>();
			Queue<LayoutPosition> queue = new Queue<LayoutPosition>();
			queue.Enqueue(start);
			while (queue.Count > 0)
			{
				LayoutPosition p = queue.Dequeue();
				region.Add(p);
				foreach (LayoutPosition d in Dirs)
				{
					LayoutPosition n = p + d;
					if (bp.Tiles.ContainsKey(n) && Editing.Interior(bp[n]) && !seen.Contains(n) && Open(bp, p, n))
					{
						seen.Add(n);
						queue.Enqueue(n);
					}
				}
			}
			regions.Add(region);
		}
		return regions;
	}

	/// <summary>
	/// Rewrites room IDs/types so every enclosed area is exactly one room and drops
	/// features that became redundant. Returns true if anything changed.
	/// </summary>
	public static bool Normalize(LayoutBlueprint bp)
	{
		return Normalize(bp, out _);
	}

	/// <summary>
	/// <see cref="Normalize(LayoutBlueprint)"/>; <paramref name="merges"/> = new room id → dominant old room id of every enclosed area
	/// that merged two or more old rooms with <see cref="UnifyFloors"/> on (empty otherwise). <see cref="SyncDecor"/> gives those rooms
	/// the dominant room's wallpaper / floor decor.
	/// </summary>
	public static bool Normalize(LayoutBlueprint bp, out Dictionary<int, int> merges)
	{
		merges = new Dictionary<int, int>();
		List<List<LayoutPosition>> regions = Regions(bp);
		// Visual floor of every tile, so re-typing a room never repaints a single tile.
		Dictionary<LayoutPosition, RoomType> visual = (from t in bp.Tiles
			where Editing.Interior(t.Value)
			select t.Key).ToDictionary((LayoutPosition p) => p, (LayoutPosition p) => Floors.Get(bp, p));
		Dictionary<LayoutPosition, Room> old = bp.Tiles.ToDictionary((KeyValuePair<LayoutPosition, Room> t) => t.Key, (KeyValuePair<LayoutPosition, Room> t) => t.Value);
		HashSet<int> usedIds = new HashSet<int>(from r in bp.Tiles.Values
			where !Editing.Interior(r)
			select r.ID) { 0 };
		RoomType[] types = new RoomType[regions.Count];
		int[] ids = new int[regions.Count];
		List<(int region, int id, int count)> candidates = new List<(int, int, int)>();
		bool unify = UnifyFloors;
		int[] dominantIds = new int[regions.Count];
		bool[] merged = new bool[regions.Count];
		for (int i = 0; i < regions.Count; i++)
		{
			List<LayoutPosition> region = regions[i];
			RoomType dominantOld = (from p in region
				group p by old[p].ID into g
				orderby g.Count() descending, g.Key
				select old[g.First()].Type).First();
			if (unify && RoomMerge.Plan(region.Select(p => (old[p].ID, (int)visual[p])).ToList(), id => (int)Floors.Natural(old[region.First(p => old[p].ID == id)]), out int dominant, out int floor))
			{
				// Two or more old rooms opened into one: the largest old room decides the room type and the floor of every tile.
				List<LayoutPosition> own = region.Where(p => old[p].ID == dominant).ToList();
				RoomType ownType = old[own[0]].Type;
				types[i] = (from p in own
					group p by Effective(bp, p) into g
					orderby g.Count() descending, (g.Key != ownType) ? 1 : 0, (int)g.Key
					select g.Key).First();
				foreach (LayoutPosition p in region)
				{
					visual[p] = (RoomType)floor;
				}
				merged[i] = true;
				dominantIds[i] = dominant;
			}
			else
			{
				types[i] = (from p in region
					group p by Effective(bp, p) into g
					orderby g.Count() descending, (g.Key != dominantOld) ? 1 : 0, (int)g.Key
					select g.Key).First();
			}
			RoomType type = types[i];
			foreach (IGrouping<int, LayoutPosition> g in from p in region
				where old[p].Type == type
				group p by old[p].ID)
			{
				candidates.Add((i, g.Key, g.Count()));
			}
		}
		// A merged room keeps the id of its largest old room when that room had the same type (decor and materials follow the id).
		foreach (int i in Enumerable.Range(0, regions.Count).Where(i => merged[i]).OrderByDescending(i => regions[i].Count(p => old[p].ID == dominantIds[i])).ThenBy(i => i))
		{
			int dom = dominantIds[i];
			if (!usedIds.Contains(dom) && regions[i].Any(p => old[p].ID == dom && old[p].Type == types[i]))
			{
				ids[i] = dom;
				usedIds.Add(dom);
			}
		}
		LastUnifiedRegions = merged.Count(m => m);
		foreach ((int region, int id, int count) c in from c in candidates
			orderby c.count descending, c.region, c.id
			select c)
		{
			if (ids[c.region] == 0 && !usedIds.Contains(c.id))
			{
				ids[c.region] = c.id;
				usedIds.Add(c.id);
			}
		}
		for (int j = 0; j < regions.Count; j++)
		{
			if (ids[j] == 0)
			{
				int id;
				do
				{
					id = Rng.Next(int.MinValue, int.MaxValue);
				}
				while (usedIds.Contains(id));
				ids[j] = id;
				usedIds.Add(id);
			}
			foreach (LayoutPosition p in regions[j])
			{
				bp.Tiles[p] = new Room(ids[j], types[j]);
			}
			if (merged[j])
			{
				merges[ids[j]] = dominantIds[j];
			}
		}
		int repainted = 0;
		foreach (KeyValuePair<LayoutPosition, RoomType> v in visual)
		{
			if (Floors.Get(bp, v.Key) != v.Value)
			{
				Floors.Set(bp, v.Key, v.Value);
				repainted++;
			}
		}
		bool changed = repainted > 0 || bp.Tiles.Any((KeyValuePair<LayoutPosition, Room> t) => old[t.Key].ID != t.Value.ID || old[t.Key].Type != t.Value.Type);
		int removed = bp.Features.RemoveAll(delegate(Feature f)
		{
			if (Floors.Marker(f))
			{
				RoomType painted = (f.Type == Floors.Tile) ? RoomType.Kitchen : RoomType.Dining;
				return bp.Tiles.ContainsKey(f.Tile1) && Editing.Interior(bp[f.Tile1]) && painted == bp[f.Tile1].Type;
			}
			if (f.Type != Editing.Solid && f.Type != Editing.Passage)
			{
				return false;
			}
			bool same = bp[f.Tile1].ID == bp[f.Tile2].ID;
			return (f.Type == Editing.Passage) ? same : (!same);
		});
		return changed || removed > 0;
	}

	public static LayoutBlueprint Preview(LayoutBlueprint draft)
	{
		LayoutBlueprint copy = new LayoutBlueprint();
		foreach (KeyValuePair<LayoutPosition, Room> t in draft.Tiles)
		{
			copy.Tiles.Add(t.Key, t.Value);
		}
		foreach (Feature f in draft.Features)
		{
			copy.Features.Add(new Feature(f));
		}
		try
		{
			Normalize(copy);
		}
		catch (Exception ex)
		{
			Debug.LogWarning("[FreeBuild] Room preview failed: " + ex.Message);
			return draft;
		}
		return copy;
	}

	/// <summary>
	/// WP09: the draft with the floors it will have after <see cref="Normalize"/> (merged rooms unified), room ids unchanged so the
	/// view's materials still apply. Draft view / compare marks use it, so the unified floor is visible before Apply.
	/// </summary>
	public static LayoutBlueprint FloorPreview(LayoutBlueprint draft, LayoutBlueprint normalized = null)
	{
		List<LayoutPosition> tiles = UnifiedTiles(draft, normalized);
		if (tiles.Count == 0)
		{
			return draft;
		}
		normalized = normalized ?? Preview(draft);
		LayoutBlueprint copy = new LayoutBlueprint(draft);
		foreach (LayoutPosition p in tiles)
		{
			Floors.Set(copy, p, Floors.Get(normalized, p));
		}
		return copy;
	}

	/// <summary>Interior tiles whose floor <see cref="Normalize"/> will change (merged rooms); empty with unify off.</summary>
	public static List<LayoutPosition> UnifiedTiles(LayoutBlueprint draft, LayoutBlueprint normalized = null)
	{
		List<LayoutPosition> tiles = new List<LayoutPosition>();
		if (draft == null || !UnifyFloors)
		{
			return tiles;
		}
		normalized = normalized ?? Preview(draft);
		foreach (KeyValuePair<LayoutPosition, Room> t in draft.Tiles)
		{
			if (Editing.Interior(t.Value) && normalized.Tiles.TryGetValue(t.Key, out Room n) && Editing.Interior(n) && Floors.Get(normalized, t.Key) != Floors.Get(draft, t.Key))
			{
				tiles.Add(t.Key);
			}
		}
		return tiles;
	}

	/// <summary>
	/// Keeps wallpaper/floor decorations attached to rooms after they are re-derived:
	/// rooms that got a new ID inherit decor from the previous room covering most of their tiles,
	/// and decor of rooms that no longer exist is removed (the decor map only holds ~15 rooms).
	/// WP09: a room in <paramref name="merges"/> (rooms opened into one, unify on) gets exactly the dominant old room's decor per
	/// material (none when the dominant room had none); the other old rooms' decor goes with them.
	/// </summary>
	public static void SyncDecor(EntityManager em, LayoutBlueprint before, LayoutBlueprint after, IReadOnlyDictionary<int, int> merges = null)
	{
		using EntityQuery query = em.CreateEntityQuery(typeof(CChangeDecorEvent));
		using NativeArray<Entity> entities = query.ToEntityArray(Allocator.Temp);
		using NativeArray<CChangeDecorEvent> events = query.ToComponentDataArray<CChangeDecorEvent>(Allocator.Temp);
		Dictionary<(int, LayoutMaterialType), int> decor = new Dictionary<(int, LayoutMaterialType), int>();
		for (int i = 0; i < events.Length; i++)
		{
			decor[(events[i].RoomID, events[i].Type)] = events[i].DecorID;
		}
		HashSet<int> live = new HashSet<int>(after.Tiles.Values.Select((Room r) => r.ID));
		HashSet<int> destroyed = new HashSet<int>();
		int added = 0;
		int unified = 0;
		foreach (IGrouping<int, KeyValuePair<LayoutPosition, Room>> room in from t in after.Tiles
			where Editing.Interior(t.Value)
			group t by t.Value.ID)
		{
			RoomType type = room.First().Value.Type;
			List<int> sources = (from t in room
				where before.Tiles.ContainsKey(t.Key) && Editing.Interior(before[t.Key])
				group t by before[t.Key] into g
				orderby (g.Key.Type != type) ? 1 : 0, g.Count() descending, g.Key.ID
				select g.Key.ID).ToList();
			bool merged = merges != null && merges.ContainsKey(room.Key);
			foreach (LayoutMaterialType mat in new LayoutMaterialType[2]
			{
				LayoutMaterialType.Wallpaper,
				LayoutMaterialType.Floor
			})
			{
				if (merged)
				{
					int want = RoomMerge.MergedDecor(merges[room.Key], DecorOf(decor, mat));
					int have = decor.TryGetValue((room.Key, mat), out int h) ? h : 0;
					if (want == have)
					{
						continue;
					}
					for (int k = 0; k < events.Length; k++)
					{
						if (events[k].RoomID == room.Key && events[k].Type == mat && destroyed.Add(k))
						{
							em.DestroyEntity(entities[k]);
						}
					}
					if (want != 0)
					{
						Entity e = em.CreateEntity();
						em.AddComponentData(e, new CChangeDecorEvent
						{
							RoomID = room.Key,
							DecorID = want,
							Type = mat
						});
					}
					unified++;
					continue;
				}
				if (decor.ContainsKey((room.Key, mat)))
				{
					continue;
				}
				foreach (int source in sources)
				{
					if (decor.TryGetValue((source, mat), out var id) && id != 0)
					{
						Entity e = em.CreateEntity();
						em.AddComponentData(e, new CChangeDecorEvent
						{
							RoomID = room.Key,
							DecorID = id,
							Type = mat
						});
						added++;
						break;
					}
				}
			}
		}
		int dropped = 0;
		for (int j = 0; j < events.Length; j++)
		{
			if (!live.Contains(events[j].RoomID) && destroyed.Add(j))
			{
				em.DestroyEntity(entities[j]);
				dropped++;
			}
		}
		LastDecorUnified = unified;
		Debug.Log("[FreeBuild] Room decor synced; inherited=" + added + "; unified=" + unified + "; removed stale=" + dropped);
	}

	/// <summary>Old room id → decor id of one material (input of <see cref="RoomMerge.MergedDecor"/>).</summary>
	private static Dictionary<int, int> DecorOf(Dictionary<(int, LayoutMaterialType), int> decor, LayoutMaterialType mat)
	{
		Dictionary<int, int> of = new Dictionary<int, int>();
		foreach (KeyValuePair<(int, LayoutMaterialType), int> d in decor)
		{
			if (d.Key.Item2 == mat)
			{
				of[d.Key.Item1] = d.Value;
			}
		}
		return of;
	}

	/// <summary>Self-test: decor materials <see cref="SyncDecor"/> set from a merged room's dominant room in its last run.</summary>
	public static int LastDecorUnified { get; private set; }

	/// <summary>Gives freshly created kitchens the kitchen floor and re-applies room decor on a rebuilt view.</summary>
	public static void PrepareMaterials(LayoutBlueprint bp, LayoutBuilder builder)
	{
		foreach (Room room in bp.Rooms())
		{
			if (room.Type == RoomType.Kitchen && (builder.Materials.Materials == null || !builder.Materials.Materials.ContainsKey(room.ID)))
			{
				builder.Materials.Get(room, LayoutMaterialType.Floor).CopyPropertiesFromMaterial(builder.Prefabs.KitchenFloor);
			}
		}
	}

	public static void RefreshDecor(LayoutView view)
	{
		try
		{
			foreach (LayoutDecorView decor in view.GetComponentsInChildren<LayoutDecorView>(includeInactive: true))
			{
				AccessTools.Field(typeof(LayoutDecorView), "HasUpdatedData").SetValue(decor, true);
			}
		}
		catch (Exception ex)
		{
			Debug.LogWarning("[FreeBuild] Decor refresh failed: " + ex.Message);
		}
	}
}
