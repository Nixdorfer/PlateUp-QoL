using System;
using System.Collections.Generic;
using System.Linq;

namespace PlateUpQoL.Sushi.Geometry;

/// <summary>
/// Pure checks of the belt geometry library, run by the offline tests (tests/Sushi) and again inside the game by the
/// in-game self-test (same code on the game's Mono runtime). <c>check(name, ok, detail)</c>.
/// </summary>
public static class SushiGeometryChecks
{
	private const float Eps = 1e-4f;

	private static readonly float Pi8 = (float)(Math.PI / 8.0);

	/// <summary>
	/// Builds a site from text rows, top row = highest Y, bottom row = Y 0, column = X. '.' outdoor, a lowercase letter
	/// an indoor room (a = 1, b = 2, ...), the uppercase letter the same room with an appliance on the tile.
	/// </summary>
	public static SushiSite SiteFromRows(params string[] rows)
	{
		SushiSite site = new SushiSite();
		for (int r = 0; r < rows.Length; r++)
		{
			int y = rows.Length - 1 - r;
			for (int x = 0; x < rows[r].Length; x++)
			{
				char c = rows[r][x];
				if (c == '.')
				{
					site.SetTile(new SushiTile(x, y), indoor: false, room: 0);
				}
				else if (char.IsLetter(c))
				{
					site.SetTile(new SushiTile(x, y), indoor: true, room: char.ToLowerInvariant(c) - 'a' + 1, occupied: char.IsUpper(c));
				}
			}
		}
		return site;
	}

	/// <summary>
	/// 10 x 8 lot: dining room a (x 1..7, y 1..6) with an appliance at (5, 4) and one at (2, 6), room b (x 8) behind a
	/// door at (7,3)|(8,3), entrance (3,1)|(3,0) with the street path below it.
	/// </summary>
	public static SushiSite Fixture()
	{
		SushiSite site = SiteFromRows(
			"..........", // y 7
			".aAaaaaab.", // y 6
			".aaaaaaab.", // y 5
			".aaaaAaab.", // y 4
			".aaaaaaab.", // y 3
			".aaaaaaab.", // y 2
			".aaaaaaab.", // y 1
			".........."); // y 0
		site.SetEntrance(new SushiTile(3, 1), new SushiTile(3, 0));
		site.StreetPath.Add(new SushiTile(3, 0));
		site.SetEdge(new SushiTile(7, 3), new SushiTile(8, 3), SushiEdgeKind.Door);
		return site;
	}

	public static void Run(Action<string, bool, string> check)
	{
		void Check(string name, bool ok, string detail = "") => check(name, ok, detail);
		Directions(Check);
		Pieces(Check);
		Shapes(Check);
		Loops(Check);
		Topology(Check);
		Drafting(Check);
		Codec(Check);
		Pricing(Check);
		SiteRules(Check);
	}

	private static bool Near(float a, float b, float eps = Eps) => Math.Abs(a - b) <= eps;

	private static bool Near(SushiVec2 a, SushiVec2 b, float eps = Eps) => a.Approximately(b, eps);

	private static void Directions(Action<string, bool, string> check)
	{
		check("dir.right-left-opposite", SushiDir.N.Right() == SushiDir.E && SushiDir.W.Right() == SushiDir.N && SushiDir.N.Left() == SushiDir.W && SushiDir.E.Opposite() == SushiDir.W, "");
		check("dir.perpendicular", SushiDir.N.Perpendicular(SushiDir.E) && !SushiDir.N.Perpendicular(SushiDir.S) && SushiDir.W.Perpendicular(SushiDir.S), "");
		check("dir.vectors", SushiDir.N.Vector().Equals(new SushiVec2(0, 1)) && SushiDir.E.Vector().Equals(new SushiVec2(1, 0)) && new SushiTile(2, 3).Step(SushiDir.S, 2) == new SushiTile(2, 1), "");
		check("dir.from-delta", SushiDirs.TryFromDelta(3, -1, out SushiDir a) && a == SushiDir.E && SushiDirs.TryFromDelta(-1, -4, out SushiDir b) && b == SushiDir.S && !SushiDirs.TryFromDelta(0, 0, out _), "");
		check("tile.at", SushiTile.At(new SushiVec2(0.49f, -0.49f)) == new SushiTile(0, 0) && SushiTile.At(new SushiVec2(0.51f, -0.51f)) == new SushiTile(1, -1) && SushiTile.At(new SushiVec2(-2.2f, 3.7f)) == new SushiTile(-2, 4), "");
		check("edge.normalised", new SushiEdge(new SushiTile(1, 0), new SushiTile(0, 0)).Equals(new SushiEdge(new SushiTile(0, 0), new SushiTile(1, 0))), "");
	}

