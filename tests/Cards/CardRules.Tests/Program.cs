using System;
using System.Collections.Generic;
using System.Linq;
using PlateUpQoL.Cards;
using PlateUpQoL.Cards.Helpers;
using PlateUpQoL.Cards.Net;
using PlateUpQoL.Cards.Pick;
using PlateUpQoL.Core;
using PlateUpQoL.Core.Net;

internal static class Program
{
	private static int _failed;

	private static void Check(bool condition, string name)
	{
		Console.WriteLine((condition ? "PASS " : "FAIL ") + name);
		if (!condition)
		{
			_failed++;
		}
	}

	private static bool Near(float a, float b)
	{
		return Math.Abs(a - b) < 0.5f;
	}

	private static int Main()
	{
		Check(CardRules.Classify(CardRules.DishBase, 0, false, false) == CardKind.Main, "base dish is a main");
		Check(CardRules.Classify(CardRules.DishMain, 0, false, false) == CardKind.Main, "main dish");
		Check(CardRules.Classify(CardRules.DishSide, 0, false, false) == CardKind.Side, "side");
		Check(CardRules.Classify(CardRules.DishStarter, 0, false, false) == CardKind.Starter, "starter");
		Check(CardRules.Classify(CardRules.DishDessert, 0, false, false) == CardKind.Dessert, "dessert");
		Check(CardRules.Classify(CardRules.DishExtra, 0, false, false) == CardKind.Extra, "extra");
		Check(CardRules.Classify(6, 0, false, false) == CardKind.OtherDish, "null dish type");
		Check(CardRules.Classify(CardRules.DishMain, CardRules.CardHeat, false, false) == CardKind.Main, "dish wins over card type");
		Check(CardRules.Classify(-1, CardRules.CardFranchiseTier, false, false) == CardKind.Franchise, "franchise");
		Check(CardRules.Classify(-1, CardRules.CardThemeUnlock, false, false) == CardKind.Themes, "theme by card type");
		Check(CardRules.Classify(-1, CardRules.CardDefault, true, false) == CardKind.Themes, "theme by class");
		Check(CardRules.Classify(-1, CardRules.CardHeat, false, false) == CardKind.HeatChill, "heat");
		Check(CardRules.Classify(-1, CardRules.CardChill, false, false) == CardKind.HeatChill, "chill");
		Check(CardRules.Classify(-1, CardRules.CardHalloweenTreat, false, false) == CardKind.Halloween, "treat");
		Check(CardRules.Classify(-1, CardRules.CardHalloweenTrick, false, false) == CardKind.Halloween, "trick");
		Check(CardRules.Classify(-1, CardRules.CardSetting, false, false) == CardKind.Settings, "setting");
		Check(CardRules.Classify(-1, CardRules.CardDefault, false, true) == CardKind.Customers, "customers");
		Check(CardRules.Classify(-1, CardRules.CardDefault, false, false) == CardKind.Effects, "effects");
		Check(CardRules.Classify(-1, CardRules.CardContract, false, false) == CardKind.Other, "contract -> other");

		string[] fields = { "Burgers", "汉堡", "Serve burgers with cheese", null };
		Check(CardRules.MatchesSearch(null, fields, 5), "null query matches");
		Check(CardRules.MatchesSearch("   ", fields, 5), "blank query matches");
		Check(CardRules.MatchesSearch("burg", fields, 5), "substring");
		Check(CardRules.MatchesSearch("CHEESE burgers", fields, 5), "words in any order, case-insensitive");
		Check(CardRules.MatchesSearch("汉堡", fields, 5), "chinese");
		Check(CardRules.MatchesSearch("汉堡　cheese", fields, 5), "ideographic space separates words");
		Check(!CardRules.MatchesSearch("pizza", fields, 5), "no match");
		Check(!CardRules.MatchesSearch("burg pizza", fields, 5), "every word must match");
		Check(CardRules.MatchesSearch("-123456", fields, -123456), "negative id");
		Check(!CardRules.MatchesSearch("12345", fields, 123456), "partial id does not match");
		Check(!CardRules.MatchesSearch("x", null, 1), "null fields");

		HashSet<int> ids = CardRules.ParseIds(" 3, -7,abc,,3;12,0 ");
		Check(ids.SetEquals(new[] { 3, -7, 12 }), "parse ids");
		Check(CardRules.ParseIds(null).Count == 0 && CardRules.ParseIds("").Count == 0, "parse empty");
		Check(CardRules.FormatIds(new[] { 12, 3, -7, 3, 0 }) == "-7,3,12", "format ids sorted, unique, no zero");
		Check(CardRules.FormatIds(null) == "", "format null");
		Check(CardRules.ParseIds(CardRules.FormatIds(ids)).SetEquals(ids), "round trip");

		Check(CardRules.StripRichText("<sprite name=\"coin\"> Gain <b>5</b><br>more <style=desc>x</style>") == "Gain 5\nmore x", "strip tags");
		Check(CardRules.StripRichText("a < b") == "a < b", "lone < kept");
		Check(CardRules.StripRichText(null) == "", "strip null");
		Check(CardRules.Tokenize(" a  b ").Length == 2, "tokenize");

		// Window fit: 1200 x 680 window on a 1280 x 720 reference canvas, match 0.5, 8 units margin.
		CardRules.CanvasSize(1920f, 1080f, 1280f, 720f, 0.5f, out float w169, out float h169);
		Check(Near(w169, 1280f) && Near(h169, 720f), "16:9 canvas is the reference size");
		Check(Near(CardRules.FitScale(w169, h169, 1200f, 680f, 8f), 1f), "16:9 needs no scaling");
		CardRules.CanvasSize(2560f, 1080f, 1280f, 720f, 0.5f, out float wUw, out float hUw);
		Check(hUw < 680f && CardRules.FitScale(wUw, hUw, 1200f, 680f, 8f) * 680f <= hUw - 16f + 0.01f, "21:9 2560x1080 fits vertically (canvas h " + hUw.ToString("0") + ")");
		CardRules.CanvasSize(3440f, 1440f, 1280f, 720f, 0.5f, out float wUw2, out float hUw2);
		Check(CardRules.FitScale(wUw2, hUw2, 1200f, 680f, 8f) * 680f <= hUw2 - 16f + 0.01f, "21:9 3440x1440 fits vertically (canvas h " + hUw2.ToString("0") + ")");
		CardRules.CanvasSize(1024f, 768f, 1280f, 720f, 0.5f, out float w43, out float h43);
		float s43 = CardRules.FitScale(w43, h43, 1200f, 680f, 8f);
		Check(w43 < 1200f && s43 * 1200f <= w43 - 16f + 0.01f, "4:3 1024x768 fits horizontally (canvas w " + w43.ToString("0") + ")");
		Check(Near(CardRules.FitScale(4000f, 4000f, 1200f, 680f, 8f), 1f), "never scaled up");
		Check(Near(CardRules.FitScale(0f, 0f, 1200f, 680f, 8f), 1f), "unknown canvas size keeps scale 1");

		ChannelChecks();
		SnapshotChecks();
		GreyscaleChecks();
		EssentialsChecks();
		UndoChecks();
		PickChecks();

		Console.WriteLine(_failed == 0 ? "ALL PASSED" : (_failed + " FAILED"));
		return _failed == 0 ? 0 : 1;
	}

