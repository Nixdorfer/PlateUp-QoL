using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Text.Json;
using PlateUpQoL.Picker.Logic;

namespace OfflineTests;

/// <summary>Offline checks of the free-purchase night shop: rules, catalog, cart, shared session (ready / join / leave), state format.</summary>
public static class FreeBuyTests
{
	private static Action<string, bool, string> _check;

	private static void Check(string name, bool ok, string detail = "")
	{
		_check("freebuy: " + name, ok, detail ?? "");
	}

	public static void Run(Action<string, bool, string> check)
	{
		_check = check;
		RuleTests();
		CartTests();
		SessionTests();
		ReadyStampTests();
		CompletedNightTests();
		LoadedNightTests();
		SkipTests();
		StateTests();
		LostWindowTests();
		FinishNowTests();
		SidebarTests();
		Batch3Tests();
	}

	/// <summary>
	/// Batch 3 WP08: renovation night rules (roll decision, session kind, catalogs), desk half price ledger, the right
	/// column (not ready / coins / cost, red), the state's new keys (kind "t", coins "g"), paid wallpaper / floor rolls.
	/// </summary>
	private static void Batch3Tests()
	{
		const int cooking = 0x20;
		Check("b3 renovation night: day % 5 == 0, not day 0", FreeBuyRules.IsRenovationNight(5) && FreeBuyRules.IsRenovationNight(10) && !FreeBuyRules.IsRenovationNight(0) && !FreeBuyRules.IsRenovationNight(4) && !FreeBuyRules.IsRenovationNight(-5));
		// Roll decision matrix: mode × renovation shop × day.
		Check("b3 roll: renovation shop skips its night whatever the mode (no rolls inside)", FreeBuyRules.Roll(NightShopMode.Random, 5, true) == RollDecision.Skip && FreeBuyRules.Roll(NightShopMode.FreePurchase, 10, true) == RollDecision.Skip);
		Check("b3 roll: free purchase without the renovation shop keeps the decor rolls on day 5", FreeBuyRules.Roll(NightShopMode.FreePurchase, 5, false) == RollDecision.SkipKeepDecorRolls);
		Check("b3 roll: free purchase normal night skips", FreeBuyRules.Roll(NightShopMode.FreePurchase, 3, true) == RollDecision.Skip && FreeBuyRules.Roll(NightShopMode.FreePurchase, 3, false) == RollDecision.Skip);
		Check("b3 roll: random normal night / random without the renovation shop / day 0 = vanilla", FreeBuyRules.Roll(NightShopMode.Random, 3, true) == RollDecision.Vanilla && FreeBuyRules.Roll(NightShopMode.Random, 5, false) == RollDecision.Vanilla && FreeBuyRules.Roll(NightShopMode.FreePurchase, 0, true) == RollDecision.Vanilla && FreeBuyRules.Roll(NightShopMode.Random, 0, true) == RollDecision.Vanilla);
		Check("b3 shop opens: free purchase from day 1, random only on the renovation shop's night", FreeBuyRules.ShopOpens(NightShopMode.FreePurchase, 1, false) && !FreeBuyRules.ShopOpens(NightShopMode.FreePurchase, 0, true) && FreeBuyRules.ShopOpens(NightShopMode.Random, 5, true) && !FreeBuyRules.ShopOpens(NightShopMode.Random, 5, false) && !FreeBuyRules.ShopOpens(NightShopMode.Random, 4, true));
		Check("b3 kind: renovation only with the shop on its night", FreeBuyRules.KindOf(5, true) == FreeBuyKind.Renovation && FreeBuyRules.KindOf(5, false) == FreeBuyKind.Normal && FreeBuyRules.KindOf(6, true) == FreeBuyKind.Normal && FreeBuyRules.KindOf(0, true) == FreeBuyKind.Normal);
		// Catalogs per kind.
		List<ShopOptionFacts> options = new List<ShopOptionFacts>
		{
			Option(1, cooking),
			Option(2, FreeBuyRules.TagBasic, staple: 1),
			Option(3, FreeBuyRules.TagDecoration),
			Option(4, FreeBuyRules.TagSpecialEvent),
			Option(5, FreeBuyRules.TagDecoration | cooking),
			Option(6, FreeBuyRules.TagDecoration, removed: true),
			Option(7, FreeBuyRules.TagDecoration, upgrade: true),
			Option(8, FreeBuyRules.TagDecoration, staple: 1)
		};
		List<int> normalOn = FreeBuyRules.Catalog(options, FreeBuyKind.Normal, true, null);
		List<int> normalOff = FreeBuyRules.Catalog(options, FreeBuyKind.Normal, false, null);
		List<int> renovation = FreeBuyRules.Catalog(options, FreeBuyKind.Renovation, true, null);
		// Option 8 (a staple that also carries the Decoration tag) goes with the decorations when the renovation shop is on:
		// not on the normal nights, sold on the renovation night (never lost).
		Check("b3 catalog normal (renovation shop on): staples + default, nothing with the Decoration bit", normalOn.SequenceEqual(new int[2] { 1, 2 }), string.Join(",", normalOn));
		Check("b3 catalog normal (renovation shop off) = the earlier night roll catalog", normalOff.SequenceEqual(FreeBuyRules.Catalog(options, null)) && normalOff.SequenceEqual(new int[6] { 1, 2, 3, 4, 5, 8 }), string.Join(",", normalOff));
		Check("b3 catalog renovation: decoration + special event non-staples + decoration staples, no removed / upgraded", renovation.SequenceEqual(new int[4] { 3, 4, 5, 8 }), string.Join(",", renovation));
		Check("b3 catalog: every option the earlier night roll sold is still sold on some night with the renovation shop on", normalOff.All((int id) => normalOn.Contains(id) || renovation.Contains(id)), string.Join(",", normalOff.Where((int id) => !normalOn.Contains(id) && !renovation.Contains(id))));
		Check("b3 catalog: pool and allowed filters still apply", FreeBuyRules.Catalog(options, FreeBuyKind.Renovation, true, (int id) => id != 3, (int id) => id != 4).SequenceEqual(new int[2] { 5, 8 }));
		Check("b3 cosmetics: allowed on the renovation night and without the renovation shop, not on its normal nights", FreeBuyRules.AllowsHiddenReason("cosmetic", FreeBuyKind.Renovation, true) && FreeBuyRules.AllowsHiddenReason("cosmetic", FreeBuyKind.Normal, false) && !FreeBuyRules.AllowsHiddenReason("cosmetic", FreeBuyKind.Normal, true) && FreeBuyRules.AllowsHiddenReason(null, FreeBuyKind.Normal, true) && !FreeBuyRules.AllowsHiddenReason("junk", FreeBuyKind.Renovation, true));
		// Wallpaper / floor prices.
		Check("b3 decor price: free = 0, paid = 30 with the discounts (rounded up)", FreeBuyRules.DecorPrice(true, 1f) == 0 && FreeBuyRules.DecorPrice(false, 1f) == 30 && FreeBuyRules.DecorPrice(false, 0.75f) == 23 && FreeBuyRules.DecorPrice(false, 0.4f) == 12);
		List<int> paid = FreeBuyRules.AffordableDecors(new int[4] { 30, 30, 30, 0 }, 65, out var spent);
		Check("b3 paid rolls: in cart order while the coins last", paid.SequenceEqual(new int[3] { 0, 1, 3 }) && spent == 60, string.Join(",", paid) + " spent " + spent);
		Check("b3 paid rolls: no coins / negative coins / empty", FreeBuyRules.AffordableDecors(new int[1] { 30 }, 0, out var s0).Count == 0 && s0 == 0 && FreeBuyRules.AffordableDecors(new int[1] { 30 }, -5, out _).Count == 0 && FreeBuyRules.AffordableDecors(null, 100, out _).Count == 0);
		// Desk half price.
		Check("b3 desk: applies with the setting on, every night and mode (U6)", FreeBuyRules.DeskHalfPriceApplies(true) && !FreeBuyRules.DeskHalfPriceApplies(false));
		Check("b3 desk: letters = 1 (+ duplicators when it can be duplicated)", FreeBuyRules.DeskLetterCount(false, 3) == 1 && FreeBuyRules.DeskLetterCount(true, 0) == 1 && FreeBuyRules.DeskLetterCount(true, 2) == 3 && FreeBuyRules.DeskLetterCount(true, -1) == 1);
		DeskHalfPriceLedger ledger = new DeskHalfPriceLedger();
		ledger.Add(10, 2);
		ledger.Add(20, 1);
		ledger.Add(10, 1);
		ledger.Add(0, 5);
		ledger.Add(30, 0);
		Check("b3 desk ledger: counts per appliance, ignores id 0 / no letters", ledger.Pending == 4);
		Check("b3 desk ledger: takes exactly the desks' letters", ledger.Take(10) && ledger.Take(20) && !ledger.Take(20) && ledger.Take(10) && ledger.Take(10) && !ledger.Take(10) && !ledger.Take(99) && ledger.Pending == 0);
		Check("b3 desk price: half rounded up = ceil(price × multiplier × 0.5) (= ceil(full / 2))", FreeBuyRules.LetterPrice(45, DeskHalfPriceLedger.Halve(1f)) == 23 && FreeBuyRules.LetterPrice(60, DeskHalfPriceLedger.Halve(0.75f)) == 23 && FreeBuyRules.LetterPrice(25, DeskHalfPriceLedger.Halve(0.4f)) == 5 && FreeBuyRules.LetterPrice(60, DeskHalfPriceLedger.Halve(0f)) == 0);
		bool identity = true;
		for (int cost = 0; cost <= 300; cost += 5)
		{
			foreach (float m in new float[5] { 1f, 0.75f, 0.4f, 0.9f, 0.5625f })
			{
				int full = FreeBuyRules.LetterPrice(cost, m);
				identity &= FreeBuyRules.LetterPrice(cost, DeskHalfPriceLedger.Halve(m)) == (full + 1) / 2;
			}
		}
		Check("b3 desk price: half = (full + 1) / 2 for the shop's prices and discounts (the self-test compares so)", identity);
		// Session kind / coins and the state's new keys.
		FreeBuySession r = new FreeBuySession(5, 10, FreeBuyKind.Renovation);
		r.SetPresent(new int[2] { 1, 2 });
		r.SetCatalog(new List<int> { 100, 200 }, new List<int> { 0, 45 }, randomPrices: false);
		int v = r.Version;
		Check("b3 session: coins change bumps the version once", r.SetMoney(80) && r.Version == v + 1 && !r.SetMoney(80) && r.Version == v + 1 && r.Money == 80);
		r.Apply(FreeBuyOps.Add, 200, 2);
		r.Apply(FreeBuyOps.Add, 100, 1);
		r.SetReady(2, ready: true);
		FreeBuyState state = r.Snapshot(0);
		string text = state.Encode();
		Check("b3 state: kind and coins round trip", FreeBuyState.TryDecode(text, out var back) && back.Kind == 1 && back.IsRenovation && back.Money == 80 && back.Encode() == text, text);
		Check("b3 state: an older encoder (no t / g) decodes as normal night, coins unknown", FreeBuyState.TryDecode("fbs1;s=3;v=4;d=2", out var old) && old.Kind == 0 && !old.IsRenovation && old.Money == -1);
		Check("b3 state: unknown keys of a newer encoder are ignored", FreeBuyState.TryDecode(text + ";zz=9", out var newer) && newer.Money == 80);
		Check("b3 session: a new session defaults to a normal night", new FreeBuySession(1, 3).Kind == FreeBuyKind.Normal && new FreeBuySession(1, 3).Snapshot(0).Kind == 0 && new FreeBuySession(1, 3).Snapshot(0).Money == -1);
		// The right column.
		Func<int, string> name = (int m) => "P" + m;
		Func<string, string> t = (string en) => en;
		Func<int, string> price = (int p) => "$" + p;
		string[] lines = FreeBuyPanel.Lines(state, name, t, price);
		Check("b3 panel: not ready = present, neither ready nor lost", lines[0] == "Not ready: P1", lines[0]);
		Check("b3 panel: coins and cost", lines[1] == "Coins: $80" && lines[2] == "Cart cost: $90", lines[1] + " | " + lines[2]);
		Check("b3 panel: cost more than the coins is red", FreeBuyPanel.OverBudget(state));
		// Paid rolls (id 100 priced here) over budget: the cost line warns that uncovered rolls are not delivered.
		FreeBuyState paidRolls = new FreeBuyState { Money = 40, Catalog = new List<int> { 100, 200 }, Prices = new List<int> { 30, 45 }, Cart = new List<KeyValuePair<int, int>> { new KeyValuePair<int, int>(100, 3) } };
		Check("b3 panel: paid rolls over budget warn on the cost line", FreeBuyPanel.PaidRollsAtRisk(paidRolls, (int id) => id == 100) && FreeBuyPanel.Lines(paidRolls, name, t, price, null, (int id) => id == 100)[2] == "Cart cost: $90 (rolls the coins do not cover are not delivered)");
		Check("b3 panel: no warning for free rolls, blueprints only, within budget or unknown rolls", !FreeBuyPanel.PaidRollsAtRisk(state, (int id) => id == 100) && !FreeBuyPanel.PaidRollsAtRisk(paidRolls, (int id) => id == 200) && !FreeBuyPanel.PaidRollsAtRisk(paidRolls, null) && !FreeBuyPanel.PaidRollsAtRisk(new FreeBuyState { Money = 90, Catalog = paidRolls.Catalog, Prices = paidRolls.Prices, Cart = paidRolls.Cart }, (int id) => id == 100) && !FreeBuyPanel.PaidRollsAtRisk(null, (int id) => true));
		r.SetMoney(90);
		Check("b3 panel: cost equal to the coins is not red", !FreeBuyPanel.OverBudget(r.Snapshot(0)));
		r.SetMoney(-1);
		FreeBuyState unknown = r.Snapshot(0);
		Check("b3 panel: unknown coins show ? and never red", FreeBuyPanel.Lines(unknown, name, t, price)[1] == "Coins: ?" && !FreeBuyPanel.OverBudget(unknown));
		r.SetReady(1, ready: true);
		Check("b3 panel: everyone ready shows –", FreeBuyPanel.Lines(r.Snapshot(0), name, t, price)[0] == "Not ready: –");
		FreeBuySession lost = new FreeBuySession(6, 3);
		lost.SetPresent(new int[2] { 1, 2 });
		lost.SetClock(0f);
		lost.WindowLost(2);
		Check("b3 panel: a lost window (counts as ready) is not listed", FreeBuyPanel.Lines(lost.Snapshot(0), name, t, price)[0] == "Not ready: P1");
		FreeBuyState random = new FreeBuyState { RandomPrices = true, Money = 0 };
		Check("b3 panel: random prices note, coins 0 shows $0 (not Free)", FreeBuyPanel.Lines(random, name, t, (int p) => p == 0 ? "Free" : "$" + p)[2] == "Cart cost: Free (random prices tonight)" && FreeBuyPanel.Lines(random, name, t, (int p) => p == 0 ? "Free" : "$" + p)[1] == "Coins: $0");
		Check("b3 panel: null state", FreeBuyPanel.Lines(null, name, t, price)[0] == "Not ready: –" && !FreeBuyPanel.OverBudget(null));
		// The opener takes "the shop opens tonight" (renovation shop in random mode included).
		LoadedNightOpener opener = new LoadedNightOpener();
		opener.Entered();
		Check("b3 opener: a loaded renovation night opens the shop in random mode", opener.Step(night: true, daytime: false, dayKnown: true, 5, FreeBuyRules.ShopOpens(NightShopMode.Random, 5, true), hasSession: false, nightDone: false));
		opener.Entered();
		Check("b3 opener: a loaded normal night in random mode does not", !opener.Step(night: true, daytime: false, dayKnown: true, 6, FreeBuyRules.ShopOpens(NightShopMode.Random, 6, true), hasSession: false, nightDone: false));
	}

