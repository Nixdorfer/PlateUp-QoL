using System;
using System.Collections.Generic;
using System.Linq;

namespace PlateUpQoL.Takeout.Logic;

/// <summary>
/// The pure checks of the takeout rules and the state codec. Run by tests/Takeout/OfflineTests (two cultures) and again on the game's
/// Mono runtime by the in-game self-test (mono.offline-checks). <c>report(name, ok, detail)</c> gets one call per check.
/// </summary>
public static class TakeoutRuleChecks
{
	/// <summary>Number of checks <see cref="Run"/> reports (the self-test expects exactly this many passes).</summary>
	public const int Count = 70;

	private static TakeoutEdge Wall => new TakeoutEdge { NeighbourOutside = true, Wall = true };

	private static TakeoutEdge Door => new TakeoutEdge { NeighbourOutside = true, Wall = false };

	private static TakeoutEdge InnerWall => new TakeoutEdge { NeighbourOutside = false, Wall = true };

	private static TakeoutEdge Open => new TakeoutEdge();

	public static void Run(Action<string, bool, string> report)
	{
		void Check(string name, bool ok, string detail = "") => report(name, ok, detail);

		// ---------------------------------------------------------------- placement
		TakeoutTileFacts middle = new TakeoutTileFacts { Inside = true, Up = Open, Right = Open, Left = Open, Down = Open };
		Check("place.middle-of-room-refused", !TakeoutRules.MayPlace(middle));
		TakeoutTileFacts north = new TakeoutTileFacts { Inside = true, Up = Wall, Right = Open, Left = Open, Down = Open };
		Check("place.outer-wall-allowed", TakeoutRules.MayPlace(north) && TakeoutRules.ValidSides(north).SequenceEqual(new[] { TakeoutSide.Up }));
		TakeoutTileFacts door = new TakeoutTileFacts { Inside = true, Up = Door, Right = Open, Left = Open, Down = Open };
		Check("place.outer-door-refused", !TakeoutRules.MayPlace(door));
		TakeoutTileFacts inner = new TakeoutTileFacts { Inside = true, Up = InnerWall, Right = Open, Left = Open, Down = Open };
		Check("place.inner-wall-refused", !TakeoutRules.MayPlace(inner));
		TakeoutTileFacts outside = new TakeoutTileFacts { Inside = false, Up = Wall };
		Check("place.outside-or-garden-refused", !TakeoutRules.MayPlace(outside));
		TakeoutTileFacts corner = new TakeoutTileFacts { Inside = true, Up = Wall, Right = Wall, Left = Open, Down = Open };
		List<TakeoutSide> cs = TakeoutRules.ValidSides(corner);
		Check("place.corner-two-sides-preferred-order", cs.SequenceEqual(new[] { TakeoutSide.Up, TakeoutSide.Right }), string.Join(",", cs));
		TakeoutTileFacts south = new TakeoutTileFacts { Inside = true, Up = InnerWall, Right = Open, Left = Open, Down = Wall };
		Check("place.inner-wall-first-still-picks-outer", TakeoutRules.ChooseSide(TakeoutRules.ValidSides(south), null) == TakeoutSide.Down);
		Check("place.choose-keeps-current", TakeoutRules.ChooseSide(cs, TakeoutSide.Right) == TakeoutSide.Right);
		Check("place.choose-replaces-invalid", TakeoutRules.ChooseSide(cs, TakeoutSide.Down) == TakeoutSide.Up);
		Check("place.choose-none", TakeoutRules.ChooseSide(new List<TakeoutSide>(), TakeoutSide.Up) == null);
		Check("serve.outer-wall-facing", TakeoutRules.Serves(north, TakeoutSide.Up) && TakeoutRules.Serves(corner, TakeoutSide.Right));
		Check("serve.wrong-facing-refused", !TakeoutRules.Serves(north, TakeoutSide.Down) && !TakeoutRules.Serves(south, TakeoutSide.Up));
		Check("serve.middle-or-outside-refused", !TakeoutRules.Serves(middle, TakeoutSide.Up) && !TakeoutRules.Serves(outside, TakeoutSide.Up) && !TakeoutRules.Serves(door, TakeoutSide.Up));
		Check("rotate.corner-cycles", TakeoutRules.NextSide(cs, TakeoutSide.Up) == TakeoutSide.Right && TakeoutRules.NextSide(cs, TakeoutSide.Right) == TakeoutSide.Up);
		Check("rotate.single-wall-none", TakeoutRules.NextSide(TakeoutRules.ValidSides(north), TakeoutSide.Up) == null);
		Check("rotate.cw-like-vanilla", TakeoutRules.RotateCW(TakeoutSide.Right) == TakeoutSide.Down && TakeoutRules.RotateCW(TakeoutSide.Down) == TakeoutSide.Left && TakeoutRules.RotateCW(TakeoutSide.Left) == TakeoutSide.Up && TakeoutRules.RotateCW(TakeoutSide.Up) == TakeoutSide.Right);
		Check("side.offsets", TakeoutRules.Offset(TakeoutSide.Up) == (0, 1) && TakeoutRules.Offset(TakeoutSide.Down) == (0, -1) && TakeoutRules.Offset(TakeoutSide.Right) == (1, 0) && TakeoutRules.Offset(TakeoutSide.Left) == (-1, 0));
		Check("side.of-vector", TakeoutRules.SideOf(0.02f, 0.99f) == TakeoutSide.Up && TakeoutRules.SideOf(-1f, 0.1f) == TakeoutSide.Left && TakeoutRules.SideOf(0.9f, 0f) == TakeoutSide.Right && TakeoutRules.SideOf(0f, -1f) == TakeoutSide.Down && TakeoutRules.SideOf(0.1f, 0.1f) == null);
		Check("side.roundtrip", TakeoutRules.PreferredOrder.All(s => TakeoutRules.SideOf(TakeoutRules.Offset(s).dx, TakeoutRules.Offset(s).dz) == s));
		Check("wall.match-outside-segment", TakeoutRules.IsShelfWall(3f, 4f, TakeoutSide.Up, 3f, 4.5f) && TakeoutRules.IsShelfWall(-2f, 0f, TakeoutSide.Left, -2.5f, 0f));
		Check("wall.other-segments-kept", !TakeoutRules.IsShelfWall(3f, 4f, TakeoutSide.Up, 3f, 3.5f) && !TakeoutRules.IsShelfWall(3f, 4f, TakeoutSide.Up, 3.5f, 4f) && !TakeoutRules.IsShelfWall(3f, 4f, TakeoutSide.Up, 4f, 4.5f));

		// ---------------------------------------------------------------- orders of a day
		Check("plan.zero-groups", TakeoutRules.PlannedOrders(0, 0.25f, 0.0) == 0);
		Check("plan.zero-rate", TakeoutRules.PlannedOrders(12, 0f, 0.0) == 0 && TakeoutRules.PlannedOrders(12, -1f, 0.0) == 0 && TakeoutRules.PlannedOrders(12, float.NaN, 0.0) == 0);
		Check("plan.exact", TakeoutRules.PlannedOrders(12, 0.25f, 0.99) == 3);
		Check("plan.fraction-roll-low", TakeoutRules.PlannedOrders(10, 0.25f, 0.1) == 3, TakeoutRules.PlannedOrders(10, 0.25f, 0.1).ToString());
		Check("plan.fraction-roll-high", TakeoutRules.PlannedOrders(10, 0.25f, 0.6) == 2);
		Check("plan.rate-above-one", TakeoutRules.PlannedOrders(4, 2f, 0.5) == 8);
		List<float> times = TakeoutRules.PlanTimes(20, 0.2f, 0.6f, new Random(7));
		Check("plan.times-sorted-in-window", times.Count == 20 && times.All(t => t >= 0.2f && t < 0.6f) && times.SequenceEqual(times.OrderBy(t => t)));
		List<float> fb = TakeoutRules.PlanTimes(5, 0.5f, 0.5f, new Random(1));
		Check("plan.times-empty-window-fallback", fb.Count == 5 && fb.All(t => t >= TakeoutRules.FallbackStart && t < TakeoutRules.FallbackEnd));
		Check("plan.times-none", TakeoutRules.PlanTimes(0, 0f, 1f, new Random(1)).Count == 0);
		Check("day.spawn-only-while-open", TakeoutRules.MaySpawn(0.99f) && !TakeoutRules.MaySpawn(1f) && !TakeoutRules.MaySpawn(1.2f));
		Check("day.cancel-after-last-group", TakeoutRules.ShouldCancelAll(1.05f, 0) && !TakeoutRules.ShouldCancelAll(1.05f, 1) && !TakeoutRules.ShouldCancelAll(0.7f, 0));

		// ---------------------------------------------------------------- slots, dishes, shelves
		Check("slot.first-free", TakeoutRules.FreeSlot(new int[0]) == 0 && TakeoutRules.FreeSlot(new[] { 0, 2 }) == 1 && TakeoutRules.FreeSlot(new[] { 1, 2, 3 }) == 0);
		Check("slot.full", TakeoutRules.FreeSlot(new[] { 0, 1, 2, 3 }) == -1 && TakeoutRules.SlotsPerShelf == 4);
		Check("slot.ignores-bad", TakeoutRules.FreeSlot(new[] { -1, 7, 0 }) == 1 && TakeoutRules.FreeSlot(null) == 0);
		List<TakeoutMenuDish> menu = new List<TakeoutMenuDish> { new TakeoutMenuDish(11, 1f), new TakeoutMenuDish(22, 3f), new TakeoutMenuDish(33, 0f) };
		Check("dish.weighted-low", TakeoutRules.PickDish(menu, null, 0.1) == 0);
		Check("dish.weighted-high", TakeoutRules.PickDish(menu, null, 0.5) == 1 && TakeoutRules.PickDish(menu, null, 1.0) == 1);
		Check("dish.zero-weight-never", Enumerable.Range(0, 50).All(i => TakeoutRules.PickDish(menu, null, i / 50.0) != 2));
		Check("dish.one-per-id-on-a-shelf", TakeoutRules.PickDish(menu, new HashSet<int> { 22 }, 0.9) == 0 && TakeoutRules.PickDish(menu, new HashSet<int> { 11 }, 0.0) == 1);
		Check("dish.none-left", TakeoutRules.PickDish(menu, new HashSet<int> { 11, 22 }, 0.5) == -1 && TakeoutRules.PickDish(new List<TakeoutMenuDish>(), null, 0.5) == -1);
		Check("shelf.fewest-orders", TakeoutRules.PickShelf(new[] { 3, 1, 2 }, null) == 1);
		Check("shelf.skip-full-and-unable", TakeoutRules.PickShelf(new[] { 4, 0, 1 }, i => i != 1) == 2 && TakeoutRules.PickShelf(new[] { 4, 4 }, null) == -1);
		Check("shelf.tie-lower-index", TakeoutRules.PickShelf(new[] { 1, 1 }, null) == 0);

		// ---------------------------------------------------------------- patience, timeout, price
		Check("patience.tick", Math.Abs(TakeoutRules.Tick(90f, 0.5f) - 89.5f) < 1e-4f && TakeoutRules.Tick(0.2f, 1f) == 0f);
		Check("patience.paused", TakeoutRules.Tick(42f, 0f) == 42f && TakeoutRules.Tick(42f, -1f) == 42f);
		Check("patience.timed-out", TakeoutRules.TimedOut(0f) && !TakeoutRules.TimedOut(0.01f));
		Check("timeout.vanilla-softcore-life", TakeoutRules.Timeout(longRun: false) == TakeoutTimeoutOutcome.LoseLife);
		Check("timeout.longrun-coins", TakeoutRules.Timeout(longRun: true) == TakeoutTimeoutOutcome.LongRunCharge);
		Check("reward.plain", TakeoutRules.Reward(15, 0, 0, false, 10f, 90f) == 15);
		Check("reward.components-and-boosts", TakeoutRules.Reward(15, 4, 3, false, 1f, 90f) == 22);
		Check("reward.pay-by-patience-ceil", TakeoutRules.Reward(10, 0, 0, true, 45f, 90f) == 5 && TakeoutRules.Reward(10, 0, 0, true, 46f, 90f) == 6);
		Check("reward.never-negative", TakeoutRules.Reward(-5, 0, 0, false, 1f, 1f) == 0 && TakeoutRules.Reward(10, 0, 0, true, -3f, 90f) == 0);
		Check("band.thresholds", TakeoutRules.Band(0.9f) == 0 && TakeoutRules.Band(0.5f) == 1 && TakeoutRules.Band(0.25f) == 1 && TakeoutRules.Band(0.24f) == 2);
		Check("ratio.clamped", TakeoutRules.Ratio(120f, 90f) == 1f && TakeoutRules.Ratio(-1f, 90f) == 0f && TakeoutRules.Ratio(5f, 0f) == 1f);
		Check("defaults", TakeoutRules.RateDefault == 0.25f && TakeoutRules.PatienceDefault == 90 && TakeoutRules.PriceDefault == 80);

		// ---------------------------------------------------------------- rider tween
		Check("rider.arrive-starts-far", Math.Abs(TakeoutRules.RiderDistance(0f, leaving: false) - TakeoutRules.RiderTravel) < 1e-4f);
		Check("rider.arrive-ends-at-shelf", TakeoutRules.RiderDistance(TakeoutRules.RiderTweenSeconds, leaving: false) == 0f && TakeoutRules.RiderDistance(99f, leaving: false) == 0f);
		Check("rider.leave", TakeoutRules.RiderDistance(0f, leaving: true) == 0f && Math.Abs(TakeoutRules.RiderDistance(TakeoutRules.RiderTweenSeconds, leaving: true) - TakeoutRules.RiderTravel) < 1e-4f);
		float half = TakeoutRules.RiderDistance(TakeoutRules.RiderTweenSeconds / 2f, leaving: false);
		Check("rider.smooth-midpoint", half > 0.3f * TakeoutRules.RiderTravel && half < 0.7f * TakeoutRules.RiderTravel, half.ToString());
		Check("rider.gone", !TakeoutRules.RiderGone(0.5f) && TakeoutRules.RiderGone(TakeoutRules.RiderTweenSeconds));

		// ---------------------------------------------------------------- codec + client state
		TakeoutSnapshot snap = new TakeoutSnapshot { Seq = 42 };
		TakeoutShelfState a = new TakeoutShelfState { X = -3, Z = 7 };
		a.Orders.Add(new TakeoutOrderState { Id = "t12v1", Slot = 0, ItemId = -1234567, Components = new[] { 5, -6 }, RemainSec = 61.5f, TotalSec = 90f, Rate = 1f });
		a.Orders.Add(new TakeoutOrderState { Id = "t13v1", Slot = 2, ItemId = 99, RemainSec = 10f, TotalSec = 90f, Rate = 0f });
		snap.Shelves.Add(a);
		snap.Shelves.Add(new TakeoutShelfState { X = 4, Z = -1 });
		string wire = TakeoutStateCodec.Encode(snap);
		TakeoutSnapshot back = TakeoutStateCodec.Decode(wire);
		Check("codec.roundtrip", back != null && back.Seq == 42 && back.Shelves.Count == 2 && back.OrderCount == 2 && back.Find(-3, 7).Orders[0].Components.SequenceEqual(new[] { 5, -6 }) && back.Find(-3, 7).Orders[1].Slot == 2 && back.Find(-3, 7).Orders[0].Id == "t12v1" && Math.Abs(back.Find(-3, 7).Orders[0].RemainSec - 61.5f) < 1e-3f, wire.Replace("\n", " | "));
		Check("codec.ascii-invariant", wire.All(c => c < 128) && !wire.Contains(","), wire.Replace("\n", " | "));
		Check("codec.rejects-garbage", TakeoutStateCodec.Decode(null) == null && TakeoutStateCodec.Decode("") == null && TakeoutStateCodec.Decode("orders1 3") == null && TakeoutStateCodec.Decode("takeout1 x") == null);
		TakeoutSnapshot tolerant = TakeoutStateCodec.Decode("takeout1 5\nS 1 2\nX future line\nO 1 id 7 - 5 10 1\nO bad\n");
		Check("codec.skips-unknown-lines", tolerant != null && tolerant.OrderCount == 1 && tolerant.Shelves[0].Orders[0].Slot == 1);
		TakeoutSnapshot empty = TakeoutStateCodec.Decode(TakeoutStateCodec.Encode(new TakeoutSnapshot { Seq = 1 }));
		Check("codec.empty", empty != null && empty.Shelves.Count == 0 && empty.OrderCount == 0);
		TakeoutClientState state = new TakeoutClientState();
		state.Apply(back, 100f);
		List<TakeoutOrderState> now = state.For(-3, 7, 102f);
		Check("client.extrapolates-by-rate", now.Count == 2 && Math.Abs(now[0].RemainSec - 59.5f) < 1e-3f && Math.Abs(now[1].RemainSec - 10f) < 1e-3f);
		Check("client.never-below-zero", state.For(-3, 7, 500f).All(o => o.RemainSec >= 0f) && state.For(-3, 7, 500f)[0].RemainSec == 0f);
		Check("client.other-tile-empty", state.For(0, 0, 100f).Count == 0 && state.Total == 2);
		state.Apply(new TakeoutSnapshot { Seq = 41 }, 101f);
		Check("client.old-seq-ignored", state.Last.Seq == 42);
		state.Apply(new TakeoutSnapshot { Seq = 43 }, 103f);
		state.Clear();
		Check("client.clear", state.Total == 0 && state.For(-3, 7, 104f).Count == 0);
	}
}
