using System;
using System.Collections.Generic;
using System.Globalization;
using System.Linq;
using System.Text;
using Kitchen.Layouts;
using Kitchen.Layouts.Features;
using UnityEngine;

namespace PlateUpQoL.Builder;

/// <summary>What a tool acts on. PART 2 tools (indoor/outdoor, entrance, resize) can add kinds here.</summary>
public enum TargetKind
{
	None,
	Tile,
	Edge
}

/// <summary>A tile or an edge between two adjacent tiles. Edges are stored in a canonical order.</summary>
public readonly struct EditTarget : IEquatable<EditTarget>
{
	public static readonly EditTarget None = default;

	public readonly TargetKind Kind;

	public readonly LayoutPosition A;

	public readonly LayoutPosition B;

	private EditTarget(TargetKind kind, LayoutPosition a, LayoutPosition b)
	{
		Kind = kind;
		A = a;
		B = b;
	}

	public static EditTarget Tile(LayoutPosition p) => new EditTarget(TargetKind.Tile, p, p);

	public static EditTarget Edge(LayoutPosition a, LayoutPosition b)
	{
		bool swap = a.x > b.x || (a.x == b.x && a.y > b.y);
		return swap ? new EditTarget(TargetKind.Edge, b, a) : new EditTarget(TargetKind.Edge, a, b);
	}

	public bool IsNone => Kind == TargetKind.None;

	/// <summary>Centre of the target in layout space (x, z).</summary>
	public Vector2 Centre => new Vector2((A.x + B.x) * 0.5f, (A.y + B.y) * 0.5f);

	/// <summary>True for an edge running along the z axis (tiles differ in x).</summary>
	public bool Vertical => Kind == TargetKind.Edge && A.x != B.x;

	public bool Equals(EditTarget other) => Kind == other.Kind && A.x == other.A.x && A.y == other.A.y && B.x == other.B.x && B.y == other.B.y;

	public override bool Equals(object obj) => obj is EditTarget t && Equals(t);

	public override int GetHashCode()
	{
		unchecked
		{
			return ((((int)Kind * 397 ^ A.x) * 397 ^ A.y) * 397 ^ B.x) * 397 ^ B.y;
		}
	}

	public static bool operator ==(EditTarget a, EditTarget b) => a.Equals(b);

	public static bool operator !=(EditTarget a, EditTarget b) => !a.Equals(b);

	public override string ToString() => Kind == TargetKind.Tile ? $"Tile {A.x},{A.y}" : Kind == TargetKind.Edge ? $"Edge {A.x},{A.y} {B.x},{B.y}" : "None";
}

/// <summary>Press-drag-release behaviour of a tool (<see cref="EditTool.Gesture"/>).</summary>
public enum DragKind
{
	Click,
	Line,
	Box
}

/// <summary>
/// Pure gesture maths of the editor: the straight edge line and the tile rectangle a drag covers,
/// and applying a tool to many targets at once. Layout space: tile (x, y) covers x ± 0.5, y ± 0.5.
/// </summary>
public static class EditGestures
{
	/// <summary>Drag distance (tiles) below which a press is a click on <c>start</c>.</summary>
	public const float ClickRadius = 0.45f;

	/// <summary>
	/// One straight wall line from the press point towards the current point along the dominant
	/// axis. Along x the line is made of edges between rows (y0, y0 + 1); along y of edges between
	/// columns (x0, x0 + 1). The boundary is the pressed edge's own boundary when it runs that way,
	/// otherwise the boundary nearest to the press point. A short drag is just the pressed edge.
	/// </summary>
	public static List<EditTarget> Line(EditTarget start, Vector2 press, Vector2 current)
	{
		List<EditTarget> list = new List<EditTarget>();
		if (start.Kind != TargetKind.Edge)
		{
			start = EditPickerMath.Classify(press.x, press.y, TargetKind.Edge);
		}
		Vector2 d = current - press;
		if (Mathf.Max(Mathf.Abs(d.x), Mathf.Abs(d.y)) < ClickRadius)
		{
			if (!start.IsNone)
			{
				list.Add(start);
			}
			return list;
		}
		if (Mathf.Abs(d.x) >= Mathf.Abs(d.y))
		{
			// Wall running along x: horizontal edges (x, y0)-(x, y0 + 1).
			bool own = start.Kind == TargetKind.Edge && start.A.x == start.B.x;
			int y0 = own ? start.A.y : Mathf.FloorToInt(press.y);
			int x0 = own ? start.A.x : Mathf.RoundToInt(press.x);
			int x1 = Mathf.RoundToInt(current.x);
			int step = (x1 >= x0) ? 1 : -1;
			for (int x = x0; ; x += step)
			{
				list.Add(EditTarget.Edge(new LayoutPosition(x, y0), new LayoutPosition(x, y0 + 1)));
				if (x == x1)
				{
					break;
				}
			}
		}
		else
		{
			// Wall running along y: vertical edges (x0, y)-(x0 + 1, y).
			bool own = start.Kind == TargetKind.Edge && start.A.y == start.B.y;
			int x0 = own ? start.A.x : Mathf.FloorToInt(press.x);
			int y0 = own ? start.A.y : Mathf.RoundToInt(press.y);
			int y1 = Mathf.RoundToInt(current.y);
			int step = (y1 >= y0) ? 1 : -1;
			for (int y = y0; ; y += step)
			{
				list.Add(EditTarget.Edge(new LayoutPosition(x0, y), new LayoutPosition(x0 + 1, y)));
				if (y == y1)
				{
					break;
				}
			}
		}
		return list;
	}