	/// <summary>
	/// The window cannot be cancelled or closed: it closes when every machine is ready, and a machine whose window is
	/// lost (reported closed / failed, never shown, stopped reporting, left) counts as ready. Host is machine 1, fake
	/// clients 2 and 3; session id 1 (window reports name it).
	/// </summary>
	private static void LostWindowTests()
	{
		const float Show = FreeBuySession.ShowTimeout;
		const float Lost = FreeBuySession.LostTimeout;
		// Single player: the window shows, Ready closes it.
		FreeBuySession solo = NewSession(1);
		solo.Tick(0f);
		Check("lost: single player, window shown -> not lost, not all ready", solo.Apply(FreeBuyOps.Shown, 1, 1) == false && solo.HasShown(1) && !solo.AllReady && solo.Lost.Count == 0);
		for (float t = 1f; t <= Show + 5f; t += FreeBuySession.HeartbeatInterval)
		{
			solo.SetClock(t);
			solo.Apply(FreeBuyOps.Shown, 1, 1);
			solo.Tick(t + 0.5f);
		}
		Check("lost: a reporting window is never lost by the show timeout", solo.Lost.Count == 0, string.Join(",", solo.Lost));
		solo.SetClock(Show + 5f);
		solo.Apply(FreeBuyOps.Add, 100, 1);
		Check("lost: single player Ready -> all ready", solo.SetReadyFor(1, solo.CartStamp) && solo.AllReady);

		// Three machines: host 1 and client 2 show their window, client 3 never does (no mod / failed to open).
		FreeBuySession s = NewSession(1, 2, 3);
		s.Tick(0f);
		s.Apply(FreeBuyOps.Shown, 1, 1);
		s.Apply(FreeBuyOps.Shown, 2, 1);
		Check("lost: a report for another session is ignored", !s.Apply(FreeBuyOps.Shown, 3, 99) && !s.HasShown(3));
		for (float t = 1f; t <= Show; t += 1f)
		{
			if (t % FreeBuySession.HeartbeatInterval < 1f)
			{
				s.SetClock(t);
				s.Apply(FreeBuyOps.Shown, 1, 1);
				s.Apply(FreeBuyOps.Shown, 2, 1);
			}
			s.Tick(t);
		}
		Check("lost: a client is not lost before the show timeout", !s.Lost.Contains(3));
		bool changed = s.Tick(Show + 0.5f);
		Check("lost: a client whose window never showed counts as ready after ShowTimeout", changed && s.Lost.Contains(3) && s.Snapshot(1).IsLost(3) && s.Snapshot(1).ReadyCount == 1, s.LastLostReason);
		Check("lost: heartbeating windows stay", !s.Lost.Contains(1) && !s.Lost.Contains(2));
		s.SetClock(Show + 1f);
		s.Apply(FreeBuyOps.Add, 100, 1);
		Check("lost: a cart change clears ready flags but not the lost fallback", s.Lost.Contains(3) && s.Ready.Count == 0);
		s.SetReadyFor(1, s.CartStamp);
		Check("lost: host ready, client 2 not yet -> not all ready", !s.AllReady);
		s.SetReadyFor(2, s.CartStamp);
		Check("lost: host + client 2 ready, client 3 lost -> all ready (the window closes)", s.AllReady);

		// A window that reported and then went silent (crash, channel lost) counts as ready after LostTimeout.
		FreeBuySession q = NewSession(1, 2);
		q.Tick(0f);
		q.Apply(FreeBuyOps.Shown, 1, 1);
		q.Apply(FreeBuyOps.Shown, 2, 1);
		for (float t = 1f; t <= Lost + 2f; t += 1f)
		{
			q.SetClock(t);
			q.Apply(FreeBuyOps.Shown, 1, 1);
			q.Tick(t);
		}
		Check("lost: a window silent for LostTimeout counts as ready", q.Lost.Contains(2) && !q.Lost.Contains(1), q.LastLostReason);
		q.SetReady(1, ready: true);
		Check("lost: then the host's Ready alone closes the shop", q.AllReady);
		q.SetReady(1, ready: false);
		Check("lost: a lost window that reports again takes part again (reopened)", q.Apply(FreeBuyOps.Shown, 2, 1) && !q.Lost.Contains(2) && !q.AllReady);

		// The window reports it was closed unexpectedly / failed to show.
		FreeBuySession r = NewSession(1, 2);
		r.Tick(0f);
		r.Apply(FreeBuyOps.Shown, 1, 1);
		r.Apply(FreeBuyOps.Shown, 2, 1);
		Check("lost: an explicit lost report counts as ready at once", r.Apply(FreeBuyOps.Lost, 2, 1) && r.Lost.Contains(2) && !r.Apply(FreeBuyOps.Lost, 2, 1));
		Check("lost: a lost report for another session is ignored", !r.Apply(FreeBuyOps.Lost, 1, 5) && !r.Lost.Contains(1));
		r.SetReady(1, ready: true);
		Check("lost: host ready + client lost -> all ready", r.AllReady);
		// Every window lost (e.g. the host's own window failed too): nobody can be blocked forever.
		FreeBuySession all = NewSession(1, 2);
		all.Tick(0f);
		all.Apply(FreeBuyOps.Lost, 1, 1);
		all.Apply(FreeBuyOps.Lost, 2, 1);
		Check("lost: every window lost -> all ready (the shop closes)", all.AllReady);

		// Blocked (popup / card choice): the window does not open by itself, so the show timeout waits.
		FreeBuySession b = NewSession(1, 2);
		b.Tick(0f);
		b.Apply(FreeBuyOps.Shown, 1, 1);
		b.SetBlocked(blocked: true);
		for (float t = 1f; t <= Show * 3f; t += 1f)
		{
			b.SetClock(t);
			b.Apply(FreeBuyOps.Shown, 1, 1);
			b.Tick(t);
		}
		Check("lost: no show timeout while the game blocks the shop", !b.Lost.Contains(2));
		b.SetBlocked(blocked: false);
		float start = Show * 3f;
		for (float t = start + 1f; t <= start + Show; t += 1f)
		{
			b.SetClock(t);
			b.Apply(FreeBuyOps.Shown, 1, 1);
			b.Tick(t);
		}
		Check("lost: the show timeout counts from the unblock", !b.Lost.Contains(2));
		b.Tick(start + Show + 2f);
		Check("lost: ... and then applies", b.Lost.Contains(2));
		Check("lost: AllReady is false while blocked even with lost windows", !Blocked(b));

		// A player joining mid-shopping must show its window too; one leaving drops its lost flag.
		FreeBuySession j = NewSession(1);
		j.Tick(0f);
		j.Apply(FreeBuyOps.Shown, 1, 1);
		j.SetReady(1, ready: true);
		Check("lost: single player ready", j.AllReady);
		j.SetClock(5f);
		j.SetPresent(new int[2] { 1, 4 });
		j.Tick(5f);
		Check("lost: a joining player blocks until its window shows / readies", !j.AllReady);
		j.SetClock(6f);
		j.Apply(FreeBuyOps.Shown, 4, 1);
		j.Apply(FreeBuyOps.Lost, 4, 1);
		Check("lost: the joiner's window lost -> all ready", j.AllReady);
		j.SetPresent(new int[1] { 1 });
		Check("lost: a machine that left keeps no lost flag", j.Lost.Count == 0);
		j.SetPresent(new int[2] { 1, 4 });
		j.Tick(7f);
		Check("lost: rejoining starts over (not ready, waits for its window)", !j.AllReady && !j.Lost.Contains(4));

		// A machine that only heartbeated, left and rejoined much later does not count as lost from its old report.
		FreeBuySession h = NewSession(1, 2, 3);
		h.Tick(0f);
		h.Apply(FreeBuyOps.Shown, 1, 1);
		h.Apply(FreeBuyOps.Shown, 2, 1);
		h.Apply(FreeBuyOps.Shown, 3, 1);
		h.SetReady(1, ready: true);
		h.SetPresent(new int[2] { 1, 3 });
		h.SetClock(30f);
		h.Apply(FreeBuyOps.Shown, 1, 1);
		h.Apply(FreeBuyOps.Shown, 3, 1);
		h.SetPresent(new int[3] { 1, 2, 3 });
		h.Tick(30f);
		h.SetReady(3, ready: true);
		Check("lost: a heartbeating machine that rejoins is not lost from its old report", !h.Lost.Contains(2) && !h.AllReady);

		// Disconnect: a client that disappears from the game never blocks.
		FreeBuySession d = NewSession(1, 2);
		d.Tick(0f);
		d.Apply(FreeBuyOps.Shown, 1, 1);
		d.Apply(FreeBuyOps.Shown, 2, 1);
		d.SetReady(1, ready: true);
		d.SetPresent(new int[1] { 1 });
		Check("lost: a client that disconnects never blocks", d.AllReady);

		// Finished / discarded sessions ignore reports and fallbacks.
		FreeBuySession f = NewSession(1);
		f.Tick(0f);
		f.Finish(0);
		Check("lost: a finished session ignores reports and timeouts", !f.Apply(FreeBuyOps.Lost, 1, 1) && !f.Tick(1000f) && f.Lost.Count == 0);

		// The state carries the lost machines to every client.
		FreeBuyState state = r.Snapshot(1);
		Check("lost: state round trip with lost machines", FreeBuyState.TryDecode(state.Encode(), out var back) && back.IsLost(2) && !back.IsLost(1) && back.ReadyCount == 2 && back.Encode() == state.Encode(), state.Encode());
		Check("lost: an old state without the lost field decodes (no lost machines)", FreeBuyState.TryDecode("fbs1;s=1;v=2;o=1,2;r=1", out var old) && old.Lost.Count == 0 && old.ReadyCount == 1);
		Check("lost: window report ops are shop ops", FreeBuyOps.IsOp(FreeBuyOps.Shown) && FreeBuyOps.IsOp(FreeBuyOps.Lost));
	}