	private static void Pieces(Action<string, bool, string> check)
	{
		SushiTile o = new SushiTile(0, 0);
		SushiPiece straight = new SushiPiece(o, SushiDir.N, SushiDir.N, SushiSide.Right);
		SushiPiece innerR = new SushiPiece(o, SushiDir.N, SushiDir.E, SushiSide.Right);
		SushiPiece outerR = new SushiPiece(o, SushiDir.N, SushiDir.W, SushiSide.Right);
		SushiPiece innerL = new SushiPiece(o, SushiDir.N, SushiDir.W, SushiSide.Left);
		SushiPiece outerL = new SushiPiece(o, SushiDir.N, SushiDir.E, SushiSide.Left);
		SushiPiece uturn = new SushiPiece(o, SushiDir.N, SushiDir.S, SushiSide.Right);
		check("piece.kinds", straight.Kind == SushiPieceKind.Straight && innerR.Kind == SushiPieceKind.Inner && outerR.Kind == SushiPieceKind.Outer && innerL.Kind == SushiPieceKind.Inner && outerL.Kind == SushiPieceKind.Outer && uturn.Kind == SushiPieceKind.Invalid, "");
		check("piece.lengths", Near(straight.Length, 1f) && Near(innerR.Length, Pi8) && Near(outerR.Length, 3f * Pi8) && uturn.Length == 0f, innerR.Length + " " + outerR.Length);
		check("piece.quarters.straight", straight.Quarters == (SushiQuarter.NE | SushiQuarter.SE) && new SushiPiece(o, SushiDir.N, SushiDir.N, SushiSide.Left).Quarters == (SushiQuarter.NW | SushiQuarter.SW) && new SushiPiece(o, SushiDir.E, SushiDir.E, SushiSide.Right).Quarters == (SushiQuarter.SE | SushiQuarter.SW), "");
		check("piece.quarters.turns", innerR.Quarters == SushiQuarter.SE && outerL.Quarters == (SushiQuarter.All & ~SushiQuarter.SE) && innerL.Quarters == SushiQuarter.SW && outerR.Quarters == (SushiQuarter.NE | SushiQuarter.SE | SushiQuarter.NW), "");
		SushiTrack one = new SushiTrack();
		one.Add(straight);
		check("track.covers-point (U9)", SushiTrack.QuarterAt(new SushiVec2(0.3f, 0.2f)) == SushiQuarter.NE && SushiTrack.QuarterAt(new SushiVec2(-0.3f, -0.2f)) == SushiQuarter.SW && SushiTrack.QuarterAt(new SushiVec2(2.3f, 0.6f)) == SushiQuarter.SE && one.CoversPoint(new SushiVec2(0.3f, -0.4f)) && one.CoversPoint(new SushiVec2(0.1f, 0.4f)) && !one.CoversPoint(new SushiVec2(-0.3f, 0.1f)) && !one.CoversPoint(new SushiVec2(1.3f, 0.1f)), "");
		check("piece.inner-outer-same-corner-disjoint", (new SushiPiece(o, SushiDir.N, SushiDir.E, SushiSide.Right).Quarters & new SushiPiece(o, SushiDir.W, SushiDir.S, SushiSide.Right).Quarters) == 0, "N->E inner + W->S outer around SE");
		check("piece.ports", innerR.ExitPort.Equals(new SushiPort(new SushiTile(1, 0), SushiDir.E, SushiSide.Right)) && innerR.EntryPort.Equals(new SushiPort(o, SushiDir.N, SushiSide.Right)), innerR.ExitPort.ToString());
		check("piece.points.straight", Near(SushiShape.Start(straight), new SushiVec2(0.25f, -0.5f)) && Near(SushiShape.End(straight), new SushiVec2(0.25f, 0.5f)), SushiShape.Start(straight) + " " + SushiShape.End(straight));
		check("piece.points.inner", Near(SushiShape.Start(innerR), new SushiVec2(0.25f, -0.5f)) && Near(SushiShape.End(innerR), new SushiVec2(0.5f, -0.25f)), SushiShape.End(innerR).ToString());
		check("piece.points.outer", Near(SushiShape.Start(outerR), new SushiVec2(0.25f, -0.5f)) && Near(SushiShape.End(outerR), new SushiVec2(-0.5f, 0.25f)), SushiShape.End(outerR).ToString());
		check("piece.side-from-press", SushiShape.SideAt(o, new SushiVec2(0.3f, 0.1f), SushiDir.N) == SushiSide.Right && SushiShape.SideAt(o, new SushiVec2(0.3f, 0.1f), SushiDir.S) == SushiSide.Left && SushiShape.SideAt(o, new SushiVec2(-0.2f, -0.3f), SushiDir.E) == SushiSide.Right && SushiShape.SideAt(o, new SushiVec2(-0.2f, 0.3f), SushiDir.E) == SushiSide.Left, "");
		check("piece.quarter-at", SushiShape.QuarterAt(o, new SushiVec2(0.2f, 0.2f)) == SushiQuarter.NE && SushiShape.QuarterAt(new SushiTile(3, 3), new SushiVec2(2.8f, 2.9f)) == SushiQuarter.SW, "");
	}

