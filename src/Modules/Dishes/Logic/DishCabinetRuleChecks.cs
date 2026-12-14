using System;
using System.Collections.Generic;
using System.Linq;

namespace PlateUpQoL.Dishes.Logic;

/// <summary>
/// Checks of the pure Dish Cabinet rules (<see cref="DishCabinetRules"/>). Run by tests/Dishes/OfflineTests and again on the
/// game's Mono runtime by the in-game self-test (mono.*).
/// </summary>
public static class DishCabinetRuleChecks
{
	public static void Run(Action<string, bool, string> check)
	{
		Constants(check);
		Duration(check);
		AutoStart(check);
		Unload(check);
		Directions(check);
	}

	private static bool Near(float a, float b) => Math.Abs(a - b) < 0.0001f;

	private static void Constants(Action<string, bool, string> check)
	{
		check("capacity.eight", DishCabinetRules.Capacity == 8, "");
		check("speed.range-k-u4", Near(DishCabinetRules.SpeedMin, 0.5f) && Near(DishCabinetRules.SpeedMax, 5f) && Near(DishCabinetRules.SpeedDefault, 1f), "0.5 .. 5, default 1 (= vanilla)");
		check("speed.steps-hit-ends", Near((DishCabinetRules.SpeedMax - DishCabinetRules.SpeedMin) / DishCabinetRules.SpeedStep % 1f, 0f), "");
		check("properties.no-spills", DishCabinetRules.DroppedProperties.SequenceEqual(new[] { "CCausesSpills" }), "");
		check("properties.added", DishCabinetRules.AddedProperties.SequenceEqual(new[] { "CDisplayDuration", "CApplianceSinkBin" }), "");
		check("price.next-tier", DishCabinetRules.NextPriceTier("Medium") == "Expensive" && DishCabinetRules.NextPriceTier("Cheap") == "MediumCheap" && DishCabinetRules.NextPriceTier("MediumCheap") == "Medium", "");
		check("price.top-and-unknown-stay", DishCabinetRules.NextPriceTier("ExtremelyExpensive") == "ExtremelyExpensive" && DishCabinetRules.NextPriceTier("DecoMedium") == "DecoMedium" && DishCabinetRules.NextPriceTier(null) == null, "");
		check("shown.clamped", DishCabinetRules.ShownPlates(-1, 8) == 0 && DishCabinetRules.ShownPlates(3, 8) == 3 && DishCabinetRules.ShownPlates(8, 8) == 8 && DishCabinetRules.ShownPlates(99, 8) == 8 && DishCabinetRules.ShownPlates(6, 4) == 4, "");
	}

	private static void Duration(Action<string, bool, string> check)
	{
		check("total.default-is-vanilla", Near(DishCabinetRules.WashTotal(10f, 1f), 10f), "K-U4: default = vanilla Dish Washer");
		check("total.half-speed-doubles", Near(DishCabinetRules.WashTotal(10f, 0.5f), 20f), "");
		check("total.speed5-fifth", Near(DishCabinetRules.WashTotal(10f, 5f), 2f), "");
		check("total.speed2", Near(DishCabinetRules.WashTotal(12f, 2f), 6f), "");
		check("total.clamped-low", Near(DishCabinetRules.WashTotal(10f, 0.1f), 20f) && Near(DishCabinetRules.WashTotal(10f, 0.49f), 20f), "below 0.5 = 0.5");
		check("total.clamped-high", Near(DishCabinetRules.WashTotal(10f, 9f), 2f), "above 5 = 5");
		check("total.bad-speed-default", Near(DishCabinetRules.WashTotal(10f, float.NaN), 10f) && Near(DishCabinetRules.WashTotal(10f, 0f), 10f) && Near(DishCabinetRules.WashTotal(10f, -3f), 10f) && Near(DishCabinetRules.WashTotal(10f, float.PositiveInfinity), 10f), "");
		check("total.bad-vanilla-fallback", Near(DishCabinetRules.WashTotal(0f, 1f), DishCabinetRules.FallbackVanillaTotal) && Near(DishCabinetRules.WashTotal(float.NaN, 2f), DishCabinetRules.FallbackVanillaTotal / 2f) && Near(DishCabinetRules.WashTotal(-4f, 1f), DishCabinetRules.FallbackVanillaTotal), "");
		check("total.monotonic", Enumerable.Range(0, 18).All(i => DishCabinetRules.WashTotal(10f, 0.5f + i * 0.25f) > DishCabinetRules.WashTotal(10f, 0.75f + i * 0.25f)), "faster = shorter over every F1 step");
		check("sync.idle-differs", DishCabinetRules.ShouldSyncTotal(10f, 2f, durationActive: false), "");
		check("sync.idle-same", !DishCabinetRules.ShouldSyncTotal(2f, 2.00001f, durationActive: false), "");
		check("sync.never-while-washing", !DishCabinetRules.ShouldSyncTotal(10f, 2f, durationActive: true), "a running wash keeps its length");
	}