	/// <summary>
	/// The host's "Finish now" (user decision: an idle player must not hold everyone): the host ends the shop with the
	/// current cart while others are not ready; a client's request over the channel is ignored. Host 1, clients 2, 3.
	/// </summary>
	private static void FinishNowTests()
	{
		FreeBuySession s = NewSession(1, 2, 3);
		s.Tick(0f);
		s.Apply(FreeBuyOps.Add, 100, 2);
		s.Apply(FreeBuyOps.Add, 200, 1);
		s.SetReadyFor(1, s.CartStamp);
		Check("finish: host ready, 2 and 3 idle -> not all ready, nothing to finish", !s.AllReady && !s.ShouldFinish && s.Snapshot(1).NotReady.SequenceEqual(new[] { 2, 3 }));
		// A client asks over the channel: ignored (no flag, no finish, no version bump).
		int version = s.Version;
		Check("finish: a client's FinishNow request is ignored", !s.Apply(FreeBuyOps.FinishNow, 2, 0) && !s.Apply(FreeBuyOps.FinishNow, 2, s.Id) && !s.Apply(FreeBuyOps.FinishNow, 1, 1) && !s.FinishRequested && !s.ShouldFinish && s.Version == version && s.Open);
		Check("finish: FinishNow is a shop op (routed to the session, which refuses it)", FreeBuyOps.IsOp(FreeBuyOps.FinishNow));
		// Blocked by the game's popup / card choice: refused.
		s.SetBlocked(blocked: true);
		Check("finish: refused while the game blocks the shop", !s.HostFinishNow() && !s.FinishRequested && !s.ShouldFinish);
		s.SetBlocked(blocked: false);
		// The host ends it.
		Check("finish: the host ends it -> should finish now (others still not ready)", s.HostFinishNow() && s.FinishRequested && s.ShouldFinish && !s.AllReady);
		Check("finish: a second request changes nothing", !s.HostFinishNow());
		List<int> letters = s.Cart.Expand();
		Check("finish: the letters are the current cart (same as all ready)", letters.Count == 3 && letters.Count((int i) => i == 100) == 2 && letters.Contains(200));
		s.Finish(letters.Count);
		Check("finish: done, closed, ended by the host", s.Done && !s.Open && s.EndedByHost && s.Spawned == 3 && !s.ShouldFinish);
		FreeBuyState state = s.Snapshot(1);
		Check("finish: the closed state reaches every client (window closes), flag round trip", FreeBuyState.TryDecode(state.Encode(), out var back) && back.Done && !back.Open && back.EndedByHost && back.Spawned == 3 && back.Encode() == state.Encode(), state.Encode());
		Check("finish: a finished session refuses another finish", !s.HostFinishNow());
		// Everyone ready the normal way is not "ended by the host".
		FreeBuySession n = NewSession(1, 2);
		n.SetReadyFor(1, n.CartStamp);
		n.SetReadyFor(2, n.CartStamp);
		n.Finish(0);
		Check("finish: all ready -> not ended by the host", n.Done && !n.EndedByHost && !n.Snapshot(1).EndedByHost);
		// The host requested it, then everyone became ready the same frame: a normal finish.
		FreeBuySession r = NewSession(1, 2);
		r.HostFinishNow();
		r.SetReadyFor(1, r.CartStamp);
		r.SetReadyFor(2, r.CartStamp);
		r.Finish(0);
		Check("finish: requested but everyone ready anyway -> counts as all ready", !r.EndedByHost);
		// A pending request waits while the game blocks the shop (letters only after the popup / card choice).
		FreeBuySession b = NewSession(1, 2);
		b.HostFinishNow();
		b.SetBlocked(blocked: true);
		Check("finish: a pending request waits while blocked", !b.ShouldFinish);
		b.SetBlocked(blocked: false);
		Check("finish: ... and applies after the unblock", b.ShouldFinish);
		// A discarded session (the day started) never finishes.
		FreeBuySession d = NewSession(1, 2);
		d.HostFinishNow();
		d.Discard();
		Check("finish: a discarded session never finishes", !d.ShouldFinish && !d.HostFinishNow());
		// Who sees the button: the host with others in the game; never a client, never alone.
		FreeBuyState two = NewSession(1, 2).Snapshot(1);
		FreeBuyState solo = NewSession(1).Snapshot(1);
		Check("finish: button shown to the host with 2+ machines", FreeBuyLabels.ShowFinishNow(isHost: true, two));
		Check("finish: button hidden for clients", !FreeBuyLabels.ShowFinishNow(isHost: false, two));
		Check("finish: button hidden in single player (Ready ends it)", !FreeBuyLabels.ShowFinishNow(isHost: true, solo));
		Check("finish: button hidden once done / without a state", !FreeBuyLabels.ShowFinishNow(isHost: true, state) && !FreeBuyLabels.ShowFinishNow(isHost: true, null));
		// Two clicks to confirm.
		FinishNowConfirm c = new FinishNowConfirm();
		Check("confirm: first click only arms", !c.Click(5, 10f) && c.Armed(5, 10f));
		Check("confirm: second click within the time confirms", c.Click(5, 10f + FinishNowConfirm.Seconds - 0.5f) && !c.Armed(5, 12f));
		Check("confirm: a click after the time arms again", !c.Click(5, 20f) && !c.Click(5, 20f + FinishNowConfirm.Seconds + 0.1f) && c.Armed(5, 25f));
		Check("confirm: arming does not carry over to another session", !c.Click(6, 25.5f) && c.Armed(6, 25.5f) && !c.Armed(5, 25.5f));
		Check("confirm: labels", FreeBuyLabels.FinishNowButton(armed: false).Contains("{0}") && FreeBuyLabels.FinishNowButton(armed: true) != FreeBuyLabels.FinishNowButton(armed: false) && FreeBuyLabels.FinishNowConfirmNote.Contains("{0}") && FreeBuyLabels.FinishNowConfirmNote.Contains("{1}"));
		// Every text has zh / de (the night shop rows "fs:" in src/Core/L10n/QolText.Picker.cs: Fs(en, zh, de); zh-Hant is generated).
		string text = File.ReadAllText(ShopTextFile());
		string[] keys = { FreeBuyLabels.FinishNowButton(armed: false), FreeBuyLabels.FinishNowButton(armed: true), FreeBuyLabels.FinishNowConfirmNote };
		List<string> counts = keys.Where((string k) => !System.Text.RegularExpressions.Regex.IsMatch(text, "Fs\\(\"" + System.Text.RegularExpressions.Regex.Escape(k) + "\", \"[^\"]+\", \"[^\"]+\"\\);")).ToList();
		Check("finish: the button / note texts exist in zh and de", counts.Count == 0, string.Join(" | ", counts));
	}

