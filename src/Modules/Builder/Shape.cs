using System;
using System.Collections.Generic;
using System.Linq;
using Kitchen.Layouts;
using Kitchen.Layouts.Features;
using UnityEngine;

namespace PlateUpQoL.Builder;

/// <summary>Rectangle of tile positions (inclusive) = the building lot.</summary>
public readonly struct Lot : IEquatable<Lot>
{
	public readonly int MinX;

	public readonly int MinY;

	public readonly int MaxX;

	public readonly int MaxY;

	public Lot(int minX, int minY, int maxX, int maxY)
	{
		MinX = minX;
		MinY = minY;
		MaxX = maxX;
		MaxY = maxY;
	}

	public int Width => MaxX - MinX + 1;

	public int Height => MaxY - MinY + 1;

	public bool IsEmpty => MaxX < MinX || MaxY < MinY;

	public bool Contains(LayoutPosition p) => p.x >= MinX && p.x <= MaxX && p.y >= MinY && p.y <= MaxY;

	public bool Equals(Lot o) => MinX == o.MinX && MinY == o.MinY && MaxX == o.MaxX && MaxY == o.MaxY;

	public override bool Equals(object obj) => obj is Lot l && Equals(l);

	public override int GetHashCode() => ((MinX * 397 ^ MinY) * 397 ^ MaxX) * 397 ^ MaxY;

	public static bool operator ==(Lot a, Lot b) => a.Equals(b);

	public static bool operator !=(Lot a, Lot b) => !a.Equals(b);

	public override string ToString() => $"{MinX},{MinY}..{MaxX},{MaxY} ({Width}x{Height})";
}

/// <summary>
/// World knowledge the pure tools need but cannot read from a blueprint: which tiles hold an
/// appliance. Set by the editor (appliance views) and by the host (TileManager). Null = nothing.
/// </summary>
public static class EditContext
{
	public static Func<LayoutPosition, bool> Occupied;

	/// <summary>
	/// WP16: another module may refuse an edge type on an edge (a UiText key, null = allowed), e.g. a door or wall where a sushi belt
	/// crosses ("why.sushiCrossing"). Asked by the edge tools on every player; the host checks applied layouts again
	/// (<see cref="ConstructionSystem.LayoutGuard"/>).
	/// </summary>
	public static Func<LayoutPosition, LayoutPosition, FeatureType, string> EdgeRefusal;

	public static string RefuseEdge(LayoutPosition a, LayoutPosition b, FeatureType type)
	{
		try
		{
			return EdgeRefusal?.Invoke(a, b, type);
		}
		catch (Exception)
		{
			return null;
		}
	}

	public static bool IsOccupied(LayoutPosition p)
	{
		try
		{
			return Occupied != null && Occupied(p);
		}
		catch (Exception)
		{
			return false;
		}
	}
}

/// <summary>
/// Exterior shape of the restaurant: indoor/outdoor tiles, the entrance (front door) and the lot
/// size. Pure functions on <see cref="LayoutBlueprint"/>; the game builds outer walls itself
/// between indoor and outdoor tiles, so changing a tile is enough for the walls to follow.
/// Game facts this relies on (Kitchen.Common, LayoutExtensions / GenericSystemBase):
/// the front door is a <see cref="FeatureType.FrontDoor"/> feature, and the game assumes it faces
/// the street (south): marker = inside tile, external tile = marker − z, queue runs along +x
/// 1.5 tiles south of the door, customers spawn on the street at z ≈ −6.
/// </summary>
public static class Shape
{
	public const int MinSize = 3;

	/// <summary>
	/// Largest lot side (WP09: F1 builder.map.maxSize, default 32 = the vanilla room-layout texture; 48 / 64 experimental). Host value:
	/// the host validates every applied layout with it, clients read the synced copy.
	/// </summary>
	public static int MaxSize => MapRules.MaxSizeOf(global::PlateUpQoL.Core.Settings.Registry.BuilderMapSettings.MaxSizeChoice);

	/// <summary>Localised text of a shape refusal key; "err.sizeLimit" names the current limit.</summary>
	public static string Explain(string key) => key == "err.sizeLimit" ? UiText.Format("err.sizeLimitN", MaxSize) : UiText.Get(key);

	public const int FallbackOutdoorId = -19010;

	public static readonly LayoutPosition[] Dirs = new LayoutPosition[4]
	{
		new LayoutPosition(-1, 0),
		new LayoutPosition(1, 0),
		new LayoutPosition(0, -1),
		new LayoutPosition(0, 1)
	};

