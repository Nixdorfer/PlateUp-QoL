using System;
using System.Collections.Generic;
using System.Linq;
using PlateUpQoL.Sushi.Geometry;
using PlateUpQoL.Sushi.Logic;

namespace PlateUpQoL.Sushi.Net.Logic;

/// <summary>
/// Pure checks of the WP16 logic (wire formats, the client's phase copy, crossed edges / the F8 guard, door conversion in the
/// apply rules). Run by tests/Sushi/NetTests and repeated by the in-game self-test (same code, the game's Mono).
/// </summary>
public static class SushiNetChecks
{
	/// <summary>Number of checks <see cref="Run"/> reports.</summary>
	public const int Count = 27;

	public static void Run(Action<string, bool, string> check)
	{
		int n = 0;
		void C(string name, bool ok, string detail = "")
		{
			n++;
			check("net." + name, ok, detail);
		}
		try
		{
			Wire(C);
			Phases(C);
			Crossing(C);
			Doors(C);
		}
		catch (Exception ex)
		{
			C("no exception", false, ex.ToString());
		}
		if (n != Count)
		{
			check("net.count", false, n + " checks ran, " + Count + " expected");
		}
	}

	private static SushiTrack Ring() => SushiDraft.Rectangle(2, 2, 4, 4, clockwise: false, SushiSide.Right);

	// ---------------------------------------------------------------- wire

