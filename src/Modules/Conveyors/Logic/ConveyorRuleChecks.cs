using System;
using System.Collections.Generic;
using System.Linq;

namespace PlateUpQoL.Conveyors.Logic;

/// <summary>One check result (detail optional).</summary>
public delegate void CheckFn(string name, bool ok, string detail = "");

/// <summary>
/// Checks of the pure conveyor rules (<see cref="CornerMath"/>, <see cref="BubbleState"/>, <see cref="ConveyorWire"/>,
/// <see cref="FilterCatalogRules"/>). Run by tests/Conveyors/OfflineTests and again on the game's Mono runtime by the in-game
/// self-test (mono.*).
/// </summary>
public static class ConveyorRuleChecks
{
	public static void Run(CheckFn check)
	{
		Corner(check);
		Bubble(check);
		Wire(check);
		Catalog(check);
	}

	private static readonly string[] Names = { "N", "E", "S", "W" };

	/// <summary>Independent model of vanilla PushItems / GrabItems: quarter turns of a (x, z) vector, clockwise seen from above.</summary>
	private static (int x, int z) Turn((int x, int z) v, int quarters)
	{
		for (int i = 0; i < CornerMath.Wrap(quarters); i++)
		{
			v = (v.z, -v.x);
		}
		return v;
	}

	private static void Corner(CheckFn check)
	{
		int ok = 0;
		for (int input = 0; input < 4; input++)
		{
			for (int output = 0; output < 4; output++)
			{
				string name = "corner.pair." + Names[input] + "-" + Names[output];
				bool made = CornerMath.TryFromInOut(input, output, out int facing, out int target);
				if (input == output)
				{
					check(name + ".rejected", !made, "same side must be refused");
					continue;
				}
				CornerMath.ToInOut(facing, target, out int backIn, out int backOut);
				// vanilla: grab from Forward(-1), push to Rotation ⊗ Target (Up = forward, Right = +X of an unturned grabber)
				(int x, int z) forward = Turn((0, 1), facing);
				(int x, int z) grabFrom = (-forward.x, -forward.z);
				(int x, int z) rel = target == CornerMath.OrientRight ? (1, 0) : target == CornerMath.OrientLeft ? (-1, 0) : (0, 1);
				(int x, int z) pushTo = Turn(rel, facing);
				bool vanilla = grabFrom == CornerMath.Offset(input) && pushTo == CornerMath.Offset(output);
				bool pass = made && backIn == input && backOut == output && vanilla && target != CornerMath.OrientDown;
				if (pass)
				{
					ok++;
				}
				check(name, pass, "facing " + Names[facing] + " target " + target + " back " + backIn + "/" + backOut + " vanilla " + vanilla);
			}
		}
		check("corner.all-12-expressible", ok == 12, ok + " of 12");
		check("corner.known.from-south-straight", CornerMath.TryFromInOut(CornerMath.South, CornerMath.North, out int f1, out int t1) && f1 == CornerMath.North && t1 == CornerMath.OrientUp, f1 + "/" + t1);
		check("corner.known.from-north-to-east-is-left", CornerMath.TryFromInOut(CornerMath.North, CornerMath.East, out int f2, out int t2) && f2 == CornerMath.South && t2 == CornerMath.OrientLeft, f2 + "/" + t2);
		check("corner.known.from-west-to-south-is-right", CornerMath.TryFromInOut(CornerMath.West, CornerMath.South, out int f3, out int t3) && f3 == CornerMath.East && t3 == CornerMath.OrientRight, f3 + "/" + t3);
		check("corner.out-of-range", !CornerMath.TryFromInOut(-1, 2, out _, out _) && !CornerMath.TryFromInOut(0, 4, out _, out _));
		CornerMath.ToInOut(CornerMath.East, CornerMath.OrientNull, out int nIn, out int nOut);
		check("corner.null-target-is-up", nIn == CornerMath.West && nOut == CornerMath.East, nIn + "/" + nOut);
		(float x, float z, int want)[] fw =
		{
			(0f, 1f, 0), (1f, 0f, 1), (0f, -1f, 2), (-1f, 0f, 3), (0.01f, 0.9999f, 0), (0.9999f, -0.01f, 1), (-0.01f, -0.9999f, 2), (-0.9999f, 0.02f, 3), (0.7f, 0.71f, 0), (0.71f, 0.7f, 1)
		};
		foreach ((float x, float z, int want) in fw)
		{
			int got = CornerMath.FacingFromForward(x, z);
			check("corner.facing-of-forward." + x.ToString(System.Globalization.CultureInfo.InvariantCulture) + "_" + z.ToString(System.Globalization.CultureInfo.InvariantCulture), got == want, got + " want " + want);
		}
		bool yaw = true;
		for (int f = 0; f < 4; f++)
		{
			double r = CornerMath.YawRadians(f);
			(int x, int z) o = CornerMath.Offset(f);
			yaw &= Math.Abs(Math.Sin(r) - o.x) < 1e-5 && Math.Abs(Math.Cos(r) - o.z) < 1e-5 && CornerMath.FacingFromForward((float)Math.Sin(r), (float)Math.Cos(r)) == f;
		}
		check("corner.yaw-matches-offset", yaw);
		check("corner.wrap", CornerMath.Wrap(-1) == 3 && CornerMath.Wrap(5) == 1 && CornerMath.Opposite(3) == 1);
	}