	public static bool Indoor(LayoutBlueprint bp, LayoutPosition p) => bp.Tiles.TryGetValue(p, out Room r) && Editing.Interior(r);

	/// <summary>Plain outdoor ground (not a garden or other special exterior room).</summary>
	public static bool PlainOutdoor(Room r) => r.Type == RoomType.NoRoom;

	public static Lot LotOf(LayoutBlueprint bp)
	{
		if (bp == null || bp.Tiles.Count == 0)
		{
			return new Lot(0, 0, -1, -1);
		}
		int minX = int.MaxValue, minY = int.MaxValue, maxX = int.MinValue, maxY = int.MinValue;
		foreach (LayoutPosition p in bp.Tiles.Keys)
		{
			minX = Math.Min(minX, p.x);
			minY = Math.Min(minY, p.y);
			maxX = Math.Max(maxX, p.x);
			maxY = Math.Max(maxY, p.y);
		}
		return new Lot(minX, minY, maxX, maxY);
	}

	public static Lot IndoorLot(LayoutBlueprint bp)
	{
		int minX = int.MaxValue, minY = int.MaxValue, maxX = int.MinValue, maxY = int.MinValue;
		bool any = false;
		foreach (KeyValuePair<LayoutPosition, Room> t in bp.Tiles)
		{
			if (!Editing.Interior(t.Value))
			{
				continue;
			}
			any = true;
			minX = Math.Min(minX, t.Key.x);
			minY = Math.Min(minY, t.Key.y);
			maxX = Math.Max(maxX, t.Key.x);
			maxY = Math.Max(maxY, t.Key.y);
		}
		return any ? new Lot(minX, minY, maxX, maxY) : new Lot(0, 0, -1, -1);
	}

	/// <summary>Room id used for outdoor tiles: the most common id among plain outdoor tiles.</summary>
	public static int OutdoorId(LayoutBlueprint bp)
	{
		var best = (from t in bp.Tiles.Values
			where PlainOutdoor(t)
			group t by t.ID into g
			orderby g.Count() descending, g.Key
			select g.Key).Take(1).ToList();
		return best.Count > 0 ? best[0] : FallbackOutdoorId;
	}

	public static List<Feature> Entrances(LayoutBlueprint bp) => bp.Features.Where(f => f.Type == FeatureType.FrontDoor).ToList();

	/// <summary>The (first) entrance as inside tile + outside tile.</summary>
	public static bool TryEntrance(LayoutBlueprint bp, out LayoutPosition inside, out LayoutPosition outside)
	{
		Feature f = bp.Features.FirstOrDefault(x => x.Type == FeatureType.FrontDoor);
		inside = outside = default;
		if (f == null)
		{
			return false;
		}
		bool firstInside = Editing.Interior(bp[f.Tile1]);
		inside = firstInside ? f.Tile1 : f.Tile2;
		outside = firstInside ? f.Tile2 : f.Tile1;
		return true;
	}

	/// <summary>True when every entrance joins exactly one indoor tile with one non-indoor neighbour.</summary>
	public static bool EntrancesOnOuterWall(LayoutBlueprint bp)
	{
		foreach (Feature f in Entrances(bp))
		{
			if (Math.Abs(f.Tile1.x - f.Tile2.x) + Math.Abs(f.Tile1.y - f.Tile2.y) != 1)
			{
				return false;
			}
			if (Editing.Interior(bp[f.Tile1]) == Editing.Interior(bp[f.Tile2]))
			{
				return false;
			}
		}
		return true;
	}

	/// <summary>
	/// The entrance faces the street (south) and nothing indoor or special stands between it and
	/// the street: every lot tile straight south of the door is plain outdoor ground.
	/// </summary>
	public static bool StreetAccess(LayoutBlueprint bp)
	{
		if (!TryEntrance(bp, out LayoutPosition inside, out LayoutPosition outside))
		{
			return false;
		}
		return StreetAccess(bp, inside, outside);
	}

	public static bool StreetAccess(LayoutBlueprint bp, LayoutPosition inside, LayoutPosition outside)
	{
		if (outside.x != inside.x || outside.y != inside.y - 1 || !Indoor(bp, inside))
		{
			return false;
		}
		foreach (KeyValuePair<LayoutPosition, Room> t in bp.Tiles)
		{
			if (t.Key.x == inside.x && t.Key.y < inside.y && t.Value.Type != RoomType.NoRoom && t.Value.Type != RoomType.FrontEntrance)
			{
				return false;
			}
		}
		return true;
	}

