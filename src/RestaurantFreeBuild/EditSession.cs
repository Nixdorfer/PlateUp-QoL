using System;
using System.Collections.Generic;
using System.Linq;
using Kitchen.Layouts;
using Kitchen.Layouts.Features;
using UnityEngine;

namespace RestaurantFreeBuild;

/// <summary>
/// Draft state of the layout editor: baseline (currently applied layout), draft, undo/redo
/// history and strokes. Pure data, no Unity objects, so it is fully testable offline.
/// </summary>
public sealed class EditSession
{
	public const int MaxHistory = 200;

	private readonly List<LayoutBlueprint> History = new List<LayoutBlueprint>();

	private readonly List<LayoutBlueprint> Future = new List<LayoutBlueprint>();

	private bool StrokeOpen;

	/// <summary>The draft when the open stroke started (committed as one undo step on release).</summary>
	private LayoutBlueprint StrokeBase;

	private bool StrokeDirty;

	private List<EditTarget> PreviewTargets;

	private EditTool PreviewTool;

	private readonly List<string> SkippedReasons = new List<string>();

	/// <summary>Targets of the open preview the tool refused (shown while dragging), and the first reason key.</summary>
	public int PreviewSkipped => SkippedReasons.Count;

	public string PreviewSkipReason => (SkippedReasons.Count > 0) ? SkippedReasons[0] : null;

	private readonly HashSet<EditTarget> StrokeTouched = new HashSet<EditTarget>();

	public LayoutBlueprint Baseline { get; private set; }

	public LayoutBlueprint Draft { get; private set; }

	public string BaselineDigest { get; private set; }

	/// <summary>Increments on every draft change; layers rebuild when it changes.</summary>
	public int Version { get; private set; }

	public bool CanUndo => History.Count > 0;

	public bool CanRedo => Future.Count > 0;

	public int UndoDepth => History.Count;

	public EditSession(LayoutBlueprint baseline)
	{
		Baseline = new LayoutBlueprint(baseline);
		Draft = new LayoutBlueprint(baseline);
		BaselineDigest = LayoutDigest.Of(Baseline);
	}

	private void Remember()
	{
		History.Add(new LayoutBlueprint(Draft));
		if (History.Count > MaxHistory)
		{
			History.RemoveAt(0);
		}
		Future.Clear();
	}

	private void Touch()
	{
		Version++;
	}

	/// <summary>
	/// Call after changing <see cref="Draft"/> directly (outside the session's own methods), so the
	/// cached diff / price and the layers see the change.
	/// </summary>
	public void MarkChanged() => Touch();

	/// <summary>
	/// Starts a stroke (mouse down). Everything until <see cref="EndStroke"/> is a preview on top of
	/// the draft as it was now; releasing commits it as one undo step, Esc drops it.
	/// </summary>
	public void BeginStroke()
	{
		EndStroke();
		StrokeOpen = true;
		StrokeBase = new LayoutBlueprint(Draft);
	}

	/// <summary>Ends the open stroke (mouse up): what it changed becomes one undo step.</summary>
	public void EndStroke()
	{
		if (StrokeOpen && StrokeDirty && StrokeBase != null && LayoutDigest.Of(StrokeBase) != LayoutDigest.Of(Draft))
		{
			History.Add(StrokeBase);
			if (History.Count > MaxHistory)
			{
				History.RemoveAt(0);
			}
			Future.Clear();
		}
		DropStroke();
	}

	/// <summary>Forgets the open stroke without committing or reverting it.</summary>
	private void DropStroke()
	{
		StrokeOpen = false;
		StrokeDirty = false;
		StrokeBase = null;
		PreviewTargets = null;
		PreviewTool = null;
		SkippedReasons.Clear();
		StrokeTouched.Clear();
	}

	public bool InStroke => StrokeOpen;

	/// <summary>True when the open stroke has changed the draft (not committed until <see cref="EndStroke"/>).</summary>
	public bool StrokeChanged => StrokeOpen && StrokeDirty;