	/// <summary>Card choice screen: paid reroll rules (cost range, which pair replaces the current one, reasons) and the request / state codec.</summary>
	private static void PickChecks()
	{
		Check(CardPickRules.NormaliseCost(0) == 10 && CardPickRules.NormaliseCost(10) == 10 && CardPickRules.NormaliseCost(12) == 10 && CardPickRules.NormaliseCost(13) == 15 && CardPickRules.NormaliseCost(47) == 45 && CardPickRules.NormaliseCost(48) == 50 && CardPickRules.NormaliseCost(500) == 50, "pick: cost clamped to 10-50 in steps of 5");
		Check(CardPickRules.Compare(1, 2, 3, 4) == PairDiff.Disjoint && CardPickRules.Compare(1, 2, 2, 1) == PairDiff.Same && CardPickRules.Compare(1, 2, 1, 5) == PairDiff.Partial && CardPickRules.Compare(1, 2, 5, 2) == PairDiff.Partial, "pick: pair comparison");
		Check(CardPickRules.Compare(1, 2, 0, 4) == PairDiff.Same && CardPickRules.Compare(1, 2, 4, 4) == PairDiff.Same && CardPickRules.Compare(1, 2, 3, 0) == PairDiff.Same, "pick: missing or doubled card is never offered");
		Check(CardPickRules.Choose(new List<(int, int)> { (1, 2), (2, 3), (4, 5), (6, 7) }, 1, 2) == 2, "pick: first pair with two new cards wins over an earlier partial one");
		Check(CardPickRules.Choose(new List<(int, int)> { (2, 1), (1, 3), (3, 2) }, 1, 2) == 1, "pick: tiny pool falls back to the first pair with one new card");
		Check(CardPickRules.Choose(new List<(int, int)> { (2, 1), (1, 2), (0, 0) }, 1, 2) == -1 && CardPickRules.Choose(new List<(int, int)>(), 1, 2) == -1, "pick: no other cards -> nothing to offer");
		Check(CardPickRules.SamePair(3, 4, 4, 3) && !CardPickRules.SamePair(3, 4, 3, 5), "pick: same pair in any order");
		Check(CardPickRules.Reason(true, true, 2, true, true, true, 10, 10) == null, "pick: enough money (exactly the cost) -> enabled");
		Check(CardPickRules.Reason(true, true, 2, true, true, true, 9, 10) == CardPickRules.ReasonMoney, "pick: one coin short -> money reason");
		Check(CardPickRules.Reason(true, true, 2, true, true, false, 100, 10) == CardPickRules.ReasonNoCards, "pick: no alternative pair -> no cards reason (before money)");
		Check(CardPickRules.Reason(false, true, 2, true, true, true, 100, 10) == CardPickRules.ReasonOff && CardPickRules.Reason(true, false, 0, false, false, false, 100, 10) == CardPickRules.ReasonNone, "pick: module off / no popup");
		Check(CardPickRules.Reason(true, true, 1, true, true, true, 100, 10) == CardPickRules.ReasonSingle && CardPickRules.Reason(true, true, 2, false, true, true, 100, 10) == CardPickRules.ReasonSpecial && CardPickRules.Reason(true, true, 2, true, false, true, 100, 10) == CardPickRules.ReasonSpecial, "pick: single card / special reward / unknown pack cannot be rerolled");
		CardsRequest ok = new CardsRequest { Op = CardsRequest.OpPickReroll, RequestId = "a:1", Sender = "a" };
		ok.Ids.Add(5);
		ok.Ids.Add(9);
		Check(CardsChannelCodec.Validate(ok) == null, "pick: reroll request with the pair is valid");
		Check(CardsChannelCodec.TryDecodeRequest(CardsChannelCodec.Encode(ok), out CardsRequest back) && back.Op == CardsRequest.OpPickReroll && back.Ids.Count == 2 && back.Ids.Contains(5) && back.Ids.Contains(9), "pick: reroll request round trip");
		CardsRequest bad = new CardsRequest { Op = CardsRequest.OpPickReroll, RequestId = "a:2", Sender = "a" };
		bad.Ids.Add(5);
		Check(CardsChannelCodec.Validate(bad) == "net.invalid", "pick: reroll request needs two cards");
		bad.Ids.Add(5);
		Check(CardsChannelCodec.Validate(bad) == "net.invalid", "pick: reroll request with the same card twice is invalid");
		CardsState s = new CardsState { InKitchen = true, PickReason = CardPickRules.ReasonMoney, PickCost = 25 };
		Check(CardsChannelCodec.TryDecodeState(CardsChannelCodec.Encode(s), out CardsState s2) && s2.PickReason == CardPickRules.ReasonMoney && s2.PickCost == 25, "pick: host status travels in the shared state");
		CardsState s3 = new CardsState { PickReason = "", PickCost = 10 };
		CardsChannelCodec.TryDecodeState(CardsChannelCodec.Encode(s3), out CardsState s4);
		CardsMirror mirror = new CardsMirror();
		mirror.Apply(s4);
		Check(mirror.PickReason == "" && mirror.PickCost == 10, "pick: mirror keeps an enabled status and the cost");
		mirror.Clear();
		Check(mirror.PickReason == "" && mirror.PickCost == 0 && !mirror.Valid, "pick: mirror cleared");
		string oldHost = System.Text.RegularExpressions.Regex.Replace(CardsChannelCodec.Encode(new CardsState { InKitchen = true }), @"\|pick[rc]=[^|]*", "");
		Check(!oldHost.Contains("pickr") && CardsChannelCodec.TryDecodeState(oldHost, out CardsState s5) && s5.PickReason == CardPickRules.ReasonNoHost, "pick: a host without the reroll (no pickr) reads as 'host does not have this feature'");
	}

