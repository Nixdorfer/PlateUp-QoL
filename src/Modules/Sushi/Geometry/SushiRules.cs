using System;
using System.Collections.Generic;
using System.Linq;

namespace PlateUpQoL.Sushi.Geometry;

public enum SushiProblemCode
{
	/// <summary>A piece turns back on itself.</summary>
	InvalidPiece,
	/// <summary>Two pieces share a quarter of a tile (crossing lanes, or lanes on top of each other).</summary>
	Overlap,
	/// <summary>More pieces in one tile than <see cref="SushiRuleOptions.MaxPiecesPerTile" />.</summary>
	TooManyInTile,
	/// <summary>Two parallel lanes in one tile run the same way (they must run opposite).</summary>
	SameDirection,
	/// <summary>A lane ends without joining another (the loop is not closed).</summary>
	Gap,
	/// <summary>A lane splits in two or two lanes merge.</summary>
	Branch,
	/// <summary>A loop mixes slow and fast pieces.</summary>
	MixedSpeed,
	/// <summary>Outside the restaurant lot.</summary>
	OutsideLot,
	/// <summary>On an outdoor tile.</summary>
	Outdoor,
	/// <summary>On the customers' way from the street to the door.</summary>
	StreetPath,
	/// <summary>On the tile inside or in front of the entrance.</summary>
	Entrance,
	/// <summary>An appliance stands on the tile.</summary>
	Occupied,
	/// <summary>Crosses the entrance.</summary>
	FrontDoor,
	/// <summary>Crosses a wall.</summary>
	Wall,
	/// <summary>Floor that could be walked to from the door no longer can.</summary>
	Enclosed,
	/// <summary>An appliance that could be reached can no longer be.</summary>
	ApplianceCutOff
}

public sealed class SushiProblem
{
	public SushiProblemCode Code;

	public SushiTile Tile;

	/// <summary>All tiles concerned (at least <see cref="Tile" />).</summary>
	public List<SushiTile> Tiles = new List<SushiTile>();

	public string Detail = "";

	/// <summary>L10n key of the reason, e.g. <c>sushi.why.gap</c>.</summary>
	public string Key => KeyOf(Code);

	public static string KeyOf(SushiProblemCode code)
	{
		string n = code.ToString();
		return "sushi.why." + char.ToLowerInvariant(n[0]) + n.Substring(1);
	}

	public override string ToString() => Code + " at " + Tile + (Tiles.Count > 1 ? " (+" + (Tiles.Count - 1) + ")" : "") + (Detail.Length > 0 ? ": " + Detail : "");
}

/// <summary>Switches for the rules (the design's defaults; easy to change in one place).</summary>
public sealed class SushiRuleOptions
{
	/// <summary>P1: one speed per loop.</summary>
	public bool AllowMixedSpeed;

	/// <summary>Belts only on indoor tiles.</summary>
	public bool RequireIndoor = true;

	public int MaxPiecesPerTile = 2;

	/// <summary>Floor reachable from the door before must stay reachable.</summary>
	public bool CheckReachability = true;

	/// <summary>Appliances reachable before must stay reachable (from a walkable neighbour, across doors / hatches too).</summary>
	public bool CheckAppliances = true;

	public static SushiRuleOptions Default => new SushiRuleOptions();
}

/// <summary>
/// Belt prices per tile (per piece, whatever its shape: a corner costs the same as a straight). A new piece costs the
/// price of its speed; re-speeding costs or refunds the difference (U5: upgrade a whole loop to fast, downgrade back
/// = full refund of the upgrade). Removing is free and refunds nothing (design Q6).
/// </summary>
public sealed class SushiPrices
{
	public int Slow = 10;

	public int Fast = 20;

	/// <summary>Fast to slow gives back the price difference (U5: downgrade = full refund).</summary>
	public bool RefundDowngrade = true;

