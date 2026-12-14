using System;
using System.Collections.Generic;
using System.Linq;

namespace PlateUpQoL.OrderHud;

/// <summary>
/// The pure order bar checks (WP13): the offline test (tests/OrderHud/OfflineTests) and the in-game self-test (mono.*) run the same
/// list. <c>report(name, ok, detail)</c>.
/// </summary>
public static class OrderHudRuleChecks
{
	private static OrderHudRequest Req(string key, int member, int item, params int[] comps) => new OrderHudRequest { Key = key, Member = member, ItemId = item, Components = comps };

	private static OrderHudEntry E(string id, float remain, float total = 100f, OrderHudKind kind = OrderHudKind.DineIn, int item = 1, float rate = 1f) => new OrderHudEntry { Id = id, ItemId = item, RemainSec = remain, TotalSec = total, Kind = kind, Rate = rate };

	public static int Run(Action<string, bool, string> report)
	{
		int n = 0;
		void Check(string name, bool ok, string detail = "")
		{
			n++;
			report(name, ok, detail);
		}

		// ---------------------------------------------------------------- bands
		Check("band.green above half", OrderHudRules.Band(0.51f) == OrderHudBand.Green && OrderHudRules.Band(1f) == OrderHudBand.Green);
		Check("band.yellow 0.25..0.5", OrderHudRules.Band(0.5f) == OrderHudBand.Yellow && OrderHudRules.Band(0.25f) == OrderHudBand.Yellow && OrderHudRules.Band(0.3f) == OrderHudBand.Yellow);
		Check("band.red below a quarter", OrderHudRules.Band(0.249f) == OrderHudBand.Red && OrderHudRules.Band(0f) == OrderHudBand.Red);
		Check("entry.ratio clamps", E("a", 150f).Ratio == 1f && E("a", -3f).Ratio == 0f && E("a", 25f).Ratio == 0.25f && new OrderHudEntry { RemainSec = 1f, TotalSec = 0f }.Ratio == 1f);

		// ---------------------------------------------------------------- sharing (U4)
		Func<int, int> noShare = _ => 0;
		List<OrderHudRequest> four = new List<OrderHudRequest> { Req("a", 0, 10), Req("b", 1, 10), Req("c", 2, 10), Req("d", 3, 10) };
		List<OrderHudEntry> plain = OrderHudRules.BuildDineIn("g1", four, noShare, 50f, 100f, 1f);
		Check("share.none: one cell per request", plain.Count == 4 && plain.All(c => c.ShareCount == 1), Describe(plain));
		List<OrderHudEntry> pie = OrderHudRules.BuildDineIn("g1", four, id => id == 10 ? 3 : 0, 50f, 100f, 1f);
		Check("share.pie for 4 (S=3): one cell", pie.Count == 1 && pie[0].ShareCount == 4 && pie[0].Id == "dg1.a", Describe(pie));
		List<OrderHudEntry> pie2 = OrderHudRules.BuildDineIn("g1", four, id => 1, 50f, 100f, 1f);
		Check("share.S=1 → pairs", pie2.Count == 2 && pie2.All(c => c.ShareCount == 2) && pie2[0].Id == "dg1.a" && pie2[1].Id == "dg1.c", Describe(pie2));
		List<OrderHudRequest> mixed = new List<OrderHudRequest> { Req("a", 0, 10), Req("b", 1, 20), Req("c", 2, 10), Req("d", 3, 20) };
		List<OrderHudEntry> mixedCells = OrderHudRules.BuildDineIn("g", mixed, id => id == 10 ? 3 : 0, 50f, 100f, 1f);
		Check("share.only the shared dish merges", mixedCells.Count == 3 && mixedCells[0].ItemId == 10 && mixedCells[0].ShareCount == 2 && mixedCells[1].ItemId == 20 && mixedCells[2].ItemId == 20, Describe(mixedCells));
		List<OrderHudRequest> comps = new List<OrderHudRequest> { Req("a", 0, 10, 1, 2), Req("b", 1, 10, 2, 1), Req("c", 2, 10, 1, 3) };
		List<OrderHudEntry> compCells = OrderHudRules.BuildDineIn("g", comps, _ => 3, 50f, 100f, 1f);
		Check("share.components must match (multiset)", compCells.Count == 2 && compCells[0].ShareCount == 2 && compCells[1].ShareCount == 1, Describe(compCells));
		List<OrderHudRequest> sameMember = new List<OrderHudRequest> { Req("a", 0, 10), Req("b", 0, 10) };
		Check("share.same member never shares with itself", OrderHudRules.BuildDineIn("g", sameMember, _ => 3, 50f, 100f, 1f).Count == 2);
		List<OrderHudRequest> partly = new List<OrderHudRequest> { Req("a", 0, 10), Req("b", 1, 10), Req("c", 2, 10) };
		OrderHudRequest done = partly[0];
		done.Satisfied = true;
		partly[0] = done;
		List<OrderHudEntry> partlyCells = OrderHudRules.BuildDineIn("g", partly, _ => 0, 50f, 100f, 1f);
		Check("share.satisfied requests are not cells", partlyCells.Count == 2 && partlyCells[0].Id == "dg.b", Describe(partlyCells));
		Check("share.MinimumShare applies like vanilla (sharers from the callback)", OrderHudRules.BuildDineIn("g", four, _ => 1, 50f, 100f, 1f).Count == 2);
		// Piecemeal: A was partly served (current components shrank, original kept), B is whole; vanilla compares the originals.
		List<OrderHudRequest> piece = new List<OrderHudRequest> { Req("a", 0, 10, 2), Req("b", 1, 10, 1, 2) };
		OrderHudRequest partA = piece[0];
		partA.OriginalItemId = 10;
		partA.OriginalComponents = new[] { 2, 1 };
		piece[0] = partA;
		List<OrderHudEntry> pieceCells = OrderHudRules.BuildDineIn("g", piece, _ => 1, 50f, 100f, 1f);
		Check("share.piecemeal compares the original order", pieceCells.Count == 1 && pieceCells[0].ShareCount == 2 && OrderHudRules.SameComponents(pieceCells[0].Components, new[] { 2 }), Describe(pieceCells));
		List<OrderHudRequest> pieceOther = new List<OrderHudRequest> { partA, Req("b", 1, 10, 2) };
		Check("share.piecemeal shrunk components alone do not match the original", OrderHudRules.BuildDineIn("g", pieceOther, _ => 1, 50f, 100f, 1f).Count == 2);
		List<OrderHudRequest> extra = new List<OrderHudRequest> { Req("a", 0, 10), Req("b", 1, 30) };
		OrderHudRequest withExtra = extra[1];
		withExtra.Satisfied = true;
		withExtra.Extra = 77;
		withExtra.ExtraRequested = true;
		extra[1] = withExtra;
		List<OrderHudEntry> extraCells = OrderHudRules.BuildDineIn("g", extra, _ => 0, 50f, 100f, 1f);
		Check("extra.requested extra is its own cell", extraCells.Count == 2 && extraCells[1].IsExtra && extraCells[1].ItemId == 77 && extraCells[1].Id == "xg.b", Describe(extraCells));
		withExtra.ExtraSatisfied = true;
		extra[1] = withExtra;
		Check("extra.satisfied extra is gone", OrderHudRules.BuildDineIn("g", extra, _ => 0, 50f, 100f, 1f).Count == 1);
		withExtra.ExtraSatisfied = false;
		withExtra.ExtraRequested = false;
		extra[1] = withExtra;
		Check("extra.not yet requested is no cell", OrderHudRules.BuildDineIn("g", extra, _ => 0, 50f, 100f, 1f).Count == 1);
		List<OrderHudEntry> clamp = OrderHudRules.BuildDineIn("g", four, noShare, 500f, 100f, -2f);
		Check("dinein.patience clamped (remain ≤ total, rate ≥ 0)", clamp.All(c => c.RemainSec == 100f && c.TotalSec == 100f && c.Rate == 0f));
		Check("dinein.bad total → 1", OrderHudRules.BuildDineIn("g", four, noShare, 5f, 0f, 1f).All(c => c.TotalSec == 1f && c.RemainSec == 1f));
		Check("dinein.throwing sharers callback = no sharing", OrderHudRules.BuildDineIn("g", four, _ => throw new InvalidOperationException(), 5f, 10f, 1f).Count == 4);

		// ---------------------------------------------------------------- order
		List<OrderHudEntry> sort = new List<OrderHudEntry> { E("c", 30f), E("t", 10f, kind: OrderHudKind.Takeout), E("a", 10f), E("b", 5f), E("z", 10f) };
		OrderHudRules.Sort(sort);
		Check("sort.most urgent first, dine-in before takeout on ties, then id", string.Join(",", sort.Select(e => e.Id)) == "b,a,z,t,c", string.Join(",", sort.Select(e => e.Id)));

		// ---------------------------------------------------------------- visible / +N
		OrderHudRules.Visible(5, 12, out int s1, out int o1);
		OrderHudRules.Visible(12, 12, out int s2, out int o2);
		OrderHudRules.Visible(13, 12, out int s3, out int o3);
		OrderHudRules.Visible(3, 0, out int s4, out int o4);
		OrderHudRules.Visible(5, 1, out int s5, out int o5);
		Check("visible.fits", s1 == 5 && o1 == 0 && s2 == 12 && o2 == 0);
		Check("visible.overflow → max-1 cells + \"+N\"", s3 == 11 && o3 == 2, s3 + "+" + o3);
		Check("visible.edge cases", s4 == 0 && o4 == 3 && s5 == 0 && o5 == 5);

		// ---------------------------------------------------------------- structure / extrapolation / icon keys
		List<OrderHudEntry> st1 = new List<OrderHudEntry> { E("a", 10f), E("b", 20f) };
		List<OrderHudEntry> st2 = new List<OrderHudEntry> { E("a", 9f), E("b", 19f) };
		List<OrderHudEntry> st3 = new List<OrderHudEntry> { E("a", 9f), E("c", 19f) };
		Check("structure.patience ignored, ids count", OrderHudRules.SameStructure(st1, st2) && !OrderHudRules.SameStructure(st1, st3) && !OrderHudRules.SameStructure(st1, st1.Take(1).ToList()));
		OrderHudEntry ex = E("a", 10f, rate: 2f);
		Check("extrapolate.rate × elapsed, capped", Math.Abs(OrderHudRules.Extrapolate(ex, 1f) - 8f) < 1e-4 && Math.Abs(OrderHudRules.Extrapolate(ex, 10f) - (10f - 2f * OrderHudRules.MaxExtrapolate)) < 1e-4 && OrderHudRules.Extrapolate(E("a", 1f, rate: 5f), 1f) == 0f && OrderHudRules.Extrapolate(ex, -1f) == 10f);
		Check("iconkey.components sorted", OrderHudRules.IconKey(5, new[] { 3, 1 }) == "5:1,3" && OrderHudRules.IconKey(5, new[] { 1, 3 }) == OrderHudRules.IconKey(5, new[] { 3, 1 }) && OrderHudRules.IconKey(5, null) == "5" && OrderHudRules.IconKey(-5, new int[0]) == "-5");

		// ---------------------------------------------------------------- rate tracker
		OrderHudRateTracker rt = new OrderHudRateTracker();
		rt.BeginRound();
		float r0 = rt.Update("g", 50f, 0f, 1.5f, active: true);
		rt.EndRound();
		rt.BeginRound();
		float r1 = rt.Update("g", 49f, 0.5f, 1.5f, active: true);
		rt.EndRound();
		Check("rate.seeded with the vanilla hint, then observed", r0 == 1.5f && Math.Abs(r1 - (1.5f * 0.5f + 2f * 0.5f)) < 1e-4, r0 + " / " + r1);
		rt.BeginRound();
		float r2 = rt.Update("g", 49f, 1.0f, 1.5f, active: true);
		rt.EndRound();
		Check("rate.no loss → 0 (paused)", r2 == 0f, r2.ToString());
		rt.BeginRound();
		float r3 = rt.Update("g", 60f, 1.5f, 1.5f, active: true);
		Check("rate.refill never negative", r3 == 0f, r3.ToString());
		Check("rate.inactive patience = 0", rt.Update("h", 10f, 1.5f, 3f, active: false) == 0f);
		rt.EndRound();
		rt.BeginRound();
		rt.Update("g", 59f, 2f, 1f, active: true);
		rt.EndRound();
		Check("rate.gone groups dropped", rt.Count == 1, rt.Count.ToString());

		// ---------------------------------------------------------------- wire format
		List<OrderHudEntry> wire = new List<OrderHudEntry>
		{
			new OrderHudEntry { Id = "dg.a", ItemId = -123456789, Components = new[] { 7, -8 }, RemainSec = 12.345f, TotalSec = 90f, Rate = 1.25f, Kind = OrderHudKind.DineIn, ShareCount = 3 },
			new OrderHudEntry { Id = "t\"7", ItemId = 42, RemainSec = 80f, TotalSec = 90f, Rate = 0f, Kind = OrderHudKind.Takeout },
			new OrderHudEntry { Id = "xg.b", ItemId = 5, RemainSec = 1f, TotalSec = 2f, Rate = 1f, IsExtra = true }
		};
		string json = OrderHudCodec.Encode(wire, 30, 9);
		OrderHudSnapshot back = OrderHudCodec.Decode(json);
		Check("wire.round trip", back != null && back.Total == 30 && back.Seq == 9 && OrderHudRules.SameStructure(wire, back.Entries) && Math.Abs(back.Entries[0].RemainSec - 12.35f) < 0.011f && back.Entries[0].Rate == 1.25f && back.Entries[1].Kind == OrderHudKind.Takeout && back.Entries[2].IsExtra, json);
		Check("wire.no culture commas", !json.Contains("12,3") && json.Contains("12.3"), json);
		List<OrderHudEntry> many = Enumerable.Range(0, 40).Select(i => E("e" + i, i)).ToList();
		OrderHudSnapshot capped = OrderHudCodec.Decode(OrderHudCodec.Encode(many, 40, 1));
		Check("wire.at most 24 entries, total kept", capped != null && capped.Entries.Count == OrderHudRules.MaxPushed && capped.Total == 40);
		Check("wire.malformed / other version → null", OrderHudCodec.Decode("{") == null && OrderHudCodec.Decode("{\"v\":2,\"e\":[]}") == null && OrderHudCodec.Decode("{\"v\":1,\"e\":[[1]]}") == null && OrderHudCodec.Decode(null) == null);
		OrderHudSnapshot empty = OrderHudCodec.Decode(OrderHudCodec.Encode(new List<OrderHudEntry>(), 0, 2));
		Check("wire.empty", empty != null && empty.Entries.Count == 0 && empty.Total == 0);

		// ---------------------------------------------------------------- client state
		OrderHudClientState cs = new OrderHudClientState();
		Check("client.nothing before a push", cs.Current(0f).Count == 0 && cs.IsStale(0f));
		cs.Apply(OrderHudCodec.Decode(OrderHudCodec.Encode(new List<OrderHudEntry> { E("a", 10f, rate: 1f), E("b", 10.5f, rate: 2f) }, 2, 1)), 100f);
		List<OrderHudEntry> now1 = cs.Current(101f);
		Check("client.extrapolates and re-sorts", now1.Count == 2 && now1[0].Id == "b" && Math.Abs(now1[0].RemainSec - 8.5f) < 1e-3 && Math.Abs(now1[1].RemainSec - 9f) < 1e-3, Describe(now1));
		Check("client.stale after 3 s", cs.Current(100f + OrderHudRules.StaleAfter + 0.1f).Count == 0 && cs.Total(104f) == 0 && cs.Total(101f) == 2);
		cs.Clear();
		Check("client.clear", cs.Current(100.5f).Count == 0);

		// ---------------------------------------------------------------- layout / paint
		List<OrderHudEntry> three = new List<OrderHudEntry> { E("r", 10f), E("y", 40f, kind: OrderHudKind.Takeout), E("g", 80f) };
		three[0].IsExtra = true;
		List<HudOp> ops = OrderHudLayout.Paint(three, 3, 1280f, 720f, 1f, 12, "TO", "EX", out int shown, out int overflow, out List<HudRect> cells);
		float cell = OrderHudLayout.CellSize(720f, 1f);
		Check("layout.cell size 6.2% of height", cell == 45f && OrderHudLayout.CellSize(1080f, 1f) == 67f && OrderHudLayout.CellSize(200f, 1f) == 28f && OrderHudLayout.CellSize(4000f, 1.5f) == 120f, cell.ToString());
		float mid = (cells.First().X + cells.Last().Right) / 2f;
		Check("layout.centred row at the top", shown == 3 && overflow == 0 && cells.Count == 3 && Math.Abs(mid - 640f) <= 1f && cells.All(c => c.Y == OrderHudLayout.Top(cell) && c.W == cell && c.H == cell), string.Join(" ", cells));
		Check("layout.left to right, no overlap", cells[0].Right < cells[1].X && cells[1].Right < cells[2].X);
		List<HudOp> fills = ops.Where(o => o.Kind == HudOpKind.Fill && o.Rect.W < cell && o.Rect.H == cell).ToList();
		Check("paint.bar widths = fraction left", fills.Count == 3 && Math.Abs(fills[0].Rect.W - Math.Round(cell * 0.1f)) < 0.01f && Math.Abs(fills[1].Rect.W - Math.Round(cell * 0.4f)) < 0.01f && Math.Abs(fills[2].Rect.W - Math.Round(cell * 0.8f)) < 0.01f, string.Join(" ", fills.Select(f => f.Rect.W)));
		Check("paint.bar colours red / yellow / green", Same(fills[0].Colour, OrderHudLayout.Red) && Same(fills[1].Colour, OrderHudLayout.Yellow) && Same(fills[2].Colour, OrderHudLayout.Green));
		Check("paint.icons inside the cells", ops.Count(o => o.Kind == HudOpKind.Icon) == 3 && ops.Where(o => o.Kind == HudOpKind.Icon).All(o => cells[o.Entry].Contains(o.Rect.X, o.Rect.Y) && o.Rect.Right <= cells[o.Entry].Right && o.Rect.Bottom <= cells[o.Entry].Bottom));
		List<string> tags = ops.Where(o => o.Kind == HudOpKind.Text).Select(o => o.Entry + ":" + o.Text).ToList();
		Check("paint.extra / takeout tags", tags.SequenceEqual(new[] { "0:EX", "1:TO" }), string.Join(",", tags));
		List<OrderHudEntry> lots = Enumerable.Range(0, 30).Select(i => E("e" + i, i + 1)).ToList();
		List<HudOp> lotsOps = OrderHudLayout.Paint(lots.Take(24).ToList(), 30, 1280f, 720f, 1f, 6, "", "", out int ls, out int lo, out List<HudRect> lc);
		HudOp more = lotsOps.LastOrDefault(o => o.Kind == HudOpKind.Text);
		Check("paint.overflow: 5 cells + \"+25\"", ls == 5 && lo == 25 && lc.Count == 6 && more.Text == "+25" && more.Entry == -1, ls + "/" + lo + " " + more.Text);
		OrderHudLayout.Paint(lots.Take(24).ToList(), 30, 1280f, 720f, 1f, 24, "", "", out int ws, out int wo, out List<HudRect> wc);
		int fit = OrderHudLayout.Fit(1280f, cell);
		Check("paint.screen width limits the row", wc.Count == fit && ws + 1 == fit && wo == 30 - ws && wc.Last().Right <= 1280f && wc.First().X >= 0f, "fit " + fit + " shown " + ws + " +" + wo);
		OrderHudLayout.Paint(lots.Take(4).ToList(), 30, 1920f, 1080f, 1f, 12, "", "", out int ps, out int po, out _);
		Check("paint.fewer pushed than cells → rest in \"+N\"", ps == 4 && po == 26, ps + "+" + po);
		Check("paint.nothing to show → no ops", OrderHudLayout.Paint(new List<OrderHudEntry>(), 0, 1280f, 720f, 1f, 12, "", "", out _, out _, out _).Count == 0);
		List<HudOp> emptyBar = OrderHudLayout.Paint(new List<OrderHudEntry> { E("z", 0f) }, 1, 1280f, 720f, 1f, 12, "", "", out _, out _, out _);
		Check("paint.empty bar draws no fill", emptyBar.Count(o => o.Kind == HudOpKind.Fill) == 1);
		return n;
	}

	private static bool Same(HudColour a, HudColour b) => a.R == b.R && a.G == b.G && a.B == b.B && a.A == b.A;

	private static string Describe(IEnumerable<OrderHudEntry> cells) => string.Join(" ", cells.Select(c => c.ToString()));
}