	/// <summary>State categories keep the list taken when they were entered.</summary>
	private static void SnapshotChecks()
	{
		Check(CategorySnapshot.IsStateCategory("enabled") && CategorySnapshot.IsStateCategory("disabled") && CategorySnapshot.IsStateCategory("fav") && CategorySnapshot.IsStateCategory("autoadd"), "state categories use a snapshot");
		Check(!CategorySnapshot.IsStateCategory("all") && !CategorySnapshot.IsStateCategory("run") && !CategorySnapshot.IsStateCategory("kind:Main") && !CategorySnapshot.IsStateCategory(null), "other categories are live");
		// Enabled cards 1..5; the window enters "Enabled".
		HashSet<int> enabled = new HashSet<int> { 1, 2, 3, 4, 5 };
		CategorySnapshot snapshot = new CategorySnapshot();
		Check(snapshot.NeedsRetake("enabled", "", false) && !snapshot.Contains(1), "nothing listed before the category is entered");
		snapshot.Take("enabled", "", enabled);
		// The player (or another player through the host) disables card 3 while looking at "Enabled".
		enabled.Remove(3);
		Check(!snapshot.NeedsRetake("enabled", "", false), "a state change alone does not retake the list");
		Check(snapshot.Contains(3) && snapshot.Count == 5, "disabled card stays in the Enabled list until it is entered again");
		// Enabling it again (symmetric): still listed, nothing moves.
		enabled.Add(3);
		Check(snapshot.Contains(3), "re-enabled card stays in place");
		enabled.Remove(3);
		Check(snapshot.NeedsRetake("enabled", "", true), "entering the category again retakes the list");
		snapshot.Take("enabled", "", enabled);
		Check(!snapshot.Contains(3) && snapshot.Count == 4, "after re-entering, the disabled card is gone");
		Check(snapshot.NeedsRetake("disabled", "", false), "switching category retakes the list");
		Check(snapshot.NeedsRetake("enabled", "burg", false), "changing the search retakes the list");
		// "Disabled" behaves the same way the other way round.
		HashSet<int> disabled = new HashSet<int> { 3, 9 };
		snapshot.Take("disabled", "", disabled);
		disabled.Remove(9);
		Check(snapshot.Contains(9) && snapshot.Key == "disabled", "enabled card stays in the Disabled list until re-entered");
		snapshot.Invalidate();
		Check(!snapshot.Valid && !snapshot.Contains(9) && snapshot.NeedsRetake("disabled", "", false), "invalidated snapshot lists nothing");
	}

	/// <summary>Disabled card pictures: grey, but the kind colour (frame, title outline) stays.</summary>
	private static void GreyscaleChecks()
	{
		CardGreyscale.ToHsv(255, 0, 0, out float hr, out float sr, out float vr);
		CardGreyscale.ToHsv(0, 0, 255, out float hb, out _, out _);
		CardGreyscale.ToHsv(200, 200, 200, out _, out float sg, out _);
		Check(Math.Abs(hr) < 0.5f && Math.Abs(sr - 1f) < 0.01f && Math.Abs(vr - 1f) < 0.01f && Math.Abs(hb - 240f) < 0.5f && sg < 0.01f, "hsv conversion");
		Check(Math.Abs(CardGreyscale.HueDistance(350f, 10f) - 20f) < 0.01f && Math.Abs(CardGreyscale.HueDistance(90f, 270f) - 180f) < 0.01f, "hue distance wraps around");
		// A 40 x 50 "card face": transparent margin, purple frame, white body, purple title outline,
		// a red and a green picture area.
		const int w = 40;
		const int h = 50;
		byte[] img = new byte[w * h * 4];
		void Set(int x, int y, byte r, byte g, byte b, byte a = 255)
		{
			int i = (y * w + x) * 4;
			img[i] = r;
			img[i + 1] = g;
			img[i + 2] = b;
			img[i + 3] = a;
		}
		byte[] Px(byte[] data, int x, int y) => new[] { data[(y * w + x) * 4], data[(y * w + x) * 4 + 1], data[(y * w + x) * 4 + 2], data[(y * w + x) * 4 + 3] };
		for (int y = 0; y < h; y++)
		{
			for (int x = 0; x < w; x++)
			{
				bool margin = x < 1 || y < 1 || x >= w - 1 || y >= h - 1;
				bool frame = !margin && (x < 4 || y < 4 || x >= w - 4 || y >= h - 4);
				if (margin)
				{
					Set(x, y, 0, 0, 0, 0);
				}
				else if (frame)
				{
					Set(x, y, 128, 64, 200);
				}
				else
				{
					Set(x, y, 240, 240, 240);
				}
			}
		}
		for (int x = 10; x < 30; x++)
		{
			Set(x, 8, 110, 50, 180); // title text outline, darker purple
		}
		for (int y = 20; y < 30; y++)
		{
			for (int x = 10; x < 20; x++)
			{
				Set(x, y, 220, 30, 30);
				Set(x + 10, y, 40, 180, 60);
			}
		}
		float hue = CardGreyscale.FrameHue(img, w, h);
		CardGreyscale.ToHsv(128, 64, 200, out float purple, out _, out _);
		Check(hue >= 0f && CardGreyscale.HueDistance(hue, purple) < 8f, "frame hue found on the edges (" + hue.ToString("0") + " vs " + purple.ToString("0") + ")");
		byte[] grey = CardGreyscale.Greyscale(img, hue);
		Check(Px(grey, 2, 20).SequenceEqual(new byte[] { 128, 64, 200, 255 }), "frame keeps its colour");
		Check(Px(grey, 15, 8).SequenceEqual(new byte[] { 110, 50, 180, 255 }), "title outline keeps its colour");
		byte[] red = Px(grey, 12, 22);
		byte[] green = Px(grey, 22, 22);
		Check(red[0] == red[1] && red[1] == red[2] && green[0] == green[1] && green[1] == green[2], "picture becomes grey");
		byte[] white = Px(grey, 30, 40);
		Check(white[0] == white[1] && white[0] < 240 && white[0] > 150, "card body is greyed and slightly darker (" + white[0] + ")");
		Check(Px(grey, 0, 0)[3] == 0 && Px(grey, 10, 10)[3] == 255, "alpha kept");
		byte[] all = CardGreyscale.Greyscale(img, -1f);
		byte[] frameGrey = Px(all, 2, 20);
		Check(frameGrey[0] == frameGrey[1] && frameGrey[1] == frameGrey[2], "icon pictures (no kind hue) become fully grey");
		byte[] plain = new byte[w * h * 4];
		for (int i = 0; i < plain.Length; i += 4)
		{
			plain[i] = plain[i + 1] = plain[i + 2] = 230;
			plain[i + 3] = 255;
		}
		Check(CardGreyscale.FrameHue(plain, w, h) < 0f && CardGreyscale.FrameHue(null, w, h) < 0f, "no coloured frame -> no kind hue");
		Check(CardGreyscale.Greyscale(img, hue).Length == img.Length && img[(20 * w + 12) * 4] == 220, "source picture is not modified");
	}