	/// <summary>Every valid piece: analytic samples agree with the port points, stay inside the tile and are arc-length parameterised.</summary>
	private static void Shapes(Action<string, bool, string> check)
	{
		int pieces = 0;
		string bad = "";
		foreach (SushiDir din in SushiDirs.All)
		{
			foreach (SushiDir dout in SushiDirs.All)
			{
				foreach (SushiSide side in new[] { SushiSide.Right, SushiSide.Left })
				{
					SushiPiece p = new SushiPiece(new SushiTile(3, -2), din, dout, side);
					if (!p.IsValid)
					{
						continue;
					}
					pieces++;
					SushiPose s0 = SushiShape.Sample(p, 0f);
					SushiPose s1 = SushiShape.Sample(p, p.Length);
					bool ends = Near(s0.Position, p.EntryPort.Point) && Near(s1.Position, p.ExitPort.Point);
					bool heads = Near(s0.Heading, din.Vector()) && Near(s1.Heading, dout.Vector());
					// arc length: the chord sum over fine steps equals Length
					float acc = 0f;
					SushiVec2 prev = s0.Position;
					bool inside = true;
					SushiQuarter covered = SushiQuarter.None;
					for (int i = 1; i <= 64; i++)
					{
						SushiPose q = SushiShape.Sample(p, p.Length * i / 64f);
						acc += SushiVec2.Distance(prev, q.Position);
						prev = q.Position;
						SushiVec2 local = q.Position - p.Tile.Centre;
						inside &= Math.Abs(local.X) <= 0.5f + Eps && Math.Abs(local.Y) <= 0.5f + Eps;
						if (i < 64 && i > 0)
						{
							covered |= SushiShape.QuarterAt(p.Tile, q.Position);
						}
					}
					bool length = Near(acc, p.Length, 2e-3f);
					bool quarters = (covered & ~p.Quarters) == 0;
					float sProj = SushiShape.Project(p, SushiShape.Sample(p, p.Length * 0.37f).Position, out float d2);
					bool project = Near(sProj, p.Length * 0.37f, 1e-3f) && d2 < 1e-6f;
					if (!(ends && heads && length && inside && quarters && project))
					{
						bad += p + " ends=" + ends + " heads=" + heads + " len=" + acc + " inside=" + inside + " quarters=" + covered + " proj=" + sProj + "; ";
					}
				}
			}
		}
		check("shape.all-pieces-consistent", pieces == 24 && bad.Length == 0, pieces + " pieces " + bad);
		SushiPiece inner = new SushiPiece(new SushiTile(0, 0), SushiDir.N, SushiDir.E, SushiSide.Right);
		SushiPose mid = SushiShape.Sample(inner, inner.Length / 2f);
		check("shape.inner-mid-45deg", Near(SushiVec2.Distance(mid.Position, new SushiVec2(0.5f, -0.5f)), 0.25f) && Near(mid.Heading.X, mid.Heading.Y) && Near(mid.YawDegrees, 45f, 1e-2f), mid.ToString());
		check("shape.side-invariant", SushiDirs.All.All(d => new[] { d.Left(), d, d.Right() }.All(o => new SushiPiece(new SushiTile(0, 0), d, o, SushiSide.Left).ExitPort.Side == SushiSide.Left)), "");
		check("shape.yaw", Near(new SushiPose(default, SushiDir.N.Vector()).YawDegrees, 0f) && Near(new SushiPose(default, SushiDir.E.Vector()).YawDegrees, 90f) && Near(Math.Abs(new SushiPose(default, SushiDir.S.Vector()).YawDegrees), 180f), "");
		check("shape.project-off-lane", Near(SushiShape.Project(new SushiPiece(new SushiTile(0, 0), SushiDir.E, SushiDir.E, SushiSide.Right), new SushiVec2(0.1f, 0.3f), out float dd), 0.6f) && Near(dd, 0.3025f), dd.ToString());
	}