	/// <summary>
	/// Live preview of a drag gesture: the draft becomes the stroke's starting draft with the tool
	/// applied to <paramref name="targets"/> (a wall line that grows and shrinks with the mouse, a
	/// rectangle of tiles). Nothing reaches the undo history until <see cref="EndStroke"/>.
	/// Returns true when the draft changed.
	/// </summary>
	public bool PreviewStroke(EditTool tool, IReadOnlyList<EditTarget> targets)
	{
		if (tool == null)
		{
			return false;
		}
		if (!StrokeOpen)
		{
			BeginStroke();
		}
		if (PreviewTargets != null && PreviewTargets.SequenceEqual(targets))
		{
			return false;
		}
		PreviewTargets = targets.ToList();
		PreviewTool = tool;
		LayoutBlueprint next = new LayoutBlueprint(StrokeBase);
		SkippedReasons.Clear();
		EditGestures.ApplyAll(tool, next, targets, SkippedReasons);
		if (LayoutDigest.Of(next) == LayoutDigest.Of(Draft))
		{
			return false;
		}
		Draft = next;
		StrokeDirty = true;
		Touch();
		return true;
	}

	/// <summary>Targets of the open preview stroke (null when none).</summary>
	public IReadOnlyList<EditTarget> StrokeTargets => PreviewTargets;

	/// <summary>
	/// Cancels the open stroke: reverts what it painted (if anything) without touching earlier
	/// undo steps, and leaves no redo entry behind. Returns true when the draft changed.
	/// </summary>
	public bool CancelStroke()
	{
		bool changed = StrokeChanged;
		LayoutBlueprint start = StrokeBase;
		DropStroke();
		if (!changed || start == null)
		{
			return false;
		}
		Draft = start;
		Touch();
		return true;
	}

	/// <summary>Applies a tool to a target. Outside a stroke the call is its own undo step.</summary>
	public bool ApplyTool(EditTool tool, EditTarget target)
	{
		if (tool == null || target.IsNone)
		{
			return false;
		}
		if (StrokeOpen && StrokeTouched.Contains(target))
		{
			return false;
		}
		if (tool.Check(Draft, target, out _) != CheckResult.Valid)
		{
			return false;
		}
		if (!StrokeOpen)
		{
			Remember();
		}
		tool.Apply(Draft, target);
		if (StrokeOpen)
		{
			StrokeTouched.Add(target);
			StrokeDirty = true;
		}
		Touch();
		return true;
	}

	public bool Undo() => Step(History, Future);

	public bool Redo() => Step(Future, History);

	private bool Step(List<LayoutBlueprint> from, List<LayoutBlueprint> to)
	{
		if (from.Count == 0)
		{
			return false;
		}
		EndStroke();
		to.Add(new LayoutBlueprint(Draft));
		Draft = from[from.Count - 1];
		from.RemoveAt(from.Count - 1);
		Touch();
		return true;
	}

	/// <summary>Discards the draft back to the applied layout (undoable).</summary>
	public bool ResetDraft()
	{
		if (Changes() == 0)
		{
			return false;
		}
		EndStroke();
		Remember();
		Draft = new LayoutBlueprint(Baseline);
		Touch();
		return true;
	}

	/// <summary>Draft operation: one big dining room without interior walls (undoable).</summary>
	public bool ClearLayout()
	{
		LayoutBlueprint next = new LayoutBlueprint(Draft);
		Editing.ClearLayout(next);
		if (EditOps.Diff(Draft, next).Count == 0)
		{
			return false;
		}
		EndStroke();
		Remember();
		Draft = next;
		Touch();
		return true;
	}

	/// <summary>
	/// Resizes the building lot to <paramref name="width"/> × <paramref name="height"/> tiles
	/// (one undo step). Returns a UiText key when refused (the draft is unchanged then).
	/// </summary>
	public string Resize(int width, int height)
	{
		string why = Shape.PlanResize(Draft, width, height, out Lot lot);
		if (why != null)
		{
			return why;
		}
		if (lot == Shape.LotOf(Draft))
		{
			return null;
		}
		LayoutBlueprint next = new LayoutBlueprint(Draft);
		Shape.SetLot(next, lot);
		EndStroke();
		Remember();
		Draft = next;
		Touch();
		return null;
	}