	/// <summary>All tiles of the rectangle between the pressed tile and the current tile.</summary>
	public static List<EditTarget> Box(Vector2 press, Vector2 current)
	{
		int x0 = Mathf.RoundToInt(press.x);
		int y0 = Mathf.RoundToInt(press.y);
		int x1 = Mathf.RoundToInt(current.x);
		int y1 = Mathf.RoundToInt(current.y);
		List<EditTarget> list = new List<EditTarget>();
		for (int x = Math.Min(x0, x1); x <= Math.Max(x0, x1); x++)
		{
			for (int y = Math.Min(y0, y1); y <= Math.Max(y0, y1); y++)
			{
				list.Add(EditTarget.Tile(new LayoutPosition(x, y)));
			}
		}
		return list;
	}

	/// <summary>Targets of a gesture (line, box or the single pressed target).</summary>
	public static List<EditTarget> Targets(DragKind kind, EditTarget start, Vector2 press, Vector2 current)
	{
		switch (kind)
		{
		case DragKind.Line:
			return Line(start, press, current);
		case DragKind.Box:
			return Box(press, current);
		default:
			return start.IsNone ? new List<EditTarget>() : new List<EditTarget> { start };
		}
	}

	/// <summary>
	/// Applies a tool to every valid target. Repeats passes while something changes, so a box of
	/// new indoor tiles grows inward from the building (each tile needs an indoor neighbour).
	/// Returns the number of targets changed.
	/// </summary>
	public static int ApplyAll(EditTool tool, LayoutBlueprint bp, IEnumerable<EditTarget> targets, List<string> skipped = null)
	{
		List<EditTarget> pending = targets.Where(t => !t.IsNone).Distinct().ToList();
		int changed = 0;
		for (int pass = 0; pass <= pending.Count && pending.Count > 0; pass++)
		{
			bool any = false;
			for (int i = 0; i < pending.Count; i++)
			{
				EditTarget t = pending[i];
				if (tool.Check(bp, t, out _) != CheckResult.Valid)
				{
					continue;
				}
				tool.Apply(bp, t);
				pending.RemoveAt(i);
				i--;
				changed++;
				any = true;
			}
			if (!any)
			{
				break;
			}
		}
		if (skipped != null)
		{
			// Targets the tool refuses (occupied, would cut the lot, ...), with the reason key.
			foreach (EditTarget t in pending)
			{
				if (tool.Check(bp, t, out string reason) == CheckResult.Invalid)
				{
					skipped.Add(reason);
				}
			}
		}
		return changed;
	}
}

/// <summary>Pure classification of a layout point (shared by the picker and the gestures).</summary>
public static class EditPickerMath
{
	/// <summary>Tile under a layout point; edge tools take the nearest edge of that tile.</summary>
	public static EditTarget Classify(float lx, float lz, TargetKind kind)
	{
		LayoutPosition tile = new LayoutPosition(Mathf.RoundToInt(lx), Mathf.RoundToInt(lz));
		if (kind == TargetKind.Tile)
		{
			return EditTarget.Tile(tile);
		}
		if (kind != TargetKind.Edge)
		{
			return EditTarget.None;
		}
		float dx = lx - tile.x;
		float dz = lz - tile.y;
		if (Mathf.Abs(dx) >= Mathf.Abs(dz))
		{
			return EditTarget.Edge(tile, tile + new LayoutPosition((dx < 0f) ? (-1) : 1, 0));
		}
		return EditTarget.Edge(tile, tile + new LayoutPosition(0, (dz < 0f) ? (-1) : 1));
	}
}