	/// <summary>Tiles that must stay outdoor so customers can walk from the street to the door.</summary>
	public static bool OnStreetPath(LayoutBlueprint bp, LayoutPosition p)
	{
		return TryEntrance(bp, out LayoutPosition inside, out _) && p.x == inside.x && p.y < inside.y;
	}

	/// <summary>Why the entrance cannot be placed on this edge (UiText key), or null.</summary>
	public static string EntranceProblem(LayoutBlueprint bp, LayoutPosition inside, LayoutPosition outside)
	{
		if (!Indoor(bp, inside) || Indoor(bp, outside))
		{
			return "why.entranceWall";
		}
		if (outside.x != inside.x || outside.y != inside.y - 1)
		{
			return "why.entranceSouth";
		}
		if (bp.Tiles.TryGetValue(outside, out Room r) && r.Type != RoomType.NoRoom && r.Type != RoomType.FrontEntrance)
		{
			return "why.entranceStreet";
		}
		if (!StreetAccess(bp, inside, outside))
		{
			return "why.entranceStreet";
		}
		// Outside the lot (the street row) only exterior decoration stands: the nameplate and the
		// front-border hedge, which ShapeEffects moves along with the door. Counting them would
		// block moving the entrance back next to where the nameplate now stands (and Undo all).
		if (EditContext.IsOccupied(inside) || (LotOf(bp).Contains(outside) && EditContext.IsOccupied(outside)))
		{
			return "why.occupied";
		}
		return null;
	}

	/// <summary>Moves the entrance: removes every front door and adds one on the given edge.</summary>
	public static void SetEntrance(LayoutBlueprint bp, LayoutPosition inside, LayoutPosition outside)
	{
		if (Math.Abs(inside.x - outside.x) + Math.Abs(inside.y - outside.y) != 1 || !Indoor(bp, inside) || Indoor(bp, outside))
		{
			throw new InvalidOperationException("why.entranceWall");
		}
		bp.Features.RemoveAll(f => f.Type == FeatureType.FrontDoor || Editing.Matches(f, inside, outside));
		// Tile1 must be the indoor tile: LayoutBuilder only builds a door from its Tile1, and the outside tile may not exist.
		bp.Features.Add(new Feature(inside, outside, FeatureType.FrontDoor));
	}

	/// <summary>Turns an outdoor tile indoor; it joins the room of its first indoor neighbour.</summary>
	public static void SetIndoor(LayoutBlueprint bp, LayoutPosition p)
	{
		if (!bp.Tiles.TryGetValue(p, out Room r) || Editing.Interior(r))
		{
			throw new InvalidOperationException("why.outsideLot");
		}
		Room room = new Room(unchecked(p.x * 7919 + p.y * 104729 + 19011), RoomType.Dining);
		foreach (LayoutPosition d in Dirs)
		{
			if (bp.Tiles.TryGetValue(p + d, out Room n) && Editing.Interior(n))
			{
				room = n;
				break;
			}
		}
		bp.Features.RemoveAll(f => f.Type != FeatureType.FrontDoor && (f.Tile1 == p || f.Tile2 == p));
		bp.Tiles[p] = new Room(room.ID, room.Type);
	}

	/// <summary>Turns an indoor tile into outdoor ground; walls, doors and paint on it disappear.</summary>
	public static void SetOutdoor(LayoutBlueprint bp, LayoutPosition p)
	{
		if (!Indoor(bp, p))
		{
			throw new InvalidOperationException("why.exteriorTile");
		}
		if (bp.Features.Any(f => f.Type == FeatureType.FrontDoor && (f.Tile1 == p || f.Tile2 == p)))
		{
			throw new InvalidOperationException("why.entranceTile");
		}
		int id = OutdoorId(bp);
		bp.Features.RemoveAll(f => f.Tile1 == p || f.Tile2 == p);
		bp.Tiles[p] = new Room(id, RoomType.NoRoom);
	}

	/// <summary>
	/// True for tiles the draft added to the applied lot (enlarging). Whatever stands there was
	/// outside the applied lot (exterior decoration) and moves outward with the lot edge on apply,
	/// so editors treat these tiles as free.
	/// </summary>
	public static bool AddedByDraft(LayoutBlueprint baseline, LayoutBlueprint draft, LayoutPosition p)
	{
		return baseline != null && draft != null && !baseline.Tiles.ContainsKey(p) && draft.Tiles.ContainsKey(p);
	}