	/// <summary>Essential appliances for a card added to the run (the game's HandleNewDish / GrantNecessaryAppliances rules).</summary>
	private static void EssentialsChecks()
	{
		const int Cook = 1, Knead = 2, Clean = 3;
		const int Hob = 100, Counter = 101, Sink = 102, Table = 103, Oven = 104;
		const int Meat = 10, Bun = 11, Lettuce = 12, Tomato = 13, Onion = 14, Plate = 50, Cup = 51;
		const int MeatProvider = 200, BunProvider = 201, DefaultProvider = 299, PlateStack = 300, CupStack = 301;
		EssentialsPlanner.Needs Burger()
		{
			EssentialsPlanner.Needs n = new EssentialsPlanner.Needs { CleaningApplianceId = Sink, NeedsCleaning = true };
			n.Processes.Add(new EssentialsPlanner.ProcessNeed(Cook, Hob, 1));
			n.Processes.Add(new EssentialsPlanner.ProcessNeed(Knead, 0, 1)); // no basic enabling appliance
			n.Ingredients.Add(new EssentialsPlanner.ItemNeed(Meat, MeatProvider, true));
			n.Ingredients.Add(new EssentialsPlanner.ItemNeed(Bun, BunProvider, true));
			n.PerCustomer.Add(new EssentialsPlanner.ItemNeed(Plate, PlateStack, true));
			return n;
		}
		string Text(List<EssentialsPlanner.Delivery> plan) => string.Join(",", plan.Select(d => d.ToString()));
		List<EssentialsPlanner.Delivery> empty = EssentialsPlanner.Plan(Burger(), new EssentialsPlanner.KitchenState());
		Check(Text(empty) == "ingredient:10,ingredient:11,appliance:100,appliance:102,appliance:300", "empty kitchen: providers, hob, sink, plates (" + Text(empty) + ")");
		EssentialsPlanner.KitchenState kitchen = new EssentialsPlanner.KitchenState { HasCleaning = true };
		kitchen.Processes.Add(Cook);
		kitchen.Items.Add(Meat);
		kitchen.ProvidedItems.Add(Plate);
		Check(Text(EssentialsPlanner.Plan(Burger(), kitchen)) == "ingredient:11", "only what is missing (" + Text(EssentialsPlanner.Plan(Burger(), kitchen)) + ")");
		kitchen.Items.Add(Bun);
		Check(EssentialsPlanner.Plan(Burger(), kitchen).Count == 0, "complete kitchen: nothing delivered");
		// Running the plan again after the delivery arrived (or the game's own parcels) never duplicates.
		EssentialsPlanner.KitchenState after = new EssentialsPlanner.KitchenState { HasCleaning = true };
		after.Processes.Add(Cook);
		after.Items.UnionWith(new[] { Meat, Bun });
		after.ProvidedItems.Add(Plate);
		Check(EssentialsPlanner.Plan(Burger(), after).Count == 0, "no duplicates once parcels are at the door");
		EssentialsPlanner.KitchenState blocked = new EssentialsPlanner.KitchenState { HasCleaning = true };
		blocked.BlockedItems.Add(Bun);
		blocked.Processes.Add(Cook);
		blocked.ProvidedItems.Add(Plate);
		Check(Text(EssentialsPlanner.Plan(Burger(), blocked)) == "ingredient:10", "blocked ingredients are not delivered");
		EssentialsPlanner.Needs salad = new EssentialsPlanner.Needs();
		salad.Ingredients.Add(new EssentialsPlanner.ItemNeed(Lettuce, MeatProvider, true));
		salad.Ingredients.Add(new EssentialsPlanner.ItemNeed(Tomato, MeatProvider, true));
		salad.Ingredients.Add(new EssentialsPlanner.ItemNeed(Onion, DefaultProvider, false));
		salad.Ingredients.Add(new EssentialsPlanner.ItemNeed(Bun, DefaultProvider, false));
		salad.Ingredients.Add(new EssentialsPlanner.ItemNeed(Bun, DefaultProvider, false));
		salad.Processes.Add(new EssentialsPlanner.ProcessNeed(Cook, MeatProvider, 1));
		Check(Text(EssentialsPlanner.Plan(salad, new EssentialsPlanner.KitchenState())) == "ingredient:12,ingredient:14,ingredient:11", "one parcel per dedicated provider, one per default-provider item, process covered by that provider");
		EssentialsPlanner.Needs pizza = new EssentialsPlanner.Needs();
		pizza.Processes.Add(new EssentialsPlanner.ProcessNeed(Clean, Oven, 2));
		pizza.Processes.Add(new EssentialsPlanner.ProcessNeed(Knead, Counter, 0));
		pizza.PerCustomer.Add(new EssentialsPlanner.ItemNeed(Cup, CupStack, true));
		pizza.PerCustomer.Add(new EssentialsPlanner.ItemNeed(Plate, 0, true));
		Check(Text(EssentialsPlanner.Plan(pizza, new EssentialsPlanner.KitchenState())) == "appliance:104,appliance:104,appliance:101,appliance:301", "enabling count respected, per-customer provider, unknown provider skipped");
		Check(!new EssentialsPlanner.Needs { NeedsCleaning = true }.IsEmpty && new EssentialsPlanner.Needs().IsEmpty, "empty needs");
		EssentialsPlanner.Needs cleanNoSink = new EssentialsPlanner.Needs { NeedsCleaning = true, CleaningApplianceId = Sink };
		Check(EssentialsPlanner.Plan(cleanNoSink, new EssentialsPlanner.KitchenState { HasCleaning = true }).Count == 0, "existing cleaning process: no sink");
		// Bigger groups: a table when no table setup seats them.
		EssentialsPlanner.Needs large = new EssentialsPlanner.Needs { GroupSize = 6, TableApplianceId = Table };
		Check(Text(EssentialsPlanner.Plan(large, new EssentialsPlanner.KitchenState { MaxTableSeats = 4 })) == "appliance:103", "group of 6, tables seat 4: one table");
		Check(EssentialsPlanner.Plan(large, new EssentialsPlanner.KitchenState { MaxTableSeats = 6 }).Count == 0, "tables already seat the group");
		Check(EssentialsPlanner.MaxSeats(4, 1, true) == 4 && EssentialsPlanner.MaxSeats(4, 2, true) == 6 && EssentialsPlanner.MaxSeats(4, 3, true) == 8 && EssentialsPlanner.MaxSeats(2, 3, false) == 2 && EssentialsPlanner.MaxSeats(4, 0, true) == 0, "table seats as the game counts them");
		Check(EssentialsPlanner.Plan(null, kitchen).Count == 0 && EssentialsPlanner.Plan(Burger(), null).Count == 0, "missing input plans nothing");
	}