/// <summary>Result of checking a tool against a target (drives hover colour and tooltip).</summary>
public enum CheckResult
{
	Valid,
	NoChange,
	Invalid
}

/// <summary>
/// A map-editing tool. Tools are pure: they read and modify a draft blueprint only.
/// Register new tools in <see cref="EditTools"/>; the HUD and picker pick them up automatically.
/// </summary>
public abstract class EditTool
{
	/// <summary>Stable identifier (used in PlayerPrefs, tests and object names).</summary>
	public string Id;

	/// <summary>UiText key of the tool's name.</summary>
	public string NameKey;

	/// <summary>UiText key of the one-line hint.</summary>
	public string HintKey;

	/// <summary>Tool group (UiText key) shown as a section in the left column.</summary>
	public string GroupKey;

	public TargetKind Target;

	public Color Swatch;

	/// <summary>Checks the tool on a target; <paramref name="reasonKey"/> explains NoChange/Invalid.</summary>
	public abstract CheckResult Check(LayoutBlueprint draft, EditTarget target, out string reasonKey);

	/// <summary>Applies the tool. Only called when <see cref="Check"/> returned Valid.</summary>
	public abstract void Apply(LayoutBlueprint draft, EditTarget target);

	/// <summary>Short "before → after" description for the tooltip.</summary>
	public abstract string Describe(LayoutBlueprint draft, EditTarget target);

	/// <summary>False for click-only tools (paint bucket, entrance): dragging does not repeat them.</summary>
	public virtual bool Drag => true;

	/// <summary>
	/// What a press-drag-release does: edge tools draw one straight line along the dominant axis,
	/// tile tools fill the dragged rectangle, click-only tools act once. The gesture is only a
	/// preview until the button is released (then one undo step).
	/// </summary>
	public virtual DragKind Gesture => !Drag ? DragKind.Click : ((Target == TargetKind.Edge) ? DragKind.Line : DragKind.Box);

	/// <summary>Tiles the tool would change (hover preview). Empty = just the target itself.</summary>
	public virtual IEnumerable<LayoutPosition> Affected(LayoutBlueprint draft, EditTarget target) => Enumerable.Empty<LayoutPosition>();
}

public sealed class EdgeTool : EditTool
{
	public FeatureType Type;

	public override CheckResult Check(LayoutBlueprint draft, EditTarget t, out string reasonKey)
	{
		reasonKey = null;
		if (t.Kind != TargetKind.Edge || !Editing.EditableEdge(draft, t.A, t.B))
		{
			reasonKey = "why.exteriorEdge";
			return CheckResult.Invalid;
		}
		if (Editing.EdgeType(draft, t.A, t.B) == Type)
		{
			reasonKey = "why.same";
			return CheckResult.NoChange;
		}
		string refused = EditContext.RefuseEdge(t.A, t.B, Type);
		if (refused != null)
		{
			reasonKey = refused;
			return CheckResult.Invalid;
		}
		return CheckResult.Valid;
	}

	public override void Apply(LayoutBlueprint draft, EditTarget t) => Editing.Set(draft, t.A, t.B, Type);

	public override string Describe(LayoutBlueprint draft, EditTarget t)
	{
		if (t.Kind != TargetKind.Edge || !Editing.EditableEdge(draft, t.A, t.B))
		{
			return UiText.Get(NameKey);
		}
		return UiText.EdgeName(Editing.EdgeType(draft, t.A, t.B)) + " → " + UiText.Get(NameKey);
	}
}

/// <summary>
/// Paint bucket: sets the floor of the whole room containing the clicked tile (room = enclosed
/// area of the current draft, as <see cref="RoomPartition.RegionOf"/> computes it). Click only.
/// </summary>
public sealed class FloorTool : EditTool
{
	public RoomType Type;

	public override bool Drag => false;

	private static bool Inside(LayoutBlueprint draft, EditTarget t) => t.Kind == TargetKind.Tile && draft.Tiles.TryGetValue(t.A, out Room r) && Editing.Interior(r);

