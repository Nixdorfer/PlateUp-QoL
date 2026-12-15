using System;
using System.Collections.Generic;
using System.Linq;
using PlateUpQoL.Builder.ItemSwap;

namespace PlateUpQoL.Buffet.Logic;

/// <summary>
/// The pure checks of the buffet override: run by tests/Buffet/OfflineTests (two cultures) and again by the in-game self-test on the
/// game's Mono runtime (<c>mono.*</c>). <paramref name="check"/> = (name, ok, detail). Item ids are the game's (design §2 K / buffet-vanilla.md).
/// </summary>
public static class BuffetRuleChecks
{
	// Items (tools/gdo-extract/items-split-dirt.txt).
	public const int TurkeyCooked = -1568853395;

	public const int TurkeySlice = -914826716;

	public const int TurkeyPlated = 1792757441;

	public const int Stuffing = -352397598;

	public const int Cranberry = -1788071646;

	public const int TurkeyGravy = 1168127977;

	public const int PizzaCooked = -1196800934;

	public const int PizzaSlice = 938942828;

	public const int PizzaPlated = -1087205958;

	public const int PizzaCrust = -48499881;

	public const int TomatoSauce = -1317168923;

	public const int CheeseWrapped = -369505908;

	public const int MushroomWrapped = -336580972;

	public const int OnionWrapped = -1633089577;

	public const int SoupPumpkinCooked = 407468560;

	public const int BroccoliServing = -1520921913;

	public static void Run(Action<string, bool, string> check)
	{
		Placement(check);
		Stacks(check);
		Walk(check);
		Planner(check);
		Misc(check);
	}

	private static void Placement(Action<string, bool, string> check)
	{
		check("kind.holder-big", BuffetRules.KindOf(true, false, true) == BuffetKind.Big, BuffetRules.KindOf(true, false, true).ToString());
		check("kind.provider-multi", BuffetRules.KindOf(true, true, false) == BuffetKind.Multi && BuffetRules.KindOf(true, true, true) == BuffetKind.Multi, "");
		check("kind.not-buffet", BuffetRules.KindOf(false, true, true) == BuffetKind.None && BuffetRules.KindOf(true, false, false) == BuffetKind.None, "");
		check("place.whole-turkey-big-only", BuffetRules.CanPlace(BuffetKind.Big, TurkeyCooked, new[] { TurkeyCooked }, splittable: true) && !BuffetRules.CanPlace(BuffetKind.Multi, TurkeyCooked, new[] { TurkeyCooked }, splittable: true),
			BuffetRules.RefuseReason(BuffetKind.Multi, TurkeyCooked, null, true));
		check("place.slice-multi-only", BuffetRules.CanPlace(BuffetKind.Multi, TurkeySlice, new[] { TurkeySlice }, splittable: false) && BuffetRules.RefuseReason(BuffetKind.Big, TurkeySlice, new[] { TurkeySlice }, splittable: false) == "buffet.refuse.big", "");
		check("place.plate-nowhere", BuffetRules.RefuseReason(BuffetKind.Big, BuffetRules.Plate, null, false) == "buffet.refuse.plate" && BuffetRules.RefuseReason(BuffetKind.Multi, BuffetRules.Plate, null, false) == "buffet.refuse.plate", "");
		check("place.dirty-plates-nowhere", new[] { BuffetRules.PlateDirty, BuffetRules.PlateDirtyWithFood, BuffetRules.PlateDirtyWithBone, BuffetRules.PlateDirtySoaked }.All(d => !BuffetRules.CanPlace(BuffetKind.Big, d, null, true) && !BuffetRules.CanPlace(BuffetKind.Multi, d, null, false)), "");
		check("place.plated-dish-nowhere", !BuffetRules.CanPlace(BuffetKind.Big, TurkeyPlated, new[] { TurkeySlice, BuffetRules.Plate }, splittable: false) && !BuffetRules.CanPlace(BuffetKind.Multi, TurkeyPlated, new[] { BuffetRules.Plate, TurkeySlice }, splittable: false), "");
		check("place.plated-even-if-splittable", BuffetRules.RefuseReason(BuffetKind.Big, 5, new[] { 7, BuffetRules.Plate }, splittable: true) == "buffet.refuse.plate", "");
		check("place.pizza-and-soup-big", BuffetRules.CanPlace(BuffetKind.Big, PizzaCooked, new[] { PizzaCrust, TomatoSauce, CheeseWrapped }, true) && BuffetRules.CanPlace(BuffetKind.Big, SoupPumpkinCooked, null, true), "");
		check("place.side-portion-multi", BuffetRules.CanPlace(BuffetKind.Multi, BroccoliServing, new[] { BroccoliServing }, false) && BuffetRules.CanPlace(BuffetKind.Multi, Cranberry, null, false), "");
		check("place.not-a-buffet-anything", BuffetRules.CanPlace(BuffetKind.None, BuffetRules.Plate, null, false) && BuffetRules.RefuseReason(BuffetKind.None, TurkeyPlated, new[] { BuffetRules.Plate }, false) == null, "");
		check("place.has-plate", BuffetRules.HasPlate(BuffetRules.Plate, null) && BuffetRules.HasPlate(TurkeyPlated, new[] { TurkeySlice, BuffetRules.Plate }) && !BuffetRules.HasPlate(TurkeySlice, new[] { TurkeySlice }) && BuffetRules.HasPlate(9, new[] { BuffetRules.PlateDirty }), "");
	}

