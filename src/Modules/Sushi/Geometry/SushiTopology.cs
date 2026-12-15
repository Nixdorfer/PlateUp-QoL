using System;
using System.Collections.Generic;
using System.Linq;

namespace PlateUpQoL.Sushi.Geometry;

/// <summary>
/// Connectivity of a track: the successor of a piece is the single piece entering through its exit port. Closed
/// cycles become <see cref="SushiLoop" />s; everything else is an open chain. Ports claimed by two pieces on either
/// side are branches (fork / merge), ports with nothing on the other side are gaps.
/// </summary>
public sealed class SushiTopology
{
	public readonly List<SushiLoop> Loops = new List<SushiLoop>();

	/// <summary>Open paths in travel order (pieces not in a loop).</summary>
	public readonly List<List<SushiPiece>> Chains = new List<List<SushiPiece>>();

	/// <summary>Exit ports nothing enters (the lane ends there).</summary>
	public readonly List<SushiPort> OpenExits = new List<SushiPort>();

	/// <summary>Entry ports nothing feeds (the lane starts there).</summary>
	public readonly List<SushiPort> OpenEntries = new List<SushiPort>();

	/// <summary>Ports entered by two or more pieces (fork) or fed by two or more pieces (merge).</summary>
	public readonly List<SushiPort> Branches = new List<SushiPort>();

	private readonly Dictionary<SushiPiece, int> _loopOf = new Dictionary<SushiPiece, int>();

	public bool AllClosed => Chains.Count == 0 && Branches.Count == 0;

	/// <summary>Index into <see cref="Loops" /> of the loop holding a piece, or -1.</summary>
	public int LoopOf(SushiPiece p) => _loopOf.TryGetValue(p, out int i) ? i : -1;

	public static SushiTopology Build(SushiTrack track) => Build(track.Pieces);

	public static SushiTopology Build(IEnumerable<SushiPiece> source)
	{
		SushiTopology topo = new SushiTopology();
		List<SushiPiece> pieces = source.Where(p => p.IsValid).Distinct().ToList();
		pieces.Sort();
		Dictionary<SushiPort, List<SushiPiece>> entering = new Dictionary<SushiPort, List<SushiPiece>>();
		Dictionary<SushiPort, List<SushiPiece>> feeding = new Dictionary<SushiPort, List<SushiPiece>>();
		foreach (SushiPiece p in pieces)
		{
			Bucket(entering, p.EntryPort).Add(p);
			Bucket(feeding, p.ExitPort).Add(p);
		}
		HashSet<SushiPort> branch = new HashSet<SushiPort>();
		foreach (KeyValuePair<SushiPort, List<SushiPiece>> kv in entering)
		{
			if (kv.Value.Count > 1)
			{
				branch.Add(kv.Key);
			}
			if (!feeding.ContainsKey(kv.Key))
			{
				topo.OpenEntries.Add(kv.Key);
			}
		}
		foreach (KeyValuePair<SushiPort, List<SushiPiece>> kv in feeding)
		{
			if (kv.Value.Count > 1)
			{
				branch.Add(kv.Key);
			}
			if (!entering.ContainsKey(kv.Key))
			{
				topo.OpenExits.Add(kv.Key);
			}
		}
		topo.Branches.AddRange(branch.OrderBy(b => b.Tile).ThenBy(b => b.Heading).ThenBy(b => b.Side));
		topo.OpenEntries.Sort((a, b) => a.Tile.CompareTo(b.Tile));
		topo.OpenExits.Sort((a, b) => a.Tile.CompareTo(b.Tile));
		SushiPiece? Succ(SushiPiece p)
		{
			SushiPort port = p.ExitPort;
			if (branch.Contains(port) || !entering.TryGetValue(port, out List<SushiPiece> l))
			{
				return null;
			}
			return l[0];
		}
		bool HasPred(SushiPiece p)
		{
			SushiPort port = p.EntryPort;
			return !branch.Contains(port) && feeding.ContainsKey(port);
		}
		HashSet<SushiPiece> used = new HashSet<SushiPiece>();
		// closed cycles: with unique successors / predecessors a walk either returns to its start or ends
		foreach (SushiPiece start in pieces)
		{
			if (used.Contains(start))
			{
				continue;
			}
			List<SushiPiece> path = new List<SushiPiece> { start };
			HashSet<SushiPiece> onPath = new HashSet<SushiPiece> { start };
			SushiPiece cur = start;
			bool closed = false;
			while (true)
			{
				SushiPiece? next = Succ(cur);
				if (next == null || used.Contains(next.Value))
				{
					break;
				}
				if (next.Value.Equals(start))
				{
					closed = true;
					break;
				}
				if (!onPath.Add(next.Value))
				{
					break;
				}
				path.Add(next.Value);
				cur = next.Value;
			}
			if (!closed)
			{
				continue;
			}
			int index = topo.Loops.Count;
			topo.Loops.Add(new SushiLoop(path));
			foreach (SushiPiece p in path)
			{
				used.Add(p);
				topo._loopOf[p] = index;
			}
		}
		// open chains: start where there is no unique predecessor
		foreach (SushiPiece start in pieces)
		{
			if (used.Contains(start) || HasPred(start) && !IsChainStartAfterUsed(start))
			{
				continue;
			}
			topo.Chains.Add(Walk(start));
		}
		// leftovers (rare: pieces whose predecessor chain could not be reached) as their own chains
		foreach (SushiPiece start in pieces)
		{
			if (!used.Contains(start))
			{
				topo.Chains.Add(Walk(start));
			}
		}
		return topo;

		bool IsChainStartAfterUsed(SushiPiece p)
		{
			// a predecessor that already belongs to a loop cannot continue into this piece
			SushiPort port = p.EntryPort;
			return feeding.TryGetValue(port, out List<SushiPiece> l) && l.All(used.Contains);
		}

		List<SushiPiece> Walk(SushiPiece first)
		{
			List<SushiPiece> chain = new List<SushiPiece>();
			SushiPiece? cur = first;
			while (cur != null && used.Add(cur.Value))
			{
				chain.Add(cur.Value);
				cur = Succ(cur.Value);
			}
			return chain;
		}
	}