	private static bool Blocked(FreeBuySession s)
	{
		s.SetBlocked(blocked: true);
		bool all = s.AllReady;
		s.SetBlocked(blocked: false);
		return all;
	}

	/// <summary>The night shop's category sidebar: F6 categories, a search spans all, a category click clears the search.</summary>
	private static void SidebarTests()
	{
		ShopSidebar side = new ShopSidebar();
		Check("sidebar: starts on All, shows everything", side.Selected == ShopSidebar.All && side.Shows("Kitchen", favourite: false, "") && side.Shows("Dining", favourite: true, ""));
		Check("sidebar: clicking a category without a search does not touch the search", !side.Click("Kitchen", "") && side.Selected == "Kitchen");
		Check("sidebar: a category shows only its blueprints", side.Shows("Kitchen", favourite: false, "") && !side.Shows("Dining", favourite: true, ""));
		Check("sidebar: highlighted = selected, nothing muted", side.Highlighted("Kitchen", "") && !side.Highlighted(ShopSidebar.All, "") && !side.Muted("Dining", ""));
		side.QueryChanged("hob");
		Check("sidebar: a search spans every category (All highlighted, others muted)", side.Selected == ShopSidebar.All && side.Shows("Dining", favourite: false, "hob") && side.Highlighted(ShopSidebar.All, "hob") && side.Muted("Kitchen", "hob") && !side.Muted(ShopSidebar.All, "hob"));
		Check("sidebar: clicking a muted category while searching clears the search and opens it", side.Click("Dining", "hob") && side.Selected == "Dining");
		Check("sidebar: ... then only that category is shown", side.Shows("Dining", favourite: false, "") && !side.Shows("Kitchen", favourite: false, ""));
		Check("sidebar: clicking All while searching keeps the search", !side.Click(ShopSidebar.All, "hob") && side.Selected == ShopSidebar.All);
		side.Click(ShopSidebar.Favourites, "");
		Check("sidebar: Favourites shows starred blueprints of any category", side.Shows("Kitchen", favourite: true, "") && !side.Shows("Kitchen", favourite: false, ""));
		side.Reset();
		Check("sidebar: a new night starts on All", side.Selected == ShopSidebar.All);
		Check("sidebar: keys match the F6 picker's", ShopSidebar.All == "All" && ShopSidebar.Favourites == "Favourites");
	}