	private int OpsVersion = -1;

	private List<EditOp> OpsCache;

	private int QuoteVersion = -1;

	private int QuoteCache;

	/// <summary>Changes of the draft against the baseline. Cached per <see cref="Version"/>; do not modify the list.</summary>
	public List<EditOp> Ops()
	{
		if (OpsCache == null || OpsVersion != Version)
		{
			OpsCache = EditOps.Diff(Baseline, Draft);
			OpsVersion = Version;
		}
		return OpsCache;
	}

	public int Changes() => Ops().Count;

	/// <summary>Construction price of the draft (independent of whether costs are enabled). Cached per <see cref="Version"/>.</summary>
	public int Quote()
	{
		if (QuoteVersion == Version)
		{
			return QuoteCache;
		}
		int quote;
		try
		{
			quote = ConstructionCosts.Quote(Baseline, Draft);
		}
		catch (InvalidOperationException)
		{
			quote = 0;
		}
		QuoteCache = quote;
		QuoteVersion = Version;
		return quote;
	}

	/// <summary>Price change if the tool were applied to the target.</summary>
	public int QuoteDelta(EditTool tool, EditTarget target)
	{
		if (tool == null || tool.Check(Draft, target, out _) != CheckResult.Valid)
		{
			return 0;
		}
		LayoutBlueprint next = new LayoutBlueprint(Draft);
		tool.Apply(next, target);
		try
		{
			return ConstructionCosts.Quote(Baseline, next) - ConstructionCosts.Quote(Baseline, Draft);
		}
		catch (InvalidOperationException)
		{
			return 0;
		}
	}

	/// <summary>
	/// The applied layout changed (own apply, undo-all or another player). The draft keeps its
	/// edits relative to the new layout; edits that no longer apply are dropped. History is cleared
	/// because the old snapshots refer to the old room ids. Returns the number of edits kept.
	/// An open drag preview survives: it is taken out before rebasing and laid again on the rebased
	/// draft, so it still grows / shrinks with the mouse and its release is one undo step.
	/// </summary>
	public int Rebase(LayoutBlueprint newBaseline)
	{
		EditTool previewTool = StrokeOpen ? PreviewTool : null;
		List<EditTarget> previewTargets = (previewTool != null) ? PreviewTargets : null;
		if (previewTool != null && StrokeBase != null)
		{
			Draft = StrokeBase;
			Touch();
		}
		List<EditOp> ops = Ops();
		Baseline = new LayoutBlueprint(newBaseline);
		BaselineDigest = LayoutDigest.Of(Baseline);
		LayoutBlueprint next = new LayoutBlueprint(newBaseline);
		EditOps.Apply(next, ops, strict: false);
		Draft = next;
		History.Clear();
		Future.Clear();
		DropStroke();
		// Bump the version first: Changes() is cached per version and Draft / Baseline were replaced.
		Touch();
		int kept = Changes();
		if (previewTool != null && previewTargets != null)
		{
			BeginStroke();
			PreviewStroke(previewTool, previewTargets);
		}
		Touch();
		return kept;
	}