	private static void Wire(Action<string, bool, string> c)
	{
		SushiTrack ring = Ring();
		string t = SushiWire.EncodeTrack(ring);
		c("wire.track-round-trip", SushiWire.TryDecodeTrack(t, out SushiTrack back) && back.SameAs(ring) && SushiWire.Hash(back) == SushiWire.Hash(ring), t);
		SushiTrack fast = new SushiTrack(ring.Pieces.Select(p => p.WithSpeed(SushiSpeed.Fast)));
		c("wire.hash-differs", SushiWire.Hash(fast) != SushiWire.Hash(ring) && SushiWire.Hash(new SushiTrack()) == SushiWire.Fnv1a("SU1:") && SushiWire.Hash(null) == SushiWire.Hash(new SushiTrack()), SushiWire.Hex(SushiWire.Hash(ring)));
		c("wire.track-rejects", !SushiWire.TryDecodeTrack("SU1:" + t, out _) && !SushiWire.TryDecodeTrack(null, out _) && !SushiWire.TryDecodeTrack("st1|SU1:1,2,NN,x", out _), "");
		SushiPhaseMessage m = new SushiPhaseMessage { Seq = 42, Running = true, Slow = 0.5f, FastMul = 1.5f, TrackHash = 0xdeadbeefu, Phases = new[] { 0f, 3.1416f, 7.25f } };
		string p = SushiWire.EncodePhase(m);
		bool ok = SushiWire.TryDecodePhase(p, out SushiPhaseMessage pm);
		c("wire.phase-round-trip", ok && pm.Seq == 42 && pm.Running && Math.Abs(pm.Slow - 0.5f) < 1e-4f && Math.Abs(pm.FastMul - 1.5f) < 1e-4f && pm.TrackHash == 0xdeadbeefu && pm.Phases.Length == 3 && Math.Abs(pm.Phases[1] - 3.1416f) < 1e-4f && !p.Contains(";"), p);
		bool emptyOk = SushiWire.TryDecodePhase(SushiWire.EncodePhase(new SushiPhaseMessage { Seq = 1, TrackHash = 1 }), out SushiPhaseMessage empty) && empty.Phases.Length == 0 && !empty.Running;
		c("wire.phase-rejects", emptyOk && !SushiWire.TryDecodePhase("sp1|1|1|0.5|1.5|zz|0", out _) && !SushiWire.TryDecodePhase("sp1|1|2|0.5|1.5|0|0", out _) && !SushiWire.TryDecodePhase("sp2|1|1|0.5|1.5|0|0", out _) && !SushiWire.TryDecodePhase("sp1|1|1|0,5|1.5|0|0", out _) && !SushiWire.TryDecodePhase("sp1|1|1|0.5|1.5|0|NaN", out _), "");
		string a = SushiWire.EncodeApply(SushiWire.Hash(ring), fast);
		c("wire.apply-round-trip", SushiWire.TryDecodeApply(a, out uint baseHash, out SushiTrack draft) && baseHash == SushiWire.Hash(ring) && draft.SameAs(fast) && !SushiWire.TryDecodeApply("sa1|" + t, out _, out _), a);
		string r = SushiWire.EncodeApplyResult(-40, 2, ring);
		c("wire.apply-result", SushiWire.TryDecodeApplyResult(r, out int net, out int doors, out SushiTrack applied) && net == -40 && doors == 2 && applied.SameAs(ring) && SushiWire.TryDecodeApplyResult(SushiWire.EncodeApplyResult(0, 0, new SushiTrack()), out _, out _, out SushiTrack none) && none.Count == 0, r);
		SushiSite site = SushiGeometryChecks.Fixture();
		site.SetEdge(new SushiTile(4, 4), new SushiTile(4, 5), SushiEdgeKind.Hatch);
		site.SetTile(new SushiTile(-1, -1), indoor: false, room: -7);
		string s = SushiWire.EncodeSite(new SushiSiteSnapshot { Site = site, Balance = -15, TrackHash = 7u });
		bool siteOk = SushiWire.TryDecodeSite(s, out SushiSiteSnapshot snap);
		string why = "";
		bool sameSite = siteOk && SameSite(site, snap.Site, out why);
		c("wire.site-round-trip", siteOk && snap.Balance == -15 && snap.TrackHash == 7u && sameSite, siteOk ? why : s.Substring(0, Math.Min(80, s.Length)));
		SushiValidation v1 = SushiRules.Validate(Ring(), site);
		SushiValidation v2 = siteOk ? SushiRules.Validate(Ring(), snap.Site) : null;
		bool noBalance = SushiWire.TryDecodeSite(SushiWire.EncodeSite(new SushiSiteSnapshot { Site = new SushiSite() }), out SushiSiteSnapshot blank) && blank.Balance == null && blank.Site.TileCount == 0 && blank.Site.EntranceInside == null;
		string Codes(SushiValidation v) => v == null ? "-" : v.Ok + ":" + string.Join(",", v.Problems.Select(x => x.Code.ToString()).OrderBy(x => x, StringComparer.Ordinal)) + ":" + v.DoorsToHatch.Count;
		c("wire.site-same-rules", v2 != null && Codes(v1) == Codes(v2) && noBalance && !SushiWire.TryDecodeSite("ss1|x", out _) && s.Contains(",i1,") && !SushiWire.TryDecodeSite(s.Replace(",i1,", ",q1,"), out _), Codes(v1) + " / " + Codes(v2));
	}

	/// <summary>Two sites agree on every tile, every edge between neighbouring tiles, the entrance and the street path.</summary>
	public static bool SameSite(SushiSite a, SushiSite b, out string why)
	{
		why = "";
		if (a.TileCount != b.TileCount)
		{
			why = "tiles " + a.TileCount + " / " + b.TileCount;
			return false;
		}
		foreach (SushiTile t in a.Tiles)
		{
			if (!b.TryGet(t, out SushiSiteTile tb) || !a.TryGet(t, out SushiSiteTile ta) || ta.Indoor != tb.Indoor || ta.Room != tb.Room || ta.Occupied != tb.Occupied)
			{
				why = "tile " + t;
				return false;
			}
			foreach (SushiDir d in SushiDirs.All)
			{
				if (a.Edge(t, t.Step(d)) != b.Edge(t, t.Step(d)))
				{
					why = "edge " + t + " " + d;
					return false;
				}
			}
		}
		if (!Equals(a.EntranceInside, b.EntranceInside) || !Equals(a.EntranceOutside, b.EntranceOutside) || !a.StreetPath.SetEquals(b.StreetPath))
		{
			why = "entrance / street";
			return false;
		}
		return true;
	}