	/// <summary>Removing a piece gives back its price (design Q6: off).</summary>
	public bool RefundRemoval = false;

	public int PerTile(SushiSpeed s) => s == SushiSpeed.Fast ? Fast : Slow;

	public static SushiPrices Default => new SushiPrices();
}

/// <summary>Result of <see cref="SushiRules.Quote" />: coins to take and coins to give back (both >= 0).</summary>
public readonly struct SushiQuote
{
	public readonly int Charge;

	public readonly int Refund;

	public SushiQuote(int charge, int refund)
	{
		Charge = charge;
		Refund = refund;
	}

	/// <summary>Signed balance: &gt; 0 = the player pays, &lt; 0 = the player gets coins back.</summary>
	public int Net => Charge - Refund;

	public override string ToString() => Refund == 0 ? Charge.ToString(System.Globalization.CultureInfo.InvariantCulture) : "+" + Charge.ToString(System.Globalization.CultureInfo.InvariantCulture) + "/-" + Refund.ToString(System.Globalization.CultureInfo.InvariantCulture);
}

public sealed class SushiValidation
{
	public readonly List<SushiProblem> Problems = new List<SushiProblem>();

	/// <summary>Ordinary doors a belt passes through: applying the track turns them into hatches (half walls).</summary>
	public readonly List<SushiEdge> DoorsToHatch = new List<SushiEdge>();

	public SushiTopology Topology;

	public bool Ok => Problems.Count == 0;

	public SushiProblem First => Problems.Count > 0 ? Problems[0] : null;

	public bool Has(SushiProblemCode code) => Problems.Any(p => p.Code == code);

	public override string ToString() => Ok ? "ok (" + Topology?.Loops.Count + " loops, " + DoorsToHatch.Count + " doors->hatch)" : string.Join("; ", Problems.Select(p => p.ToString()));
}

/// <summary>Validation and pricing of a belt layout. Pure; the editor greys "apply" while <see cref="SushiValidation.Ok" /> is false.</summary>
public static class SushiRules
{
	public static SushiValidation Validate(SushiTrack track, SushiSite site, SushiRuleOptions options = null)
	{
		options = options ?? SushiRuleOptions.Default;
		SushiValidation v = new SushiValidation();
		List<SushiPiece> pieces = track.Pieces;
		v.Topology = SushiTopology.Build(pieces);
		foreach (SushiPiece p in pieces.Where(p => !p.IsValid))
		{
			Add(v, SushiProblemCode.InvalidPiece, p.Tile, p.ToString());
		}
		// per-tile geometry
		HashSet<SushiTile> branchTiles = new HashSet<SushiTile>(v.Topology.Branches.SelectMany(b => new[] { b.Tile, b.Tile.Step(b.Heading.Opposite()) }));
		foreach (SushiTile t in track.Tiles.OrderBy(t => t))
		{
			List<SushiPiece> here = track.In(t).Where(p => p.IsValid).ToList();
			if (here.Count > options.MaxPiecesPerTile)
			{
				Add(v, SushiProblemCode.TooManyInTile, t, here.Count + " pieces");
			}
			for (int i = 0; i < here.Count; i++)
			{
				for (int j = i + 1; j < here.Count; j++)
				{
					SushiPiece a = here[i];
					SushiPiece b = here[j];
					if ((a.Quarters & b.Quarters) != 0)
					{
						if (!branchTiles.Contains(t))
						{
							Add(v, SushiProblemCode.Overlap, t, a + " / " + b);
						}
					}
					else if (Parallel(a, b) && SameWay(a, b))
					{
						Add(v, SushiProblemCode.SameDirection, t, a + " / " + b);
					}
				}
			}
		}
		foreach (SushiPort b in v.Topology.Branches)
		{
			Add(v, SushiProblemCode.Branch, b.Tile, b.ToString());
		}
		foreach (SushiPort g in v.Topology.OpenExits)
		{
			// report the tile the lane ends in
			Add(v, SushiProblemCode.Gap, g.Tile.Step(g.Heading.Opposite()), "lane ends towards " + g);
		}
		foreach (SushiPort g in v.Topology.OpenEntries)
		{
			Add(v, SushiProblemCode.Gap, g.Tile, "lane starts at " + g);
		}
		if (!options.AllowMixedSpeed)
		{
			foreach (SushiLoop loop in v.Topology.Loops.Where(l => l.MixedSpeed))
			{
				Add(v, SushiProblemCode.MixedSpeed, loop.Anchor.Tile, loop.Pieces.Count(p => p.Speed == SushiSpeed.Fast) + " fast / " + loop.Pieces.Count(p => p.Speed == SushiSpeed.Slow) + " slow");
			}
		}
		// the site
		if (site != null)
		{
			CheckSite(v, track, site, options);
		}
		return v;
	}