	private static void Stacks(Action<string, bool, string> check)
	{
		check("stack.vanilla-three", BuffetRules.IsPlateStack(BuffetRules.PlateStack, false) && BuffetRules.IsPlateStack(BuffetRules.PlateStackStarting, false) && BuffetRules.IsPlateStack(BuffetRules.PlateStackWeak, false), "");
		check("stack.self-cleaning-by-setting", BuffetRules.IsPlateStack(BuffetRules.PlateStackSelfCleaning, true) && !BuffetRules.IsPlateStack(BuffetRules.PlateStackSelfCleaning, false), "");
		check("stack.not-washers", !BuffetRules.IsPlateStack(-823922901, true) && !BuffetRules.IsPlateStack(-214126192, true) && !BuffetRules.IsPlateStack(739504637, true) && !BuffetRules.IsPlateStack(-1248669347, true), "dish washer / large sink / auto plater / counter");
		check("stack.usable-same-room", BuffetRules.StackUsable(3, 3, 3, frontFree: true, reachable: true, available: 1), "");
		check("stack.other-room-not", !BuffetRules.StackUsable(2, 2, 3, true, true, 5) && !BuffetRules.StackUsable(3, 2, 3, true, true, 5), "K-U3: only the customer's room, front tile in it too");
		check("stack.blocked-or-empty-not", !BuffetRules.StackUsable(3, 3, 3, frontFree: false, reachable: true, available: 4) && !BuffetRules.StackUsable(3, 3, 3, true, reachable: false, available: 4) && !BuffetRules.StackUsable(3, 3, 3, true, true, available: 0), "");
		check("stack.no-room-not", !BuffetRules.StackUsable(0, 0, 0, true, true, 4), "");
	}

	private static readonly HashSet<int> TurkeyMandatory = BuffetRules.Mandatory(new (IList<int>, int, bool)[]
	{
		(new[] { TurkeySlice, BuffetRules.Plate }, 2, false),
		(new[] { Stuffing, TurkeyGravy, Cranberry }, 0, false)
	});