	// ---------------------------------------------------------------- phases

	private static SushiRunLayout Layout() => SushiRunLayout.Build(Ring());

	private static void Phases(Action<string, bool, string> c)
	{
		c("phase.shortest-delta", Near(SushiPhaseSync.ShortestDelta(8f, 7.9f, 0.1f), 0.2f) && Near(SushiPhaseSync.ShortestDelta(8f, 0.1f, 7.9f), -0.2f) && Near(SushiPhaseSync.ShortestDelta(8f, 1f, 5f), 4f) && Near(SushiPhaseSync.ShortestDelta(8f, 2f, 2f), 0f) && SushiPhaseSync.ShortestDelta(0f, 1f, 2f) == 0f, "");
		SushiRunLayout host = Layout();
		SushiRunLayout client = Layout();
		uint hash = SushiWire.Hash(host.Track);
		float length = host.Loops[0].Loop.Length;
		SushiPhaseSync sync = new SushiPhaseSync();
		// small difference: corrected smoothly (no jump), converges
		host.Loops[0].Phase = 0.3f;
		bool got = sync.Receive(Msg(1, false, hash, host), client, hash);
		float after1 = client.Loops[0].Phase;
		for (int i = 0; i < 120; i++)
		{
			sync.Tick(client, 1f / 60f);
		}
		c("phase.soft-correction", got && after1 == 0f && Near(client.Loops[0].Phase, 0.3f, 0.01f) && sync.HardSnaps == 0, "first " + after1 + " then " + client.Loops[0].Phase);
		// big difference: applied at once
		host.Loops[0].Phase = 3f;
		sync.Receive(Msg(2, false, hash, host), client, hash);
		c("phase.hard-snap", Near(client.Loops[0].Phase, 3f) && sync.HardSnaps == 1 && Near(sync.Error(0), 0f), client.Loops[0].Phase.ToString());
		// running: extrapolates at the host's speed
		sync.Receive(Msg(3, true, hash, host), client, hash);
		for (int i = 0; i < 30; i++)
		{
			sync.Tick(client, 1f / 30f);
		}
		c("phase.extrapolates", Near(client.Loops[0].Phase, host.Loops[0].Loop.Wrap(3f + 0.5f), 0.01f) && sync.Running, client.Loops[0].Phase.ToString());
		// ignored: the same push twice, other track, other loop count
		float before = client.Loops[0].Phase;
		bool older = sync.Receive(Msg(3, true, hash, host), client, hash);
		bool otherHash = sync.Receive(Msg(9, true, hash + 1, host), client, hash);
		SushiPhaseMessage two = Msg(10, true, hash, host);
		two.Phases = new[] { 1f, 2f };
		bool otherCount = sync.Receive(two, client, hash);
		c("phase.ignores", !older && !otherHash && !otherCount && sync.Ignored == 3 && client.Loops[0].Phase == before, "ignored " + sync.Ignored);
		// stale: the loops stop without pushes
		for (int i = 0; i < 4; i++)
		{
			sync.Tick(client, 1f);
		}
		float stopped = client.Loops[0].Phase;
		sync.Tick(client, 1f);
		c("phase.stale-stops", !sync.Running && client.Loops[0].Phase == stopped, "running " + sync.Running);
		// a restarted host (counter from 1 again) is accepted
		c("phase.host-restart", sync.Receive(Msg(1, false, hash, host), client, hash) && sync.LastSeq == 1, "");
		// end to end: host at 60 fps, pushes every 0.5 s arriving 80..120 ms late; the client never moves back and stays close
		SushiRunLayout h = Layout();
		SushiRunLayout cl = Layout();
		SushiPhaseSync s = new SushiPhaseSync();
		List<(float at, SushiPhaseMessage msg)> inFlight = new List<(float, SushiPhaseMessage)>();
		float dt = 1f / 60f;
		float maxBack = 0f;
		float maxError = 0f;
		long seq = 0;
		float nextPush = 0f;
		for (int f = 0; f < 60 * 20; f++)
		{
			float now = f * dt;
			h.Advance(dt, 0.5f, 1.5f);
			if (now >= nextPush)
			{
				nextPush = now + 0.5f;
				inFlight.Add((now + 0.08f + 0.04f * (seq % 3) / 2f, Msg(++seq, true, hash, h)));
			}
			for (int i = inFlight.Count - 1; i >= 0; i--)
			{
				if (inFlight[i].at <= now)
				{
					s.Receive(inFlight[i].msg, cl, hash);
					inFlight.RemoveAt(i);
				}
			}
			float prev = cl.Loops[0].Phase;
			s.Tick(cl, dt);
			float step = SushiPhaseSync.ShortestDelta(length, prev, cl.Loops[0].Phase);
			if (now > 2f)
			{
				maxBack = Math.Max(maxBack, -step);
				maxError = Math.Max(maxError, Math.Abs(SushiPhaseSync.ShortestDelta(length, cl.Loops[0].Phase, h.Loops[0].Phase)));
			}
		}
		c("phase.smooth-close (U5)", maxBack <= 1e-4f && maxError < 0.1f && s.HardSnaps == 0, "max back " + maxBack + ", max error " + maxError + ", snaps " + s.HardSnaps);
	}