	private static void Loops(Action<string, bool, string> check)
	{
		// clockwise on the right lane = inner corners, counter-clockwise on the right lane = outer corners
		SushiTrack cw = SushiDraft.Rectangle(0, 0, 2, 2, clockwise: true, SushiSide.Right);
		SushiTrack ccw = SushiDraft.Rectangle(0, 0, 2, 2, clockwise: false, SushiSide.Right);
		SushiTrack cwL = SushiDraft.Rectangle(0, 0, 2, 2, clockwise: true, SushiSide.Left);
		SushiTopology tcw = SushiTopology.Build(cw);
		SushiTopology tccw = SushiTopology.Build(ccw);
		check("loop.rect-cw-closed", tcw.Loops.Count == 1 && tcw.AllClosed && cw.Count == 8 && tcw.Loops[0].Pieces.Count(p => p.Kind == SushiPieceKind.Inner) == 4, cw.Count + " pieces, loops " + tcw.Loops.Count);
		check("loop.rect-cw-length", tcw.Loops.Count == 1 && Near(tcw.Loops[0].Length, 4f + 4f * Pi8, 1e-3f), tcw.Loops.Count > 0 ? tcw.Loops[0].Length.ToString() : "-");
		check("loop.rect-ccw-outer", tccw.Loops.Count == 1 && tccw.Loops[0].Pieces.Count(p => p.Kind == SushiPieceKind.Outer) == 4 && Near(tccw.Loops[0].Length, 4f + 12f * Pi8, 1e-3f), tccw.Loops.Count > 0 ? tccw.Loops[0].Length.ToString() : "-");
		check("loop.rect-cw-left-outer", SushiTopology.Build(cwL).Loops.Count == 1 && cwL.Pieces.Count(p => p.Kind == SushiPieceKind.Outer) == 4, "");
		check("loop.valid-no-site", SushiRules.Validate(cw, null).Ok && SushiRules.Validate(ccw, null).Ok, SushiRules.Validate(cw, null) + " / " + SushiRules.Validate(ccw, null));
		SushiLoop loop = tcw.Loops[0];
		bool continuous = true;
		for (int i = 0; i < loop.Pieces.Count; i++)
		{
			SushiPiece a = loop.Pieces[i];
			SushiPiece b = loop.Pieces[(i + 1) % loop.Pieces.Count];
			continuous &= Near(SushiShape.Sample(a, a.Length).Position, SushiShape.Sample(b, 0f).Position) && Near(SushiShape.Sample(a, a.Length).Heading, SushiShape.Sample(b, 0f).Heading);
		}
		check("loop.continuous", continuous, "");
		check("loop.sample-wraps", Near(loop.Sample(0.3f).Position, loop.Sample(0.3f + loop.Length).Position) && Near(loop.Sample(-0.2f).Position, loop.Sample(loop.Length - 0.2f).Position), "");
		check("loop.locate", loop.Locate(loop.Starts[3] + 0.01f).Index == 3 && Near(loop.Locate(loop.Starts[3] + 0.01f).Offset, 0.01f) && loop.Locate(0f).Index == 0, "");
		int slots = loop.SlotCount();
		int inTiles = cw.Tiles.Sum(t => loop.SlotsIn(t, slots, 0.37f).Count());
		check("loop.slots", slots == 8 && slots == loop.Pieces.Count && inTiles == slots && Near(loop.SlotDistance(1, slots, 0f) - loop.SlotDistance(0, slots, 0f), loop.Length / slots), "slots " + slots + " in tiles " + inTiles);
		// U5: one food per tile lane whatever the corners: 8 out + 8 back = 16, inner or outer corners alike
		int longOuter = SushiTopology.Build(SushiDraft.Rectangle(0, 0, 7, 1, clockwise: false, SushiSide.Right)).Loops[0].SlotCount();
		int longInner = SushiTopology.Build(SushiDraft.Rectangle(0, 0, 7, 1, clockwise: true, SushiSide.Right)).Loops[0].SlotCount();
		int tinyInner = SushiTopology.Build(SushiDraft.Rectangle(0, 0, 1, 1, clockwise: true, SushiSide.Right)).Loops[0].SlotCount();
		check("loop.slots-per-tile", longOuter == 16 && longInner == 16 && tinyInner == 4, longOuter + " / " + longInner + " / " + tinyInner);
		float proj = loop.Project(loop.Sample(2.2f).Position, out float d2);
		check("loop.project", Near(proj, 2.2f, 1e-3f) && d2 < 1e-6f, proj + " " + d2);
		// the same loop built in another order has the same anchor and distances
		SushiTrack reversedOrder = new SushiTrack(cw.Pieces.AsEnumerable().Reverse());
		SushiLoop again = SushiTopology.Build(reversedOrder).Loops[0];
		check("loop.canonical", again.Anchor.Equals(loop.Anchor) && again.Starts.SequenceEqual(loop.Starts), loop.Anchor.ToString());
		// two lanes in the same tiles, opposite ways: a CW and a CCW loop on the right lane share tiles without overlap
		SushiTrack both = new SushiTrack(cw.Pieces.Concat(ccw.Pieces));
		SushiValidation vb = SushiRules.Validate(both, null);
		check("loop.double-lane-ok", vb.Ok && vb.Topology.Loops.Count == 2, vb.ToString());
		// a long thin loop 2 tiles wide
		SushiTrack thin = SushiDraft.Rectangle(0, 0, 1, 5, clockwise: false, SushiSide.Right);
		SushiValidation vt = SushiRules.Validate(thin, null);
		check("loop.thin-2-wide", vt.Ok && vt.Topology.Loops.Count == 1, vt.ToString());
		// the tiny 2x2 clockwise right loop is a circle of 4 inner corners
		SushiTrack tiny = SushiDraft.Rectangle(0, 0, 1, 1, clockwise: true, SushiSide.Right);
		SushiTopology tt = SushiTopology.Build(tiny);
		check("loop.tiny-circle", tt.Loops.Count == 1 && tiny.Count == 4 && Near(tt.Loops[0].Length, 4f * Pi8, 1e-3f), tiny.Count + " pieces");
	}