	public override IEnumerable<LayoutPosition> Affected(LayoutBlueprint draft, EditTarget t)
	{
		return Inside(draft, t) ? RoomPartition.RegionOf(draft, t.A) : Enumerable.Empty<LayoutPosition>();
	}

	public override CheckResult Check(LayoutBlueprint draft, EditTarget t, out string reasonKey)
	{
		reasonKey = null;
		if (!Inside(draft, t))
		{
			reasonKey = "why.exteriorTile";
			return CheckResult.Invalid;
		}
		if (RoomPartition.RegionOf(draft, t.A).All(p => Floors.Get(draft, p) == Type))
		{
			reasonKey = "why.same";
			return CheckResult.NoChange;
		}
		return CheckResult.Valid;
	}

	public override void Apply(LayoutBlueprint draft, EditTarget t)
	{
		foreach (LayoutPosition p in RoomPartition.RegionOf(draft, t.A))
		{
			if (Floors.Get(draft, p) != Type)
			{
				Floors.Set(draft, p, Type);
			}
		}
	}

	public override string Describe(LayoutBlueprint draft, EditTarget t)
	{
		if (!Inside(draft, t))
		{
			return UiText.Get(NameKey);
		}
		List<LayoutPosition> room = RoomPartition.RegionOf(draft, t.A);
		int changing = room.Count(p => Floors.Get(draft, p) != Type);
		return UiText.Format("tip.fill", room.Count, changing) + " → " + UiText.Get(NameKey);
	}
}

/// <summary>Turns tiles indoor or outdoor; outer walls follow automatically. Drag paints.</summary>
public sealed class ShapeTool : EditTool
{
	public bool MakeIndoor;

	public override CheckResult Check(LayoutBlueprint draft, EditTarget t, out string reasonKey)
	{
		reasonKey = null;
		if (t.Kind != TargetKind.Tile || !draft.Tiles.TryGetValue(t.A, out Room r))
		{
			// Vanilla lots have no outdoor margin (lot = indoor box): space comes from the size panel.
			reasonKey = MakeIndoor ? "why.outsideLotGrow" : "why.outsideLot";
			return CheckResult.Invalid;
		}
		bool indoor = Editing.Interior(r);
		if (indoor == MakeIndoor)
		{
			reasonKey = "why.same";
			return CheckResult.NoChange;
		}
		if (MakeIndoor)
		{
			if (!Shape.PlainOutdoor(r))
			{
				reasonKey = "why.special";
				return CheckResult.Invalid;
			}
			if (Shape.TryEntrance(draft, out _, out LayoutPosition outside) && outside == t.A)
			{
				reasonKey = "why.entranceOutside";
				return CheckResult.Invalid;
			}
			if (Shape.StreetAccess(draft) && Shape.OnStreetPath(draft, t.A))
			{
				reasonKey = "why.entranceStreet";
				return CheckResult.Invalid;
			}
			if (!Shape.Dirs.Any(d => Shape.Indoor(draft, t.A + d)))
			{
				reasonKey = "why.notAdjacent";
				return CheckResult.Invalid;
			}
			return CheckResult.Valid;
		}
		if (draft.Features.Any(f => f.Type == FeatureType.FrontDoor && (f.Tile1 == t.A || f.Tile2 == t.A)))
		{
			reasonKey = "why.entranceTile";
			return CheckResult.Invalid;
		}
		if (draft.Tiles.Values.Count(Editing.Interior) <= 1)
		{
			reasonKey = "why.lastTile";
			return CheckResult.Invalid;
		}
		if (EditContext.IsOccupied(t.A))
		{
			reasonKey = "why.occupied";
			return CheckResult.Invalid;
		}
		return CheckResult.Valid;
	}

	public override void Apply(LayoutBlueprint draft, EditTarget t)
	{
		if (MakeIndoor)
		{
			Shape.SetIndoor(draft, t.A);
		}
		else
		{
			Shape.SetOutdoor(draft, t.A);
		}
	}

	public override string Describe(LayoutBlueprint draft, EditTarget t)
	{
		if (t.Kind != TargetKind.Tile || !draft.Tiles.TryGetValue(t.A, out Room r))
		{
			return UiText.Get(NameKey);
		}
		return UiText.Get(Editing.Interior(r) ? "tile.indoor" : "tile.outdoor") + " → " + UiText.Get(NameKey);
	}
}

/// <summary>Moves the entrance to an outer wall facing the street. Click only.</summary>
public sealed class EntranceTool : EditTool
{
	public override bool Drag => false;

