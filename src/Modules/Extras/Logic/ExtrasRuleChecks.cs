using System;
using System.Collections.Generic;
using PlateUpQoL.Builder.ItemSwap;

namespace PlateUpQoL.Extras.Logic;

/// <summary>
/// The pure checks of the conveniences module: run by tests/Extras/OfflineTests (two cultures) and again by the in-game self-test on
/// the game's Mono runtime (<c>mono.*</c>). <paramref name="check"/> = (name, ok, detail).
/// </summary>
public static class ExtrasRuleChecks
{
	public static void Run(Action<string, bool, string> check)
	{
		YardSale(check);
		PutBack(check);
		CountUp(check);
		Swap(check);
	}

	private static YardSaleFacts Outside(int cost, int? tracked = null)
	{
		return new YardSaleFacts { MarkedForDeletion = true, Known = true, PurchaseCost = cost, TrackedMin = tracked };
	}

	private static void YardSale(Action<string, bool, string> check)
	{
		check("ys.price.half", YardSaleRules.SellPrice(60, null, 50) == 30, YardSaleRules.SellPrice(60, null, 50).ToString());
		check("ys.price.floor", YardSaleRules.SellPrice(25, null, 50) == 12 && YardSaleRules.SellPrice(35, null, 10) == 3, YardSaleRules.SellPrice(25, null, 50) + "/" + YardSaleRules.SellPrice(35, null, 10));
		check("ys.price.tracked-lower-wins", YardSaleRules.SellPrice(100, 40, 50) == 20 && YardSaleRules.SellPrice(40, 100, 50) == 20, YardSaleRules.SellPrice(100, 40, 50) + "/" + YardSaleRules.SellPrice(40, 100, 50));
		check("ys.price.free-blueprint-zero", YardSaleRules.SellPrice(100, 0, 150) == 0, YardSaleRules.SellPrice(100, 0, 150).ToString());
		check("ys.price.percent-range", YardSaleRules.SellPrice(100, null, 150) == 150 && YardSaleRules.SellPrice(100, null, 400) == 150 && YardSaleRules.SellPrice(100, null, -5) == 0 && YardSaleRules.SellPrice(100, null, 0) == 0,
			YardSaleRules.SellPrice(100, null, 150) + "/" + YardSaleRules.SellPrice(100, null, 400) + "/" + YardSaleRules.SellPrice(100, null, -5));
		check("ys.price.negative-cost", YardSaleRules.SellPrice(-10, null, 50) == 0 && YardSaleRules.SellPrice(10, -3, 50) == 0, "");
		check("ys.price.no-overflow", YardSaleRules.SellPrice(int.MaxValue, null, 150) > 0, YardSaleRules.SellPrice(int.MaxValue, null, 150).ToString());
		YardSaleFacts f = Outside(80);
		check("ys.sell.outside", YardSaleRules.SellPrice(in f, 50) == 40, "");
		YardSaleFacts g = f;
		g.MarkedForDeletion = false;
		check("ys.sell.inside-not-sold", YardSaleRules.SellPrice(in g, 50) == 0 && !YardSaleRules.Sellable(in g), "");
		g = f;
		g.HideBin = true;
		check("ys.sell.hidden-bin-not-sold", YardSaleRules.SellPrice(in g, 50) == 0, "");
		g = f;
		g.IsDecor = true;
		check("ys.sell.decor-not-sold", YardSaleRules.SellPrice(in g, 50) == 0, "");
		g = f;
		g.IsForSale = true;
		check("ys.sell.blueprint-not-sold", YardSaleRules.SellPrice(in g, 50) == 0, "");
		g = f;
		g.Excluded = true;
		check("ys.sell.excluded-not-sold", YardSaleRules.SellPrice(in g, 50) == 0, "");
		g = f;
		g.Known = false;
		check("ys.sell.unknown-not-sold", YardSaleRules.SellPrice(in g, 50) == 0, "");
		check("ys.track.lowers-only", YardSaleRules.Track(null, 70) == 70 && YardSaleRules.Track(70, 40) == 40 && YardSaleRules.Track(40, 70) == 40 && YardSaleRules.Track(40, -1) == 0, "");
		check("ys.sum", YardSaleRules.Sum(new[] { 10, 20, -5 }) == 30 && YardSaleRules.Sum(new[] { int.MaxValue, 5 }) == int.MaxValue, "");
		Dictionary<int, int> t = new Dictionary<int, int> { [-1248669347] = 5, [1551609169] = 0, [12] = 300 };
		string s = YardSaleRules.FormatTable(50, t);
		bool parsed = YardSaleRules.TryParseTable(s, out int pct, out Dictionary<int, int> back);
		check("ys.table.round-trip", parsed && pct == 50 && back.Count == 3 && back[-1248669347] == 5 && back[1551609169] == 0 && back[12] == 300, s);
		check("ys.table.sorted-invariant", s == "YS1|50|-1248669347:5,12:300,1551609169:0", s);
		check("ys.table.empty", YardSaleRules.TryParseTable(YardSaleRules.FormatTable(0, new Dictionary<int, int>()), out int p0, out Dictionary<int, int> e0) && p0 == 0 && e0.Count == 0, YardSaleRules.FormatTable(0, new Dictionary<int, int>()));
		check("ys.table.rejects-bad", !YardSaleRules.TryParseTable("YS2|50|1:2", out _, out _) && !YardSaleRules.TryParseTable("YS1|x|1:2", out _, out _) && !YardSaleRules.TryParseTable("YS1|50|1:-2", out _, out _)
			&& !YardSaleRules.TryParseTable("YS1|50|1:2,1:3", out _, out _) && !YardSaleRules.TryParseTable("YS1|500|1:2", out _, out _) && !YardSaleRules.TryParseTable(null, out _, out _) && !YardSaleRules.TryParseTable("YS1|50|:2", out _, out Dictionary<int, int> bad) && bad.Count == 0, "");
		check("ys.tag.text", YardSaleRules.TagText(12) == "$12" && YardSaleRules.TagText(0) == "" && YardSaleRules.TagText(1234567) == "$1234567", YardSaleRules.TagText(12));
		check("ys.money-row-is-bin", YardSaleRules.MoneyRowId == 1551609169, "");
	}

