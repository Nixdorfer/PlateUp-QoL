using System;
using System.Collections.Generic;

namespace PlateUpQoL.Sushi.Geometry;

/// <summary>What stands on the edge between two tiles, as far as belts and walking are concerned.</summary>
public enum SushiEdgeKind : byte
{
	/// <summary>No wall (same room, or plain outdoor ground).</summary>
	Open,
	Wall,
	/// <summary>Half wall / serving hatch: belts pass, people do not.</summary>
	Hatch,
	/// <summary>Any ordinary door: walkable; a belt through it turns it into a hatch.</summary>
	Door,
	/// <summary>The restaurant entrance: never crossed by a belt.</summary>
	FrontDoor
}

public struct SushiSiteTile
{
	public bool Indoor;

	public int Room;

	/// <summary>An appliance (or anything else that is not ours) stands here.</summary>
	public bool Occupied;
}

/// <summary>
/// The restaurant as the belt rules see it: lot tiles (indoor / room / occupied), explicit edges, the entrance and the
/// customers' street path. Built by the game adapter (SushiSiteReader) or by hand in tests. Edges without an explicit
/// kind: Open inside one room or between two outdoor tiles, Wall otherwise (like the game's own layout rules).
/// </summary>
public sealed class SushiSite
{
	private readonly Dictionary<SushiTile, SushiSiteTile> _tiles = new Dictionary<SushiTile, SushiSiteTile>();

	private readonly Dictionary<SushiEdge, SushiEdgeKind> _edges = new Dictionary<SushiEdge, SushiEdgeKind>();

	public readonly HashSet<SushiTile> StreetPath = new HashSet<SushiTile>();

	/// <summary>Indoor tile of the front door.</summary>
	public SushiTile? EntranceInside;

	/// <summary>Outdoor tile in front of the front door.</summary>
	public SushiTile? EntranceOutside;

	public IEnumerable<SushiTile> Tiles => _tiles.Keys;

	public int TileCount => _tiles.Count;

	/// <summary>The explicitly set edges (WP16: the site snapshot a client's belt editor gets from the host).</summary>
	public IEnumerable<KeyValuePair<SushiEdge, SushiEdgeKind>> ExplicitEdges => _edges;

	public void SetTile(SushiTile t, bool indoor, int room, bool occupied = false)
	{
		_tiles[t] = new SushiSiteTile { Indoor = indoor, Room = room, Occupied = occupied };
	}

	public void SetOccupied(SushiTile t, bool occupied)
	{
		if (_tiles.TryGetValue(t, out SushiSiteTile s))
		{
			s.Occupied = occupied;
			_tiles[t] = s;
		}
	}

	public void SetEdge(SushiTile a, SushiTile b, SushiEdgeKind kind)
	{
		if (SushiTile.Manhattan(a, b) != 1)
		{
			throw new ArgumentException("not adjacent: " + a + " " + b);
		}
		_edges[new SushiEdge(a, b)] = kind;
	}

	public void SetEntrance(SushiTile inside, SushiTile outside)
	{
		EntranceInside = inside;
		EntranceOutside = outside;
		SetEdge(inside, outside, SushiEdgeKind.FrontDoor);
	}

	public bool Contains(SushiTile t) => _tiles.ContainsKey(t);

	public bool TryGet(SushiTile t, out SushiSiteTile info) => _tiles.TryGetValue(t, out info);

	public bool Indoor(SushiTile t) => _tiles.TryGetValue(t, out SushiSiteTile s) && s.Indoor;

	public bool Occupied(SushiTile t) => _tiles.TryGetValue(t, out SushiSiteTile s) && s.Occupied;

	public SushiEdgeKind Edge(SushiTile a, SushiTile b)
	{
		if (_edges.TryGetValue(new SushiEdge(a, b), out SushiEdgeKind k))
		{
			return k;
		}
		if (!_tiles.TryGetValue(a, out SushiSiteTile ta) || !_tiles.TryGetValue(b, out SushiSiteTile tb))
		{
			return SushiEdgeKind.Wall;
		}
		if (ta.Indoor != tb.Indoor)
		{
			return SushiEdgeKind.Wall;
		}
		if (!ta.Indoor)
		{
			return SushiEdgeKind.Open;
		}
		return ta.Room == tb.Room ? SushiEdgeKind.Open : SushiEdgeKind.Wall;
	}

	public static bool Walkable(SushiEdgeKind k) => k == SushiEdgeKind.Open || k == SushiEdgeKind.Door || k == SushiEdgeKind.FrontDoor;

	/// <summary>A player can reach an appliance across it (vanilla IsReaching: doors and hatches).</summary>
	public static bool Reaching(SushiEdgeKind k) => k != SushiEdgeKind.Wall;

	/// <summary>
	/// Indoor tiles people can walk to from the entrance. <paramref name="blocked" /> tiles (belts) are not entered,
	/// occupied tiles never are; <paramref name="hatched" /> doors count as hatches (not walkable).
	/// Empty when the site has no entrance.
	/// </summary>
	public HashSet<SushiTile> Reachable(Func<SushiTile, bool> blocked, ICollection<SushiEdge> hatched)
	{
		HashSet<SushiTile> seen = new HashSet<SushiTile>();
		if (EntranceInside == null)
		{
			return seen;
		}
		SushiTile start = EntranceInside.Value;
		if (!Indoor(start) || (blocked != null && blocked(start)))
		{
			return seen;
		}
		Queue<SushiTile> queue = new Queue<SushiTile>();
		queue.Enqueue(start);
		seen.Add(start);
		while (queue.Count > 0)
		{
			SushiTile t = queue.Dequeue();
			foreach (SushiDir d in SushiDirs.All)
			{
				SushiTile n = t.Step(d);
				if (seen.Contains(n) || !_tiles.TryGetValue(n, out SushiSiteTile info) || !info.Indoor || info.Occupied || (blocked != null && blocked(n)))
				{
					continue;
				}
				SushiEdgeKind k = Edge(t, n);
				if (k == SushiEdgeKind.Door && hatched != null && hatched.Contains(new SushiEdge(t, n)))
				{
					k = SushiEdgeKind.Hatch;
				}
				if (!Walkable(k))
				{
					continue;
				}
				seen.Add(n);
				queue.Enqueue(n);
			}
		}
		return seen;
	}
}