	private static bool Split(LayoutBlueprint draft, EditTarget t, out LayoutPosition inside, out LayoutPosition outside)
	{
		inside = outside = default;
		if (t.Kind != TargetKind.Edge)
		{
			return false;
		}
		bool a = Shape.Indoor(draft, t.A);
		bool b = Shape.Indoor(draft, t.B);
		if (a == b)
		{
			return false;
		}
		inside = a ? t.A : t.B;
		outside = a ? t.B : t.A;
		return true;
	}

	public override CheckResult Check(LayoutBlueprint draft, EditTarget t, out string reasonKey)
	{
		reasonKey = null;
		if (!Split(draft, t, out LayoutPosition inside, out LayoutPosition outside))
		{
			reasonKey = "why.entranceWall";
			return CheckResult.Invalid;
		}
		if (draft.Features.Any(f => f.Type == FeatureType.FrontDoor && Editing.Matches(f, inside, outside)) && Shape.Entrances(draft).Count == 1)
		{
			reasonKey = "why.same";
			return CheckResult.NoChange;
		}
		reasonKey = Shape.EntranceProblem(draft, inside, outside);
		return (reasonKey == null) ? CheckResult.Valid : CheckResult.Invalid;
	}

	public override void Apply(LayoutBlueprint draft, EditTarget t)
	{
		Split(draft, t, out LayoutPosition inside, out LayoutPosition outside);
		Shape.SetEntrance(draft, inside, outside);
	}

	public override string Describe(LayoutBlueprint draft, EditTarget t) => UiText.Get("edge.wall") + " → " + UiText.Get(NameKey);
}

/// <summary>Tool registry. Order = order in the left column and hotkeys 1..9.</summary>
public static class EditTools
{
	public static readonly Color WallColour = new Color(0.95f, 0.94f, 0.88f);

	public static readonly Color DoorColour = new Color(0.3f, 0.79f, 0.94f);

	public static readonly Color HatchColour = new Color(1f, 0.76f, 0.27f);

	public static readonly Color PassageColour = new Color(0.9f, 0.28f, 0.3f);

	public static readonly Color DiningColour = new Color(0.62f, 0.45f, 0.3f);

	public static readonly Color KitchenColour = new Color(0.45f, 0.58f, 0.72f);

	public static readonly Color IndoorColour = new Color(0.86f, 0.78f, 0.6f);

	public static readonly Color OutdoorColour = new Color(0.42f, 0.66f, 0.36f);

	public static readonly Color EntranceColour = new Color(0.24f, 0.86f, 0.82f);

	public static readonly List<EditTool> All = new List<EditTool>
	{
		new EdgeTool { Id = "wall", NameKey = "tool.wall", HintKey = "hint.wall", GroupKey = "group.walls", Target = TargetKind.Edge, Swatch = WallColour, Type = Editing.Solid },
		new EdgeTool { Id = "hatch", NameKey = "tool.hatch", HintKey = "hint.hatch", GroupKey = "group.walls", Target = TargetKind.Edge, Swatch = HatchColour, Type = FeatureType.Hatch },
		new EdgeTool { Id = "door", NameKey = "tool.door", HintKey = "hint.door", GroupKey = "group.walls", Target = TargetKind.Edge, Swatch = DoorColour, Type = FeatureType.Door },
		new FloorTool { Id = "floor.dining", NameKey = "tool.dining", HintKey = "hint.dining", GroupKey = "group.floors", Target = TargetKind.Tile, Swatch = DiningColour, Type = RoomType.Dining },
		new FloorTool { Id = "floor.kitchen", NameKey = "tool.kitchen", HintKey = "hint.kitchen", GroupKey = "group.floors", Target = TargetKind.Tile, Swatch = KitchenColour, Type = RoomType.Kitchen },
		new ShapeTool { Id = "shape.indoor", NameKey = "tool.indoor", HintKey = "hint.indoor", GroupKey = "group.shape", Target = TargetKind.Tile, Swatch = IndoorColour, MakeIndoor = true },
		new ShapeTool { Id = "shape.outdoor", NameKey = "tool.outdoor", HintKey = "hint.outdoor", GroupKey = "group.shape", Target = TargetKind.Tile, Swatch = OutdoorColour, MakeIndoor = false },
		new EntranceTool { Id = "shape.entrance", NameKey = "tool.entrance", HintKey = "hint.entrance", GroupKey = "group.shape", Target = TargetKind.Edge, Swatch = EntranceColour }
	};