	private static PutBackFacts Portion()
	{
		return new PutBackFacts { FeatureOn = true, IsPlayer = true, HoldsItem = true, HeldId = -5035543, TargetSplittable = true, SubItem = -5035543, Remaining = 3, Total = 5 };
	}

	private static void PutBack(Action<string, bool, string> check)
	{
		PutBackFacts f = Portion();
		check("pb.allowed", PutBackRules.Check(in f) == null, PutBackRules.Check(in f));
		(string name, Func<PutBackFacts, PutBackFacts> change, string reason)[] cases =
		{
			("off", x => { x.FeatureOn = false; return x; }, "off"),
			("grabber", x => { x.IsPlayer = false; return x; }, "not a chef"),
			("tray", x => { x.TrayEquipped = true; return x; }, "tray"),
			("empty-hand", x => { x.HoldsItem = false; return x; }, "empty hand"),
			("chef-target", x => { x.TargetIsPlayer = true; return x; }, "target is a chef"),
			("blocked", x => { x.TargetBlocked = true; return x; }, "target blocked"),
			("not-splittable", x => { x.TargetSplittable = false; return x; }, "target not splittable"),
			("other-item", x => { x.HeldId = 42; return x; }, "other item"),
			("no-sub-item", x => { x.SubItem = 0; x.HeldId = 0; return x; }, "other item"),
			("by-components", x => { x.SplitByComponents = true; return x; }, "split keeps components"),
			("copy-split", x => { x.CopySplit = true; return x; }, "split keeps components"),
			("endless", x => { x.Total = 999; x.Remaining = 3; return x; }, "endless"),
			("full", x => { x.Remaining = 5; return x; }, "full"),
			("partial-or-processing", x => { x.HeldChanged = true; return x; }, "portion changed"),
			("components", x => { x.HeldHasComponents = true; return x; }, "portion has more on it"),
			("partly-split", x => { x.HeldPartlySplit = true; return x; }, "portion partly used")
		};
		foreach ((string name, Func<PutBackFacts, PutBackFacts> change, string reason) in cases)
		{
			PutBackFacts c = change(f);
			string got = PutBackRules.Check(in c);
			check("pb.refuse." + name, got == reason, got ?? "allowed");
		}
		PutBackFacts zero = f;
		zero.Remaining = 0;
		check("pb.allowed-when-empty-but-not-replaced", PutBackRules.Can(in zero), PutBackRules.Check(in zero));
		check("pb.after", PutBackRules.After(3, 5) == 4 && PutBackRules.After(5, 5) == 5 && PutBackRules.After(0, 1) == 1, "");
	}