	/// <summary>Why the tile at the lot border cannot be removed (UiText key), or null.</summary>
	public static string RemovalProblem(LayoutBlueprint bp, LayoutPosition p)
	{
		if (!bp.Tiles.TryGetValue(p, out Room r))
		{
			return null;
		}
		if (Editing.Interior(r) || !PlainOutdoor(r))
		{
			return "err.shrinkWalls";
		}
		if (bp.Features.Any(f => f.Type == FeatureType.FrontDoor && (f.Tile1 == p || f.Tile2 == p)))
		{
			return "err.shrinkWalls";
		}
		if (EditContext.IsOccupied(p))
		{
			return "err.shrinkOccupied";
		}
		return null;
	}

	/// <summary>Sets the lot: removes tiles outside (must be free outdoor ground) and adds outdoor tiles inside.</summary>
	public static void SetLot(LayoutBlueprint bp, Lot lot)
	{
		if (lot.IsEmpty)
		{
			throw new InvalidOperationException("err.sizeLimit");
		}
		List<LayoutPosition> removed = bp.Tiles.Keys.Where(p => !lot.Contains(p)).ToList();
		foreach (LayoutPosition p in removed)
		{
			Room r = bp.Tiles[p];
			if (Editing.Interior(r) || !PlainOutdoor(r) || bp.Features.Any(f => f.Type == FeatureType.FrontDoor && (f.Tile1 == p || f.Tile2 == p)))
			{
				throw new InvalidOperationException("err.shrinkWalls");
			}
		}
		int id = OutdoorId(bp);
		HashSet<LayoutPosition> gone = new HashSet<LayoutPosition>(removed);
		foreach (LayoutPosition p in removed)
		{
			bp.Tiles.Remove(p);
		}
		bp.Features.RemoveAll(f => gone.Contains(f.Tile1) || gone.Contains(f.Tile2));
		for (int x = lot.MinX; x <= lot.MaxX; x++)
		{
			for (int y = lot.MinY; y <= lot.MaxY; y++)
			{
				LayoutPosition p = new LayoutPosition(x, y);
				if (!bp.Tiles.ContainsKey(p))
				{
					bp.Tiles[p] = new Room(id, RoomType.NoRoom);
				}
			}
		}
	}

	private static string ColumnProblem(LayoutBlueprint bp, Lot lot, int x)
	{
		for (int y = lot.MinY; y <= lot.MaxY; y++)
		{
			string why = RemovalProblem(bp, new LayoutPosition(x, y));
			if (why != null)
			{
				return why;
			}
		}
		return null;
	}

	private static string RowProblem(LayoutBlueprint bp, Lot lot, int y)
	{
		for (int x = lot.MinX; x <= lot.MaxX; x++)
		{
			string why = RemovalProblem(bp, new LayoutPosition(x, y));
			if (why != null)
			{
				return why;
			}
		}
		return null;
	}

	/// <summary>
	/// Plans a new lot of <paramref name="width"/> × <paramref name="height"/> tiles. The street
	/// side (bottom row) never moves; height changes at the back. Width grows on the side where
	/// the building is closest to the edge and shrinks on the side with the most free columns.
	/// Returns a UiText key when refused (shrinking would cut outer walls, sizes out of range).
	/// </summary>
	public static string PlanResize(LayoutBlueprint bp, int width, int height, out Lot next)
	{
		Lot cur = LotOf(bp);
		next = cur;
		if (width < MinSize || height < MinSize || width > MaxSize || height > MaxSize)
		{
			return "err.sizeLimit";
		}
		Lot inner = IndoorLot(bp);
		int minX = cur.MinX, maxX = cur.MaxX, maxY = cur.MaxY;
		for (int w = cur.Width; w < width; w++)
		{
			int left = inner.IsEmpty ? 0 : inner.MinX - minX;
			int right = inner.IsEmpty ? 0 : maxX - inner.MaxX;
			if (left < right)
			{
				minX--;
			}
			else
			{
				maxX++;
			}
		}
		for (int w = cur.Width; w > width; w--)
		{
			Lot now = new Lot(minX, cur.MinY, maxX, maxY);
			string leftWhy = ColumnProblem(bp, now, minX);
			string rightWhy = ColumnProblem(bp, now, maxX);
			if (leftWhy != null && rightWhy != null)
			{
				return (leftWhy == "err.shrinkOccupied" && rightWhy == "err.shrinkOccupied") ? "err.shrinkOccupied" : "err.shrinkWalls";
			}
			int freeLeft = 0, freeRight = 0;
			for (int x = minX; x <= maxX && ColumnProblem(bp, now, x) == null; x++)
			{
				freeLeft++;
			}
			for (int x = maxX; x >= minX && ColumnProblem(bp, now, x) == null; x--)
			{
				freeRight++;
			}
			if (freeLeft > freeRight)
			{
				minX++;
			}
			else
			{
				maxX--;
			}
		}
		for (int h = cur.Height; h < height; h++)
		{
			maxY++;
		}
		for (int h = cur.Height; h > height; h--)
		{
			string why = RowProblem(bp, new Lot(minX, cur.MinY, maxX, maxY), maxY);
			if (why != null)
			{
				return why;
			}
			maxY--;
		}
		next = new Lot(minX, cur.MinY, maxX, maxY);
		return null;
	}