	private static void CheckSite(SushiValidation v, SushiTrack track, SushiSite site, SushiRuleOptions options)
	{
		foreach (SushiTile t in track.Tiles.OrderBy(t => t))
		{
			if (!site.TryGet(t, out SushiSiteTile info))
			{
				Add(v, SushiProblemCode.OutsideLot, t);
				continue;
			}
			if (options.RequireIndoor && !info.Indoor)
			{
				Add(v, SushiProblemCode.Outdoor, t);
			}
			if (site.StreetPath.Contains(t))
			{
				Add(v, SushiProblemCode.StreetPath, t);
			}
			if (t == site.EntranceInside || t == site.EntranceOutside)
			{
				Add(v, SushiProblemCode.Entrance, t);
			}
			if (info.Occupied)
			{
				Add(v, SushiProblemCode.Occupied, t);
			}
		}
		// edges crossed by connected lanes
		HashSet<SushiPort> entries = new HashSet<SushiPort>(track.Pieces.Select(p => p.EntryPort));
		HashSet<SushiEdge> doors = new HashSet<SushiEdge>();
		foreach (SushiPiece p in track.Pieces.Where(p => p.IsValid))
		{
			if (!entries.Contains(p.ExitPort))
			{
				continue;
			}
			SushiEdgeKind k = site.Edge(p.Tile, p.Next);
			switch (k)
			{
			case SushiEdgeKind.FrontDoor:
				Add(v, SushiProblemCode.FrontDoor, p.Tile, "to " + p.Next);
				break;
			case SushiEdgeKind.Wall:
				Add(v, SushiProblemCode.Wall, p.Tile, "to " + p.Next);
				break;
			case SushiEdgeKind.Door:
				doors.Add(new SushiEdge(p.Tile, p.Next));
				break;
			}
		}
		v.DoorsToHatch.AddRange(doors.OrderBy(e => e.A).ThenBy(e => e.B));
		if (site.EntranceInside == null || (!options.CheckReachability && !options.CheckAppliances))
		{
			return;
		}
		HashSet<SushiTile> before = site.Reachable(null, null);
		HashSet<SushiTile> after = site.Reachable(track.Occupies, v.DoorsToHatch);
		if (options.CheckReachability)
		{
			List<SushiTile> lost = before.Where(t => !track.Occupies(t) && !after.Contains(t)).OrderBy(t => t).ToList();
			if (lost.Count > 0)
			{
				SushiProblem pr = Add(v, SushiProblemCode.Enclosed, lost[0], lost.Count + " tiles");
				pr.Tiles.Clear();
				pr.Tiles.AddRange(lost);
			}
		}
		if (options.CheckAppliances)
		{
			HashSet<SushiEdge> hatched = new HashSet<SushiEdge>(v.DoorsToHatch);
			List<SushiTile> cut = new List<SushiTile>();
			foreach (SushiTile t in site.Tiles.Where(site.Occupied).OrderBy(t => t))
			{
				if (track.Occupies(t))
				{
					continue;
				}
				if (Accessible(site, t, before, null) && !Accessible(site, t, after, hatched))
				{
					cut.Add(t);
				}
			}
			if (cut.Count > 0)
			{
				SushiProblem pr = Add(v, SushiProblemCode.ApplianceCutOff, cut[0], cut.Count + " appliances");
				pr.Tiles.Clear();
				pr.Tiles.AddRange(cut);
			}
		}
	}