	/// <summary>A restaurant entered at night (a save loaded, the day restarted) opens the shop by itself in free-purchase mode.</summary>
	private static void LoadedNightTests()
	{
		LoadedNightOpener o = new LoadedNightOpener();
		Check("loaded: nothing pending before an entry", !o.Pending && !o.Step(night: true, daytime: false, dayKnown: true, 3, freePurchase: true, hasSession: false, nightDone: false));
		o.Entered();
		Check("loaded: a loaded night (day >= 1, free purchase) opens the shop", o.Pending && o.Step(night: true, daytime: false, dayKnown: true, 3, freePurchase: true, hasSession: false, nightDone: false) && !o.Pending);
		Check("loaded: decided once per entry", !o.Step(night: true, daytime: false, dayKnown: true, 3, freePurchase: true, hasSession: false, nightDone: false));
		o.Entered();
		bool waitMarkers = !o.Step(night: false, daytime: false, dayKnown: false, 0, freePurchase: true, hasSession: false, nightDone: false) && o.Pending;
		bool waitDay = !o.Step(night: true, daytime: false, dayKnown: false, 0, freePurchase: true, hasSession: false, nightDone: false) && o.Pending;
		Check("loaded: waits for the loaded world's night / day markers and SDay", waitMarkers && waitDay && o.Step(night: true, daytime: false, dayKnown: true, 4, freePurchase: true, hasSession: false, nightDone: false));
		o.Entered();
		for (int i = 0; i < LoadedNightOpener.MaxWaitFrames; i++)
		{
			o.Step(night: false, daytime: false, dayKnown: true, 4, freePurchase: true, hasSession: false, nightDone: false);
		}
		Check("loaded: gives up after MaxWaitFrames without a marker", !o.Pending && !o.Step(night: true, daytime: false, dayKnown: true, 4, freePurchase: true, hasSession: false, nightDone: false));
		o.Entered();
		Check("loaded: entered in the day -> no shop (and nothing pending afterwards)", !o.Step(night: false, daytime: true, dayKnown: true, 4, freePurchase: true, hasSession: false, nightDone: false) && !o.Pending && !o.Step(night: true, daytime: false, dayKnown: true, 4, freePurchase: true, hasSession: false, nightDone: false));
		o.Entered();
		Check("loaded: the run's first night (day 0, new run) -> no shop", !o.Step(night: true, daytime: false, dayKnown: true, 0, freePurchase: true, hasSession: false, nightDone: false) && !o.Pending);
		o.Entered();
		Check("loaded: random mode -> no shop", !o.Step(night: true, daytime: false, dayKnown: true, 3, freePurchase: false, hasSession: false, nightDone: false) && !o.Pending);
		o.Entered();
		Check("loaded: a session already started (the roll was skipped) -> no second one", !o.Step(night: true, daytime: false, dayKnown: true, 3, freePurchase: true, hasSession: true, nightDone: false) && !o.Pending);
		o.Entered();
		Check("loaded: a night that stays done (left practice mode) opens nothing", !o.Step(night: true, daytime: false, dayKnown: true, 3, freePurchase: true, hasSession: false, nightDone: true) && !o.Pending);
		o.Entered();
		o.Cancel();
		Check("loaded: cancel (left the restaurant)", !o.Pending && !o.Step(night: true, daytime: false, dayKnown: true, 3, freePurchase: true, hasSession: false, nightDone: false));
		// The reload path end to end: the night shopped after its save is forgotten, then opens again.
		CompletedNights nights = new CompletedNights();
		nights.Add("seed:3", lettersInSave: false);
		nights.ForgetOnLoad(leftPractice: false);
		o.Entered();
		Check("loaded: a night shopped after its save opens again after the reload", o.Step(night: true, daytime: false, dayKnown: true, 3, freePurchase: true, hasSession: false, nightDone: nights.Contains("seed:3")));
		// Review r13: "restart day" after a lost day. StartNewDay's full save at the day start marks night 3 saved;
		// the restart loads that save (night 3) and the shop must open anyway (user decision: duplicates are fine).
		nights.Add("seed:3", lettersInSave: false);
		nights.MarkSaved();
		nights.ForgetOnLoad(leftPractice: false);
		o.Entered();
		Check("loaded: restart day after the day-start save -> the night opens again", o.Step(night: true, daytime: false, dayKnown: true, 3, freePurchase: true, hasSession: false, nightDone: nights.Contains("seed:3")));
		// Leaving practice mode reloads the practice popup's save of the same night: a night shopped before it stays done.
		nights.Add("seed:3", lettersInSave: false);
		nights.MarkSaved();
		nights.ForgetOnLoad(leftPractice: true);
		o.Entered();
		Check("loaded: leaving practice mode after the shop -> the night stays done", !o.Step(night: true, daytime: false, dayKnown: true, 3, freePurchase: true, hasSession: false, nightDone: nights.Contains("seed:3")));
	}

	/// <summary>Skip: the button on an empty shared cart; everyone ready on an empty cart closes the shop without letters.</summary>
	private static void SkipTests()
	{
		Check("labels: empty cart -> Skip", FreeBuyLabels.ReadyButton(cartEmpty: true, ready: false) == "Skip {0}" && FreeBuyLabels.ReadyButton(cartEmpty: true, ready: true) == "★ Skip {0}");
		Check("labels: cart with blueprints -> Ready", FreeBuyLabels.ReadyButton(cartEmpty: false, ready: false) == "Ready {0}" && FreeBuyLabels.ReadyButton(cartEmpty: false, ready: true) == "★ Ready {0}");
		Check("labels: cart-changed note names the button shown", FreeBuyLabels.CartChanged(cartEmpty: true).Contains("Skip") && FreeBuyLabels.CartChanged(cartEmpty: false).Contains("Ready"));
		FreeBuySession s = NewSession(1, 2);
		Check("skip: A skips on the empty cart, B not yet -> still open", s.Apply(FreeBuyOps.Ready, 1, s.CartStamp) && s.Ready.Contains(1) && !s.AllReady);
		// Vanilla-like: any cart change clears every ready, so A's Skip does not agree to B's new blueprint.
		s.Apply(FreeBuyOps.Add, 100, 1);
		Check("skip: B adds a blueprint -> A's Skip is cleared (A sees Ready now)", s.Ready.Count == 0 && !s.Cart.IsEmpty);
		s.Apply(FreeBuyOps.Remove, 100, 0);
		Check("skip: B removes it again -> empty cart, nobody ready (Skip again)", s.Cart.IsEmpty && s.Ready.Count == 0);
		s.Apply(FreeBuyOps.Ready, 1, s.CartStamp);
		s.Apply(FreeBuyOps.Ready, 2, s.CartStamp);
		Check("skip: everyone skips -> all ready on an empty cart, no letters", s.AllReady && s.Cart.Expand().Count == 0);
		s.Finish(0);
		Check("skip: finished with 0 letters = done, closed", s.Done && !s.Open && s.Spawned == 0 && !s.AllReady);
		FreeBuyState state = s.Snapshot(1);
		Check("skip: the closed state reaches every player (window closes)", FreeBuyState.TryDecode(state.Encode(), out var back) && back.Done && !back.Open && back.Cart.Count == 0 && back.Spawned == 0);
		// Every text key the shop window uses has a Chinese text (the night shop rows "fs:" in src/Core/L10n/QolText.Picker.cs).
		string text = File.ReadAllText(ShopTextFile());
		string[] keys = { "Skip {0}", "★ Skip {0}", "Ready {0}", "★ Ready {0}", FreeBuyLabels.CartChanged(true), FreeBuyLabels.CartChanged(false) };
		List<string> missing = keys.Where((string k) => !text.Contains("Fs(\"" + k + "\", \"")).ToList();
		Check("skip: every button / note text has a Chinese text", missing.Count == 0, string.Join(" | ", missing));
	}