	/// <summary>
	/// Tools that exist but have no button / hotkey (WP09, user U8: the wall group shows only wall / half wall / door). "passage"
	/// (remove) is what the right-button drag of a wall tool draws (<see cref="RemoveTool"/>); tests and ops still find it by id.
	/// </summary>
	public static readonly List<EditTool> Hidden = new List<EditTool>
	{
		new EdgeTool { Id = "passage", NameKey = "tool.passage", HintKey = "hint.passage", GroupKey = "group.walls", Target = TargetKind.Edge, Swatch = PassageColour, Type = Editing.Passage },
	};

	/// <summary>A listed or hidden tool by id.</summary>
	public static EditTool Find(string id) => All.FirstOrDefault(t => t.Id == id) ?? Hidden.FirstOrDefault(t => t.Id == id);

	/// <summary>The remove tool of the right-button drag (hidden "passage").</summary>
	public static EditTool RemoveTool => Find("passage");

	/// <summary>Wall tools (wall / half wall / door): their right-button drag removes (<see cref="DragStep.RightStart"/>); other tools keep
	/// the right click = revert the draft change under the pointer.</summary>
	public static bool RightDragRemoves(EditTool tool) => tool is EdgeTool && tool.Target == TargetKind.Edge && RemoveTool != null;

	/// <summary>Adds a tool (PART 2 extension point). Ignored if the id already exists (listed or hidden).</summary>
	public static void Register(EditTool tool)
	{
		if (tool != null && Find(tool.Id) == null)
		{
			All.Add(tool);
		}
	}
}

/// <summary>One atomic layout change. Kind 'E' = edge type, 'F' = floor type. PART 2 adds more kinds.</summary>
public struct EditOp
{
	public char Kind;

	public LayoutPosition A;

	public LayoutPosition B;

	public int Value;

	public override string ToString() => Kind + "," + A.x + "," + A.y + "," + B.x + "," + B.y + "," + Value;
}

/// <summary>
/// Diffs between blueprints as a list of ops. Used to send drafts to the host (which re-applies
/// them on its own authoritative layout) and to rebase a draft when the applied layout changes.
/// </summary>
public static class EditOps
{
	public static readonly LayoutPosition[] Forward = new LayoutPosition[2]
	{
		new LayoutPosition(1, 0),
		new LayoutPosition(0, 1)
	};

	/// <summary>All editable edges (between two adjacent interior tiles), each once.</summary>
	public static IEnumerable<EditTarget> InteriorEdges(LayoutBlueprint bp)
	{
		foreach (KeyValuePair<LayoutPosition, Room> t in bp.Tiles)
		{
			if (!Editing.Interior(t.Value))
			{
				continue;
			}
			foreach (LayoutPosition d in Forward)
			{
				LayoutPosition n = t.Key + d;
				if (bp.Tiles.TryGetValue(n, out Room r) && Editing.Interior(r))
				{
					yield return EditTarget.Edge(t.Key, n);
				}
			}
		}
	}

	public static IEnumerable<LayoutPosition> InteriorTiles(LayoutBlueprint bp)
	{
		return from t in bp.Tiles
			where Editing.Interior(t.Value)
			select t.Key;
	}

	/// <summary>
	/// Ops turning <paramref name="before"/> into <paramref name="after"/>, in apply order:
	/// lot ('S'), indoor/outdoor tiles ('T'), entrance ('D'), then edges ('E') and floors ('F')
	/// compared against the intermediate layout, so new tiles get explicit edges only where needed.
	/// </summary>
	public static List<EditOp> Diff(LayoutBlueprint before, LayoutBlueprint after)
	{
		List<EditOp> ops = new List<EditOp>();
		if (before == null || after == null)
		{
			return ops;
		}
		LayoutBlueprint mid = before;
		List<EditOp> shape = ShapeDiff(before, after);
		if (shape.Count > 0)
		{
			mid = new LayoutBlueprint(before);
			try
			{
				Apply(mid, shape, strict: true);
			}
			catch (Exception)
			{
				mid = new LayoutBlueprint(before);
				Apply(mid, shape, strict: false);
			}
			ops.AddRange(shape);
		}
		ops.AddRange(InteriorDiff(mid, after));
		return ops;
	}