	private static bool Accessible(SushiSite site, SushiTile appliance, HashSet<SushiTile> walk, HashSet<SushiEdge> hatched)
	{
		foreach (SushiDir d in SushiDirs.All)
		{
			SushiTile n = appliance.Step(d);
			if (walk.Contains(n) && SushiSite.Reaching(site.Edge(n, appliance)))
			{
				return true;
			}
		}
		return false;
	}

	/// <summary>Straights on one axis, or turns around the same corner.</summary>
	public static bool Parallel(SushiPiece a, SushiPiece b)
	{
		if (!a.IsTurn && !b.IsTurn)
		{
			return a.In.Vertical() == b.In.Vertical();
		}
		if (a.IsTurn && b.IsTurn)
		{
			return a.CornerLocal.Approximately(b.CornerLocal);
		}
		return false;
	}

	/// <summary>Parallel pieces run the same way (same heading; for turns the same rotation sense).</summary>
	public static bool SameWay(SushiPiece a, SushiPiece b)
	{
		if (!a.IsTurn)
		{
			return a.In == b.In;
		}
		return (a.Out == a.In.Right()) == (b.Out == b.In.Right());
	}

	private static SushiProblem Add(SushiValidation v, SushiProblemCode code, SushiTile tile, string detail = "")
	{
		SushiProblem p = new SushiProblem { Code = code, Tile = tile, Detail = detail };
		p.Tiles.Add(tile);
		v.Problems.Add(p);
		return p;
	}

	/// <summary>
	/// Price of going from <paramref name="before" /> to <paramref name="after" />, per piece (= per tile lane): a piece
	/// whose shape is new costs the tile price of its speed; a piece that only changed speed costs the difference when
	/// faster and refunds it when slower (<see cref="SushiPrices.RefundDowngrade" />); a removed piece refunds its price
	/// only with <see cref="SushiPrices.RefundRemoval" />. Unchanged pieces are free.
	/// </summary>
	public static SushiQuote Quote(SushiTrack before, SushiTrack after, SushiPrices prices = null)
	{
		prices = prices ?? SushiPrices.Default;
		int charge = 0;
		int refund = 0;
		// shape (speed normalised to slow) -> old speed
		Dictionary<SushiPiece, SushiSpeed> old = new Dictionary<SushiPiece, SushiSpeed>();
		foreach (SushiPiece p in before?.Pieces ?? new List<SushiPiece>())
		{
			old[p.WithSpeed(SushiSpeed.Slow)] = p.Speed;
		}
		HashSet<SushiPiece> kept = new HashSet<SushiPiece>();
		foreach (SushiPiece p in after?.Pieces ?? new List<SushiPiece>())
		{
			SushiPiece shape = p.WithSpeed(SushiSpeed.Slow);
			if (!old.TryGetValue(shape, out SushiSpeed was))
			{
				charge += prices.PerTile(p.Speed);
				continue;
			}
			kept.Add(shape);
			int diff = prices.PerTile(p.Speed) - prices.PerTile(was);
			if (diff > 0)
			{
				charge += diff;
			}
			else if (diff < 0 && prices.RefundDowngrade)
			{
				refund -= diff;
			}
		}
		if (prices.RefundRemoval)
		{
			foreach (KeyValuePair<SushiPiece, SushiSpeed> kv in old)
			{
				if (!kept.Contains(kv.Key))
				{
					refund += prices.PerTile(kv.Value);
				}
			}
		}
		return new SushiQuote(charge, refund);
	}
}