	private static void Topology(Action<string, bool, string> check)
	{
		SushiTrack open = new SushiTrack(new[] { SushiPiece.Straight(0, 0, SushiDir.N, SushiSide.Right), SushiPiece.Straight(0, 1, SushiDir.N, SushiSide.Right) });
		SushiValidation vo = SushiRules.Validate(open, null);
		check("topo.open-chain-gaps", vo.Topology.Chains.Count == 1 && vo.Topology.Chains[0].Count == 2 && vo.Problems.Count(p => p.Code == SushiProblemCode.Gap) == 2 && vo.Topology.Loops.Count == 0, vo.ToString());
		SushiTrack mismatch = new SushiTrack(new[] { SushiPiece.Straight(0, 0, SushiDir.N, SushiSide.Right), SushiPiece.Straight(0, 1, SushiDir.N, SushiSide.Left) });
		check("topo.lane-change-is-gap", SushiRules.Validate(mismatch, null).Problems.Count(p => p.Code == SushiProblemCode.Gap) == 4, "S-shaped lane change");
		SushiTrack fork = SushiDraft.Rectangle(0, 0, 2, 2, clockwise: true, SushiSide.Right);
		fork.Add(new SushiPiece(new SushiTile(0, 1), SushiDir.N, SushiDir.W, SushiSide.Right));
		SushiValidation vf = SushiRules.Validate(fork, null);
		check("topo.fork-branch", vf.Has(SushiProblemCode.Branch) && !vf.Has(SushiProblemCode.Overlap), vf.ToString());
		SushiTrack cross = new SushiTrack(new[] { SushiPiece.Straight(0, 0, SushiDir.N, SushiSide.Right), SushiPiece.Straight(0, 0, SushiDir.E, SushiSide.Right) });
		check("topo.crossing-overlap", SushiRules.Validate(cross, null).Has(SushiProblemCode.Overlap), "");
		SushiTrack same = new SushiTrack(new[] { SushiPiece.Straight(0, 0, SushiDir.N, SushiSide.Right), SushiPiece.Straight(0, 0, SushiDir.N, SushiSide.Left) });
		SushiValidation vs = SushiRules.Validate(same, null);
		check("topo.parallel-same-way", vs.Has(SushiProblemCode.SameDirection) && !vs.Has(SushiProblemCode.Overlap), vs.ToString());
		SushiTrack anti = new SushiTrack(new[] { SushiPiece.Straight(0, 0, SushiDir.N, SushiSide.Right), SushiPiece.Straight(0, 0, SushiDir.S, SushiSide.Right) });
		SushiValidation va = SushiRules.Validate(anti, null);
		check("topo.antiparallel-allowed", !va.Has(SushiProblemCode.SameDirection) && !va.Has(SushiProblemCode.Overlap), va.ToString());
		SushiTrack arcsSame = new SushiTrack(new[] { new SushiPiece(new SushiTile(0, 0), SushiDir.N, SushiDir.E, SushiSide.Right), new SushiPiece(new SushiTile(0, 0), SushiDir.N, SushiDir.E, SushiSide.Left) });
		check("topo.concentric-same-way", SushiRules.Validate(arcsSame, null).Has(SushiProblemCode.SameDirection), "");
		SushiTrack three = new SushiTrack(new[] { new SushiPiece(new SushiTile(0, 0), SushiDir.N, SushiDir.E, SushiSide.Right), new SushiPiece(new SushiTile(0, 0), SushiDir.S, SushiDir.W, SushiSide.Right), new SushiPiece(new SushiTile(0, 0), SushiDir.S, SushiDir.E, SushiSide.Left) });
		check("topo.too-many-in-tile", SushiRules.Validate(three, null).Has(SushiProblemCode.TooManyInTile), SushiRules.Validate(three, null).ToString());
		SushiTrack mixed = SushiDraft.Rectangle(0, 0, 2, 2, clockwise: true, SushiSide.Right);
		SushiPiece one = mixed.Pieces[0];
		mixed.Replace(one, one.WithSpeed(SushiSpeed.Fast));
		check("topo.mixed-speed", SushiRules.Validate(mixed, null).Has(SushiProblemCode.MixedSpeed) && !SushiRules.Validate(mixed, null, new SushiRuleOptions { AllowMixedSpeed = true }).Has(SushiProblemCode.MixedSpeed), "");
		check("topo.invalid-piece", SushiRules.Validate(new SushiTrack(new[] { new SushiPiece(new SushiTile(0, 0), SushiDir.N, SushiDir.S, SushiSide.Right) }), null).Has(SushiProblemCode.InvalidPiece), "");
		check("topo.problem-key", SushiProblem.KeyOf(SushiProblemCode.ApplianceCutOff) == "sushi.why.applianceCutOff" && SushiProblem.KeyOf(SushiProblemCode.Gap) == "sushi.why.gap", "");
	}

