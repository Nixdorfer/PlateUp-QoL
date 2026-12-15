using System.Collections.Generic;
using System.Linq;

namespace PlateUpQoL.Sushi.Geometry;

/// <summary>
/// The belt layout: a set of lane pieces (the single source of truth; loops are derived by <see cref="SushiTopology" />).
/// Pieces are stored per tile; a tile holds at most a few. Mutations do not validate (see <see cref="SushiRules" />).
/// </summary>
public sealed class SushiTrack
{
	private readonly Dictionary<SushiTile, List<SushiPiece>> _byTile = new Dictionary<SushiTile, List<SushiPiece>>();

	private int _count;

	public SushiTrack()
	{
	}

	public SushiTrack(IEnumerable<SushiPiece> pieces)
	{
		foreach (SushiPiece p in pieces)
		{
			Add(p);
		}
	}

	public int Count => _count;

	public IEnumerable<SushiTile> Tiles => _byTile.Keys;

	/// <summary>All pieces in a stable order (tile Y, X, then In / Out / Side / Speed).</summary>
	public List<SushiPiece> Pieces
	{
		get
		{
			List<SushiPiece> all = new List<SushiPiece>(_count);
			foreach (List<SushiPiece> l in _byTile.Values)
			{
				all.AddRange(l);
			}
			all.Sort();
			return all;
		}
	}

	private static readonly List<SushiPiece> Empty = new List<SushiPiece>();

	public IReadOnlyList<SushiPiece> In(SushiTile tile) => _byTile.TryGetValue(tile, out List<SushiPiece> l) ? l : Empty;

	public bool Occupies(SushiTile tile) => _byTile.ContainsKey(tile);

	/// <summary>The quarter of its tile a world point (x, z) lies in (east / north halves include the tile centre lines).</summary>
	public static SushiQuarter QuarterAt(SushiVec2 p)
	{
		SushiTile t = SushiTile.At(p);
		bool east = p.X >= t.X;
		bool north = p.Y >= t.Y;
		return east ? (north ? SushiQuarter.NE : SushiQuarter.SE) : (north ? SushiQuarter.NW : SushiQuarter.SW);
	}

	/// <summary>
	/// A lane runs over the quarter of the tile that holds <paramref name="p"/> (U9: the pointer meets the belt surface there, so
	/// the belt is what the player aims at; the other quarters of a one-lane tile are see-through).
	/// </summary>
	public bool CoversPoint(SushiVec2 p) => (QuartersIn(SushiTile.At(p)) & QuarterAt(p)) != 0;

	public SushiQuarter QuartersIn(SushiTile tile)
	{
		SushiQuarter q = SushiQuarter.None;
		foreach (SushiPiece p in In(tile))
		{
			q |= p.Quarters;
		}
		return q;
	}

	public void Add(SushiPiece p)
	{
		if (!_byTile.TryGetValue(p.Tile, out List<SushiPiece> l))
		{
			l = new List<SushiPiece>(2);
			_byTile[p.Tile] = l;
		}
		l.Add(p);
		_count++;
	}

	public bool Remove(SushiPiece p)
	{
		if (!_byTile.TryGetValue(p.Tile, out List<SushiPiece> l))
		{
			return false;
		}
		int i = l.FindIndex(x => x.Equals(p));
		if (i < 0)
		{
			return false;
		}
		l.RemoveAt(i);
		_count--;
		if (l.Count == 0)
		{
			_byTile.Remove(p.Tile);
		}
		return true;
	}

	/// <summary>Replaces a piece by another in the same tile (keeps the order of the tile list).</summary>
	public bool Replace(SushiPiece old, SushiPiece now)
	{
		if (old.Tile != now.Tile || !_byTile.TryGetValue(old.Tile, out List<SushiPiece> l))
		{
			return false;
		}
		int i = l.FindIndex(x => x.Equals(old));
		if (i < 0)
		{
			return false;
		}
		l[i] = now;
		return true;
	}

	public int RemoveTile(SushiTile tile)
	{
		if (!_byTile.TryGetValue(tile, out List<SushiPiece> l))
		{
			return 0;
		}
		int n = l.Count;
		_byTile.Remove(tile);
		_count -= n;
		return n;
	}

	public void Clear()
	{
		_byTile.Clear();
		_count = 0;
	}

	/// <summary>The piece covering a world point (by tile quarter), or null.</summary>
	public SushiPiece? PieceAt(SushiVec2 world)
	{
		SushiTile tile = SushiTile.At(world);
		SushiQuarter q = SushiShape.QuarterAt(tile, world);
		foreach (SushiPiece p in In(tile))
		{
			if ((p.Quarters & q) != 0)
			{
				return p;
			}
		}
		return null;
	}

	/// <summary>The piece in <paramref name="tile" /> whose lane passes nearest to <paramref name="world" />, or null.</summary>
	public SushiPiece? NearestIn(SushiTile tile, SushiVec2 world)
	{
		SushiPiece? best = null;
		float bestD = float.MaxValue;
		foreach (SushiPiece p in In(tile))
		{
			SushiShape.Project(p, world, out float d);
			if (d < bestD)
			{
				bestD = d;
				best = p;
			}
		}
		return best;
	}

	public SushiTrack Clone() => new SushiTrack(Pieces);

	/// <summary>Same pieces (order-independent, speed included).</summary>
	public bool SameAs(SushiTrack o)
	{
		if (o == null || o.Count != Count)
		{
			return false;
		}
		return Pieces.SequenceEqual(o.Pieces);
	}
}