	/// <summary>The night shop's text rows (src/Core/L10n/QolText.Picker.cs, WP02 moved them out of FreeBuyText.cs).</summary>
	private static string ShopTextFile() => Path.Combine(SourceDir(), "..", "..", "Core", "L10n", "QolText.Picker.cs");

	/// <summary>src/Modules/Picker, found upwards from the test binary.</summary>
	private static string SourceDir()
	{
		DirectoryInfo dir = new DirectoryInfo(AppContext.BaseDirectory);
		while (dir != null && !Directory.Exists(Path.Combine(dir.FullName, "src", "Modules", "Picker")))
		{
			dir = dir.Parent;
		}
		return (dir == null) ? "" : Path.Combine(dir.FullName, "src", "Modules", "Picker");
	}

	/// <summary>A Ready names the cart it agrees to (two clients changing / readying at the same time).</summary>
	private static void ReadyStampTests()
	{
		FreeBuySession s = NewSession(1, 2);
		int empty = s.CartStamp;
		Check("stamp: a new session starts at its own stamp", empty == FreeBuySession.FirstCartStamp(s.Id) && empty > 0 && FreeBuySession.FirstCartStamp(-123456789) > 0 && FreeBuySession.FirstCartStamp(int.MinValue) > 0);
		s.Apply(FreeBuyOps.Add, 100, 1);
		int one = s.CartStamp;
		Check("stamp: a cart change changes the stamp", one != empty);
		s.SetReady(1, ready: true);
		s.SetBlocked(blocked: true);
		s.SetBlocked(blocked: false);
		s.SetPresent(new int[3] { 1, 2, 3 });
		s.SetPresent(new int[2] { 1, 2 });
		Check("stamp: ready / blocked / players do not change the stamp", s.CartStamp == one);
		Check("stamp: ready over the channel for the cart shown", s.Apply(FreeBuyOps.Ready, 1, one) && s.Ready.Contains(1));
		// Client B adds Sink; client A's Ready (sent while A still saw the old cart) arrives after it.
		s.Apply(FreeBuyOps.Add, 200, 1);
		Check("stamp: the add cleared every ready", s.Ready.Count == 0);
		Check("stamp: a Ready for the older cart is refused", !s.Apply(FreeBuyOps.Ready, 1, one) && !s.Ready.Contains(1) && !s.AllReady);
		s.Apply(FreeBuyOps.Ready, 2, s.CartStamp);
		Check("stamp: B's Ready for the new cart counts, A must look again", s.Ready.SequenceEqual(new int[1] { 2 }) && !s.AllReady);
		Check("stamp: A's Ready for the new cart -> everyone ready", s.Apply(FreeBuyOps.Ready, 1, s.CartStamp) && s.AllReady);
		Check("stamp: un-ready needs no stamp", s.Apply(FreeBuyOps.Ready, 1, 0) && !s.Ready.Contains(1));
		Check("stamp: a stamp of another session is refused", !s.Apply(FreeBuyOps.Ready, 1, FreeBuySession.FirstCartStamp(s.Id + 1)) && !s.Apply(FreeBuyOps.Ready, 1, 1));
		int before = s.CartStamp;
		s.SetCatalog(new List<int> { 100, 300 }, new List<int> { 20, 60 }, randomPrices: false);
		Check("stamp: a catalog change that drops a cart entry changes the stamp", s.CartStamp != before && s.Cart.Count(200) == 0);
		before = s.CartStamp;
		s.SetCatalog(new List<int> { 100, 300 }, new List<int> { 25, 60 }, randomPrices: false);
		Check("stamp: a price change alone keeps the stamp", s.CartStamp == before);
		Check("stamp: travels in the state", FreeBuyState.TryDecode(s.Snapshot(1).Encode(), out var back) && back.CartStamp == s.CartStamp);
	}

	/// <summary>Finished nights after a reload (the game's night save is made before the shop is done).</summary>
	private static void CompletedNightTests()
	{
		CompletedNights nights = new CompletedNights();
		nights.Add("seed:3", lettersInSave: false);
		nights.Add("seed:4", lettersInSave: true);
		Check("nights: finished nights cannot be shopped again", nights.Contains("seed:3") && nights.Contains("seed:4") && !nights.Contains("seed:5") && !nights.Contains(null));
		Check("nights: a reload forgets nights whose letters are in no save", nights.ForgetUnsaved() == 1 && !nights.Contains("seed:3"));
		Check("nights: a night finished before its save stays done (the save holds the letters)", nights.Contains("seed:4") && nights.ForgetUnsaved() == 0 && nights.Count == 1);
		nights.Add("seed:3", lettersInSave: false);
		Check("nights: the reloaded night shopped again is done again", nights.Contains("seed:3"));
		Check("nights: a full save (practice mode, quit to the HQ) holds the letters of every finished night", nights.MarkSaved() == 1 && nights.MarkSaved() == 0);
		Check("nights: after that save a reload keeps them done", nights.ForgetUnsaved() == 0 && nights.Contains("seed:3") && nights.Contains("seed:4"));
		Check("nights: leaving practice mode keeps saved nights done", nights.ForgetOnLoad(leftPractice: true) == 0 && nights.Count == 2);
		nights.Add("seed:5", lettersInSave: false);
		Check("nights: leaving practice mode forgets a night finished after the practice save", nights.ForgetOnLoad(leftPractice: true) == 1 && !nights.Contains("seed:5") && nights.Count == 2);
		Check("nights: any other load (continue, restart day, new run) forgets every night, saved or not", nights.ForgetOnLoad(leftPractice: false) == 2 && nights.Count == 0 && nights.ForgetOnLoad(leftPractice: false) == 0);
		nights.Add("seed:3", lettersInSave: true);
		nights.Clear();
		Check("nights: clear", nights.Count == 0);
	}

	private static ShopOptionFacts Option(int id, int tags, bool upgrade = false, bool removed = false, int staple = 0)
	{
		return new ShopOptionFacts
		{
			Appliance = id,
			Tags = tags,
			SellAsUpgrade = upgrade,
			IsRemoved = removed,
			Staple = staple
		};
	}

	private static void RuleTests()
	{
		Check("mode parse", FreeBuyRules.ParseMode("FreePurchase") == NightShopMode.FreePurchase && FreeBuyRules.ParseMode("Random") == NightShopMode.Random && FreeBuyRules.ParseMode(null) == NightShopMode.Random && FreeBuyRules.ParseMode("junk") == NightShopMode.Random);
		const int cooking = 0x20;
		const int halloween = 0x1000;
		const int christmas = 0x80;
		Check("roll: a cooking item", FreeBuyRules.NightRollCanOffer(Option(1, cooking)));
		Check("roll: a staple (Basic request)", FreeBuyRules.NightRollCanOffer(Option(2, FreeBuyRules.TagBasic, staple: 1)));
		Check("roll: a Basic-only item that is no staple tonight is not rolled", !FreeBuyRules.NightRollCanOffer(Option(3, FreeBuyRules.TagBasic)));
		Check("roll: decorations (every 5th night)", FreeBuyRules.NightRollCanOffer(Option(4, FreeBuyRules.TagDecoration)));
		Check("roll: special event items (every 5th night)", FreeBuyRules.NightRollCanOffer(Option(5, FreeBuyRules.TagSpecialEvent)));
		Check("roll: Halloween / Christmas only tags are never rolled", !FreeBuyRules.NightRollCanOffer(Option(6, halloween)) && !FreeBuyRules.NightRollCanOffer(Option(7, christmas)));
		Check("roll: upgraded items (SellAsUpgrade) are excluded", !FreeBuyRules.NightRollCanOffer(Option(8, cooking, upgrade: true)) && !FreeBuyRules.NightRollCanOffer(Option(8, FreeBuyRules.TagBasic, upgrade: true, staple: 1)));
		Check("roll: removed by the shop filters", !FreeBuyRules.NightRollCanOffer(Option(9, cooking, removed: true)));
		Check("roll: a staple with a default tag is only rolled as a staple", FreeBuyRules.MatchesRequest(Option(10, cooking, staple: 1), FreeBuyRules.TagBasic) && !FreeBuyRules.MatchesRequest(Option(10, cooking, staple: 1), FreeBuyRules.TagDefault) && FreeBuyRules.NightRollCanOffer(Option(10, cooking, staple: 1)));
		Check("roll: no appliance", !FreeBuyRules.NightRollCanOffer(Option(0, cooking)));
		List<ShopOptionFacts> options = new List<ShopOptionFacts>
		{
			Option(30, cooking),
			Option(10, cooking),
			Option(30, cooking),
			Option(20, cooking, upgrade: true),
			Option(40, halloween),
			Option(50, cooking),
			Option(60, cooking)
		};
		List<int> catalog = FreeBuyRules.Catalog(options, (int id) => id != 50, (int id) => id != 60);
		Check("catalog: roll candidates once, in option order, in the pool and allowed", catalog.SequenceEqual(new int[2] { 30, 10 }), string.Join(",", catalog));
		Dictionary<int, string> pool = new Dictionary<int, string>
		{
			[1] = "shop",
			[2] = "upgrade",
			[3] = "granted",
			[4] = "enchantment"
		};
		Check("catalog: only the pool's \"shop\" entries are base blueprints", FreeBuyRules.IsShopPoolEntry(pool, 1) && !FreeBuyRules.IsShopPoolEntry(pool, 2) && !FreeBuyRules.IsShopPoolEntry(pool, 3) && !FreeBuyRules.IsShopPoolEntry(pool, 4) && !FreeBuyRules.IsShopPoolEntry(pool, 5) && !FreeBuyRules.IsShopPoolEntry(null, 1));
		float m = FreeBuyRules.PriceMultiplier(new float[2] { 0.5f, 0.2f }, redEnvelopes: false);
		Check("price: discounts multiply (1-0.5)(1-0.2)", Math.Abs(m - 0.4f) < 1e-5f, m.ToString());
		Check("price: red envelopes x0.75", Math.Abs(FreeBuyRules.PriceMultiplier(null, redEnvelopes: true) - 0.75f) < 1e-6f);
		Check("price: letter price rounds up like PostHelpers (Mathf.CeilToInt)", FreeBuyRules.LetterPrice(25, 0.4f) == 10 && FreeBuyRules.LetterPrice(30, 0.75f) == 23 && FreeBuyRules.LetterPrice(60, 1f) == 60 && FreeBuyRules.LetterPrice(0, 1f) == 0);
	}

