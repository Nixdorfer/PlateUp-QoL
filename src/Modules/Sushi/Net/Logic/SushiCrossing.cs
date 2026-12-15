using System.Collections.Generic;
using PlateUpQoL.Sushi.Geometry;

namespace PlateUpQoL.Sushi.Net.Logic;

/// <summary>
/// Edges between two tiles a lane runs across (pure, offline tested). WP16 uses them twice: the Builder guard (F8 must not put
/// a door or a wall on such an edge: <see cref="Allows"/>, key <see cref="Key"/>) and the hatches whose wall model is hidden
/// under the belt (the belt itself is the half wall there).
/// </summary>
public static class SushiCrossing
{
	/// <summary>Builder (UiText) key of the F8 refusal.</summary>
	public const string Key = "why.sushiCrossing";

	/// <summary>Every edge a lane of <paramref name="track"/> crosses (from a piece's tile to its next tile).</summary>
	public static HashSet<SushiEdge> Edges(SushiTrack track)
	{
		HashSet<SushiEdge> edges = new HashSet<SushiEdge>();
		if (track == null)
		{
			return edges;
		}
		foreach (SushiPiece p in track.Pieces)
		{
			edges.Add(new SushiEdge(p.Tile, p.Next));
		}
		return edges;
	}

	/// <summary>What may stand on a crossed edge: nothing (open floor) or a hatch. Walls and doors (any kind) may not.</summary>
	public static bool Allows(SushiEdgeKind kind) => kind == SushiEdgeKind.Open || kind == SushiEdgeKind.Hatch;

	/// <summary>
	/// The first crossed edge of <paramref name="track"/> whose kind in <paramref name="next"/> is not allowed, while it was allowed
	/// (or the same) in <paramref name="before"/>; null when none. Edges that were already bad before are not the editor's fault
	/// (e.g. a stale side file) and are left to the belt's own validation.
	/// </summary>
	public static SushiEdge? Violation(SushiTrack track, System.Func<SushiEdge, SushiEdgeKind> before, System.Func<SushiEdge, SushiEdgeKind> next)
	{
		foreach (SushiEdge e in Edges(track))
		{
			SushiEdgeKind now = next(e);
			if (!Allows(now) && (before == null || before(e) != now))
			{
				return e;
			}
		}
		return null;
	}
}