	private static SushiPhaseMessage Msg(long seq, bool running, uint hash, SushiRunLayout layout)
	{
		return new SushiPhaseMessage { Seq = seq, Running = running, Slow = 0.5f, FastMul = 1.5f, TrackHash = hash, Phases = layout.Loops.Select(l => l.Phase).ToArray() };
	}

	private static bool Near(float a, float b, float eps = 1e-3f) => Math.Abs(a - b) <= eps;

	// ---------------------------------------------------------------- crossed edges / F8 guard

	private static void Crossing(Action<string, bool, string> c)
	{
		SushiTrack ring = Ring();
		HashSet<SushiEdge> edges = SushiCrossing.Edges(ring);
		c("cross.edges", edges.Count == 8 && edges.Contains(new SushiEdge(new SushiTile(2, 2), new SushiTile(3, 2))) && edges.Contains(new SushiEdge(new SushiTile(2, 3), new SushiTile(2, 2))) && !edges.Contains(new SushiEdge(new SushiTile(3, 3), new SushiTile(3, 2))) && SushiCrossing.Edges(null).Count == 0, edges.Count + " edges");
		c("cross.allows", SushiCrossing.Allows(SushiEdgeKind.Open) && SushiCrossing.Allows(SushiEdgeKind.Hatch) && !SushiCrossing.Allows(SushiEdgeKind.Wall) && !SushiCrossing.Allows(SushiEdgeKind.Door) && !SushiCrossing.Allows(SushiEdgeKind.FrontDoor), "");
		SushiEdge e = new SushiEdge(new SushiTile(2, 2), new SushiTile(3, 2));
		Func<SushiEdge, SushiEdgeKind> open = _ => SushiEdgeKind.Open;
		SushiEdgeKind K(SushiEdge x, SushiEdgeKind k) => x.Equals(e) ? k : SushiEdgeKind.Open;
		SushiEdge? door = SushiCrossing.Violation(ring, open, x => K(x, SushiEdgeKind.Door));
		SushiEdge? wall = SushiCrossing.Violation(ring, open, x => K(x, SushiEdgeKind.Wall));
		SushiEdge? hatch = SushiCrossing.Violation(ring, open, x => K(x, SushiEdgeKind.Hatch));
		c("cross.guard", door.HasValue && door.Value.Equals(e) && wall.HasValue && hatch == null && SushiCrossing.Violation(ring, open, open) == null, "");
		// already bad before (a stale side file): not the editor's fault, left to the belt's own validation; a change of it is refused
		SushiEdge? same = SushiCrossing.Violation(ring, x => K(x, SushiEdgeKind.Door), x => K(x, SushiEdgeKind.Door));
		SushiEdge? changed = SushiCrossing.Violation(ring, x => K(x, SushiEdgeKind.Door), x => K(x, SushiEdgeKind.Wall));
		c("cross.guard-stale", same == null && changed.HasValue && SushiCrossing.Key == "why.sushiCrossing", "");
		// an edge no lane crosses is never refused
		SushiEdge far = new SushiEdge(new SushiTile(8, 8), new SushiTile(9, 8));
		c("cross.other-edges-free", SushiCrossing.Violation(ring, open, x => x.Equals(far) ? SushiEdgeKind.Door : SushiEdgeKind.Open) == null, "");
	}