	/// <summary>
	/// Right click on a draft change: reverts just that piece to the applied layout (one undo step).
	/// Edge: its wall/door/hatch change (and the entrance if it is that edge). Tile: its indoor /
	/// outdoor change and the entrance on it; without one, the floor change of the room it lies in.
	/// The remaining edits are replayed on the applied layout, so everything else stays as drafted.
	/// <paramref name="shape"/> / <paramref name="floor"/> limit a tile revert to that kind of change
	/// (the right click of a shape tool never reverts a room's floor, a floor tool never the shape).
	/// </summary>
	public bool RevertAt(EditTarget target, bool shape = true, bool floor = true)
	{
		if (target.IsNone || StrokeOpen)
		{
			return false;
		}
		List<EditOp> ops = Ops();
		HashSet<LayoutPosition> room = null;
		if (target.Kind == TargetKind.Tile && floor && !(shape && ops.Any(o => o.Kind == 'T' && o.A == target.A)) && Draft.Tiles.TryGetValue(target.A, out Room r) && Editing.Interior(r))
		{
			room = new HashSet<LayoutPosition>(RoomPartition.RegionOf(Draft, target.A));
		}
		List<EditOp> keep = new List<EditOp>();
		bool hit = false;
		foreach (EditOp op in ops)
		{
			bool touches;
			if (target.Kind == TargetKind.Edge)
			{
				touches = (op.Kind == 'E' || op.Kind == 'D') && EditTarget.Edge(op.A, op.B) == target;
			}
			else
			{
				touches = (shape && op.Kind == 'T' && op.A == target.A) || (shape && op.Kind == 'D' && (op.A == target.A || op.B == target.A)) || (op.Kind == 'F' && room != null && room.Contains(op.A));
			}
			if (touches)
			{
				hit = true;
			}
			else
			{
				keep.Add(op);
			}
		}
		if (!hit)
		{
			return false;
		}
		LayoutBlueprint next = new LayoutBlueprint(Baseline);
		EditOps.Apply(next, keep, strict: false);
		if (LayoutDigest.Of(next) == LayoutDigest.Of(Draft))
		{
			return false;
		}
		Remember();
		Draft = next;
		Touch();
		return true;
	}

	public IEnumerable<EditTarget> ChangedEdges()
	{
		return from op in Ops()
			where op.Kind == 'E'
			select EditTarget.Edge(op.A, op.B);
	}

	public IEnumerable<LayoutPosition> ChangedTiles()
	{
		return from op in Ops()
			where op.Kind == 'F'
			select op.A;
	}

	/// <summary>Tiles turned indoor (true) or outdoor (false) by the draft.</summary>
	public IEnumerable<(LayoutPosition tile, bool indoor)> ChangedShape()
	{
		return from op in Ops()
			where op.Kind == 'T'
			select (op.A, op.Value != 0);
	}