	private static void CountUp(Action<string, bool, string> check)
	{
		check("cu.portions", CountUpRules.Portions(3, false) == 3 && CountUpRules.Portions(3, true) == 4 && CountUpRules.Portions(-1, false) == 0 && CountUpRules.Portions(0, true) == 1, "");
		check("cu.split-label", CountUpRules.SplitLabel(4, 5, false, false) == "4" && CountUpRules.SplitLabel(4, 5, true, true) == "5" && CountUpRules.SplitLabel(0, 0, false, false) == "", CountUpRules.SplitLabel(4, 5, false, false));
		check("cu.split-label.endless", CountUpRules.SplitLabel(990, 999, false, false) == CountUpRules.Infinite && CountUpRules.SplitLabel(990, 999, false, true) == "", CountUpRules.SplitLabel(990, 999, false, false));
		check("cu.item-text", CountUpRules.ItemText("<sprite=1>", "3") == "<sprite=1> 3" && CountUpRules.ItemText("", "3") == "3" && CountUpRules.ItemText("<sprite=1>", "") == "<sprite=1>" && CountUpRules.ItemText(null, "") == "", CountUpRules.ItemText("<sprite=1>", "3"));
		check("cu.provider.shown", CountUpRules.ShowProvider(3, 4, false, false) && CountUpRules.ShowProvider(0, 4, false, false) && CountUpRules.ShowProvider(3, -1, false, false), "");
		check("cu.provider.endless-hidden", !CountUpRules.ShowProvider(99, 0, false, false) && !CountUpRules.ShowProvider(99, -1, false, false), "");
		check("cu.provider.single-or-huge-hidden", !CountUpRules.ShowProvider(1, 1, false, false) && !CountUpRules.ShowProvider(30, 60, false, false) && CountUpRules.ShowProvider(30, 50, false, false), "");
		check("cu.provider.colourblind", !CountUpRules.ShowProvider(3, 4, true, false) && CountUpRules.ShowProvider(3, 4, true, true), "");
		check("cu.bin", CountUpRules.BinSpace(2, 5) == 3 && CountUpRules.BinSpace(7, 5) == 0 && CountUpRules.BinSpace(0, 300) == -1 && CountUpRules.BinSpace(0, 0) == -1, CountUpRules.BinSpace(2, 5).ToString());
	}

	private static SwapFacts SwapCase()
	{
		return new SwapFacts { FeatureOn = true, GrabPress = true, ItemsMode = true, IsPlayer = true, HoldsItem = true, HasTarget = true, TargetHasSlot = true, TargetHoldsItem = true };
	}

	private static void Swap(Action<string, bool, string> check)
	{
		SwapFacts s = SwapCase();
		check("swap.precheck.plain-swaps", ItemSwapRules.Precheck(in s) == null, ItemSwapRules.Precheck(in s));
		s.CanPutBack = true;
		check("swap.precheck.put-back-wins", ItemSwapRules.Precheck(in s) == "put back", ItemSwapRules.Precheck(in s));
		s.GrabPress = false;
		s.Look = true;
		check("swap.precheck.put-back-look", ItemSwapRules.Precheck(in s) == "put back", ItemSwapRules.Precheck(in s));
	}
}