	private static void CartTests()
	{
		FreeBuyCart cart = new FreeBuyCart();
		cart.Add(5);
		cart.Add(7);
		cart.Add(5);
		Check("cart: + twice = 2 copies", cart.Count(5) == 2 && cart.Count(7) == 1 && cart.Total == 3 && cart.Distinct == 2);
		Check("cart: order of first add", cart.Items.Select((KeyValuePair<int, int> p) => p.Key).SequenceEqual(new int[2] { 5, 7 }));
		Check("cart: expand = one letter per copy, grouped", cart.Expand().SequenceEqual(new int[3] { 5, 5, 7 }));
		Check("cart: total price", cart.TotalPrice((int id) => id * 10) == 170);
		Check("cart: − removes one copy", cart.Decrement(5) && cart.Count(5) == 1 && cart.Total == 2);
		Check("cart: − on the last copy removes the entry", cart.Decrement(7) && cart.Count(7) == 0 && cart.Distinct == 1 && !cart.Decrement(7));
		Check("cart: × removes every copy", cart.Remove(5) == 1 && cart.IsEmpty && cart.Remove(5) == 0);
		for (int i = 0; i < FreeBuyCart.MaxPerItem + 5; i++)
		{
			cart.Add(1);
		}
		Check("cart: at most MaxPerItem of one", cart.Count(1) == FreeBuyCart.MaxPerItem && !cart.Add(1));
		for (int id = 2; id < 10; id++)
		{
			for (int i = 0; i < FreeBuyCart.MaxPerItem; i++)
			{
				cart.Add(id);
			}
		}
		Check("cart: at most MaxTotal", cart.Total == FreeBuyCart.MaxTotal && !cart.Add(99));
		int dropped = cart.RemoveWhere((int id) => id != 1);
		Check("cart: RemoveWhere drops the rest", dropped == FreeBuyCart.MaxTotal - FreeBuyCart.MaxPerItem && cart.Distinct == 1 && cart.Count(1) == FreeBuyCart.MaxPerItem);
		cart.Clear();
		Check("cart: clear", cart.IsEmpty && cart.Distinct == 0 && cart.Expand().Count == 0);
	}

	private static FreeBuySession NewSession(params int[] machines)
	{
		FreeBuySession s = new FreeBuySession(1, 4);
		s.SetCatalog(new List<int> { 100, 200, 300 }, new List<int> { 20, 40, 60 }, randomPrices: false);
		s.SetPresent(machines);
		return s;
	}

	private static void SessionTests()
	{
		FreeBuySession s = NewSession(1);
		Check("session: + of an offered blueprint", s.Apply(FreeBuyOps.Add, 100, 1) && s.Apply(FreeBuyOps.Add, 100, 0) && s.Cart.Count(100) == 2);
		Check("session: + of a blueprint not offered tonight is refused", !s.Apply(FreeBuyOps.Add, 999, 1) && s.Cart.Count(999) == 0);
		Check("session: + with a count adds that many", s.Apply(FreeBuyOps.Add, 200, 3) && s.Cart.Count(200) == 3);
		Check("session: − / ×", s.Apply(FreeBuyOps.Decrement, 200, 0) && s.Cart.Count(200) == 2 && s.Apply(FreeBuyOps.Remove, 200, 0) && s.Cart.Count(200) == 0 && !s.Apply(FreeBuyOps.Remove, 200, 0));
		Check("session: prices from the catalog", s.Price(100) == 20 && s.Price(300) == 60 && s.Price(999) == 0);
		Check("session: single player ready = everyone ready", s.SetReady(1, ready: true) && s.AllReady);
		Check("session: ready toggles off", s.SetReady(1, ready: false) && !s.AllReady && !s.SetReady(1, ready: false));
		Check("session: a machine that is not in the game cannot be ready", !s.SetReady(77, ready: true) && !s.Ready.Contains(77));
		// Two players.
		s = NewSession(1, 2);
		s.Apply(FreeBuyOps.Add, 100, 1);
		s.SetReady(1, ready: true);
		Check("session: one of two ready = not yet", !s.AllReady && s.Ready.Count == 1);
		s.SetReady(2, ready: true);
		Check("session: both ready = go", s.AllReady);
		int version = s.Version;
		s.Apply(FreeBuyOps.Add, 300, 1);
		Check("session: a cart change clears every ready flag", s.Ready.Count == 0 && !s.AllReady && s.Version > version);
		s.Apply(FreeBuyOps.Clear, 0, 0);
		Check("session: clear empties the shared cart", s.Cart.IsEmpty);
		s.SetReady(1, ready: true);
		s.SetReady(2, ready: true);
		Check("session: everyone ready with an empty cart is allowed (spawns nothing)", s.AllReady && s.Cart.Expand().Count == 0);
		// Join / leave.
		s = NewSession(1, 2);
		s.SetReady(1, ready: true);
		s.SetReady(2, ready: true);
		s.SetPresent(new int[3] { 1, 2, 3 });
		Check("session: a player who joins must be ready too", !s.AllReady && s.Ready.Count == 2);
		s.SetPresent(new int[2] { 1, 2 });
		Check("session: the joiner leaves again -> everyone ready", s.AllReady);
		s = NewSession(1, 2, 3);
		s.SetReady(1, ready: true);
		s.SetReady(3, ready: true);
		s.SetPresent(new int[2] { 1, 3 });
		Check("session: the only player not ready leaves -> no deadlock", s.AllReady);
		s.SetPresent(new int[2] { 3, 4 });
		Check("session: ready flags of players who left are dropped", s.Ready.SequenceEqual(new int[1] { 3 }) && !s.AllReady);
		s.SetPresent(new int[0]);
		Check("session: nobody in the game is never \"everyone ready\"", !s.AllReady && s.Ready.Count == 0);
		Check("session: unchanged player list is no change", !NewSession(1, 2).SetPresent(new int[2] { 2, 1 }));
		// Popups / card choice.
		s = NewSession(1);
		s.SetReady(1, ready: true);
		s.SetBlocked(blocked: true);
		Check("session: a popup / card choice clears ready and blocks it", s.Ready.Count == 0 && !s.SetReady(1, ready: true) && !s.AllReady);
		s.SetBlocked(blocked: false);
		Check("session: after the popup ready works again", s.SetReady(1, ready: true) && s.AllReady);
		// Catalog changes.
		s = NewSession(1);
		s.Apply(FreeBuyOps.Add, 100, 1);
		s.Apply(FreeBuyOps.Add, 200, 1);
		s.SetReady(1, ready: true);
		s.SetCatalog(new List<int> { 100, 300 }, new List<int> { 20, 60 }, randomPrices: false);
		Check("session: a blueprint leaving the catalog leaves the cart (and clears ready)", s.Cart.Count(200) == 0 && s.Cart.Count(100) == 1 && s.Ready.Count == 0);
		Check("session: same catalog again is no change", !s.SetCatalog(new List<int> { 100, 300 }, new List<int> { 20, 60 }, randomPrices: false));
		// End.
		s = NewSession(1);
		s.Apply(FreeBuyOps.Add, 100, 1);
		s.SetReady(1, ready: true);
		s.Finish(1);
		Check("session: finished = closed, nothing changes afterwards", s.Done && !s.Open && !s.AllReady && !s.Apply(FreeBuyOps.Add, 100, 1) && !s.SetReady(1, ready: false));
		s = NewSession(1);
		s.Discard();
		Check("session: discarded (day started) = closed, not done", !s.Open && !s.Done && !s.Apply(FreeBuyOps.Add, 100, 1));
		Check("ops: prefix", FreeBuyOps.IsOp(FreeBuyOps.Ready) && FreeBuyOps.IsOp(FreeBuyOps.Open) && !FreeBuyOps.IsOp(PickerRequest.OpSpawn) && !FreeBuyOps.IsOp(PickerRequest.OpLoadoutAdd) && !FreeBuyOps.IsOp(null));
	}