	private static void Bubble(CheckFn check)
	{
		BubbleState s = BubbleState.FromInOut(CornerMath.South, CornerMath.North);
		check("bubble.initial", s.ToString() == "B.R." && s.CanConfirm, s.ToString());
		s.LeftClick(CornerMath.East);
		check("bubble.left-moves-blue", s.ToString() == ".BR." && s.TryGet(out int i1, out int o1) && i1 == CornerMath.South && o1 == CornerMath.East, s.ToString());
		s.LeftClick(CornerMath.East);
		check("bubble.left-on-blue-grays", s.ToString() == "..R." && !s.CanConfirm, s.ToString());
		s.RightClick(CornerMath.West);
		check("bubble.right-moves-red", s.ToString() == "...R" && !s.CanConfirm, s.ToString());
		s.LeftClick(CornerMath.West);
		check("bubble.left-on-red-becomes-blue", s.ToString() == "...B" && s.Count(BubbleCell.Red) == 0, s.ToString());
		s.RightClick(CornerMath.West);
		check("bubble.right-on-blue-becomes-red", s.ToString() == "...R", s.ToString());
		s.RightClick(CornerMath.West);
		check("bubble.right-on-red-grays", s.ToString() == "....", s.ToString());
		s.RightClick(CornerMath.North);
		s.LeftClick(CornerMath.South);
		check("bubble.confirm-one-each", s.CanConfirm && s.TryGet(out int i2, out int o2) && i2 == CornerMath.North && o2 == CornerMath.South, s.ToString());
		s.LeftClick(9);
		s.RightClick(-1);
		check("bubble.out-of-range-ignored", s.ToString() == "R.B.", s.ToString());
		BubbleState bad = BubbleState.FromInOut(2, 2);
		check("bubble.same-side-initial", bad.ToString() == "..R." && !bad.CanConfirm, bad.ToString());
	}