	/// <summary>Offline tests for sessions, ops, clear layout and digests. Throws on failure.</summary>
	public static void RunTests()
	{
		LayoutBlueprint fixture = RoomTests.Fixture();
		EditSession s = new EditSession(fixture);
		EditTool wall = EditTools.Find("wall");
		EditTool door = EditTools.Find("door");
		EditTool kitchen = EditTools.Find("floor.kitchen");
		EditTarget inner = EditTarget.Edge(new LayoutPosition(0, 0), new LayoutPosition(0, 1));
		EditTarget exterior = EditTarget.Edge(new LayoutPosition(-1, 0), new LayoutPosition(0, 0));
		if (wall.Check(s.Draft, inner, out _) != CheckResult.Valid || wall.Check(s.Draft, exterior, out _) != CheckResult.Invalid)
		{
			throw new Exception("Tool validity check failed");
		}
		if (EditTarget.Edge(new LayoutPosition(1, 0), new LayoutPosition(0, 0)) != EditTarget.Edge(new LayoutPosition(0, 0), new LayoutPosition(1, 0)))
		{
			throw new Exception("Edge targets are not canonical");
		}
		if (!s.ApplyTool(wall, inner) || s.Changes() != 1 || s.Quote() != 10 || s.ApplyTool(wall, inner))
		{
			throw new Exception("Single tool application failed");
		}
		// Paint bucket: one click fills the whole room (the 2×2 dining room 100), one undo step.
		if (!s.ApplyTool(kitchen, EditTarget.Tile(new LayoutPosition(0, 0))) || s.Changes() != 5 || s.UndoDepth != 2 || s.ApplyTool(kitchen, EditTarget.Tile(new LayoutPosition(1, 1))))
		{
			throw new Exception("Paint bucket did not fill the room in one step");
		}
		s.Undo();
		// A drag stroke with an edge tool is one undo step.
		s.BeginStroke();
		s.ApplyTool(wall, EditTarget.Edge(new LayoutPosition(0, 0), new LayoutPosition(1, 0)));
		s.ApplyTool(wall, EditTarget.Edge(new LayoutPosition(0, 1), new LayoutPosition(1, 1)));
		s.ApplyTool(wall, EditTarget.Edge(new LayoutPosition(0, 1), new LayoutPosition(1, 1)));
		s.ApplyTool(wall, EditTarget.Edge(new LayoutPosition(1, 0), new LayoutPosition(1, 1)));
		s.EndStroke();
		if (s.Changes() != 4 || s.UndoDepth != 2)
		{
			throw new Exception("Drag stroke was not a single undo step");
		}
		s.Undo();
		if (s.Changes() != 1)
		{
			throw new Exception("Undo of stroke failed");
		}
		s.Redo();
		if (s.Changes() != 4)
		{
			throw new Exception("Redo of stroke failed");
		}
		if (s.QuoteDelta(door, inner) != 10)
		{
			throw new Exception("Hover price delta wrong (wall 10 → door 20)");
		}
		List<EditOp> ops = s.Ops();
		List<EditOp> decoded = EditOps.Decode(EditOps.Encode(ops));
		LayoutBlueprint replay = new LayoutBlueprint(fixture);
		if (EditOps.Apply(replay, decoded, strict: true) != ops.Count || EditOps.Diff(s.Draft, replay).Count != 0 || LayoutDigest.Of(replay) != LayoutDigest.Of(s.Draft))
		{
			throw new Exception("Edit op encode/replay failed");
		}
		s.ResetDraft();
		if (s.Changes() != 0 || !s.CanUndo)
		{
			throw new Exception("Reset draft failed or is not undoable");
		}
		s.Undo();
		if (s.Changes() != 4)
		{
			throw new Exception("Undo of reset failed");
		}
		s.ClearLayout();
		LayoutBlueprint rooms = RoomPartition.Preview(s.Draft);
		List<int> ids = (from r in rooms.Tiles.Values.Where(Editing.Interior)
			select r.ID).Distinct().ToList();
		if (ids.Count != 1 || rooms.Tiles.Values.Where(Editing.Interior).Any(r => r.Type != RoomType.Dining))
		{
			throw new Exception("Clear layout did not produce one dining room");
		}
		Editing.Validate(s.Draft);
		LayoutBlueprint normalized = new LayoutBlueprint(s.Draft);
		RoomPartition.Normalize(normalized);
		if (LayoutDigest.Of(normalized) != LayoutDigest.Of(s.Draft))
		{
			throw new Exception("Room normalisation changed what the editor shows");
		}
		if (fixture.Features.Count(f => f.Type == FeatureType.FrontDoor) != s.Draft.Features.Count(f => f.Type == FeatureType.FrontDoor))
		{
			throw new Exception("Clear layout touched the entrance");
		}
		s.Undo();
		if (s.Changes() != 4)
		{
			throw new Exception("Undo of clear layout failed");
		}
		LayoutBlueprint other = new LayoutBlueprint(fixture);
		Editing.Set(other, new LayoutPosition(4, 0), new LayoutPosition(4, 1), Editing.Solid);
		int kept = s.Rebase(other);
		if (kept != 4 || EditOps.Diff(other, s.Draft).Count != 4 || s.CanUndo)
		{
			throw new Exception("Rebase onto another player's layout lost edits");
		}
		LayoutBlueprint applied = new LayoutBlueprint(s.Draft);
		RoomPartition.Normalize(applied);
		if (s.Rebase(applied) != 0)
		{
			throw new Exception("Rebase after own apply left phantom changes");
		}
		if (LayoutDigest.Of(fixture) == LayoutDigest.Of(other))
		{
			throw new Exception("Digest ignores edge changes");
		}
		LayoutBlueprint renumbered = new LayoutBlueprint(fixture);
		RoomPartition.Normalize(renumbered);
		if (LayoutDigest.Of(renumbered) != LayoutDigest.Of(fixture))
		{
			throw new Exception("Digest depends on room ids");
		}
		RunGestureTests();
	}