	private static void Walk(Action<string, bool, string> check)
	{
		int[] turkeyFull = { TurkeySlice, BuffetRules.Plate, Cranberry };
		check("phase.not-plated", BuffetRules.PhaseOf(new[] { SoupPumpkinCooked }, new[] { SoupPumpkinCooked }, false) == PlatePhase.NotPlated, "");
		check("phase.needs-plate", BuffetRules.PhaseOf(turkeyFull, turkeyFull, false) == PlatePhase.NeedsPlate, "");
		check("phase.holding", BuffetRules.PhaseOf(turkeyFull, new[] { TurkeySlice, Cranberry }, false) == PlatePhase.Holding && BuffetRules.PhaseOf(turkeyFull, new[] { Cranberry }, false) == PlatePhase.Holding, "");
		check("phase.done", BuffetRules.PhaseOf(turkeyFull, turkeyFull, true) == PlatePhase.Done && BuffetRules.PhaseOf(turkeyFull, new int[0], false) == PlatePhase.Done, "");
		check("needs-plate.runtime-list", BuffetRules.NeedsPlate(turkeyFull) && !BuffetRules.NeedsPlate(new[] { SoupPumpkinCooked }) && !BuffetRules.NeedsPlate(null), "Turkey - Plated yes, served soup no");
		check("rank.plate-main-extra", BuffetRules.Rank(BuffetRules.Plate, TurkeyMandatory) == 0 && BuffetRules.Rank(TurkeySlice, TurkeyMandatory) == 1 && BuffetRules.Rank(Cranberry, TurkeyMandatory) == 2, "");
		check("rank.mandatory-from-sets", TurkeyMandatory.SetEquals(new[] { TurkeySlice, BuffetRules.Plate }), string.Join(",", TurkeyMandatory));
		HashSet<int> steak = BuffetRules.Mandatory(new (IList<int>, int, bool)[] { (new[] { 1, 2, 3 }, 1, false), (new[] { 4, 5 }, 0, false), (new[] { 6 }, 0, true) });
		check("rank.choose-one-is-main", steak.SetEquals(new[] { 1, 2, 3, 6 }), string.Join(",", steak));
		check("contribution.own-id", Same(BuffetRules.Contribution(TurkeySlice, new[] { TurkeySlice }, new[] { TurkeySlice, Cranberry }), TurkeySlice), "");
		check("contribution.unwanted-null", BuffetRules.Contribution(Stuffing, new[] { Stuffing }, new[] { TurkeySlice, Cranberry }) == null, "");
		int[] pizzaOrder = { PizzaCrust, TomatoSauce, CheeseWrapped, MushroomWrapped };
		check("contribution.pizza-slice-components", Same(BuffetRules.Contribution(PizzaSlice, new[] { PizzaCrust, TomatoSauce, CheeseWrapped, MushroomWrapped }, pizzaOrder), PizzaCrust, TomatoSauce, CheeseWrapped, MushroomWrapped), "");
		check("contribution.wrong-topping-null", BuffetRules.Contribution(PizzaSlice, new[] { PizzaCrust, TomatoSauce, CheeseWrapped, OnionWrapped }, pizzaOrder) == null, "an onion slice never goes onto a mushroom order");
		check("contribution.empty-order-null", BuffetRules.Contribution(TurkeySlice, null, new int[0]) == null && BuffetRules.Contribution(0, null, new[] { 0 }) == null, "");
		int[] holding = { TurkeySlice, Cranberry };
		check("piece.main-first", BuffetRules.AcceptsPiece(holding, new[] { TurkeySlice }, TurkeyMandatory) && !BuffetRules.AcceptsPiece(holding, new[] { Cranberry }, TurkeyMandatory), "K-U2: slice before the cranberry sauce");
		check("piece.extra-after-main", BuffetRules.AcceptsPiece(new[] { Cranberry }, new[] { Cranberry }, TurkeyMandatory), "");
		check("piece.not-before-plate", !BuffetRules.AcceptsPiece(new[] { BuffetRules.Plate, TurkeySlice }, new[] { TurkeySlice }, TurkeyMandatory), "K-U5: the plate comes first");
		check("piece.never-a-plate", !BuffetRules.AcceptsPiece(holding, new[] { BuffetRules.Plate }, TurkeyMandatory), "");
		check("piece.unwanted-no", !BuffetRules.AcceptsPiece(holding, null, TurkeyMandatory) && !BuffetRules.AcceptsPiece(holding, new[] { Stuffing }, TurkeyMandatory), "");
		check("piece.pizza-slice-whole", BuffetRules.AcceptsPiece(pizzaOrder, new[] { PizzaCrust, TomatoSauce, CheeseWrapped, MushroomWrapped }, new HashSet<int> { PizzaCrust, TomatoSauce, CheeseWrapped, BuffetRules.Plate }), "");
		List<int> left = BuffetRules.Strip(new[] { TurkeySlice, Cranberry, Cranberry }, new[] { Cranberry });
		check("strip.one-of-each", left.Count == 2 && left.Count(x => x == Cranberry) == 1, string.Join(",", left));
		check("strip.to-empty", BuffetRules.Strip(new[] { Cranberry }, new[] { Cranberry }).Count == 0 && BuffetRules.Strip(null, new[] { 1 }).Count == 0, "");
		check("needs.without-plate", Same(BuffetRules.NeedsWithoutPlate(turkeyFull), TurkeySlice, Cranberry), "");
	}