	private static void Wire(CheckFn check)
	{
		ConveyorState st = new ConveyorState
		{
			Appliance = -1238047163,
			Smart = true,
			Rotatable = true,
			Filter = 1234,
			FilterComps = new[] { 1234, -5, 77 },
			Facing = 3,
			Target = CornerMath.OrientLeft,
			Relevant = new List<FilterEntry> { FilterEntry.Plain(10), new FilterEntry(-20, new[] { 1, 2, -3 }), FilterEntry.Plain(30) }
		};
		string text = ConveyorWire.FormatState(st);
		bool parsed = ConveyorWire.TryParseState(text, out ConveyorState back);
		check("wire.state-roundtrip", parsed && back.Appliance == st.Appliance && back.Smart && back.Rotatable && back.Filter == 1234 && back.FilterComps.SequenceEqual(st.FilterComps) && back.Facing == 3 && back.Target == CornerMath.OrientLeft && !back.Truncated && back.Relevant.Select(e => e.Key).SequenceEqual(st.Relevant.Select(e => e.Key)), text);
		check("wire.state-no-separators-in-values", !text.Contains("==") && text.Split(';').All(p => p == ConveyorWire.Version || p.IndexOf('=') > 0), text);
		check("wire.state-rejects-garbage", !ConveyorWire.TryParseState("", out _) && !ConveyorWire.TryParseState("c0;app=1", out _) && !ConveyorWire.TryParseState("c1;app=x", out _) && !ConveyorWire.TryParseState("c1;rel=1:", out _) && !ConveyorWire.TryParseState("c1;rel=0", out _));
		List<FilterEntry> many = Enumerable.Range(1, 5000).Select(i => new FilterEntry(i * 7919, new[] { i, i + 1 })).ToList();
		string big = ConveyorWire.FormatState(new ConveyorState { Smart = true, Relevant = many });
		check("wire.state-truncates-relevant", ConveyorWire.TryParseState(big, out ConveyorState cut) && cut.Truncated && cut.Relevant.Count > 100 && cut.Relevant.Count < many.Count && big.Length < ConveyorWire.MaxRelevantChars + 200, "length " + big.Length + ", entries " + cut?.Relevant.Count);
		ConveyorSet set = new ConveyorSet { X = -3, Z = 12, HasFilter = true, Filter = 55, FilterComps = new[] { 55 }, HasDirection = true, Input = 2, Output = 1 };
		bool ps = ConveyorWire.TryParseSet(ConveyorWire.FormatSet(set), out ConveyorSet sb, out string err);
		check("wire.set-roundtrip", ps && sb.X == -3 && sb.Z == 12 && sb.HasFilter && sb.Filter == 55 && sb.FilterComps.SequenceEqual(new[] { 55 }) && sb.HasDirection && sb.Input == 2 && sb.Output == 1, ConveyorWire.FormatSet(set) + " " + err);
		bool pc = ConveyorWire.TryParseSet(ConveyorWire.FormatSet(new ConveyorSet { X = 1, Z = 2, HasFilter = true, Filter = 0 }), out ConveyorSet clear, out _);
		check("wire.set-clear", pc && clear.HasFilter && clear.Filter == 0 && clear.FilterComps.Length == 0 && !clear.HasDirection);
		bool pd = ConveyorWire.TryParseSet(ConveyorWire.FormatSet(new ConveyorSet { X = 1, Z = 2, HasDirection = true, Input = 0, Output = 3 }), out ConveyorSet dir, out _);
		check("wire.set-direction-only", pd && !dir.HasFilter && dir.HasDirection && dir.Input == 0 && dir.Output == 3);
		string[] bad =
		{
			"c1;x=1;z=2", "c1;x=1;z=2;io=1,1", "c1;x=1;z=2;io=0,4", "c1;x=1;z=2;io=1", "c1;x=1;z=2;f=0;fc=3", "c1;x=1;z=2;f=5;fc=",
			"c1;x=1;z=2;f=5;fc=" + string.Join(".", Enumerable.Range(1, 16)), "c1;z=2;f=5;fc=5", "c1;x=a;z=2;f=5;fc=5", "c2;x=1;z=2;f=5;fc=5", "c1;x=1;z=2;f=5;fc=5;bogus"
		};
		check("wire.set-rejects-invalid", bad.All(b => !ConveyorWire.TryParseSet(b, out _, out _)), string.Join(" | ", bad.Where(b => ConveyorWire.TryParseSet(b, out _, out _))));
		check("wire.set-accepts-15-components", ConveyorWire.TryParseSet("c1;x=1;z=2;f=5;fc=" + string.Join(".", Enumerable.Range(1, 15)), out ConveyorSet c15, out _) && c15.FilterComps.Length == 15);
		check("wire.entry-key-order-free", new FilterEntry(9, new[] { 3, 1, 2 }).Key == new FilterEntry(9, new[] { 2, 3, 1 }).Key && new FilterEntry(9, null).IsPlain && new FilterEntry(9, new int[0]).Key == "9");
		// Every refusal the host / QolNet / the client can give has its own localized text (no raw English code in the status line).
		string[] codes = { "gone", "not-smart", "not-corner", "bad-item", "bad-direction", "bad direction", "bad request", "bad filter", "bad filter components", "nothing to set", ConveyorWire.ModuleOffCode, "no game", "no connection", "timeout" };
		check("wire.error-codes-localized", codes.All(c => ConveyorWire.ErrorKey(c) != null && ConveyorWire.ErrorKey(c).StartsWith("conv.err.", StringComparison.Ordinal)) && ConveyorWire.ErrorKey("something else") == null && ConveyorWire.ErrorKey(null) == null, string.Join(",", codes.Where(c => ConveyorWire.ErrorKey(c) == null)));
	}

