using System;
using System.Collections.Generic;
using System.Linq;
using Kitchen.Layouts;
using Kitchen.Layouts.Features;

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

	private bool StrokeRemembered;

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

	/// <summary>Starts a stroke (mouse down). All changes until <see cref="EndStroke"/> form one undo step.</summary>
	public void BeginStroke()
	{
		StrokeOpen = true;
		StrokeRemembered = false;
		StrokeTouched.Clear();
	}

	public void EndStroke()
	{
		StrokeOpen = false;
		StrokeRemembered = false;
		StrokeTouched.Clear();
	}

	public bool InStroke => StrokeOpen;

	/// <summary>True when the open stroke has changed the draft (it owns the last undo step).</summary>
	public bool StrokeChanged => StrokeOpen && StrokeRemembered;

	/// <summary>
	/// Cancels the open stroke: reverts what it painted (if anything) without touching earlier
	/// undo steps, and leaves no redo entry behind. Returns true when the draft changed.
	/// </summary>
	public bool CancelStroke()
	{
		bool changed = StrokeChanged;
		EndStroke();
		if (!changed || History.Count == 0)
		{
			return false;
		}
		Draft = History[History.Count - 1];
		History.RemoveAt(History.Count - 1);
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
		if (!StrokeOpen || !StrokeRemembered)
		{
			Remember();
			StrokeRemembered = StrokeOpen;
		}
		tool.Apply(Draft, target);
		if (StrokeOpen)
		{
			StrokeTouched.Add(target);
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
	/// </summary>
	public int Rebase(LayoutBlueprint newBaseline)
	{
		List<EditOp> ops = Ops();
		Baseline = new LayoutBlueprint(newBaseline);
		BaselineDigest = LayoutDigest.Of(Baseline);
		LayoutBlueprint next = new LayoutBlueprint(newBaseline);
		EditOps.Apply(next, ops, strict: false);
		Draft = next;
		History.Clear();
		Future.Clear();
		EndStroke();
		Touch();
		return Changes();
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
	}
}