	private static DishCabinetState Full() => new DishCabinetState { Available = 8, Maximum = 8, HoldsDirty = true, Inactive = true };

	private static void AutoStart(Action<string, bool, string> check)
	{
		check("autostart.full-dirty-idle", DishCabinetRules.ShouldAutoStart(Full(), settingOn: true), "");
		check("autostart.setting-off", !DishCabinetRules.ShouldAutoStart(Full(), settingOn: false), "");
		DishCabinetState s = Full();
		s.Available = 7;
		check("autostart.seven-not", !DishCabinetRules.ShouldAutoStart(s, settingOn: true), "");
		s = Full();
		s.HoldsDirty = false;
		s.HoldsClean = true;
		check("autostart.clean-not", !DishCabinetRules.ShouldAutoStart(s, settingOn: true), "8 clean plates are not washed again");
		s = Full();
		s.Inactive = false;
		check("autostart.running-not", !DishCabinetRules.ShouldAutoStart(s, settingOn: true), "");
		s = Full();
		s.DurationActive = true;
		check("autostart.duration-active-not", !DishCabinetRules.ShouldAutoStart(s, settingOn: true), "");
		s = Full();
		s.Blocked = true;
		check("autostart.blocked-not", !DishCabinetRules.ShouldAutoStart(s, settingOn: true), "");
		s = Full();
		s.Maximum = 0;
		check("autostart.infinite-provider-not", !DishCabinetRules.ShouldAutoStart(s, settingOn: true), "Maximum 0 = infinite, never a cabinet");
	}

	private static DishCabinetState Clean(int n) => new DishCabinetState { Available = n, Maximum = 8, HoldsClean = true, Inactive = true };

	private static DishUnloadTarget Stack(int available, int max = 8) => new DishUnloadTarget { Exists = true, ProvidesPlate = true, Available = available, Maximum = max, Reachable = true };