	/// <summary>
	/// Host-side (and live) check of a shape change from <paramref name="before"/> to
	/// <paramref name="after"/>. Returns a UiText key, or null when the change is fine.
	/// </summary>
	public static string ValidateChange(LayoutBlueprint before, LayoutBlueprint after)
	{
		if (!after.Tiles.Values.Any(Editing.Interior))
		{
			return "err.noIndoor";
		}
		Lot lb = LotOf(before);
		Lot la = LotOf(after);
		if (lb != la && (la.Width > MaxSize || la.Height > MaxSize || la.Width < MinSize || la.Height < MinSize))
		{
			return "err.sizeLimit";
		}
		if (lb != la && la.MinY != lb.MinY)
		{
			return "err.streetSide";
		}
		foreach (KeyValuePair<LayoutPosition, Room> t in before.Tiles)
		{
			bool wasIndoor = Editing.Interior(t.Value);
			if (!after.Tiles.TryGetValue(t.Key, out Room now))
			{
				// An indoor tile may leave the lot when the same draft first turned it outdoor
				// (or Undo all returns to a smaller lot): fine if nothing stands there. The draft
				// itself can never cut walls (PlanResize only removes outdoor tiles of the draft).
				if (!wasIndoor && !PlainOutdoor(t.Value))
				{
					return "err.shrinkWalls";
				}
				if (EditContext.IsOccupied(t.Key))
				{
					return "err.shrinkOccupied";
				}
				continue;
			}
			if (wasIndoor && !Editing.Interior(now) && EditContext.IsOccupied(t.Key))
			{
				return "why.occupied";
			}
			if (!wasIndoor && !PlainOutdoor(t.Value) && now.Type != t.Value.Type)
			{
				return "why.special";
			}
		}
		List<Feature> eb = Entrances(before);
		List<Feature> ea = Entrances(after);
		if (ea.Count == 0)
		{
			return "err.entranceCount";
		}
		if (!EntrancesOnOuterWall(after))
		{
			return "why.entranceWall";
		}
		bool sameEntrances = eb.Count == ea.Count && ea.All(f => eb.Any(g => Editing.Matches(g, f.Tile1, f.Tile2)));
		if (!sameEntrances)
		{
			if (ea.Count != 1)
			{
				return "err.entranceCount";
			}
			TryEntrance(after, out LayoutPosition inside, out LayoutPosition outside);
			string why = EntranceProblem(after, inside, outside);
			if (why != null)
			{
				return why;
			}
		}
		else if (StreetAccess(before) && !StreetAccess(after))
		{
			return "why.entranceStreet";
		}
		return null;
	}

	/// <summary>Offline tests of the shape model. Throws on failure.</summary>
	public static void RunTests()
	{
		Func<LayoutPosition, bool> saved = EditContext.Occupied;
		try
		{
			EditContext.Occupied = null;
			RunTestsInner();
		}
		finally
		{
			EditContext.Occupied = saved;
		}
	}

	/// <summary>A small restaurant: 4×3 indoor (two rooms), outdoor ring, entrance at the bottom.</summary>
	public static LayoutBlueprint Fixture()
	{
		LayoutBlueprint bp = new LayoutBlueprint();
		for (int x = -2; x <= 5; x++)
		{
			for (int y = -2; y <= 4; y++)
			{
				bp[new LayoutPosition(x, y)] = new Room(900, RoomType.NoRoom);
			}
		}
		for (int x = 0; x <= 3; x++)
		{
			for (int y = 0; y <= 2; y++)
			{
				bp[new LayoutPosition(x, y)] = (x < 2) ? new Room(1, RoomType.Dining) : new Room(2, RoomType.Kitchen);
			}
		}
		bp.Features.Add(new Feature(new LayoutPosition(1, 1), new LayoutPosition(2, 1), FeatureType.Door));
		bp.Features.Add(new Feature(new LayoutPosition(0, 0), new LayoutPosition(0, -1), FeatureType.FrontDoor));
		return bp;
	}