	private static List<EditOp> ShapeDiff(LayoutBlueprint before, LayoutBlueprint after)
	{
		List<EditOp> ops = new List<EditOp>();
		Lot lb = Shape.LotOf(before);
		Lot la = Shape.LotOf(after);
		if (lb != la && !la.IsEmpty)
		{
			ops.Add(new EditOp { Kind = 'S', A = new LayoutPosition(la.MinX, la.MinY), B = new LayoutPosition(la.MaxX, la.MaxY), Value = 0 });
		}
		// Indoor tiles that leave the lot (turned outdoor and cut off in the same draft) get an
		// explicit outdoor op too: the lot cut only removes outdoor ground.
		foreach (LayoutPosition p in after.Tiles.Keys.Concat(before.Tiles.Keys.Where(k => !after.Tiles.ContainsKey(k))).OrderBy(p => p.x).ThenBy(p => p.y))
		{
			bool now = after.Tiles.TryGetValue(p, out Room a) && Editing.Interior(a);
			bool was = before.Tiles.TryGetValue(p, out Room r) && Editing.Interior(r);
			if (now != was)
			{
				ops.Add(new EditOp { Kind = 'T', A = p, B = p, Value = now ? 1 : 0 });
			}
		}
		bool hasA = Shape.TryEntrance(after, out LayoutPosition ai, out LayoutPosition ao);
		bool hasB = Shape.TryEntrance(before, out LayoutPosition bi, out LayoutPosition bo);
		if (hasA && (!hasB || ai != bi || ao != bo || Shape.Entrances(before).Count != Shape.Entrances(after).Count))
		{
			ops.Add(new EditOp { Kind = 'D', A = ai, B = ao, Value = 0 });
		}
		return ops;
	}

	private static List<EditOp> InteriorDiff(LayoutBlueprint before, LayoutBlueprint after)
	{
		List<EditOp> ops = new List<EditOp>();
		foreach (EditTarget e in InteriorEdges(after).OrderBy(e => e.A.x).ThenBy(e => e.A.y).ThenBy(e => e.B.x))
		{
			if (!Editing.EditableEdge(before, e.A, e.B))
			{
				continue;
			}
			FeatureType now = Editing.EdgeType(after, e.A, e.B);
			if (now != Editing.EdgeType(before, e.A, e.B))
			{
				ops.Add(new EditOp { Kind = 'E', A = e.A, B = e.B, Value = (int)now });
			}
		}
		foreach (LayoutPosition p in InteriorTiles(after).OrderBy(p => p.x).ThenBy(p => p.y))
		{
			if (!before.Tiles.TryGetValue(p, out Room r) || !Editing.Interior(r))
			{
				continue;
			}
			RoomType now = Floors.Get(after, p);
			if (now != Floors.Get(before, p))
			{
				ops.Add(new EditOp { Kind = 'F', A = p, B = p, Value = (int)now });
			}
		}
		return ops;
	}

	/// <summary>
	/// Applies ops to <paramref name="bp"/>. A lot change is split: the lot first grows to the union
	/// of old and new lot (only adds outdoor tiles), then the tile/edge ops run, then the lot is cut
	/// to its final size. So a diff that turns tiles outdoor and shrinks the lot over them (or grows
	/// the lot and builds on the new tiles) applies in any op order. Returns the number of ops that changed it.
	/// </summary>
	public static int Apply(LayoutBlueprint bp, IEnumerable<EditOp> ops, bool strict)
	{
		List<EditOp> list = ops.ToList();
		int lotIndex = list.FindLastIndex(o => o.Kind == 'S');
		if (lotIndex < 0)
		{
			return ApplySequential(bp, list, strict);
		}
		EditOp lotOp = list[lotIndex];
		Lot before = Shape.LotOf(bp);
		Lot target = new Lot(lotOp.A.x, lotOp.A.y, lotOp.B.x, lotOp.B.y);
		int changed = 0;
		try
		{
			Lot union = new Lot(Math.Min(before.MinX, target.MinX), Math.Min(before.MinY, target.MinY), Math.Max(before.MaxX, target.MaxX), Math.Max(before.MaxY, target.MaxY));
			if (before != target && union != before)
			{
				Shape.SetLot(bp, union);
			}
		}
		catch (Exception) when (!strict)
		{
		}
		changed += ApplySequential(bp, list.Where(o => o.Kind != 'S'), strict);
		try
		{
			if (Shape.LotOf(bp) != target)
			{
				Shape.SetLot(bp, target);
			}
		}
		catch (Exception) when (!strict)
		{
		}
		if (Shape.LotOf(bp) != before)
		{
			changed++;
		}
		return changed;
	}