	private static void Catalog(CheckFn check)
	{
		Dictionary<int, int[]> graph = new Dictionary<int, int[]>
		{
			[1] = new[] { 2, 3 },
			[2] = new[] { 4, 1 },
			[3] = new[] { 4, 5 },
			[5] = new[] { 6 },
			[6] = new[] { 5, 0 }
		};
		IEnumerable<int> Next(int id) => graph.TryGetValue(id, out int[] n) ? n : null;
		List<int> c = FilterCatalogRules.Closure(new[] { 1, 0, 1 }, Next);
		check("catalog.closure-bfs-order", c.SequenceEqual(new[] { 1, 2, 3, 4, 5, 6 }), string.Join(",", c));
		check("catalog.closure-max", FilterCatalogRules.Closure(new[] { 1 }, Next, 3).Count == 3);
		check("catalog.closure-throwing-next", FilterCatalogRules.Closure(new[] { 7, 8 }, id => throw new InvalidOperationException()).SequenceEqual(new[] { 7, 8 }));
		GroupSet[] sets =
		{
			new GroupSet { Items = new[] { 100 }, Min = 1 },
			new GroupSet { Items = new[] { 200, 201, 202 }, Min = 2, RequiresUnlock = true },
			new GroupSet { Items = new[] { 300 }, Min = 0 }
		};
		int[] all = FilterCatalogRules.MinConfiguration(sets, id => true);
		int[] some = FilterCatalogRules.MinConfiguration(sets, id => id != 200);
		int[] none = FilterCatalogRules.MinConfiguration(new[] { new GroupSet { Items = new[] { 1 }, Min = 0 } }, id => true);
		check("catalog.min-config", all.SequenceEqual(new[] { 100, 200, 201 }) && some.SequenceEqual(new[] { 100, 201, 202 }) && none == null, string.Join(",", all) + " / " + string.Join(",", some));
		int[] capped = FilterCatalogRules.MinConfiguration(new[] { new GroupSet { Items = Enumerable.Range(1, 30).ToArray(), Min = 30 } }, null);
		check("catalog.min-config-capped", capped.Length == ConveyorWire.MaxComponents);
		check("catalog.first-name", FilterCatalogRules.FirstName("res", null, " ", "?", " Burger ") == "Burger" && FilterCatalogRules.FirstName("res", "", null) == "res");
		check("catalog.pretty-resource", FilterCatalogRules.PrettyResource("Tomato  -  Chopped") == "Tomato - Chopped" && FilterCatalogRules.PrettyResource("Burger_Bun ") == "Burger Bun" && FilterCatalogRules.PrettyResource(null) == "");
		check("catalog.search", FilterCatalogRules.Matches("", "x") && FilterCatalogRules.Matches("tom chop", "Tomato - Chopped") && FilterCatalogRules.Matches("TOM", "tomato") && !FilterCatalogRules.Matches("tom fry", "Tomato - Chopped") && FilterCatalogRules.Matches("番茄", "切好的番茄") && FilterCatalogRules.Matches("bun", "汉堡", "Burger Bun") && !FilterCatalogRules.Matches("x", null, ""));
		List<FilterEntry> entries = new List<FilterEntry> { FilterEntry.Plain(5), new FilterEntry(6, new[] { 1, 2 }), new FilterEntry(6, new[] { 1, 3 }) };
		check("catalog.index-of-filter", FilterCatalogRules.IndexOfFilter(entries, 6, new[] { 3, 1 }) == 2 && FilterCatalogRules.IndexOfFilter(entries, 5, new[] { 5 }) == 0 && FilterCatalogRules.IndexOfFilter(entries, 5, null) == 0 && FilterCatalogRules.IndexOfFilter(entries, 0, null) == -1 && FilterCatalogRules.IndexOfFilter(entries, 6, new[] { 9 }) == -1);
		List<FilterEntry> d = FilterCatalogRules.Distinct(new[] { FilterEntry.Plain(5), new FilterEntry(5, new[] { 5 }), new FilterEntry(6, new[] { 2, 1 }), new FilterEntry(6, new[] { 1, 2 }), FilterEntry.Plain(0) });
		check("catalog.distinct", d.Count == 2, string.Join(",", d));
	}
}
