using System;
using System.Collections.Generic;
using System.Linq;

namespace PlateUpQoL.Sushi.Geometry;

/// <summary>What one editing gesture changed.</summary>
public sealed class SushiEdit
{
	public readonly List<SushiPiece> Added = new List<SushiPiece>();

	public readonly List<SushiPiece> Removed = new List<SushiPiece>();

	/// <summary>The stroke continued or turned out of an existing lane end.</summary>
	public bool JoinedStart;

	/// <summary>The stroke ran into an existing lane start.</summary>
	public bool JoinedEnd;

	public bool Changed => Added.Count > 0 || Removed.Count > 0;

	public override string ToString() => "+" + Added.Count + " -" + Removed.Count + (JoinedStart ? " joinedStart" : "") + (JoinedEnd ? " joinedEnd" : "");
}

/// <summary>
/// Editing gestures on a track (the editor's draft). A left-drag is a straight stroke: the drag direction is the travel
/// direction, the press point picks the half-tile lane. Strokes join existing lane ends: a stroke that starts in (or
/// just after) the last tile of a dangling lane turns that tile into a corner, and the stroke takes over that lane's
/// side, so inner / outer corners follow from the side; the same at the stroke's end with a dangling lane start. New
/// pieces replace the pieces they overlap (latest stroke wins). Right-click removes the piece under the pointer.
/// </summary>
public sealed class SushiDraft
{
	public readonly SushiTrack Track;

	public SushiDraft(SushiTrack track = null)
	{
		Track = track ?? new SushiTrack();
	}

	/// <summary>
	/// Stroke from a press point to a release point (world x, z). The line runs along the major axis of the tile delta
	/// from the press tile; a drag inside one tile uses the sub-tile delta (at least 0.2) for the direction.
	/// </summary>
	public SushiEdit Stroke(SushiVec2 press, SushiVec2 release, SushiSpeed speed)
	{
		SushiTile from = SushiTile.At(press);
		SushiTile to = SushiTile.At(release);
		int dx = to.X - from.X;
		int dy = to.Y - from.Y;
		SushiDir dir;
		int count;
		if (dx == 0 && dy == 0)
		{
			SushiVec2 d = release - press;
			if (d.Length < 0.2f || !SushiDirs.TryFromDelta(d.X, d.Y, out dir))
			{
				return new SushiEdit();
			}
			count = 1;
		}
		else
		{
			SushiDirs.TryFromDelta(dx, dy, out dir);
			count = (dir.Vertical() ? Math.Abs(dy) : Math.Abs(dx)) + 1;
		}
		return Lay(from, dir, count, SushiShape.SideAt(from, press, dir), speed);
	}

	/// <summary>Lays <paramref name="count" /> tiles of lane from <paramref name="start" /> heading <paramref name="dir" />.</summary>
	public SushiEdit Lay(SushiTile start, SushiDir dir, int count, SushiSide side, SushiSpeed speed)
	{
		SushiEdit edit = new SushiEdit();
		if (count <= 0)
		{
			return edit;
		}
		List<SushiTile> tiles = new List<SushiTile>(count);
		for (int i = 0; i < count; i++)
		{
			tiles.Add(start.Step(dir, i));
		}
		// ---- join at the start
		SushiPiece? startReplace = null;
		bool consumeFirst = false;
		SushiPiece? behindPiece = DanglingExit(start.Step(dir.Opposite()), p => p.Out == dir);
		if (behindPiece != null)
		{
			side = behindPiece.Value.Side;
			edit.JoinedStart = true;
		}
		else
		{
			SushiPiece? here = DanglingExit(start, p => p.Out.Perpendicular(dir) && p.In != dir.Opposite());
			if (here != null)
			{
				startReplace = here;
				consumeFirst = true;
			}
			else
			{
				here = DanglingExit(start.Step(dir.Opposite()), p => p.Out.Perpendicular(dir) && p.In != dir.Opposite());
				if (here != null)
				{
					startReplace = here;
				}
			}
			if (startReplace != null)
			{
				side = startReplace.Value.Side;
				edit.JoinedStart = true;
			}
		}
		// ---- join at the end
		SushiTile last = tiles[tiles.Count - 1];
		SushiPiece? endReplace = null;
		bool consumeLast = false;
		SushiPiece? ahead = DanglingEntry(last.Step(dir), p => p.In == dir);
		if (ahead != null && (ahead.Value.Side == side || !edit.JoinedStart))
		{
			side = ahead.Value.Side;
			edit.JoinedEnd = true;
		}
		else
		{
			SushiPiece? here = DanglingEntry(last, p => p.In.Perpendicular(dir) && p.Out != dir.Opposite());
			if (here != null && (here.Value.Side == side || !edit.JoinedStart) && !(consumeFirst && count == 1))
			{
				endReplace = here;
				consumeLast = true;
			}
			else
			{
				here = DanglingEntry(last.Step(dir), p => p.In.Perpendicular(dir) && p.Out != dir.Opposite());
				if (here != null && (here.Value.Side == side || !edit.JoinedStart))
				{
					endReplace = here;
				}
			}
			if (endReplace != null)
			{
				side = endReplace.Value.Side;
				edit.JoinedEnd = true;
			}
		}
		// ---- the corner pieces
		if (startReplace != null)
		{
			SushiPiece old = startReplace.Value;
			SushiPiece corner = new SushiPiece(old.Tile, old.In, dir, old.Side, speed);
			Track.Remove(old);
			edit.Removed.Add(old);
			Place(corner, edit);
		}
		if (endReplace != null)
		{
			SushiPiece old = endReplace.Value;
			SushiPiece corner = new SushiPiece(old.Tile, dir, old.Out, old.Side, speed);
			if (Track.Remove(old))
			{
				edit.Removed.Add(old);
			}
			Place(corner, edit);
		}
		// ---- the straights
		for (int i = 0; i < tiles.Count; i++)
		{
			if ((i == 0 && consumeFirst) || (i == tiles.Count - 1 && consumeLast))
			{
				continue;
			}
			Place(new SushiPiece(tiles[i], dir, dir, side, speed), edit);
		}
		return edit;
	}