	private static List<SushiPiece> Bucket(Dictionary<SushiPort, List<SushiPiece>> d, SushiPort k)
	{
		if (!d.TryGetValue(k, out List<SushiPiece> l))
		{
			l = new List<SushiPiece>(1);
			d[k] = l;
		}
		return l;
	}
}

/// <summary>Location on a loop: piece index and arc distance into that piece.</summary>
public readonly struct SushiLoopPoint
{
	public readonly int Index;

	public readonly float Offset;

	public SushiLoopPoint(int index, float offset)
	{
		Index = index;
		Offset = offset;
	}
}

/// <summary>
/// A closed loop in travel order. Arc-length parameterised (distance 0 = start of piece 0, the smallest piece); carriers
/// sit on <see cref="SlotCount" /> equally spaced slots that move by the loop phase.
/// </summary>
public sealed class SushiLoop
{
	/// <summary>
	/// Carrier slots per piece (U5: one food per tile lane, e.g. 8 tiles out + 8 back = at most 16). The count follows
	/// the pieces, not the arc length, so corner radii never add or lose capacity.
	/// </summary>
	public const int SlotsPerPiece = 1;

	public readonly List<SushiPiece> Pieces;

	/// <summary>Arc distance of each piece start.</summary>
	public readonly float[] Starts;

	public readonly float Length;

	public SushiLoop(List<SushiPiece> path)
	{
		if (path == null || path.Count == 0)
		{
			throw new ArgumentException("empty loop");
		}
		// canonical rotation: start at the smallest piece, so the same loop always gets the same distances
		int min = 0;
		for (int i = 1; i < path.Count; i++)
		{
			if (path[i].CompareTo(path[min]) < 0)
			{
				min = i;
			}
		}
		Pieces = new List<SushiPiece>(path.Count);
		for (int i = 0; i < path.Count; i++)
		{
			Pieces.Add(path[(min + i) % path.Count]);
		}
		Starts = new float[Pieces.Count];
		float acc = 0f;
		for (int i = 0; i < Pieces.Count; i++)
		{
			Starts[i] = acc;
			acc += Pieces[i].Length;
		}
		Length = acc;
	}

	/// <summary>Stable identity of the loop: its smallest piece (ignores speed).</summary>
	public SushiPiece Anchor => Pieces[0];

	public bool MixedSpeed => Pieces.Any(p => p.Speed != Pieces[0].Speed);

	/// <summary>The speed of the loop (of its first piece when mixed).</summary>
	public SushiSpeed Speed => Pieces[0].Speed;

	/// <summary>Number of tiles the loop touches.</summary>
	public int TileCount => Pieces.Select(p => p.Tile).Distinct().Count();

	public float Wrap(float distance)
	{
		if (Length <= 0f)
		{
			return 0f;
		}
		float d = distance % Length;
		return d < 0f ? d + Length : d;
	}

	public SushiLoopPoint Locate(float distance)
	{
		float d = Wrap(distance);
		int lo = 0;
		int hi = Starts.Length - 1;
		while (lo < hi)
		{
			int mid = (lo + hi + 1) >> 1;
			if (Starts[mid] <= d)
			{
				lo = mid;
			}
			else
			{
				hi = mid - 1;
			}
		}
		return new SushiLoopPoint(lo, d - Starts[lo]);
	}

	public SushiPose Sample(float distance)
	{
		SushiLoopPoint at = Locate(distance);
		return SushiShape.Sample(Pieces[at.Index], at.Offset);
	}

	/// <summary>The piece under a loop distance.</summary>
	public SushiPiece PieceAt(float distance) => Pieces[Locate(distance).Index];

	/// <summary>
	/// Number of carriers on the loop: <see cref="SlotsPerPiece" /> per piece (one per tile lane). They stay equally
	/// spaced along the arc (spacing = Length / SlotCount), so on a loop whose corners are shorter or longer than a
	/// tile a single piece can briefly hold 0 or 2 carriers while the total never exceeds the piece count.
	/// </summary>
	public int SlotCount() => Math.Max(1, Pieces.Count * SlotsPerPiece);

	/// <summary>Loop distance of slot <paramref name="slot" /> when the loop has moved by <paramref name="phase" />.</summary>
	public float SlotDistance(int slot, int slotCount, float phase) => Wrap(phase + slot * (Length / Math.Max(1, slotCount)));

	/// <summary>Nearest point of the loop to a world point: loop distance and squared distance.</summary>
	public float Project(SushiVec2 world, out float sqrDistance)
	{
		sqrDistance = float.MaxValue;
		float best = 0f;
		for (int i = 0; i < Pieces.Count; i++)
		{
			float s = SushiShape.Project(Pieces[i], world, out float d);
			if (d < sqrDistance)
			{
				sqrDistance = d;
				best = Starts[i] + s;
			}
		}
		return best;
	}

	/// <summary>Slots whose position is inside <paramref name="tile" /> at <paramref name="phase" />.</summary>
	public IEnumerable<int> SlotsIn(SushiTile tile, int slotCount, float phase)
	{
		for (int i = 0; i < slotCount; i++)
		{
			if (PieceAt(SlotDistance(i, slotCount, phase)).Tile == tile)
			{
				yield return i;
			}
		}
	}
}