	private static void Drafting(Action<string, bool, string> check)
	{
		// N stroke pressed on the east half: right lane
		SushiDraft d = new SushiDraft();
		SushiEdit e1 = d.Stroke(new SushiVec2(0.3f, 0f), new SushiVec2(0.2f, 3f), SushiSpeed.Slow);
		check("draft.stroke-straights", e1.Added.Count == 4 && d.Track.Pieces.All(p => p.In == SushiDir.N && !p.IsTurn && p.Side == SushiSide.Right), e1.ToString());
		// E stroke from the last tile, pressed on the north half (= left of E): joins and takes the right lane
		SushiEdit e2 = d.Stroke(new SushiVec2(0f, 3.4f), new SushiVec2(3f, 3.1f), SushiSpeed.Slow);
		SushiPiece corner = d.Track.In(new SushiTile(0, 3)).Single();
		check("draft.auto-corner", e2.JoinedStart && corner.In == SushiDir.N && corner.Out == SushiDir.E && corner.Kind == SushiPieceKind.Inner && d.Track.In(new SushiTile(3, 3)).Single().Side == SushiSide.Right, corner + " " + e2);
		// S stroke starting one tile after the corner tile (3,3): (3,3) turns
		d.Stroke(new SushiVec2(3.2f, 2f), new SushiVec2(3.2f, 0f), SushiSpeed.Slow);
		check("draft.corner-from-next-tile", d.Track.In(new SushiTile(3, 3)).Single().Out == SushiDir.S, d.Track.In(new SushiTile(3, 3)).Single().ToString());
		// W stroke closing the loop: ends in (0,0) where the first lane starts
		SushiEdit e4 = d.Stroke(new SushiVec2(3f, 0f), new SushiVec2(0f, 0f), SushiSpeed.Slow);
		SushiValidation v = SushiRules.Validate(d.Track, null);
		check("draft.closed-loop", e4.JoinedStart && e4.JoinedEnd && v.Ok && v.Topology.Loops.Count == 1 && v.Topology.Loops[0].TileCount == 12, v + " " + e4);
		// redraw one side with the fast tool: replaced, then the whole loop becomes fast
		int before = d.Track.Count;
		d.Stroke(new SushiVec2(2f, 0f), new SushiVec2(1f, 0f), SushiSpeed.Fast);
		check("draft.redraw-replaces", d.Track.Count == before && d.Track.In(new SushiTile(1, 0)).Single().Speed == SushiSpeed.Fast && SushiRules.Validate(d.Track, null).Has(SushiProblemCode.MixedSpeed), d.Track.Count + " vs " + before);
		int changed = d.SetSpeedOfPath(d.Track.In(new SushiTile(1, 0)).Single(), SushiSpeed.Fast);
		check("draft.loop-speed", changed == 10 && SushiRules.Validate(d.Track, null).Ok && d.Track.Pieces.All(p => p.Speed == SushiSpeed.Fast), changed + " changed");
		// right-click removes the piece under the pointer
		SushiPiece? removed = d.RemoveAt(new SushiVec2(1.1f, 2.6f));
		SushiValidation vr = SushiRules.Validate(d.Track, null);
		check("draft.remove-at", removed != null && removed.Value.Tile == new SushiTile(1, 3) && vr.Has(SushiProblemCode.Gap) && vr.Topology.Loops.Count == 0, removed?.ToString() ?? "null");
		check("draft.remove-at-empty-quarter", d.RemoveAt(new SushiVec2(1.1f, 3.3f)) == null, "north half of (1,3) is empty now");
		// re-drawing the gap closes the loop again
		d.Lay(new SushiTile(1, 3), SushiDir.E, 1, SushiSide.Left, SushiSpeed.Fast);
		SushiValidation vg = SushiRules.Validate(d.Track, null);
		check("draft.refill-gap", vg.Ok && d.Track.In(new SushiTile(1, 3)).Single().Side == SushiSide.Right, vg.ToString());
		// reverse redraw of a side: replaces the lane (now it runs the other way = gaps)
		SushiDraft r = new SushiDraft(SushiDraft.Rectangle(0, 0, 3, 3, clockwise: true, SushiSide.Right));
		SushiEdit rev = r.Lay(new SushiTile(2, 3), SushiDir.W, 2, SushiSide.Left, SushiSpeed.Slow);
		check("draft.reverse-replaces", rev.Removed.Count == 2 && rev.Added.Count == 2 && SushiRules.Validate(r.Track, null).Has(SushiProblemCode.Gap), rev.ToString());
		// a tap without movement does nothing; a short drag inside one tile lays one piece
		SushiDraft t = new SushiDraft();
		check("draft.tap-nothing", !t.Stroke(new SushiVec2(0f, 0f), new SushiVec2(0.05f, 0f), SushiSpeed.Slow).Changed && t.Track.Count == 0, "");
		check("draft.short-drag", t.Stroke(new SushiVec2(-0.2f, 0.2f), new SushiVec2(0.2f, 0.2f), SushiSpeed.Slow).Added.Count == 1 && t.Track.Pieces[0].In == SushiDir.E && t.Track.Pieces[0].Side == SushiSide.Left, t.Track.Count > 0 ? t.Track.Pieces[0].ToString() : "none");
		// counter-clockwise drawing on the right lane gives outer corners
		SushiDraft c = new SushiDraft();
		c.Stroke(new SushiVec2(0f, -0.2f), new SushiVec2(2f, 0f), SushiSpeed.Slow);
		c.Stroke(new SushiVec2(2.2f, 0f), new SushiVec2(2f, 2f), SushiSpeed.Slow);
		c.Stroke(new SushiVec2(2f, 2.2f), new SushiVec2(0f, 2f), SushiSpeed.Slow);
		c.Stroke(new SushiVec2(-0.2f, 2f), new SushiVec2(0f, 0f), SushiSpeed.Slow);
		SushiValidation vc = SushiRules.Validate(c.Track, null);
		check("draft.ccw-outer-corners", vc.Ok && c.Track.Pieces.Count(p => p.Kind == SushiPieceKind.Outer) == 4, vc.ToString());
		check("draft.remove-tiles", c.RemoveTiles(new[] { new SushiTile(1, 0), new SushiTile(1, 0), new SushiTile(2, 0) }) == 2 && c.Track.Count == 6, c.Track.Count.ToString());
	}