	/// <summary>Adds a piece, removing the pieces it overlaps in its tile (identical shape: speed update).</summary>
	private void Place(SushiPiece p, SushiEdit edit)
	{
		foreach (SushiPiece o in Track.In(p.Tile).ToList())
		{
			if ((o.Quarters & p.Quarters) != 0 && !edit.Added.Contains(o))
			{
				Track.Remove(o);
				edit.Removed.Add(o);
			}
		}
		Track.Add(p);
		edit.Added.Add(p);
	}

	/// <summary>A piece in <paramref name="tile" /> whose lane runs into nothing.</summary>
	private SushiPiece? DanglingExit(SushiTile tile, Func<SushiPiece, bool> filter)
	{
		foreach (SushiPiece p in Track.In(tile))
		{
			if (filter(p) && !HasEntry(p.ExitPort))
			{
				return p;
			}
		}
		return null;
	}

	/// <summary>A piece in <paramref name="tile" /> nothing runs into.</summary>
	private SushiPiece? DanglingEntry(SushiTile tile, Func<SushiPiece, bool> filter)
	{
		foreach (SushiPiece p in Track.In(tile))
		{
			if (filter(p) && !HasExit(p.EntryPort))
			{
				return p;
			}
		}
		return null;
	}

	private bool HasEntry(SushiPort port) => Track.In(port.Tile).Any(q => q.EntryPort.Equals(port));

	private bool HasExit(SushiPort port) => Track.In(port.Tile.Step(port.Heading.Opposite())).Any(q => q.ExitPort.Equals(port));

	/// <summary>Removes the piece under a world point (right-click). Returns it, or null.</summary>
	public SushiPiece? RemoveAt(SushiVec2 world)
	{
		SushiPiece? p = Track.PieceAt(world);
		if (p != null)
		{
			Track.Remove(p.Value);
		}
		return p;
	}

	/// <summary>Removes every piece in the given tiles (a right-drag).</summary>
	public int RemoveTiles(IEnumerable<SushiTile> tiles)
	{
		int n = 0;
		foreach (SushiTile t in tiles.Distinct().ToList())
		{
			n += Track.RemoveTile(t);
		}
		return n;
	}

	/// <summary>Sets the speed of the whole loop or chain containing <paramref name="piece" />. Returns pieces changed.</summary>
	public int SetSpeedOfPath(SushiPiece piece, SushiSpeed speed)
	{
		SushiTopology topo = SushiTopology.Build(Track);
		IEnumerable<SushiPiece> path = null;
		int li = topo.LoopOf(piece);
		if (li >= 0)
		{
			path = topo.Loops[li].Pieces;
		}
		else
		{
			path = topo.Chains.FirstOrDefault(c => c.Contains(piece));
		}
		if (path == null)
		{
			return 0;
		}
		int n = 0;
		foreach (SushiPiece p in path.ToList())
		{
			if (p.Speed != speed && Track.Replace(p, p.WithSpeed(speed)))
			{
				n++;
			}
		}
		return n;
	}

	/// <summary>Convenience: a closed rectangular loop with corners at (x0, y0) and (x1, y1), clockwise or not.</summary>
	public static SushiTrack Rectangle(int x0, int y0, int x1, int y1, bool clockwise, SushiSide side, SushiSpeed speed = SushiSpeed.Slow)
	{
		if (x1 <= x0 || y1 <= y0)
		{
			throw new ArgumentException("rectangle needs at least 2x2 tiles");
		}
		SushiDraft d = new SushiDraft();
		// walk the perimeter; each side drawn as a stroke, the corners join automatically
		SushiTile[] corners = clockwise
			? new[] { new SushiTile(x0, y0), new SushiTile(x0, y1), new SushiTile(x1, y1), new SushiTile(x1, y0) }
			: new[] { new SushiTile(x0, y0), new SushiTile(x1, y0), new SushiTile(x1, y1), new SushiTile(x0, y1) };
		for (int i = 0; i < 4; i++)
		{
			SushiTile a = corners[i];
			SushiTile b = corners[(i + 1) % 4];
			SushiDirs.TryFromDelta(b.X - a.X, b.Y - a.Y, out SushiDir dir);
			int count = SushiTile.Manhattan(a, b) + 1;
			d.Lay(a, dir, count, side, speed);
		}
		return d.Track;
	}
}