	private static void Expect(bool ok, string what)
	{
		if (!ok)
		{
			throw new Exception(what);
		}
	}

	private static void RunTestsInner()
	{
		LayoutBlueprint bp = Fixture();
		Editing.Validate(bp);
		Expect(StreetAccess(bp), "fixture entrance has street access");
		Expect(LotOf(bp) == new Lot(-2, -2, 5, 4) && IndoorLot(bp) == new Lot(0, 0, 3, 2), "lot/indoor bounds");
		EditTool indoor = EditTools.Find("shape.indoor");
		EditTool outdoor = EditTools.Find("shape.outdoor");
		EditTool entrance = EditTools.Find("shape.entrance");
		EditTool kitchen = EditTools.Find("floor.kitchen");
		// Indoor / outdoor tiles
		Expect(indoor.Check(bp, EditTarget.Tile(new LayoutPosition(4, 1)), out _) == CheckResult.Valid, "indoor next to the building");
		Expect(indoor.Check(bp, EditTarget.Tile(new LayoutPosition(5, 4)), out string why) == CheckResult.Invalid && why == "why.notAdjacent", "indoor needs an indoor neighbour");
		Expect(indoor.Check(bp, EditTarget.Tile(new LayoutPosition(0, -1)), out why) == CheckResult.Invalid && why == "why.entranceOutside", "entrance outside tile stays outdoor");
		Expect(indoor.Check(bp, EditTarget.Tile(new LayoutPosition(9, 9)), out why) == CheckResult.Invalid && why == "why.outsideLotGrow", "outside the lot");
		Expect(outdoor.Check(bp, EditTarget.Tile(new LayoutPosition(0, 0)), out why) == CheckResult.Invalid && why == "why.entranceTile", "entrance inside tile stays indoor");
		EditSession s = new EditSession(bp);
		Expect(s.ApplyTool(indoor, EditTarget.Tile(new LayoutPosition(4, 1))), "indoor apply");
		Expect(Indoor(s.Draft, new LayoutPosition(4, 1)) && s.Draft[new LayoutPosition(4, 1)].ID == 2, "new tile joins the kitchen");
		Expect(s.ApplyTool(outdoor, EditTarget.Tile(new LayoutPosition(3, 2))), "outdoor apply");
		Expect(!Indoor(s.Draft, new LayoutPosition(3, 2)), "tile is outdoor");
		Expect(s.Quote() == ConstructionCosts.IndoorTilePrice + ConstructionCosts.OutdoorTilePrice, "shape price " + s.Quote());
		Editing.Validate(s.Draft);
		Expect(ValidateChange(s.Baseline, s.Draft) == null, "valid shape change");
		// Occupied tiles cannot be made outdoor
		EditContext.Occupied = p => p == new LayoutPosition(1, 2);
		Expect(outdoor.Check(s.Draft, EditTarget.Tile(new LayoutPosition(1, 2)), out why) == CheckResult.Invalid && why == "why.occupied", "appliance blocks outdoor");
		LayoutBlueprint forced = new LayoutBlueprint(s.Draft);
		SetOutdoor(forced, new LayoutPosition(1, 2));
		Expect(ValidateChange(s.Draft, forced) == "why.occupied", "host refuses outdoor under appliance");
		EditContext.Occupied = null;
		// Entrance
		EditTarget south = EditTarget.Edge(new LayoutPosition(2, 0), new LayoutPosition(2, -1));
		EditTarget side = EditTarget.Edge(new LayoutPosition(-1, 1), new LayoutPosition(0, 1));
		Expect(entrance.Check(s.Draft, side, out why) == CheckResult.Invalid && why == "why.entranceSouth", "entrance must face the street");
		Expect(entrance.Check(s.Draft, EditTarget.Edge(new LayoutPosition(0, 0), new LayoutPosition(0, -1)), out _) == CheckResult.NoChange, "same entrance");
		Expect(s.ApplyTool(entrance, south), "entrance move");
		Expect(Entrances(s.Draft).Count == 1 && TryEntrance(s.Draft, out LayoutPosition din, out LayoutPosition dout) && din == new LayoutPosition(2, 0) && dout == new LayoutPosition(2, -1), "exactly one entrance at the new place");
		Expect(indoor.Check(s.Draft, EditTarget.Tile(new LayoutPosition(2, -2)), out why) == CheckResult.Invalid && why == "why.entranceStreet", "street path stays outdoor");
		Expect(ValidateChange(s.Baseline, s.Draft) == null, "entrance move valid");
		// Resize: grow both ways, refused shrink, shrink back
		Expect(s.Resize(10, 9) == null && LotOf(s.Draft).Width == 10 && LotOf(s.Draft).Height == 9 && LotOf(s.Draft).MinY == -2, "grow keeps the street side");
		Expect(s.Resize(3, 9) != null && LotOf(s.Draft).Width == 10, "shrink through outer walls refused");
		Expect(s.Resize(9, 7) == null && LotOf(s.Draft).Width == 9 && LotOf(s.Draft).Height == 7, "shrink outdoor columns");
		Expect(s.Resize(8, 7) == null && LotOf(s.Draft) == new Lot(-2, -2, 5, 4), "back to the original lot");
		// Grow then shrink back in the same draft while decorations stand around the applied lot
		EditSession g = new EditSession(bp);
		Lot g0 = LotOf(bp);
		EditContext.Occupied = p => !g0.Contains(p) && !AddedByDraft(g.Baseline, g.Draft, p);
		Expect(g.Resize(10, 8) == null && LotOf(g.Draft).Width == 10, "grow next to decorations");
		Expect(g.Resize(8, 7) == null && LotOf(g.Draft) == g0, "shrink back in the same draft is allowed " + g.Resize(8, 7));
		EditContext.Occupied = null;
		Expect(PlanResize(g.Draft, 3, 7, out _) == "err.shrinkWalls", "cutting walls says walls");
		string refuse = PlanResize(s.Draft, 8, 2, out _);
		Expect(refuse == "err.sizeLimit", "minimum size");
		Expect(PlanResize(s.Draft, 8, 4, out _) == "err.shrinkWalls", "height shrink through the building refused " + PlanResize(s.Draft, 8, 4, out _));
		// Applied indoor tile outside the original lot: outdoor again + shrink in one draft, and
		// Undo all back to the smaller lot, are both valid changes
		EditSession u = new EditSession(bp);
		Expect(u.Resize(9, 7) == null && LotOf(u.Draft).MaxX == 6, "grow one column on the right " + LotOf(u.Draft));
		LayoutPosition added = new LayoutPosition(6, 1);
		Expect(u.ApplyTool(indoor, EditTarget.Tile(new LayoutPosition(4, 1))) && u.ApplyTool(indoor, EditTarget.Tile(new LayoutPosition(5, 1))) && u.ApplyTool(indoor, EditTarget.Tile(added)), "indoor up to the added column");
		LayoutBlueprint appliedBig = new LayoutBlueprint(u.Draft);
		EditSession v = new EditSession(appliedBig);
		Expect(v.ApplyTool(outdoor, EditTarget.Tile(added)) && v.ApplyTool(outdoor, EditTarget.Tile(new LayoutPosition(5, 1))) && v.Resize(8, 7) == null && LotOf(v.Draft) == LotOf(bp), "outdoor again then shrink in one draft " + LotOf(v.Draft));
		Expect(ValidateChange(v.Baseline, v.Draft) == null, "host accepts outdoor-then-shrink " + ValidateChange(v.Baseline, v.Draft));
		LayoutBlueprint hostReplay = new LayoutBlueprint(appliedBig);
		EditOps.Apply(hostReplay, EditOps.Decode(EditOps.Encode(v.Ops())), strict: true);
		Expect(LayoutDigest.Of(hostReplay) == LayoutDigest.Of(v.Draft), "host replays outdoor-then-shrink ops (lot op after tile ops)");
		Expect(ValidateChange(appliedBig, bp) == null, "undo all back to the smaller lot " + ValidateChange(appliedBig, bp));
		EditContext.Occupied = q => q == added;
		Expect(ValidateChange(appliedBig, bp) == "err.shrinkOccupied", "removed indoor tile under an appliance refused");
		EditContext.Occupied = null;
		s.Resize(11, 8);
		Lot grown = LotOf(s.Draft);
		// Ops round trip with every op kind
		List<EditOp> ops = s.Ops();
		Expect(ops.Any(o => o.Kind == 'S') && ops.Any(o => o.Kind == 'T') && ops.Any(o => o.Kind == 'D'), "ops contain lot, tile and entrance");
		LayoutBlueprint replay = new LayoutBlueprint(bp);
		EditOps.Apply(replay, EditOps.Decode(EditOps.Encode(ops)), strict: true);
		Expect(LayoutDigest.Of(replay) == LayoutDigest.Of(s.Draft), "shape ops replay to the same layout");
		Expect(LotOf(replay) == grown, "replayed lot");
		LayoutBlueprint applied = new LayoutBlueprint(replay);
		RoomPartition.Normalize(applied);
		Editing.Validate(applied);
		Expect(Entrances(applied).Count == 1, "one entrance after normalisation");
		Expect(LayoutDigest.Of(applied) == LayoutDigest.Of(s.Draft), "normalisation keeps the shape");
		Expect(s.Rebase(applied) == 0, "rebase after own apply is clean");
		// Paint bucket: fills the whole room, one undo step, price of all tiles
		EditSession b = new EditSession(bp);
		EditTarget dining = EditTarget.Tile(new LayoutPosition(0, 1));
		Expect(kitchen.Affected(b.Draft, dining).Count() == 6, "bucket area = whole room");
		Expect(b.QuoteDelta(kitchen, dining) == 6 * ConstructionCosts.FloorPrice, "bucket price for all tiles");
		Expect(b.ApplyTool(kitchen, dining) && b.UndoDepth == 1 && b.Changes() == 6, "bucket fill one step");
		Expect(kitchen.Check(b.Draft, EditTarget.Tile(new LayoutPosition(1, 2)), out _) == CheckResult.NoChange, "room already filled");
		b.Undo();
		Expect(b.Changes() == 0, "bucket undo");
		// Esc during a stroke reverts only that stroke, never an earlier undo step
		EditSession esc = new EditSession(bp);
		Expect(esc.ApplyTool(kitchen, dining) && esc.UndoDepth == 1, "esc: first step");
		esc.BeginStroke();
		Expect(!esc.ApplyTool(kitchen, dining) && !esc.StrokeChanged, "esc: bucket on a filled room changes nothing");
		Expect(!esc.CancelStroke() && esc.Changes() == 6 && esc.UndoDepth == 1, "esc: empty stroke keeps the previous step");
		esc.BeginStroke();
		Expect(esc.ApplyTool(indoor, EditTarget.Tile(new LayoutPosition(4, 1))) && esc.StrokeChanged, "esc: stroke paints");
		Expect(esc.CancelStroke() && !Indoor(esc.Draft, new LayoutPosition(4, 1)) && esc.Changes() == 6 && esc.UndoDepth == 1 && !esc.CanRedo, "esc: painted stroke reverted, nothing else");
		// Cached diff / price follow direct draft changes after MarkChanged
		int cached = esc.Changes();
		Floors.Set(esc.Draft, new LayoutPosition(0, 1), RoomType.Dining);
		esc.MarkChanged();
		Expect(esc.Changes() != cached, "esc: cache invalidated by MarkChanged");
		// Lot changes are refused when they move the street side
		LayoutBlueprint down = new LayoutBlueprint(bp);
		SetLot(down, new Lot(-2, -3, 5, 4));
		Expect(ValidateChange(bp, down) == "err.streetSide", "street side is fixed");
		// Exterior decorations follow the edge they belong to; the street (south) stays.
		Lot a = new Lot(-7, -5, 7, 5);
		Lot c = new Lot(-8, -5, 9, 8);
		Expect(ShapeEffects.Shift(new Vector3(0f, 0f, 5.65f), a, c) == new Vector3(0f, 0f, 8.65f), "back fence moves with the back");
		Expect(ShapeEffects.Shift(new Vector3(9.5f, 0f, -5.5f), a, c) == new Vector3(11.5f, 0f, -5.5f), "street-front fence moves sideways");
		Expect(ShapeEffects.Shift(new Vector3(-9.5f, 0f, 5.65f), a, c) == new Vector3(-10.5f, 0f, 8.65f), "corner piece moves both ways");
		Expect(!ShapeEffects.Shift(new Vector3(0f, 0f, -6.5f), a, c).HasValue && !ShapeEffects.Shift(new Vector3(2f, 0f, 2f), a, c).HasValue, "street and lot contents stay");
		// The navigation floor grows with the lot and never shrinks below vanilla.
		Bounds vanilla = LayoutGeometry.VanillaNavBox;
		Expect(LayoutGeometry.NavBox(vanilla, a).size == vanilla.size, "vanilla lot keeps the vanilla navigation floor");
		Bounds big = LayoutGeometry.NavBox(vanilla, new Lot(-8, -5, 20, 22));
		Expect(big.Contains(new Vector3(22f, 0f, 24f)) && big.Contains(new Vector3(-29f, 0f, -9f)), "navigation floor covers an enlarged lot");
	}
}