	private static void Expect(bool ok, string what)
	{
		if (!ok)
		{
			throw new Exception("Gesture test failed: " + what);
		}
	}

	/// <summary>Wall line drag, box selection, preview-until-release, Esc and right-click revert.</summary>
	public static void RunGestureTests()
	{
		LayoutBlueprint fixture = RoomTests.Fixture();
		EditTool wall = EditTools.Find("wall");
		EditTool kitchen = EditTools.Find("floor.kitchen");
		EditTool outdoor = EditTools.Find("shape.outdoor");
		EditTool indoor = EditTools.Find("shape.indoor");
		Expect(wall.Gesture == DragKind.Line && outdoor.Gesture == DragKind.Box && indoor.Gesture == DragKind.Box && kitchen.Gesture == DragKind.Click && EditTools.Find("shape.entrance").Gesture == DragKind.Click, "gesture kinds");
		// Line maths: a drag through tile centres along x stays one straight line (no perpendicular stubs).
		EditTarget start = EditTarget.Edge(new LayoutPosition(0, 0), new LayoutPosition(0, 1));
		List<EditTarget> line = EditGestures.Line(start, new Vector2(0.1f, 0.45f), new Vector2(3.3f, 0.2f));
		Expect(line.Count == 4 && line.All(e => e.A.x == e.B.x && e.A.y == 0 && e.B.y == 1) && line.Select(e => e.A.x).SequenceEqual(new[] { 0, 1, 2, 3 }), "line along x: " + string.Join(" ", line));
		List<EditTarget> back = EditGestures.Line(start, new Vector2(0.1f, 0.45f), new Vector2(-0.2f, 0.4f));
		Expect(back.Count == 1 && back[0] == start, "short drag = pressed edge");
		List<EditTarget> up = EditGestures.Line(EditTarget.Edge(new LayoutPosition(1, 0), new LayoutPosition(2, 0)), new Vector2(1.5f, 0.1f), new Vector2(1.4f, 3.2f));
		Expect(up.Count == 4 && up.All(e => e.A.y == e.B.y && e.A.x == 1 && e.B.x == 2), "line along y: " + string.Join(" ", up));
		List<EditTarget> crossed = EditGestures.Line(start, new Vector2(0.1f, 0.45f), new Vector2(0.3f, 2.8f));
		Expect(crossed.All(e => e.A.y == e.B.y) && crossed.Count == 4, "dominant axis switches the line to y: " + string.Join(" ", crossed));
		List<EditTarget> box = EditGestures.Box(new Vector2(4.2f, 2.1f), new Vector2(5.4f, 3.3f));
		Expect(box.Count == 4 && box.All(t => t.Kind == TargetKind.Tile && t.A.x >= 4 && t.A.y >= 2), "box 2x2");
		// Preview stroke: grows and shrinks with the mouse, nothing in the history until release.
		EditSession s = new EditSession(fixture);
		s.BeginStroke();
		s.PreviewStroke(wall, line);
		Expect(s.Changes() == 4 && s.UndoDepth == 0 && s.StrokeChanged, "preview of 4 walls, not committed: changes=" + s.Changes() + " depth=" + s.UndoDepth);
		s.PreviewStroke(wall, EditGestures.Line(start, new Vector2(0.1f, 0.45f), new Vector2(1.2f, 0.5f)));
		Expect(s.Changes() == 2 && s.UndoDepth == 0, "preview shrinks to 2 walls: " + s.Changes());
		Expect(s.Ops().All(o => o.Kind == 'E' && o.A.x == o.B.x), "only walls along the line");
		s.EndStroke();
		Expect(s.Changes() == 2 && s.UndoDepth == 1, "release = one undo step");
		s.Undo();
		Expect(s.Changes() == 0, "undo of a line removes the whole line");
		s.Redo();
		// Esc while dragging drops the preview, history untouched.
		s.BeginStroke();
		s.PreviewStroke(wall, up);
		Expect(s.CancelStroke() && s.Changes() == 2 && s.UndoDepth == 1 && !s.CanRedo, "esc drops the preview only");
		// Box: four tiles turn outdoor in one step, then indoor again (needs passes: corner tile has no indoor neighbour at first).
		s.BeginStroke();
		s.PreviewStroke(outdoor, box);
		s.EndStroke();
		Expect(box.All(t => !Shape.Indoor(s.Draft, t.A)) && s.UndoDepth == 2, "box outdoor, one step");
		s.BeginStroke();
		s.PreviewStroke(indoor, box);
		s.EndStroke();
		Expect(box.All(t => Shape.Indoor(s.Draft, t.A)) && s.UndoDepth == 3, "box indoor fills inward, one step");
		s.Undo();
		// Right click revert: only the clicked piece goes back to the applied layout, as one undo step.
		EditSession r = new EditSession(fixture);
		r.BeginStroke();
		r.PreviewStroke(wall, line);
		r.EndStroke();
		r.ApplyTool(kitchen, EditTarget.Tile(new LayoutPosition(0, 0)));
		int changes = r.Changes();
		int depth = r.UndoDepth;
		Expect(r.RevertAt(line[2]) && r.Changes() == changes - 1 && r.UndoDepth == depth + 1 && Editing.EdgeType(r.Draft, line[2].A, line[2].B) == Editing.EdgeType(fixture, line[2].A, line[2].B), "revert one wall");
		Expect(line.Where((e, i) => i != 2).All(e => Editing.EdgeType(r.Draft, e.A, e.B) == Editing.Solid), "other walls kept");
		Expect(!r.RevertAt(line[2]), "revert of an unchanged edge does nothing");
		int before = r.Changes();
		Expect(r.RevertAt(EditTarget.Tile(new LayoutPosition(0, 0))) && Floors.Get(r.Draft, new LayoutPosition(0, 0)) == Floors.Get(fixture, new LayoutPosition(0, 0)) && r.Changes() < before && r.Ops().All(o => o.Kind == 'E'), "revert the floor fill of the clicked room");
		r.Undo();
		Expect(r.Changes() == before, "undo of a revert");
		// Scoped revert (right click of a shape tool): a tile without a shape change leaves the room's floor alone.
		Expect(!r.RevertAt(EditTarget.Tile(new LayoutPosition(0, 0)), shape: true, floor: false) && r.Changes() == before, "shape-tool revert never reverts a floor fill");
		Expect(r.RevertAt(EditTarget.Tile(new LayoutPosition(0, 0)), shape: false, floor: true) && r.Changes() < before, "floor-tool revert reverts the room's floor");
		r.Undo();
		// Rebase (another player applied) during an open drag: the preview survives on the rebased
		// draft, can still shrink, and its release is one undo step.
		EditSession g = new EditSession(fixture);
		g.BeginStroke();
		g.PreviewStroke(wall, line);
		int keptByRebase = g.Rebase(fixture);
		Expect(keptByRebase == 0 && g.InStroke && g.Changes() == 4 && g.UndoDepth == 0, "rebase keeps the open preview: kept=" + keptByRebase + " changes=" + g.Changes());
		g.PreviewStroke(wall, EditGestures.Line(start, new Vector2(0.1f, 0.45f), new Vector2(1.2f, 0.5f)));
		Expect(g.Changes() == 2, "preview still shrinks after a rebase: " + g.Changes());
		g.EndStroke();
		Expect(g.UndoDepth == 1 && g.Changes() == 2, "release after a rebase = one undo step: depth=" + g.UndoDepth);
		g.Undo();
		Expect(g.Changes() == 0, "undo after a rebase removes the whole line");
	}
}