	private static void Unload(Action<string, bool, string> check)
	{
		check("unload.clean-idle", DishCabinetRules.CanUnload(Clean(8), settingOn: true) && DishCabinetRules.CanUnload(Clean(1), settingOn: true), "");
		check("unload.setting-off", !DishCabinetRules.CanUnload(Clean(8), settingOn: false), "");
		check("unload.empty-not", !DishCabinetRules.CanUnload(Clean(0), settingOn: true), "");
		DishCabinetState s = Clean(8);
		s.HoldsClean = false;
		s.HoldsDirty = true;
		check("unload.dirty-not", !DishCabinetRules.CanUnload(s, settingOn: true), "");
		s = Clean(8);
		s.Inactive = false;
		check("unload.washing-not", !DishCabinetRules.CanUnload(s, settingOn: true), "");
		s = Clean(8);
		s.Blocked = true;
		check("unload.blocked-not", !DishCabinetRules.CanUnload(s, settingOn: true), "");
		s = Clean(8);
		s.DurationActive = true;
		check("unload.duration-active-not", !DishCabinetRules.CanUnload(s, settingOn: true), "");

		check("target.stack-with-room", DishCabinetRules.Accepts(Stack(3)), "");
		check("target.full-not", !DishCabinetRules.Accepts(Stack(8)), "");
		DishUnloadTarget t = Stack(0, 0);
		check("target.infinite-not", !DishCabinetRules.Accepts(t), "Maximum 0 = infinite source, never filled");
		t = Stack(2);
		t.ProvidesPlate = false;
		check("target.other-item-not", !DishCabinetRules.Accepts(t), "dirty plate rack, counter, sink");
		t = Stack(2);
		t.IsWasher = true;
		check("target.washer-not", !DishCabinetRules.Accepts(t), "a clean Dish Washer / cabinet next to it is no plate stack");
		t = Stack(2);
		t.PreventReturns = true;
		check("target.prevent-returns-not", !DishCabinetRules.Accepts(t), "");
		t = Stack(2);
		t.DirectInsertionOnly = true;
		check("target.direct-only-not", !DishCabinetRules.Accepts(t), "");
		t = Stack(2);
		t.Blocked = true;
		check("target.blocked-not", !DishCabinetRules.Accepts(t), "");
		t = Stack(2);
		t.Reachable = false;
		check("target.wall-between-not", !DishCabinetRules.Accepts(t), "");
		check("target.missing-not", !DishCabinetRules.Accepts(default(DishUnloadTarget)), "");

		DishUnloadTarget none = default(DishUnloadTarget);
		check("pick.first-in-order", DishCabinetRules.PickUnloadTarget(new[] { Stack(1), Stack(0), none, none }) == 0, "");
		check("pick.skips-full", DishCabinetRules.PickUnloadTarget(new[] { Stack(8), none, Stack(7), Stack(0) }) == 2, "");
		check("pick.back-last", DishCabinetRules.PickUnloadTarget(new[] { none, none, none, Stack(0) }) == 3, "");
		check("pick.none", DishCabinetRules.PickUnloadTarget(new[] { Stack(8), none, none, none }) == -1 && DishCabinetRules.PickUnloadTarget(new DishUnloadTarget[0]) == -1 && DishCabinetRules.PickUnloadTarget(null) == -1, "");
		DishUnloadTarget walled = Stack(0);
		walled.Reachable = false;
		check("pick.unreachable-skipped", DishCabinetRules.PickUnloadTarget(new List<DishUnloadTarget> { walled, Stack(4), none, none }) == 1, "");
	}

	private static string Steps(DishTileStep[] s) => string.Join(" ", s.Select(x => x.ToString()));

	private static void Directions(Action<string, bool, string> check)
	{
		// Identity rotation: forward +Z, the door (model front) faces -Z, the camera side.
		DishTileStep door = DishCabinetRules.DoorStep(0f, 1f);
		check("door.identity-faces-camera", door.X == 0 && door.Z == -1, door.ToString());
		check("door.turned", DishCabinetRules.DoorStep(1f, 0f).X == -1 && DishCabinetRules.DoorStep(-1f, 0f).X == 1 && DishCabinetRules.DoorStep(0f, -1f).Z == 1, "");
		check("door.float-noise", DishCabinetRules.DoorStep(-4.37e-8f, -1f).Z == 1 && DishCabinetRules.DoorStep(0.99999994f, 1e-7f).X == -1, "");
		DishTileStep[] north = DishCabinetRules.NeighbourOrder(new DishTileStep(0, 1));
		check("order.north-door", Steps(north) == "(0,1) (1,0) (-1,0) (0,-1)", Steps(north));
		DishTileStep[] south = DishCabinetRules.NeighbourOrder(new DishTileStep(0, -1));
		check("order.south-door", Steps(south) == "(0,-1) (-1,0) (1,0) (0,1)", Steps(south));
		DishTileStep[] east = DishCabinetRules.NeighbourOrder(new DishTileStep(1, 0));
		check("order.east-door", Steps(east) == "(1,0) (0,-1) (0,1) (-1,0)", Steps(east));
		bool allFour = new[] { new DishTileStep(0, 1), new DishTileStep(1, 0), new DishTileStep(0, -1), new DishTileStep(-1, 0) }
			.All(d => DishCabinetRules.NeighbourOrder(d).Select(s => (s.X, s.Z)).Distinct().Count() == 4 && DishCabinetRules.NeighbourOrder(d).All(s => Math.Abs(s.X) + Math.Abs(s.Z) == 1));
		check("order.four-distinct-neighbours", allFour, "");
	}
}