	private static void Codec(Action<string, bool, string> check)
	{
		SushiTrack t = SushiDraft.Rectangle(-3, -2, 0, 1, clockwise: false, SushiSide.Left, SushiSpeed.Fast);
		t.Add(SushiPiece.Straight(5, 5, SushiDir.W, SushiSide.Right));
		string s = SushiCodec.Encode(t);
		check("codec.roundtrip", SushiCodec.TryDecode(s, out SushiTrack back, out string err) && back.SameAs(t) && SushiCodec.Encode(back) == s, err ?? s);
		check("codec.order-independent", SushiCodec.Encode(new SushiTrack(t.Pieces.AsEnumerable().Reverse())) == s, "");
		check("codec.format", s.StartsWith("SU1:") && s.Contains("5,5,WW,r") && s.Contains(",L"), s);
		check("codec.empty", SushiCodec.Encode(new SushiTrack()) == "SU1:" && SushiCodec.TryDecode("SU1:", out SushiTrack e, out _) && e.Count == 0, "");
		string[] junk = { null, "", "SU2:0,0,NN,r", "SU1:0,0,NN", "SU1:0,0,NX,r", "SU1:a,0,NN,r", "SU1:0,0,NS,r", "SU1:0,0,NN,q", "SU1:0,0,NN,r;0,0,NN,r", "SU1:0,0,NN,r;" };
		check("codec.rejects-junk", junk.All(j => !SushiCodec.TryDecode(j, out SushiTrack x, out _) && x.Count == 0), "");
	}

	private static void Pricing(Action<string, bool, string> check)
	{
		// 3x3 ring: 8 pieces (4 straights + 4 inner corners), priced per tile lane, not by arc length
		SushiTrack cw = SushiDraft.Rectangle(0, 0, 2, 2, clockwise: true, SushiSide.Right);
		SushiQuote full = SushiRules.Quote(new SushiTrack(), cw);
		check("price.new-loop", full.Charge == 80 && full.Refund == 0 && full.Net == 80, full.ToString());
		SushiTrack ccw = SushiDraft.Rectangle(0, 0, 2, 2, clockwise: false, SushiSide.Right);
		SushiTrack tiny = SushiDraft.Rectangle(0, 0, 1, 1, clockwise: true, SushiSide.Right);
		check("price.per-tile", SushiRules.Quote(null, ccw).Net == 80 && SushiRules.Quote(null, tiny).Net == 40, SushiRules.Quote(null, ccw) + " / " + SushiRules.Quote(null, tiny));
		check("price.unchanged-free", SushiRules.Quote(cw, cw.Clone()).Net == 0 && SushiRules.Quote(cw, cw.Clone()).Charge == 0 && SushiRules.Quote(null, new SushiTrack()).Net == 0, "");
		SushiTrack smaller = cw.Clone();
		smaller.RemoveTile(new SushiTile(1, 0));
		SushiQuote removed = SushiRules.Quote(cw, smaller);
		check("price.remove-free", removed.Charge == 0 && removed.Refund == 0, removed.ToString());
		check("price.remove-refund-switch", SushiRules.Quote(cw, smaller, new SushiPrices { RefundRemoval = true }).Refund == 10, SushiRules.Quote(cw, smaller, new SushiPrices { RefundRemoval = true }).ToString());
		SushiTrack fast = new SushiTrack(cw.Pieces.Select(p => p.WithSpeed(SushiSpeed.Fast)));
		SushiQuote up = SushiRules.Quote(cw, fast);
		check("price.respeed-fast", up.Charge == 80 && up.Refund == 0, up.ToString());
		check("price.new-fast-loop", SushiRules.Quote(null, fast).Net == 160, SushiRules.Quote(null, fast).ToString());
		// U5: downgrading a whole loop gives the upgrade back in full
		SushiQuote down = SushiRules.Quote(fast, cw);
		check("price.respeed-slow-refund", down.Charge == 0 && down.Refund == 80 && down.Net == -80 && up.Net + down.Net == 0, down.ToString());
		check("price.respeed-slow-switch", SushiRules.Quote(fast, cw, new SushiPrices { RefundDowngrade = false }).Net == 0, "");
		SushiTrack plusOne = cw.Clone();
		plusOne.Add(SushiPiece.Straight(9, 9, SushiDir.N, SushiSide.Left));
		check("price.only-new-pieces", SushiRules.Quote(cw, plusOne).Net == 10 && SushiRules.Quote(cw, plusOne, new SushiPrices { Slow = 7 }).Net == 7, "");
	}