	private static int ApplySequential(LayoutBlueprint bp, IEnumerable<EditOp> ops, bool strict)
	{
		int changed = 0;
		foreach (EditOp op in ops)
		{
			try
			{
				switch (op.Kind)
				{
				case 'E':
					if (Editing.EdgeType(bp, op.A, op.B) != (FeatureType)op.Value)
					{
						Editing.Set(bp, op.A, op.B, (FeatureType)op.Value);
						changed++;
					}
					break;
				case 'F':
					if (Floors.Get(bp, op.A) != (RoomType)op.Value)
					{
						Floors.Set(bp, op.A, (RoomType)op.Value);
						changed++;
					}
					break;
				case 'S':
				{
					Lot lot = new Lot(op.A.x, op.A.y, op.B.x, op.B.y);
					if (Shape.LotOf(bp) != lot)
					{
						Shape.SetLot(bp, lot);
						changed++;
					}
					break;
				}
				case 'T':
					if (Shape.Indoor(bp, op.A) != (op.Value != 0))
					{
						if (op.Value != 0)
						{
							Shape.SetIndoor(bp, op.A);
						}
						else
						{
							Shape.SetOutdoor(bp, op.A);
						}
						changed++;
					}
					break;
				case 'D':
					if (!bp.Features.Any(f => f.Type == FeatureType.FrontDoor && Editing.Matches(f, op.A, op.B)) || Shape.Entrances(bp).Count != 1)
					{
						Shape.SetEntrance(bp, op.A, op.B);
						changed++;
					}
					break;
				default:
					throw new InvalidOperationException("Unknown edit op " + op.Kind);
				}
			}
			catch (Exception) when (!strict)
			{
			}
		}
		return changed;
	}

	public static string Encode(IEnumerable<EditOp> ops)
	{
		return string.Join(";", ops.Select(o => o.ToString()));
	}

	public static List<EditOp> Decode(string s)
	{
		List<EditOp> ops = new List<EditOp>();
		if (string.IsNullOrEmpty(s))
		{
			return ops;
		}
		foreach (string part in s.Split(';'))
		{
			string[] f = part.Split(',');
			if (f.Length != 6 || f[0].Length != 1)
			{
				throw new FormatException("Bad edit op: " + part);
			}
			int[] n = f.Skip(1).Select(x => int.Parse(x, CultureInfo.InvariantCulture)).ToArray();
			ops.Add(new EditOp { Kind = f[0][0], A = new LayoutPosition(n[0], n[1]), B = new LayoutPosition(n[2], n[3]), Value = n[4] });
		}
		return ops;
	}
}

/// <summary>Order-independent fingerprint of everything the editor can see or change.</summary>
public static class LayoutDigest
{
	public static string Of(LayoutBlueprint bp)
	{
		if (bp == null)
		{
			return "";
		}
		StringBuilder sb = new StringBuilder();
		foreach (KeyValuePair<LayoutPosition, Room> t in bp.Tiles.OrderBy(t => t.Key.x).ThenBy(t => t.Key.y))
		{
			bool inside = Editing.Interior(t.Value);
			sb.Append(t.Key.x).Append(',').Append(t.Key.y).Append(inside ? 'i' : 'o');
			if (inside)
			{
				sb.Append((int)Floors.Get(bp, t.Key));
				foreach (LayoutPosition d in EditOps.Forward)
				{
					LayoutPosition n = t.Key + d;
					if (bp.Tiles.TryGetValue(n, out Room r) && Editing.Interior(r))
					{
						sb.Append(':').Append((int)Editing.EdgeType(bp, t.Key, n));
					}
				}
			}
			sb.Append(';');
		}
		foreach (Feature f in bp.Features.Where(f => f.Type == FeatureType.FrontDoor).OrderBy(f => f.Tile1.x).ThenBy(f => f.Tile1.y))
		{
			sb.Append("D").Append(f.Tile1.x).Append(',').Append(f.Tile1.y).Append(',').Append(f.Tile2.x).Append(',').Append(f.Tile2.y);
		}
		unchecked
		{
			ulong h = 14695981039346656037UL;
			foreach (char c in sb.ToString())
			{
				h ^= c;
				h *= 1099511628211UL;
			}
			return h.ToString("x16");
		}
	}
}
