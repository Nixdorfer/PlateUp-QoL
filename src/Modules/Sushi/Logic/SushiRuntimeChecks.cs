using System;
using System.Collections.Generic;
using System.Linq;
using PlateUpQoL.Sushi.Geometry;

namespace PlateUpQoL.Sushi.Logic;

/// <summary>
/// Pure checks of the WP14 runtime logic (running loops, lanes, carrier choice, editor gestures / undo / quote / blockers, belt
/// mesh, side file). Run by tests/Sushi/RuntimeTests and repeated by the in-game self-test (same code, the game's Mono).
/// </summary>
public static class SushiRuntimeChecks
{
	private const float Eps = 1e-3f;

	/// <summary>Number of checks <see cref="Run" /> reports (the self-test's expected count adds it).</summary>
	public const int Count = 43;

	public static void Run(Action<string, bool, string> check)
	{
		int n = 0;
		void C(string name, bool ok, string detail = "")
		{
			n++;
			check("rt." + name, ok, detail);
		}
		try
		{
			RunAll(C);
		}
		catch (Exception ex)
		{
			C("no exception", false, ex.ToString());
		}
		if (n != Count)
		{
			check("rt.count", false, n + " checks ran, " + Count + " expected");
		}
	}

	private static void RunAll(Action<string, bool, string> c)
	{
		// ---- speeds
		c("speed slow / fast", Math.Abs(SushiSpeeds.TilesPerSecond(SushiSpeed.Slow, 0.5f, 1.5f) - 0.5f) < Eps && Math.Abs(SushiSpeeds.TilesPerSecond(SushiSpeed.Fast, 0.5f, 1.5f) - 0.75f) < Eps, "");
		c("speed clamps", Math.Abs(SushiSpeeds.TilesPerSecond(SushiSpeed.Slow, float.NaN, 1.5f) - SushiSpeeds.DefaultSlow) < Eps && SushiSpeeds.TilesPerSecond(SushiSpeed.Fast, 0.5f, 99f) <= SushiSpeeds.MaxSlow * SushiSpeeds.MaxFastMul, "");

		// ---- layout of a 4 x 3 rectangle (clockwise, right lanes)
		SushiTrack rect = SushiDraft.Rectangle(1, 1, 4, 3, clockwise: true, SushiSide.Right);
		SushiRunLayout lay = SushiRunLayout.Build(rect);
		c("layout one loop", lay.Loops.Count == 1, lay.Loops.Count + " loops");
		c("one carrier per lane piece (U5)", lay.CarrierCount == rect.Count && lay.Loops[0].Slots == rect.Count, lay.CarrierCount + " / " + rect.Count);
		c("tiles = track tiles", lay.TileCount == rect.Tiles.Count() && rect.Tiles.All(lay.Occupies), lay.TileCount.ToString());
		SushiRunLoop loop = lay.Loops[0];
		float spacing = loop.Spacing;
		bool equal = true;
		for (int s = 0; s < loop.Slots; s++)
		{
			float a = loop.SlotDistance(s);
			float b = loop.SlotDistance((s + 1) % loop.Slots);
			float d = loop.Loop.Wrap(b - a);
			equal &= Math.Abs(d - spacing) < Eps;
		}
		c("carriers equally spaced (U5)", equal, "spacing " + spacing);
		SushiVec2 before = loop.SlotPose(0).Position;
		lay.Advance(1f, 0.5f, 1.5f);
		SushiVec2 after = loop.SlotPose(0).Position;
		c("advance moves by speed x time", Math.Abs(loop.Phase - 0.5f) < Eps && SushiVec2.Distance(before, after) > 0.3f, "phase " + loop.Phase);
		lay.Advance(1000f, 0.5f, 1.5f);
		c("phase stays wrapped", loop.Phase >= 0f && loop.Phase < loop.Loop.Length, loop.Phase.ToString());
		lay.Advance(-1f, 0.5f, 1.5f);
		lay.Advance(float.NaN, 0.5f, 1.5f);
		c("advance ignores bad time", loop.Phase >= 0f && loop.Phase < loop.Loop.Length, "");

		// smooth motion: a small time step moves every carrier a small distance (no jumps at piece seams)
		float maxJump = 0f;
		for (int step = 0; step < 400; step++)
		{
			SushiVec2[] p0 = Enumerable.Range(0, loop.Slots).Select(s => loop.SlotPose(s).Position).ToArray();
			lay.Advance(0.05f, 0.5f, 1.5f);
			for (int s = 0; s < loop.Slots; s++)
			{
				maxJump = Math.Max(maxJump, SushiVec2.Distance(p0[s], loop.SlotPose(s).Position));
			}
		}
		c("motion is smooth (no jump at seams)", maxJump < 0.05f, "max step " + maxJump);

		// identify carriers by their rest position
		bool identified = true;
		for (int s = 0; s < loop.Slots; s++)
		{
			SushiSlotRef r = new SushiSlotRef(0, s);
			identified &= lay.TryIdentify(lay.RestPosition(r), out SushiSlotRef got) && got.Equals(r);
		}
		c("carriers identify by rest position", identified, "");
		c("unknown position is no carrier", !lay.TryIdentify(new SushiVec2(50f, 50f), out SushiSlotRef none) && !none.Valid, "");

		// ---- two lanes in one tile (a clockwise and a counter-clockwise loop share tiles) and the nearest lane
		SushiTrack both = new SushiTrack(SushiDraft.Rectangle(0, 0, 2, 2, clockwise: true, SushiSide.Right).Pieces.Concat(SushiDraft.Rectangle(0, 0, 2, 2, clockwise: false, SushiSide.Right).Pieces));
		SushiValidation vBoth = SushiRules.Validate(both, null);
		SushiRunLayout lay3 = SushiRunLayout.Build(both);
		SushiTile shared = new SushiTile(0, 1);
		IReadOnlyList<SushiLane> sharedLanes = lay3.LanesIn(shared);
		c("one tile, two lanes (two loops)", vBoth.Ok && lay3.Loops.Count == 2 && sharedLanes.Count == 2 && lay3.LanesIn(new SushiTile(40, 40)).Count == 0, vBoth + "; " + sharedLanes.Count + " lanes");
		bool nearWest = lay3.NearestLane(shared, new SushiVec2(-0.45f, 1f), out SushiLane west);
		bool nearEast = lay3.NearestLane(shared, new SushiVec2(0.45f, 1f), out SushiLane east);
		SushiVec2 westCentre = SushiShape.Sample(lay3.PieceOf(west), lay3.PieceOf(west).Length * 0.5f).Position;
		SushiVec2 eastCentre = SushiShape.Sample(lay3.PieceOf(east), lay3.PieceOf(east).Length * 0.5f).Position;
		c("nearest lane follows the point (vanilla nearest / U9 pointer)", nearWest && nearEast && west.Loop != east.Loop && westCentre.X < 0f && eastCentre.X > 0f, west + " " + westCentre + " / " + east + " " + eastCentre);

		// carrier choice on a lane
		HashSet<SushiSlotRef> full = new HashSet<SushiSlotRef>();
		foreach (SushiRunLoop l in lay3.Loops)
		{
			l.Phase = 0f;
		}
		List<int> onWest = new List<int>();
		lay3.Loops[west.Loop].SlotsOnPiece(west.Piece, SushiRunLayout.HandMargin, onWest);
		c("a lane piece has a carrier within the hand margin", onWest.Count >= 1, onWest.Count + " carriers");
		SushiSlotRef pickEmpty = lay3.PickSlot(west, westCentre, SushiRunLayout.HandMargin, r => !full.Contains(r));
		c("pick an empty carrier on that lane", pickEmpty.Valid && pickEmpty.Loop == west.Loop && onWest.Contains(pickEmpty.Slot), pickEmpty.ToString());
		full.Add(pickEmpty);
		SushiSlotRef pickFull = lay3.PickSlot(west, westCentre, SushiRunLayout.HandMargin, r => full.Contains(r));
		SushiSlotRef pickNone = lay3.PickSlot(west, westCentre, SushiRunLayout.HandMargin, r => false);
		c("pick a full carrier / none", pickFull.Equals(pickEmpty) && !pickNone.Valid, pickFull + " / " + pickNone);
		SushiSlotRef pickOther = lay3.PickSlot(east, eastCentre, SushiRunLayout.HandMargin, r => full.Contains(r));
		c("the other lane's carriers are not offered", !pickOther.Valid, pickOther.ToString());
		List<SushiSlotRef> inLane = new List<SushiSlotRef>();
		lay3.SlotsInLane(west, inLane);
		c("slots in lane (customers) without margin", inLane.Count <= onWest.Count, inLane.Count + " <= " + onWest.Count);
		c("empty layout", SushiRunLayout.Build(null).IsEmpty && SushiRunLayout.Build(new SushiTrack()).CarrierCount == 0, "");

		// ---- editor: four strokes counter-clockwise on the right lane = a closed 3 x 3 loop of 8 pieces
		SushiEditorModel ed = new SushiEditorModel(new SushiTrack());
		c("editor starts unchanged", !ed.Changed && !ed.CanUndo && ed.Blocker(ed.Validate(null), ed.Quote(SushiPrices.Default), true, 100) == SushiApplyRules.KeyNothing, "");
		SushiGestureResult r1 = ed.Left(new SushiVec2(0f, -0.2f), new SushiVec2(2f, 0f), SushiSpeed.Slow);
		ed.Left(new SushiVec2(2.2f, 0f), new SushiVec2(2f, 2f), SushiSpeed.Slow);
		ed.Left(new SushiVec2(2f, 2.2f), new SushiVec2(0f, 2f), SushiSpeed.Slow);
		SushiGestureResult r4 = ed.Left(new SushiVec2(-0.2f, 2f), new SushiVec2(0f, 0f), SushiSpeed.Slow);
		SushiValidation ev = ed.Validate(null);
		c("strokes lay a closed loop", r1 == SushiGestureResult.Laid && r4 == SushiGestureResult.Laid && ev.Ok && ev.Topology.Loops.Count == 1 && ed.Changed, ev.ToString());
		int lanesLaid = ed.Track.Count;
		SushiQuote q1 = ed.Quote(new SushiPrices { Slow = 10, Fast = 20 });
		c("quote charges per tile lane", lanesLaid == 8 && q1.Charge == 10 * lanesLaid && q1.Refund == 0, q1 + " for " + lanesLaid);
		c("blocker: coins", ed.Blocker(ev, q1, true, q1.Net - 1) == SushiApplyRules.KeyCoins && ed.Blocker(ev, q1, true, q1.Net) == null && ed.Blocker(ev, q1, false, 0) == null && ed.Blocker(ev, q1, true, null) == SushiApplyRules.KeyBalance, "");
		SushiVec2 onLane = new SushiVec2(1f, -0.25f);
		SushiGestureResult r3 = ed.Left(onLane, onLane, SushiSpeed.Fast);
		c("click a lane: whole loop to the tool speed (U5)", r3 == SushiGestureResult.Respeed && ed.Track.Pieces.All(p => p.Speed == SushiSpeed.Fast), r3 + "; " + ed.Track.Pieces.Count(p => p.Speed == SushiSpeed.Fast) + " fast of " + ed.Track.Count);
		c("click again with the same speed does nothing", ed.Left(onLane, onLane, SushiSpeed.Fast) == SushiGestureResult.Nothing, "");
		c("undo / redo", ed.Undo() && ed.Track.Pieces.All(p => p.Speed == SushiSpeed.Slow) && ed.Redo() && ed.Track.Pieces.All(p => p.Speed == SushiSpeed.Fast), "");
		// baseline slow loop, draft fast loop: upgrade = difference; back to slow = refund in full (U5)
		SushiTrack slowLoop = new SushiTrack(ed.Track.Pieces.Select(p => p.WithSpeed(SushiSpeed.Slow)));
		SushiEditorModel up = new SushiEditorModel(slowLoop);
		up.Left(onLane, onLane, SushiSpeed.Fast);
		SushiQuote qUp = up.Quote(new SushiPrices { Slow = 10, Fast = 20 });
		c("upgrade costs the difference", qUp.Charge == 10 * slowLoop.Count && qUp.Refund == 0, qUp.ToString());
		SushiEditorModel down = new SushiEditorModel(up.Track);
		down.Left(onLane, onLane, SushiSpeed.Slow);
		SushiQuote qDown = down.Quote(new SushiPrices { Slow = 10, Fast = 20, RefundDowngrade = true });
		c("downgrade refunds in full (U5)", qDown.Refund == 10 * slowLoop.Count && qDown.Charge == 0 && qDown.Net < 0, qDown.ToString());
		SushiGestureResult rr = ed.RightClick(onLane);
		c("right click removes a lane piece", rr == SushiGestureResult.Removed && ed.Track.Count == lanesLaid - 1 && !ed.Validate(null).Ok, ed.Track.Count + " left");
		SushiGestureResult rd = ed.RightDrag(new SushiVec2(0f, 2f), new SushiVec2(2f, 2f));
		c("right drag removes the line", rd == SushiGestureResult.Removed && ed.Track.Count == lanesLaid - 4, ed.Track.Count + " left");
		c("revert", ed.Revert() && !ed.Changed && ed.Track.Count == 0 && ed.Undo() && ed.Track.Count == lanesLaid - 4, "");
		SushiEditorModel open = new SushiEditorModel(new SushiTrack());
		open.Left(new SushiVec2(0f, -0.25f), new SushiVec2(4f, -0.25f), SushiSpeed.Slow);
		SushiValidation ov = open.Validate(null);
		string openWhy = open.Blocker(ov, open.Quote(SushiPrices.Default), false, null);
		c("blocker: open lane = rule key", openWhy == SushiProblem.KeyOf(SushiProblemCode.Gap) && openWhy == "sushi.why.gap", openWhy);
		SushiEditorModel reb = new SushiEditorModel(new SushiTrack());
		reb.Rebase(slowLoop);
		c("rebase of an unedited draft follows the applied track", !reb.Changed && reb.Track.SameAs(slowLoop), "");

		// ---- mesh
		SushiBeltMeshData mesh = SushiBeltMeshData.Build(rect.Pieces, new SushiVec2(0f, 0f));
		mesh.Bounds(out SushiVec3 mn, out SushiVec3 mx);
		c("mesh has body and belt triangles", mesh.Body.Count > 0 && mesh.Belt.Count > 0 && mesh.Body.Count % 3 == 0 && mesh.Belt.Count % 3 == 0, mesh.TriangleCount + " triangles");
		c("mesh finite, unit normals", mesh.Finite() && mesh.Normals.Count == mesh.Positions.Count, "");
		c("mesh bounds = track + half lane, rail height", mn.X >= 0.5f - Eps && mx.X <= 4.5f + Eps && mn.Z >= 0.5f - Eps && mx.Z <= 3.5f + Eps && Math.Abs(mx.Y - SushiBeltMeshData.RailTop) < Eps && Math.Abs(mn.Y) < Eps, mn + " .. " + mx);
		SushiPiece one = rect.Pieces[0];
		SushiBeltMeshData tileMesh = SushiBeltMeshData.Build(new[] { one }, one.Tile.Centre);
		tileMesh.Bounds(out SushiVec3 tmn, out SushiVec3 tmx);
		c("tile mesh is local to its tile", tmn.X >= -0.5f - Eps && tmx.X <= 0.5f + Eps && tmn.Z >= -0.5f - Eps && tmx.Z <= 0.5f + Eps, tmn + " .. " + tmx);
		c("belt surface faces up", BeltFacesUp(mesh), "");

		// ---- side file
		SushiSidecarFile file = new SushiSidecarFile { Fingerprint = "seed-1" };
		file.Put(1, slowLoop, 40);
		file.Put(3, new SushiTrack(), 90);
		file.Put(2, up.Track);
		SushiSidecarFile back = SushiSidecarFile.FromJson(file.ToJson());
		c("side file round trip", back != null && back.Fingerprint == "seed-1" && back.Snapshots.Count == 3 && back.Pick(1, 40).SameAs(slowLoop) && back.Pick(2, 7).SameAs(up.Track) && back.Snapshots.Find(s => s.Day == 1)?.Money == 40, back?.ToString());
		c("side file picks the same day and coins only", back.Pick(5, 90) == null && back.Pick(0) == null && back.Pick(3, 90).Count == 0 && back.Pick(1, 41) == null && back.Pick(1, 41, 40).SameAs(slowLoop) && back.Pick(1, null, null).SameAs(slowLoop), "");
		for (int day = 4; day < 10; day++)
		{
			file.Put(day, slowLoop);
		}
		c("side file keeps the last days", file.Snapshots.Count == SushiSidecarFile.Keep && file.Snapshots[0].Day == 9 && SushiSidecarFile.FromJson("{\"format\":99}") == null && SushiSidecarFile.FromJson("nonsense") == null, file.ToString());
		c("side file name is safe", SushiSidecarFile.FileNameFor("a/b:c") == "restaurant-a_b_c.json" && SushiSidecarFile.FileNameFor("") == "restaurant-unknown.json", SushiSidecarFile.FileNameFor("a/b:c"));
	}

	private static bool BeltFacesUp(SushiBeltMeshData m)
	{
		for (int i = 0; i + 2 < m.Belt.Count; i += 3)
		{
			SushiVec3 p0 = m.Positions[m.Belt[i]];
			SushiVec3 p1 = m.Positions[m.Belt[i + 1]];
			SushiVec3 p2 = m.Positions[m.Belt[i + 2]];
			// Unity front face normal = Cross(p1 - p0, p2 - p0); its y must be > 0 for the belt top
			float ux = p1.X - p0.X, uz = p1.Z - p0.Z;
			float vx = p2.X - p0.X, vz = p2.Z - p0.Z;
			float ny = uz * vx - ux * vz;
			if (ny <= 0f)
			{
				return false;
			}
		}
		return m.Belt.Count > 0;
	}
}