	// ---------------------------------------------------------------- doors become hatches (apply rules)

	private static void Doors(Action<string, bool, string> c)
	{
		SushiSite site = SushiGeometryChecks.Fixture();
		SushiTrack loop = SushiDraft.Rectangle(4, 2, 5, 3, clockwise: false, SushiSide.Right);
		site.SetEdge(new SushiTile(4, 2), new SushiTile(5, 2), SushiEdgeKind.Door);
		SushiValidation v = SushiRules.Validate(loop, site);
		c("doors.validation", v.Ok && v.DoorsToHatch.Count == 1 && v.DoorsToHatch[0].Equals(new SushiEdge(new SushiTile(4, 2), new SushiTile(5, 2))), v.ToString());
		bool saved = SushiApplyRules.ConvertDoors;
		SushiQuote q = SushiRules.Quote(new SushiTrack(), loop, new SushiPrices { Slow = 10, Fast = 20, RefundDowngrade = true });
		string on;
		string off;
		try
		{
			SushiApplyRules.ConvertDoors = true;
			on = SushiApplyRules.Blocker(true, v, q, true, 1000);
			SushiApplyRules.ConvertDoors = false;
			off = SushiApplyRules.Blocker(true, v, q, true, 1000);
		}
		finally
		{
			SushiApplyRules.ConvertDoors = saved;
		}
		c("doors.convert-on-apply", saved && on == null && off == SushiApplyRules.KeyDoor, "on " + (on ?? "ok") + " off " + off);
		// after the conversion the same belt is valid with nothing left to convert, and F8 may not put the door back
		SushiSite hatched = SushiGeometryChecks.Fixture();
		hatched.SetEdge(new SushiTile(4, 2), new SushiTile(5, 2), SushiEdgeKind.Hatch);
		SushiValidation after = SushiRules.Validate(loop, hatched);
		SushiEdge? back = SushiCrossing.Violation(loop, x => hatched.Edge(x.A, x.B), x => x.Equals(new SushiEdge(new SushiTile(4, 2), new SushiTile(5, 2))) ? SushiEdgeKind.Door : hatched.Edge(x.A, x.B));
		c("doors.after-hatch", after.Ok && after.DoorsToHatch.Count == 0 && back.HasValue, after.ToString());
		// the front door is never converted
		SushiSite front = SushiGeometryChecks.Fixture();
		SushiValidation fv = SushiRules.Validate(SushiDraft.Rectangle(3, 0, 4, 1, clockwise: true, SushiSide.Right), front, new SushiRuleOptions { RequireIndoor = false });
		c("doors.front-door-refused", !fv.Ok && fv.Has(SushiProblemCode.FrontDoor) && fv.DoorsToHatch.Count == 0, fv.ToString());
		// keys of the WP16 messages are distinct
		string[] keys = { SushiApplyRules.KeyDoorsFailed, SushiApplyRules.KeyFailed, SushiApplyRules.KeyDoor, SushiApplyRules.KeyCoins, "sushi.edit.conflict", "sushi.edit.busy", "sushi.edit.noHost", "sushi.edit.timeout" };
		c("doors.keys", keys.Distinct().Count() == keys.Length && keys.All(k => k.StartsWith("sushi.", StringComparison.Ordinal)), string.Join(",", keys));
	}
}