	private static void StateTests()
	{
		FreeBuySession s = NewSession(-123456789, 42);
		s.Apply(FreeBuyOps.Add, 100, 2);
		s.Apply(FreeBuyOps.Add, 300, 1);
		s.SetReady(42, ready: true);
		FreeBuyState state = s.Snapshot(1);
		string text = state.Encode();
		bool ok = FreeBuyState.TryDecode(text, out var back);
		Check("state: round trip", ok && back.Encode() == text, text);
		Check("state: fields", ok && back.Session == 1 && back.Day == 4 && back.Mode == 1 && back.Open && !back.Done && back.CartCount(100) == 2 && back.CartCount(300) == 1 && back.CartTotal == 3 && back.TotalPrice == 100 && back.Present.SequenceEqual(new int[2] { -123456789, 42 }) && back.IsReady(42) && !back.IsReady(-123456789) && back.ReadyCount == 1 && back.Catalog.SequenceEqual(new int[3] { 100, 200, 300 }) && back.Price(200) == 40);
		FreeBuyState flags = new FreeBuyState
		{
			Session = 0,
			CanStart = true,
			Blocked = true,
			RandomPrices = true,
			Done = true
		};
		Check("state: flags", FreeBuyState.TryDecode(flags.Encode(), out var f) && f.CanStart && f.Blocked && f.RandomPrices && f.Done && !f.Open && f.Catalog.Count == 0 && f.Cart.Count == 0);
		Check("state: survives the channel codec (inside a result message)", ChannelCodec.TryDecodeResult(ChannelCodec.Encode(new PickerResult
		{
			Ok = true,
			Message = text
		}), out var result) && result.Message == text);
		Check("state: other messages are not states", !FreeBuyState.TryDecode("", out _) && !FreeBuyState.TryDecode("ok", out _) && !FreeBuyState.TryDecode("fbs1;", out _) && !FreeBuyState.TryDecode(null, out _));
		FreeBuyState older = s.Snapshot(1);
		s.Apply(FreeBuyOps.Add, 200, 1);
		FreeBuyState newer = s.Snapshot(1);
		Check("state: newer version wins, a new session always wins", newer.IsNewerThan(older) && !older.IsNewerThan(newer) && new FreeBuySession(2, 5).Snapshot(0).IsNewerThan(newer));
		// A large catalog still fits easily (the game's own views carry much bigger data).
		FreeBuySession big = new FreeBuySession(3, 9);
		big.SetCatalog(Enumerable.Range(0, 200).Select((int i) => -2000000000 + i * 7919).ToList(), Enumerable.Range(0, 200).Select((int i) => 10 + i).ToList(), randomPrices: false);
		big.SetPresent(new int[4] { 1, 2, 3, 4 });
		for (int i = 0; i < 60; i++)
		{
			big.Apply(FreeBuyOps.Add, big.Catalog[i % 20], 1);
		}
		int length = ChannelCodec.Encode(new PickerResult
		{
			Ok = true,
			Message = big.Snapshot(1).Encode()
		}).Length;
		Check("state: 200 blueprints + a full cart stay under 6 KB", length < 6000, length + " chars");
	}

	/// <summary>The catalog rule against the game data dump: options = every shop appliance (CreateShopOptions), no filters.</summary>
	public static void RunDump(List<JsonElement> appliances, Dictionary<int, string> pool, Action<string, bool, string> check)
	{
		_check = check;
		Dictionary<string, int> bits = new Dictionary<string, int>
		{
			["Basic"] = 1, ["Decoration"] = 2, ["Technology"] = 4, ["FrontOfHouse"] = 8, ["Plumbing"] = 0x10, ["Cooking"] = 0x20, ["Automation"] = 0x40,
			["Christmas"] = 0x80, ["Misc"] = 0x100, ["Office"] = 0x200, ["BlueprintUpgrader"] = 0x400, ["BlueprintStore"] = 0x800, ["Halloween"] = 0x1000, ["SpecialEvent"] = 0x2000
		};
		Dictionary<int, JsonElement> byId = new Dictionary<int, JsonElement>();
		List<ShopOptionFacts> options = new List<ShopOptionFacts>();
		foreach (JsonElement a in appliances)
		{
			int id = a.GetProperty("ID").GetInt32();
			byId[id] = a;
			bool purchasable = a.GetProperty("IsPurchasable").GetBoolean();
			bool asUpgrade = a.GetProperty("IsPurchasableAsUpgrade").GetBoolean();
			string season = a.GetProperty("Season").GetString();
			if (!(purchasable || asUpgrade) || (season != "Normal" && !string.IsNullOrEmpty(season)))
			{
				continue;
			}
			int tags = 0;
			foreach (string name in (a.GetProperty("ShoppingTags").GetString() ?? "").Split(',').Select((string t) => t.Trim()))
			{
				if (bits.TryGetValue(name, out var bit))
				{
					tags |= bit;
				}
			}
			// TagStaples marks the Basic appliances as staples.
			options.Add(Option(id, tags, asUpgrade, removed: false, ((tags & 1) != 0) ? 1 : 0));
		}
		List<int> catalog = FreeBuyRules.Catalog(options, (int id) => FreeBuyRules.IsShopPoolEntry(pool, id));
		string Name(int id) => byId[id].GetProperty("asset").GetString();
		Console.WriteLine("INFO freebuy: dump catalog (no dish filters) = " + catalog.Count + " of " + options.Count + " shop options");
		List<string> upgrades = catalog.Where((int id) => byId[id].GetProperty("IsPurchasableAsUpgrade").GetBoolean()).Select(Name).ToList();
		Check("dump: no IsPurchasableAsUpgrade item in the catalog", upgrades.Count == 0, string.Join(", ", upgrades));
		List<string> notPurchasable = catalog.Where((int id) => !byId[id].GetProperty("IsPurchasable").GetBoolean()).Select(Name).ToList();
		Check("dump: every catalog item is IsPurchasable", notPurchasable.Count == 0, string.Join(", ", notPurchasable));
		Check("dump: every catalog item is a \"shop\" pool entry", catalog.All((int id) => FreeBuyRules.IsShopPoolEntry(pool, id)));
		List<string> upgradeOnly = catalog.Where((int id) => byId[id].GetProperty("IsAnUpgrade").GetBoolean() && !byId[id].GetProperty("IsPurchasable").GetBoolean()).Select(Name).ToList();
		Check("dump: no upgrade-only furniture", upgradeOnly.Count == 0, string.Join(", ", upgradeOnly));
		string[] expectedIn = new string[3] { "Hob", "Sink - Normal", "Countertop" };
		string[] expectedOut = new string[4] { "Hob - Danger", "Hob - Safe", "Grabber - Smart", "Dish Washer" };
		HashSet<string> names = new HashSet<string>(catalog.Select(Name));
		Check("dump: base items are offered (Hob, Sink - Normal, Countertop)", expectedIn.All(names.Contains), string.Join(", ", expectedIn.Where((string n) => !names.Contains(n))));
		Check("dump: their upgrades are not (Hob - Danger / Safe, Grabber - Smart, Dish Washer)", !expectedOut.Any(names.Contains), string.Join(", ", expectedOut.Where(names.Contains)));
		List<string> seasonal = catalog.Where((int id) => (byId[id].GetProperty("ShoppingTags").GetString() ?? "").Split(',').Select((string t) => t.Trim()).All((string t) => t == "Halloween" || t == "Christmas")).Select(Name).ToList();
		Check("dump: no seasonal-only tagged items", seasonal.Count == 0, string.Join(", ", seasonal));
	}
}