	private static void Planner(Action<string, bool, string> check)
	{
		check("units.provider-splittable-single", BuffetRules.Units(true, 3, false, 0) == 3 && BuffetRules.Units(false, 0, true, 4) == 4 && BuffetRules.Units(false, 0, false, 0) == 1 && BuffetRules.Units(true, -2, false, 0) == 0, "");
		List<BuffetOffer> offers = new List<BuffetOffer> { new BuffetOffer(1, new[] { TurkeySlice }), new BuffetOffer(2, new[] { Cranberry }) };
		Dictionary<long, int> units = new Dictionary<long, int> { [1] = 1, [2] = 5 };
		check("alloc.covers", BuffetRules.TryAllocate(new[] { TurkeySlice, Cranberry }, offers, units, commit: false) && units[1] == 1, "dry run keeps units");
		check("alloc.missing-extra-fails", !BuffetRules.TryAllocate(new[] { TurkeySlice, Stuffing }, offers, units, commit: true) && units[1] == 1 && units[2] == 5, "K-U5: no plate unless the extras are there too; failed allocation takes nothing");
		check("alloc.commit-takes", BuffetRules.TryAllocate(new[] { TurkeySlice }, offers, units, commit: true) && units[1] == 0 && !BuffetRules.TryAllocate(new[] { TurkeySlice }, offers, units, commit: false), "");
		check("alloc.empty-needs", BuffetRules.TryAllocate(new int[0], null, null, true), "");
		check("alloc.two-from-one-source", BuffetRules.TryAllocate(new[] { Cranberry, Cranberry }, offers, new Dictionary<long, int> { [2] = 2 }, false) && !BuffetRules.TryAllocate(new[] { Cranberry, Cranberry }, offers, new Dictionary<long, int> { [2] = 1 }, false), "");
		// Four customers, three portions on the platter, plates enough: the fourth does not fetch a plate.
		List<PlateCandidate> four = new List<PlateCandidate>();
		for (int i = 0; i < 4; i++)
		{
			four.Add(new PlateCandidate { Key = 10 + i, Room = 1, Needs = new[] { TurkeySlice }, Offers = new List<BuffetOffer> { new BuffetOffer(1, new[] { TurkeySlice }) } });
		}
		HashSet<long> plan = BuffetRules.PlanPlates(four, new Dictionary<long, int> { [1] = 3 }, new Dictionary<int, int> { [1] = 8 });
		check("plan.food-limits", plan.Count == 3 && plan.SetEquals(new long[] { 10, 11, 12 }), string.Join(",", plan));
		Dictionary<int, int> plates = new Dictionary<int, int> { [1] = 2 };
		plan = BuffetRules.PlanPlates(four, new Dictionary<long, int> { [1] = 9 }, plates);
		check("plan.plates-limit", plan.Count == 2 && plates[1] == 0, string.Join(",", plan));
		four[3].Walking = true;
		plan = BuffetRules.PlanPlates(four, new Dictionary<long, int> { [1] = 1 }, new Dictionary<int, int> { [1] = 8 });
		check("plan.walking-keeps-turn", plan.Count == 1 && plan.Contains(13), string.Join(",", plan));
		four[3].Walking = false;
		four[0].Holding = true;
		plan = BuffetRules.PlanPlates(four, new Dictionary<long, int> { [1] = 2 }, new Dictionary<int, int> { [1] = 8 });
		check("plan.holder-reserves-first", plan.Count == 1 && plan.Contains(11) && !plan.Contains(10), "the holder keeps a portion; one more customer may go");
		four[0].Holding = false;
		PlateCandidate otherRoom = new PlateCandidate { Key = 99, Room = 2, Needs = new[] { TurkeySlice }, Offers = new List<BuffetOffer> { new BuffetOffer(1, new[] { TurkeySlice }) } };
		plan = BuffetRules.PlanPlates(new List<PlateCandidate> { otherRoom }, new Dictionary<long, int> { [1] = 3 }, new Dictionary<int, int> { [1] = 8 });
		check("plan.no-plate-in-room", plan.Count == 0, "K-U3");
		PlateCandidate noFood = new PlateCandidate { Key = 5, Room = 1, Needs = new[] { TurkeySlice } };
		check("plan.no-food-no-plate", BuffetRules.PlanPlates(new List<PlateCandidate> { noFood }, new Dictionary<long, int>(), new Dictionary<int, int> { [1] = 8 }).Count == 0, "K-U5");
		check("plan.null-safe", BuffetRules.PlanPlates(null, null, null).Count == 0, "");
		check("drop.holding-only", BuffetRules.PlatesLeftBehind(new[] { PlatePhase.Holding, PlatePhase.NeedsPlate, PlatePhase.Done, PlatePhase.NotPlated, PlatePhase.Holding }) == 2 && BuffetRules.PlatesLeftBehind(null) == 0, "R5");
	}