	/// <summary>Request channel: ids, codec, validation, mirror, two-language messages.</summary>
	private static void ChannelChecks()
	{
		// Channel id (from the shared QolChannels table): high range, positive, distinct from the other modules' channels.
		int id = QolChannels.Cards;
		int[] siblings = QolChannels.All.Where(c => c.Module != ModuleIds.Cards).Select(c => c.Id).ToArray();
		Check(id > 0 && (id & 0x40000000) != 0, "channel id in the high range (" + id + ")");
		Check(!siblings.Contains(id) && siblings[0] != siblings[1], "channel id differs from the other modules (" + string.Join(",", siblings) + ")");
		Check(QolChannels.Fnv1a("a") == 0xE40C292Cu, "FNV-1a reference value");
		Check(QolChannels.StableId("PlateUpQoL.Cards.Channel.v1") == id, "channel id is stable");

		// Request round trip with characters the format uses.
		CardsRequest request = new CardsRequest
		{
			Op = CardsRequest.OpPref,
			RequestId = "abc:1",
			Sender = "abc",
			Ids = new List<int> { 5, -3, 5 },
			Value = true,
			Key = "CardGroupsEnabled",
			Text = "VANILLA|x=%7C"
		};
		string text = CardsChannelCodec.Encode(request);
		Check(CardsChannelCodec.TryDecodeRequest(text, out CardsRequest back) && back.Op == request.Op && back.RequestId == "abc:1" && back.Sender == "abc" && back.Value && back.Key == request.Key && back.Text == request.Text && back.Ids.SequenceEqual(new[] { -3, 5 }), "request round trip (escaping, ids sorted / unique)");
		Check(CardsChannelCodec.KindOf(text) == "req", "kind of request");
		Check(!CardsChannelCodec.TryDecodeRequest("apcn1|k=req|op=spawn", out _), "AppliancePicker payload is not ours");
		Check(!CardsChannelCodec.TryDecodeRequest(null, out _) && !CardsChannelCodec.TryDecodeRequest("", out _) && !CardsChannelCodec.TryDecodeRequest("garbage", out _), "garbage rejected");
		Check(!CardsChannelCodec.TryDecodeRequest("cmgr1|k=res|op=enable", out _), "a result is not a request");
		Check(CardsChannelCodec.TryDecodeRequest("cmgr1|k=req|op=sync|rid=r|snd=s|future=1", out CardsRequest sync) && sync.Op == "sync" && sync.Ids.Count == 0, "unknown keys ignored, missing keys default");

		// Validation.
		CardsRequest Make(string op, string key = "", string value = "", params int[] ids) => new CardsRequest { Op = op, RequestId = "r:1", Sender = "s", Key = key, Text = value, Ids = ids.ToList() };
		Check(CardsChannelCodec.Validate(Make(CardsRequest.OpEnable, ids: new[] { 1, 2 })) == null, "enable ok");
		Check(CardsChannelCodec.Validate(Make(CardsRequest.OpEnable)) == "net.invalid", "enable without cards");
		Check(CardsChannelCodec.Validate(Make(CardsRequest.OpAutoAdd, ids: Enumerable.Range(1, CardsChannelCodec.MaxIds + 1).ToArray())) == "net.invalid", "too many cards");
		Check(CardsChannelCodec.Validate(Make(CardsRequest.OpRunAdd, ids: new[] { 9 })) == null, "run add ok");
		Check(CardsChannelCodec.Validate(Make(CardsRequest.OpRunRemove, ids: new[] { 9, 10 })) == "net.invalid", "run remove takes one card");
		Check(CardsChannelCodec.Validate(Make(CardsRequest.OpRunAdd)) == "net.invalid", "run add without card");
		Check(CardsChannelCodec.Validate(Make(CardsRequest.OpPref, "Mode", "2")) == null, "mode 2 ok");
		Check(CardsChannelCodec.Validate(Make(CardsRequest.OpPref, "Mode", "3")) == "net.invalid", "mode 3 rejected");
		Check(CardsChannelCodec.Validate(Make(CardsRequest.OpPref, "CardDayInterval", "-1")) == null && CardsChannelCodec.Validate(Make(CardsRequest.OpPref, "CardDayInterval", "11")) == "net.invalid", "day interval range");
		Check(CardsChannelCodec.Validate(Make(CardsRequest.OpPref, "CardGroupsEnabled", "MODDED")) == null && CardsChannelCodec.Validate(Make(CardsRequest.OpPref, "CardGroupsEnabled", "modded")) == "net.invalid", "card groups values");
		Check(CardsChannelCodec.Validate(Make(CardsRequest.OpPref, "AddRemoveValidityCheck", "false")) == null, "rule accepts false");
		Check(CardsChannelCodec.Validate(Make(CardsRequest.OpPref, "Favourites", "1,2")) == "net.invalid", "favourites stay local");
		Check(CardsChannelCodec.Validate(Make(CardsRequest.OpPref, "Language", "zh")) == "net.invalid", "unshared preference rejected");
		Check(CardsChannelCodec.Validate(Make("drop.tables")) == "net.invalid", "unknown op rejected");
		Check(CardsChannelCodec.Validate(Make(CardsRequest.OpReset)) == null && CardsChannelCodec.Validate(Make(CardsRequest.OpSync)) == null, "reset / sync ok");
		CardsRequest noSender = Make(CardsRequest.OpSync);
		noSender.Sender = "";
		Check(CardsChannelCodec.Validate(noSender) == "net.invalid", "sender required");
		CardsRequest longId = Make(CardsRequest.OpSync);
		longId.RequestId = new string('x', 65);
		Check(CardsChannelCodec.Validate(longId) == "net.invalid", "request id length limited");

		// Result / done round trips.
		string marked = Bilingual.Mark("Queued adding ", "已加入添加队列：") + "Burgers (5)";
		CardsResult result = new CardsResult { RequestId = "r:1", Sender = "s", Op = "run.add", Ok = true, Message = marked + "|=%", Changed = 3, ErrorKey = "" };
		Check(CardsChannelCodec.TryDecodeResult(CardsChannelCodec.Encode(result), out CardsResult r2) && r2.Ok && r2.Changed == 3 && r2.Message == result.Message && r2.Op == "run.add" && r2.Sender == "s", "result round trip (keeps two-language text)");
		CardsDone done = new CardsDone { Seq = "h:1", Sender = "s", Id = -42, Ok = false, Message = marked };
		Check(CardsChannelCodec.TryDecodeDone(CardsChannelCodec.Encode(done), out CardsDone d2) && d2.Id == -42 && !d2.Ok && d2.Seq == "h:1" && d2.Message == marked, "done round trip");
		Check(CardsChannelCodec.KindOf(CardsChannelCodec.Encode(done)) == "done" && CardsChannelCodec.KindOf("nope") == null, "kind of done / garbage");

		// Two-language messages.
		Check(Bilingual.Resolve(marked, false) == "Queued adding Burgers (5)", "bilingual english");
		Check(Bilingual.Resolve(marked, true) == "已加入添加队列：Burgers (5)", "bilingual chinese");
		Check(Bilingual.Resolve("plain", true) == "plain" && Bilingual.Resolve(null, false) == "", "plain text unchanged");
		Check(Bilingual.Resolve(Bilingual.Mark("A", null) + "-" + Bilingual.Mark("B", "乙"), true) == "A-乙", "missing chinese falls back to english; several pieces");
		Check(Bilingual.Resolve("x\u0001broken", false) == "xbroken", "broken marker does not leak control characters");
		Check(Bilingual.Resolve(Bilingual.Mark("a\u0002b", "c"), false) == "ab", "control characters inside a piece are removed");
		// WP17: German travels as a third part; a two-part piece (or an empty German part) shows English in German.
		string tri = Bilingual.Mark("Removed ", "已移除：", "Entfernt: ") + "Burgers";
		Check(Bilingual.Resolve(tri, Bilingual.German) == "Entfernt: Burgers" && Bilingual.Resolve(tri, Bilingual.Chinese) == "已移除：Burgers" && Bilingual.Resolve(tri, Bilingual.English) == "Removed Burgers", "trilingual parts");
		Check(Bilingual.Resolve(tri, false) == "Removed Burgers" && Bilingual.Resolve(tri, true) == "已移除：Burgers", "trilingual via the two-way overload");
		Check(Bilingual.Resolve(marked, Bilingual.German) == "Queued adding Burgers (5)" && Bilingual.Resolve(Bilingual.Mark("A", "甲", ""), Bilingual.German) == "A", "missing German falls back to English");
		Check(Bilingual.Resolve("\u0001en\u0002zh\u0003", Bilingual.German) == "en" && Bilingual.Resolve("\u0001en\u0002zh\u0003", Bilingual.Chinese) == "zh", "old two-part pieces still resolve");
		Check(Bilingual.Resolve(Bilingual.Mark("a", "b", "c\u0002d"), Bilingual.German) == "cd", "control characters inside the German part are removed");
		Check(UndoEntry.MentionsDelivery("Added X" + UndoEntry.DeliveredMarkerDe + "Herd") && UndoEntry.MentionsDelivery("x" + UndoEntry.DeliveredMarkerHant + "y"), "delivery marker in German / zh-Hant");

		// State round trip and mirror.
		CardsState state = new CardsState { InKitchen = true, RunKnown = true };
		state.Run.UnionWith(new[] { 1, 2 });
		state.Pending.Add(2);
		state.Enabled.UnionWith(Enumerable.Range(1, 900).Select(i => i * 7919));
		state.AutoAdd.Add(7919);
		state.Prefs["Mode"] = "2";
		state.Prefs["CardGroupsEnabled"] = "ALL";
		state.Prefs["AddRemoveValidityCheck"] = "0";
		string stateText = CardsChannelCodec.Encode(state);
		Check(CardsChannelCodec.TryDecodeState(stateText, out CardsState s2) && s2.InKitchen && s2.RunKnown && s2.Run.SetEquals(state.Run) && s2.Pending.SetEquals(state.Pending) && s2.Enabled.SetEquals(state.Enabled) && s2.AutoAdd.SetEquals(state.AutoAdd) && s2.Prefs.Count == 3 && s2.Prefs["Mode"] == "2", "state round trip (" + stateText.Length + " chars for 900 cards)");
		Check(CardsChannelCodec.TryDecodeState("cmgr1|k=state|p.Mode=9|p.Evil=1|p.CardDayInterval=4", out CardsState s3) && !s3.Prefs.ContainsKey("Mode") && !s3.Prefs.ContainsKey("Evil") && s3.Prefs["CardDayInterval"] == "4", "state ignores invalid / unknown settings");
		CardsMirror mirror = new CardsMirror();
		Check(!mirror.Valid && !mirror.TryGet<bool>("7919", out _), "empty mirror answers nothing");
		mirror.Apply(s2);
		Check(mirror.TryGet<bool>("7919", out bool en) && en && mirror.TryGet<bool>("5", out bool en5) && !en5, "mirror enabled state");
		Check(mirror.TryGet<bool>("7919_AutoAdd", out bool aa) && aa && mirror.TryGet<bool>("15838_AutoAdd", out bool aa2) && !aa2, "mirror auto-add state");
		Check(mirror.TryGet<int>("Mode", out int mode) && mode == 2 && mirror.TryGet<bool>("AddRemoveValidityCheck", out bool chk) && !chk && mirror.TryGet<string>("CardGroupsEnabled", out string grp) && grp == "ALL", "mirror shared settings (typed)");
		Check(!mirror.TryGet<string>("Favourites", out _) && !mirror.TryGet<int>("7919", out _) && !mirror.TryGet<bool>("abc", out _), "favourites / non-card keys stay local");
		mirror.ApplyOptimistic(new CardsRequest { Op = CardsRequest.OpEnable, Ids = new List<int> { 5 }, Value = true });
		mirror.ApplyOptimistic(new CardsRequest { Op = CardsRequest.OpPref, Key = "Mode", Text = "0" });
		mirror.ApplyOptimistic(new CardsRequest { Op = CardsRequest.OpPref, Key = "Mode", Text = "8" });
		mirror.ApplyOptimistic(new CardsRequest { Op = CardsRequest.OpRunAdd, Ids = new List<int> { 99 } });
		Check(mirror.TryGet<bool>("5", out bool opt) && opt && mirror.TryGet<int>("Mode", out int m0) && m0 == 0 && mirror.Pending.Contains(99), "optimistic edits shown, invalid value ignored");
		mirror.Revert();
		Check(mirror.TryGet<bool>("5", out bool rev) && !rev && mirror.TryGet<int>("Mode", out int m2) && m2 == 2 && !mirror.Pending.Contains(99), "revert to the host state");
		mirror.Clear();
		Check(!mirror.Valid && !mirror.TryGet<int>("Mode", out _), "cleared mirror answers nothing");
		Check(SharedPrefs.Format(true) == "1" && SharedPrefs.Format(-1) == "-1" && SharedPrefs.Format("ALL") == "ALL", "format typed setting values");

		// Who edits what (host / client roles).
		Check(CardsChannelCodec.ClientRole(false, true, true, 0f) == CardsChannelCodec.RoleLocal && CardsChannelCodec.ClientRole(false, false, false, 99f) == CardsChannelCodec.RoleLocal, "host / single player edit locally");
		Check(CardsChannelCodec.ClientRole(true, false, false, 0f) == CardsChannelCodec.RoleConnecting && CardsChannelCodec.ClientRole(true, true, false, 1f) == CardsChannelCodec.RoleConnecting, "just joined: wait for the host's state (no local writes)");
		Check(CardsChannelCodec.ClientRole(true, false, false, CardsChannelCodec.ConnectGrace) == CardsChannelCodec.RoleLocalOnly, "no channel after the grace period: host lacks this version");
		Check(CardsChannelCodec.ClientRole(true, true, false, CardsChannelCodec.ConnectGrace + 1f) == CardsChannelCodec.RoleShared, "channel up after the grace period: send to the host");
		Check(CardsChannelCodec.ClientRole(true, false, true, 0f) == CardsChannelCodec.RoleShared && CardsChannelCodec.ClientRole(true, true, true, 0f) == CardsChannelCodec.RoleShared, "host state known: send to the host (also while the channel is reconnecting)");
		Check(!CardsChannelCodec.ExpectsReply(CardsRequest.OpSync) && new[] { CardsRequest.OpEnable, CardsRequest.OpAutoAdd, CardsRequest.OpPref, CardsRequest.OpReset, CardsRequest.OpRunAdd, CardsRequest.OpRunRemove }.All(CardsChannelCodec.ExpectsReply), "only sync has no reply to wait for");
	}