	private static void SiteRules(Action<string, bool, string> check)
	{
		SushiSite site = Fixture();
		check("site.fixture", site.TileCount == 80 && site.Indoor(new SushiTile(1, 1)) && !site.Indoor(new SushiTile(0, 0)) && site.Occupied(new SushiTile(5, 4)) && site.Edge(new SushiTile(7, 3), new SushiTile(8, 3)) == SushiEdgeKind.Door && site.Edge(new SushiTile(7, 2), new SushiTile(8, 2)) == SushiEdgeKind.Wall && site.Edge(new SushiTile(1, 1), new SushiTile(2, 1)) == SushiEdgeKind.Open, "");
		HashSet<SushiTile> reach = site.Reachable(null, null);
		check("site.reachable", reach.Count == 6 * 7 + 6 - 2 && reach.Contains(new SushiTile(8, 6)) && !reach.Contains(new SushiTile(5, 4)), reach.Count.ToString());
		// a 2x2 loop in the open room: fine
		SushiValidation ok = SushiRules.Validate(SushiDraft.Rectangle(5, 1, 6, 2, true, SushiSide.Right), site);
		check("site.ok-loop", ok.Ok, ok.ToString());
		// a 3x3 ring encloses its middle tile
		SushiValidation ring = SushiRules.Validate(SushiDraft.Rectangle(1, 2, 3, 4, true, SushiSide.Right), site);
		check("site.enclosed", ring.Has(SushiProblemCode.Enclosed) && ring.Problems.First(p => p.Code == SushiProblemCode.Enclosed).Tiles.SequenceEqual(new[] { new SushiTile(2, 3) }), ring.ToString());
		// a ring around the appliance at (5,4): nothing walkable lost, the appliance is cut off
		SushiValidation cut = SushiRules.Validate(SushiDraft.Rectangle(4, 3, 6, 5, true, SushiSide.Right), site);
		check("site.appliance-cut-off", cut.Has(SushiProblemCode.ApplianceCutOff) && !cut.Has(SushiProblemCode.Enclosed) && cut.Problems.Single(p => p.Code == SushiProblemCode.ApplianceCutOff).Tile == new SushiTile(5, 4), cut.ToString());
		check("site.appliance-check-option", !SushiRules.Validate(SushiDraft.Rectangle(4, 3, 6, 5, true, SushiSide.Right), site, new SushiRuleOptions { CheckAppliances = false }).Has(SushiProblemCode.ApplianceCutOff), "");
		// on an appliance / on the entrance / outdoors / outside the lot
		check("site.occupied", SushiRules.Validate(SushiDraft.Rectangle(1, 5, 2, 6, true, SushiSide.Right), site).Has(SushiProblemCode.Occupied), "");
		SushiValidation entrance = SushiRules.Validate(SushiDraft.Rectangle(2, 1, 3, 2, true, SushiSide.Right), site);
		check("site.entrance", entrance.Has(SushiProblemCode.Entrance), entrance.ToString());
		SushiValidation outdoor = SushiRules.Validate(SushiDraft.Rectangle(8, 0, 9, 1, true, SushiSide.Right), site);
		check("site.outdoor-and-wall", outdoor.Has(SushiProblemCode.Outdoor) && outdoor.Has(SushiProblemCode.Wall), outdoor.ToString());
		SushiValidation outside = SushiRules.Validate(SushiDraft.Rectangle(9, 6, 10, 7, true, SushiSide.Right), site);
		check("site.outside-lot", outside.Has(SushiProblemCode.OutsideLot), outside.ToString());
		// across the entrance (outdoor allowed for this check): front door refused, street path refused
		SushiValidation front = SushiRules.Validate(SushiDraft.Rectangle(3, 0, 4, 1, true, SushiSide.Right), site, new SushiRuleOptions { RequireIndoor = false });
		check("site.front-door", front.Has(SushiProblemCode.FrontDoor) && front.Has(SushiProblemCode.StreetPath) && !front.Has(SushiProblemCode.Outdoor), front.ToString());
		// across two doors into room b: allowed, the doors become hatches, and the rest of room b is then cut off
		SushiSite twoDoors = Fixture();
		twoDoors.SetEdge(new SushiTile(7, 4), new SushiTile(8, 4), SushiEdgeKind.Door);
		SushiValidation door = SushiRules.Validate(SushiDraft.Rectangle(7, 3, 8, 4, true, SushiSide.Right), twoDoors);
		check("site.door-to-hatch", door.DoorsToHatch.Count == 2 && door.DoorsToHatch[0].Equals(new SushiEdge(new SushiTile(7, 3), new SushiTile(8, 3))) && !door.Has(SushiProblemCode.Wall), door.ToString());
		check("site.one-door-and-wall", SushiRules.Validate(SushiDraft.Rectangle(7, 3, 8, 4, true, SushiSide.Right), site).Has(SushiProblemCode.Wall), "");
		check("site.door-hatch-encloses", door.Has(SushiProblemCode.Enclosed) && door.Problems.First(p => p.Code == SushiProblemCode.Enclosed).Tiles.Count == 4, door.ToString());
		// a wall between rooms a and b without a door
		SushiValidation wall = SushiRules.Validate(SushiDraft.Rectangle(7, 1, 8, 2, true, SushiSide.Right), site);
		check("site.wall", wall.Has(SushiProblemCode.Wall) && wall.DoorsToHatch.Count == 0, wall.ToString());
		// no entrance: reachability is skipped
		SushiSite noDoor = SiteFromRows("aaa", "aaa", "aaa");
		check("site.no-entrance-skips-flood", SushiRules.Validate(SushiDraft.Rectangle(0, 0, 2, 2, true, SushiSide.Right), noDoor).Ok, "");
		// a straight belt row that splits the room in two (no loop needed to cut a room)
		SushiSite corridor = SiteFromRows("aaaa", "aaaa", "aaaa", "aaaa");
		corridor.SetEntrance(new SushiTile(0, 0), new SushiTile(0, -1));
		SushiValidation split = SushiRules.Validate(SushiDraft.Rectangle(0, 1, 3, 2, true, SushiSide.Right), corridor);
		check("site.split-room", split.Has(SushiProblemCode.Enclosed) && split.Problems.First(p => p.Code == SushiProblemCode.Enclosed).Tiles.Count == 4, split.ToString());
	}
}