	private static void Misc(Action<string, bool, string> check)
	{
		check("platter.range", BuffetRules.PlatterMaximum(true, 5) == 5 && BuffetRules.PlatterMaximum(true, 1) == 3 && BuffetRules.PlatterMaximum(true, 40) == 8 && BuffetRules.PlatterMaximum(false, 8) == BuffetRules.VanillaPlatterMax, "");
		check("platter.save-clamp", BuffetRules.SavedPortions(7) == 3 && BuffetRules.SavedPortions(2) == 2 && BuffetRules.SavedPortions(-1) == 0, "an overfull platter is saved with the vanilla 3");
		check("platter.give-back", BuffetRules.PortionsGivenBack(3, 4) == 4 && BuffetRules.PortionsGivenBack(0, 4) == 0 && BuffetRules.PortionsGivenBack(2, -1) == 0, "held-back portions come back unless the platter was emptied");
		check("key.member", BuffetRules.MemberKey(7, 2) == 114 && BuffetRules.MemberKey(7, 99) == 127 && BuffetRules.MemberKey(0, -1) == 0, "");
		string s = BuffetRules.EncodePlates(new[] { 30, 4, 30, 0, -7 });
		check("codec.encode", s == "BP1|-7,4,30", s);
		check("codec.round-trip", BuffetRules.TryDecodePlates(s, out HashSet<int> ids) && ids.SetEquals(new[] { -7, 4, 30 }), "");
		check("codec.empty", BuffetRules.EncodePlates(null) == "BP1|" && BuffetRules.TryDecodePlates("BP1|", out HashSet<int> none) && none.Count == 0, "");
		check("codec.bad", !BuffetRules.TryDecodePlates("XX|1", out _) && !BuffetRules.TryDecodePlates("BP1|1,a", out _) && !BuffetRules.TryDecodePlates(null, out _) && !BuffetRules.TryDecodePlates("BP1|0", out _), "");
		check("swap.vanilla-buffet-late-prunes-skipped", ItemSwapRules.SkipInSwapPass("HandleBuffetUsers") && ItemSwapRules.SkipInSwapPass("PruneBuffetsByDistance") && ItemSwapRules.SkipInSwapPass("MarkBuffetUsersAsUnconfirmed") && ItemSwapRules.SkipInSwapPass("HandleInvalidBuffetUsers"), "");
		check("swap.qol-buffet-systems-not-skipped", !ItemSwapRules.SkipInSwapPass("QolBuffetPlacePrune") && !ItemSwapRules.SkipInSwapPass("QolBuffetPieceAccept") && !ItemSwapRules.SkipInSwapPass("QolBuffetPlateProposals"), "design §2 K.2 naming row: explicit names");
	}

	private static bool Same(int[] got, params int[] want)
	{
		return got != null && got.Length == want.Length && BuffetRules.IsSubMultiset(got, want) && BuffetRules.IsSubMultiset(want, got);
	}
}