	/// <summary>Undo / redo stacks of the cards window (Ctrl+Z, Ctrl+Y / Ctrl+Shift+Z).</summary>
	private static void UndoChecks()
	{
		// Keys.
		Check(UndoEntry.ReadKey(true, false, false, true, false) == UndoKey.Undo, "Ctrl+Z undoes");
		Check(UndoEntry.ReadKey(true, true, false, true, false) == UndoKey.Redo && UndoEntry.ReadKey(true, false, false, false, true) == UndoKey.Redo, "Ctrl+Shift+Z and Ctrl+Y redo");
		Check(UndoEntry.ReadKey(false, false, false, true, false) == UndoKey.None && UndoEntry.ReadKey(true, false, true, true, false) == UndoKey.None && UndoEntry.ReadKey(true, false, false, false, false) == UndoKey.None, "Z without Ctrl, AltGr+Z, Ctrl alone: nothing");

		// Inverse of every kind.
		UndoHistory history = new UndoHistory(3);
		UndoEntry enable = history.Create(UndoKind.Enable);
		enable.Ids.AddRange(new[] { 4, 9 });
		enable.Value = true;
		UndoEntry inverse = enable.Inverse();
		Check(inverse.Kind == UndoKind.Enable && !inverse.Value && inverse.Ids.SequenceEqual(new[] { 4, 9 }) && inverse.Inverse().Value, "enable inverse disables the same cards");
		Check(enable.For(UndoStep.Undo).Value == false && enable.For(UndoStep.Redo) == enable && enable.For(UndoStep.Do) == enable, "undo applies the inverse, redo / do the entry");
		UndoEntry mode = history.Create(UndoKind.Mode);
		mode.PreviousMode = 0;
		mode.Mode = 2;
		Check(mode.Inverse().Mode == 0 && mode.Inverse().PreviousMode == 2, "mode inverse restores the previous mode");
		UndoEntry run = history.Create(UndoKind.Run);
		run.Ids.Add(77);
		run.Value = true;
		Check(run.IsRun && !run.Inverse().Value && run.Inverse().Ids[0] == 77, "undo of + Run is - Run of the same card");

		// Batch: only the cards that change are recorded.
		List<int> changing = UndoEntry.Changing(new[] { new KeyValuePair<int, bool>(1, true), new KeyValuePair<int, bool>(2, false), new KeyValuePair<int, bool>(3, false), new KeyValuePair<int, bool>(3, false), new KeyValuePair<int, bool>(0, false) }, true);
		Check(changing.SequenceEqual(new[] { 2, 3 }), "batch records only changed cards (no duplicates, no id 0)");
		Check(UndoEntry.Changing(null, true).Count == 0, "batch of nothing");

		// Stacks.
		Check(!history.TryTakeUndo(out _) && !history.TryTakeRedo(out _), "empty history: nothing to undo / redo");
		UndoEntry empty = history.Create(UndoKind.Enable);
		Check(!history.Push(empty) && history.UndoCount == 0, "an operation that changed nothing is not recorded");
		UndoEntry noMode = history.Create(UndoKind.Mode);
		noMode.Mode = noMode.PreviousMode = 1;
		Check(!history.Push(noMode), "mode set to the same value is not recorded");
		Check(history.Push(enable) && history.Push(mode) && history.UndoCount == 2, "push");
		Check(history.TryTakeUndo(out UndoEntry t1) && t1 == mode && history.CompleteUndo(t1) && history.RedoCount == 1 && history.UndoCount == 1, "undo moves the newest entry to redo");
		Check(history.TryTakeRedo(out UndoEntry t2) && t2 == mode && history.CompleteRedo(t2) && history.UndoCount == 2 && history.RedoCount == 0, "redo moves it back");
		history.TryTakeUndo(out UndoEntry t3);
		history.CompleteUndo(t3);
		UndoEntry fav = history.Create(UndoKind.Favourite);
		fav.Ids.Add(5);
		fav.Value = true;
		Check(history.Push(fav) && history.RedoCount == 0, "a new operation clears redo");
		Check(history.TryTakeUndo(out UndoEntry t4) && t4 == fav && history.Restore(t4, UndoStep.Undo) && history.PeekUndo == fav, "failed undo goes back to try again");
		Check(!history.Restore(t4, UndoStep.Do), "restore of a plain operation does nothing");

		// Bounded.
		UndoHistory small = new UndoHistory(3);
		for (int i = 1; i <= 5; i++)
		{
			UndoEntry e = small.Create(UndoKind.Favourite);
			e.Ids.Add(i);
			e.Value = true;
			small.Push(e);
		}
		Check(small.UndoCount == 3 && small.PeekUndo.Ids[0] == 5, "bounded: oldest entries dropped");
		small.TryTakeUndo(out UndoEntry s1);
		small.TryTakeUndo(out UndoEntry s2);
		small.TryTakeUndo(out UndoEntry s3);
		Check(s3.Ids[0] == 3 && !small.TryTakeUndo(out _), "bounded: only the newest three can be undone");
		Check(new UndoHistory().Capacity == UndoHistory.DefaultCapacity && UndoHistory.DefaultCapacity == 50, "default capacity 50");

		// Scope: run entries are forgotten when the restaurant changes, the rest stays.
		UndoHistory scoped = new UndoHistory();
		UndoEntry poolEntry = scoped.Create(UndoKind.Enable);
		poolEntry.Ids.Add(1);
		poolEntry.Value = true;
		UndoEntry runEntry = scoped.Create(UndoKind.Run);
		runEntry.Ids.Add(2);
		runEntry.Value = true;
		scoped.Push(poolEntry);
		scoped.Push(runEntry);
		scoped.TryTakeUndo(out UndoEntry inFlightRun);
		UndoEntry runEntry2 = scoped.Create(UndoKind.Run);
		runEntry2.Ids.Add(3);
		runEntry2.Value = false;
		Check(scoped.Push(runEntry2), "push run entry");
		Check(scoped.RemoveRunEntries() == 1 && scoped.UndoCount == 1 && scoped.PeekUndo == poolEntry, "restaurant change forgets + Run / - Run only");
		Check(!scoped.CompleteUndo(inFlightRun) && scoped.RedoCount == 0, "a run result arriving after the restaurant changed is ignored");
		UndoEntry lateRun = new UndoEntry { Kind = UndoKind.Run, Value = true };
		lateRun.Ids.Add(9);
		Check(!scoped.Push(lateRun), "a + Run made before the restaurant changed is not recorded afterwards");
		scoped.TryTakeUndo(out UndoEntry inFlightPool);
		Check(scoped.CompleteUndo(inFlightPool) && scoped.RedoCount == 1, "settings entries survive a restaurant change");
		UndoEntry stale = scoped.Create(UndoKind.Favourite);
		stale.Ids.Add(4);
		stale.Value = true;
		scoped.Clear();
		Check(scoped.UndoCount == 0 && scoped.RedoCount == 0 && !scoped.Push(stale), "clear (settings now belong to another host) forgets everything, late results too");

		// Failures: only transient ones keep the entry, so one refused entry never blocks the stack.
		Check(UndoEntry.KeepAfterFailure(UndoStep.Undo, true, false) && UndoEntry.KeepAfterFailure(UndoStep.Redo, true, false), "timeout / not sent: kept for another try");
		Check(!UndoEntry.KeepAfterFailure(UndoStep.Undo, false, false) && !UndoEntry.KeepAfterFailure(UndoStep.Redo, false, false), "refused by the game (not in run, dependants, attached...): dropped");
		Check(!UndoEntry.KeepAfterFailure(UndoStep.Undo, true, true) && !UndoEntry.KeepAfterFailure(UndoStep.Do, true, false), "never applicable / plain click: not kept");
		UndoHistory blocked = new UndoHistory();
		UndoEntry below = blocked.Create(UndoKind.Enable);
		below.Ids.Add(1);
		below.Value = true;
		UndoEntry refused = blocked.Create(UndoKind.Run);
		refused.Ids.Add(2);
		refused.Value = true;
		blocked.Push(below);
		blocked.Push(refused);
		blocked.TryTakeUndo(out UndoEntry r1);
		if (UndoEntry.KeepAfterFailure(UndoStep.Undo, false, false))
		{
			blocked.Restore(r1, UndoStep.Undo);
		}
		Check(blocked.PeekUndo == below, "after a refused undo the next Ctrl+Z reaches the entry below");

		// Target already reached (another player did it): counts as done.
		UndoEntry addX = new UndoEntry { Kind = UndoKind.Run, Value = true };
		addX.Ids.Add(7);
		Check(UndoEntry.AlreadyApplied(addX.Inverse(), false) && !UndoEntry.AlreadyApplied(addX.Inverse(), true) && !UndoEntry.AlreadyApplied(addX.Inverse(), null), "undo of + Run when the card is already out: done; unknown state: try");
		Check(UndoEntry.AlreadyApplied(addX, true) && !UndoEntry.AlreadyApplied(new UndoEntry { Kind = UndoKind.Mode }, true), "redo of + Run when already in: done; mode never short-cut");

		// Results arriving late keep the click order; a new operation during an undo clears its redo.
		UndoHistory order = new UndoHistory();
		UndoEntry a1 = order.Create(UndoKind.Run);
		a1.Ids.Add(1);
		a1.Value = true;
		UndoEntry a2 = order.Create(UndoKind.Enable);
		a2.Ids.Add(2);
		a2.Value = true;
		order.Push(a2);
		order.Push(a1);
		Check(order.PeekUndo == a2, "a + Run finishing after a later click goes under it");
		order.TryTakeUndo(out UndoEntry u2);
		UndoEntry a3 = order.Create(UndoKind.Favourite);
		a3.Ids.Add(3);
		a3.Value = true;
		order.Push(a3);
		Check(!order.CompleteUndo(u2) && order.RedoCount == 0, "undo finishing after a new operation cannot be redone (new operation clears redo)");
		order.TryTakeUndo(out UndoEntry u3);
		UndoEntry a4 = order.Create(UndoKind.Favourite);
		a4.Ids.Add(4);
		a4.Value = true;
		order.Push(a4);
		Check(order.Restore(u3, UndoStep.Undo) && order.PeekUndo == a4 && order.UndoCount == 3, "a failed undo goes back under newer operations");
		order.TryTakeUndo(out UndoEntry u4);
		order.CompleteUndo(u4);
		order.TryTakeRedo(out UndoEntry r4);
		UndoEntry a5 = order.Create(UndoKind.Favourite);
		a5.Ids.Add(5);
		a5.Value = true;
		order.Push(a5);
		Check(!order.Restore(r4, UndoStep.Redo) && order.RedoCount == 0, "a failed redo is not put back once a new operation cleared redo");

		// Batch flag survives the inverse (notice says "Enable all" even for one card); delivery marker.
		UndoEntry batch = new UndoEntry { Kind = UndoKind.Enable, Batch = true, Value = true };
		batch.Ids.Add(1);
		Check(batch.Inverse().Batch && !batch.Inverse().Value, "batch flag kept by the inverse");
		Check(UndoEntry.MentionsDelivery("Added Burgers" + UndoEntry.DeliveredMarkerEn + "Hob") && UndoEntry.MentionsDelivery("已添加：汉堡" + UndoEntry.DeliveredMarkerZh + "灶台") && UndoEntry.MentionsDelivery("已添加：漢堡" + UndoEntry.DeliveredMarkerHant + "灶台") && !UndoEntry.MentionsDelivery("Added Sharp Cutlery") && !UndoEntry.MentionsDelivery(null), "delivery marker detected in en / zh-Hans / zh-Hant only when parcels were posted");
	}
}
