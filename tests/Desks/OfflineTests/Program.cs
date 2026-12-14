using System;
using System.Collections.Generic;
using System.Linq;
using PlateUpQoL.Desks.Logic;

namespace DesksOfflineTests;

/// <summary>Offline checks of the Desks priority / target / choice / codec / side-file rules. Usage: dotnet run --project tests/Desks/OfflineTests</summary>
public static class Program
{
	private static int _pass;

	private static int _fail;

	private static void Check(string name, bool ok, string detail = "")
	{
		if (ok)
		{
			_pass++;
		}
		else
		{
			_fail++;
		}
		Console.WriteLine((ok ? "PASS " : "FAIL ") + name + (detail.Length > 0 ? " — " + detail : ""));
	}

	private static string Ids(IEnumerable<int> ids)
	{
		return string.Join(",", ids);
	}

	private const CabFlags Upgradable = CabFlags.InUse | CabFlags.CanUpgrade;

	/// <summary>Model with n cabinets at (i, 0), all upgradable, price 10.</summary>
	private static DeskModel Model(int n, NewCabinetPolicy policy = NewCabinetPolicy.AppendEnabled)
	{
		DeskModel m = new DeskModel();
		for (int i = 0; i < n; i++)
		{
			int id = m.AddCabinet(i, 0, policy);
			m.Observe(id, i, 0, 100 + i, 10, Upgradable, 0);
		}
		return m;
	}

	public static int Main()
	{
		Ordering();
		Numbering();
		Hidden();
		Picking();
		Choice();
		Rules();
		Codec();
		Sidecar();
		Icons();
		Console.WriteLine();
		Console.WriteLine("Desks offline tests: " + _pass + " passed, " + _fail + " failed");
		return (_fail == 0) ? 0 : 1;
	}

	private static void Ordering()
	{
		DeskModel m = Model(4);
		Check("new cabinets append in every kind", Ids(m.OrderOf(DeskKind.Research)) == "1,2,3,4" && Ids(m.OrderOf(DeskKind.Copy)) == "1,2,3,4");
		m.Move(DeskKind.Research, 4, 1);
		Check("move before", Ids(m.OrderOf(DeskKind.Research)) == "4,1,2,3", Ids(m.OrderOf(DeskKind.Research)));
		m.Move(DeskKind.Research, 4, 0);
		Check("move to end", Ids(m.OrderOf(DeskKind.Research)) == "1,2,3,4");
		Check("move is per kind", Ids(m.OrderOf(DeskKind.Discount)) == "1,2,3,4");
		int v = m.Version;
		Check("move onto itself is a no-op", !m.Move(DeskKind.Research, 2, 2) && m.Version == v);
		Check("move to same place is a no-op", !m.Move(DeskKind.Research, 2, 3) && m.Version == v);
		m.SetEnabled(DeskKind.Research, 2, false);
		m.Move(DeskKind.Research, 4, 2);
		Check("disabled cabinet can be a move anchor", Ids(m.OrderOf(DeskKind.Research)) == "1,4,2,3");
		m.RemoveCabinet(4);
		Check("removing drops it everywhere", Ids(m.OrderOf(DeskKind.Research)) == "1,2,3" && !m.Cabinets.ContainsKey(4));
		DeskModel top = Model(2, NewCabinetPolicy.Top);
		Check("policy Top puts new cabinets first", Ids(top.OrderOf(DeskKind.Research)) == "2,1");
		DeskModel off = Model(2, NewCabinetPolicy.AppendDisabled);
		Check("policy AppendDisabled greys new cabinets", !off.IsEnabled(DeskKind.Research, 1) && !off.IsEnabled(DeskKind.Copy, 2));
		DeskModel r = new DeskModel();
		int a = r.AddCabinet(5, 2, NewCabinetPolicy.AppendEnabled);
		int b = r.AddCabinet(1, 2, NewCabinetPolicy.AppendEnabled);
		int c = r.AddCabinet(3, 0, NewCabinetPolicy.AppendEnabled);
		r.SetEnabled(DeskKind.Research, a, false);
		r.Reset(DeskKind.Research);
		Check("reset sorts by tile (z, x) and enables all", Ids(r.OrderOf(DeskKind.Research)) == Ids(new[] { c, b, a }) && r.IsEnabled(DeskKind.Research, a));
	}

	private static void Numbering()
	{
		DeskModel m = Model(4);
		Check("numbers 1..n", Enumerable.Range(1, 4).All((int id) => m.Number(DeskKind.Research, id) == id));
		m.SetEnabled(DeskKind.Research, 2, false);
		Check("disabled shows 0", m.Number(DeskKind.Research, 2) == 0);
		Check("numbering skips greyed cells (decision 4)", m.Number(DeskKind.Research, 3) == 2 && m.Number(DeskKind.Research, 4) == 3);
		Check("greyed cell stays in place", Ids(m.OrderOf(DeskKind.Research)) == "1,2,3,4" && Ids(m.VisibleInOrder(DeskKind.Research).Select((CabinetInfo c) => c.Id)) == "1,2,3,4");
		m.SetEnabled(DeskKind.Research, 2, true);
		Check("re-enabled returns to its place", m.Number(DeskKind.Research, 2) == 2);
		int id5 = m.AddCabinet(9, 9, NewCabinetPolicy.AppendEnabled);
		m.Observe(id5, 9, 9, 200, 10, Upgradable, 0);
		Check("numbers grow with cabinet count", m.Number(DeskKind.Research, id5) == 5);
		Check("SetAll off", m.SetAll(DeskKind.Copy, false) && m.VisibleInOrder(DeskKind.Copy).All((CabinetInfo c) => !m.IsEnabled(DeskKind.Copy, c.Id)));
		Check("SetAll on", m.SetAll(DeskKind.Copy, true) && m.VisibleInOrder(DeskKind.Copy).All((CabinetInfo c) => m.IsEnabled(DeskKind.Copy, c.Id)));
	}

	private static void Hidden()
	{
		DeskModel m = Model(4);
		// Cabinet 2 holds something that can't be upgraded: hidden on the research page, keeps its place.
		m.Observe(2, 1, 0, 300, 10, CabFlags.InUse, 0);
		Check("non-upgradable hidden on research page", Ids(m.VisibleInOrder(DeskKind.Research).Select((CabinetInfo c) => c.Id)) == "1,3,4");
		Check("hidden cabinet still shown on copy page", m.VisibleInOrder(DeskKind.Copy).Any((CabinetInfo c) => c.Id == 2));
		Check("hidden cabinet has number 0, others compact", m.Number(DeskKind.Research, 2) == 0 && m.Number(DeskKind.Research, 3) == 2);
		// Drag cabinet 4 to visible index 1 (between 1 and 3): before = 3, hidden 2 untouched.
		int before = m.BeforeForVisibleIndex(DeskKind.Research, 4, 1);
		m.Move(DeskKind.Research, 4, before);
		Check("drag in the visible subsequence", before == 3 && Ids(m.OrderOf(DeskKind.Research)) == "1,2,4,3", Ids(m.OrderOf(DeskKind.Research)));
		Check("drag to end", m.BeforeForVisibleIndex(DeskKind.Research, 1, 5) == 0);
		m.Observe(2, 1, 0, 301, 10, Upgradable, 0);
		Check("upgradable again: back at its old place", Ids(m.VisibleInOrder(DeskKind.Research).Select((CabinetInfo c) => c.Id)) == "1,2,4,3");
		m.Observe(3, 2, 0, 0, 0, CabFlags.None, 0);
		Check("empty cabinet hidden everywhere", !m.VisibleInOrder(DeskKind.Copy).Any((CabinetInfo c) => c.Id == 3));
		m.Observe(1, 0, 0, 100, 1, Upgradable, 0);
		Check("discount page hides price <= 1", !m.VisibleInOrder(DeskKind.Discount).Any((CabinetInfo c) => c.Id == 1));
		m.Observe(4, 3, 0, 103, 10, CabFlags.InUse | CabFlags.CanEnchant, 0);
		Check("enchant page shows enchantable only", Ids(m.VisibleInOrder(DeskKind.Enchant).Select((CabinetInfo c) => c.Id)) == "4");
		Check("upgrade page shows upgradable or enchantable", DeskRules.UpgradePageVisible(m.Get(4)) && DeskRules.UpgradePageVisible(m.Get(1)) && !DeskRules.UpgradePageVisible(m.Get(3)));
	}

	private static void Picking()
	{
		List<int> order = new List<int> { 2, 1, 3 };
		HashSet<int> disabled = new HashSet<int> { 3 };
		Func<int, bool> all = (int id) => true;
		Check("first by priority", TargetPicker.Pick(order, disabled, all, null, true, true, null) == 2);
		Check("disabled never picked", TargetPicker.Pick(order, new HashSet<int> { 2 }, all, null, true, true, null) == 1 && TargetPicker.Pick(order, new HashSet<int> { 2, 1, 3 }, all, null, true, true, null) == 0);
		Check("ineligible skipped (e.g. full for copy)", TargetPicker.Pick(order, disabled, (int id) => id != 2, null, true, true, null) == 1);
		Check("none eligible -> 0", TargetPicker.Pick(order, disabled, (int id) => false, null, true, true, null) == 0);
		Check("claimed by same-kind desk skipped", TargetPicker.Pick(order, disabled, all, new HashSet<int> { 2 }, true, true, null) == 1);
		Check("all claimed -> first anyway", TargetPicker.Pick(order, disabled, all, new HashSet<int> { 2, 1 }, true, true, null) == 2);
		Check("avoidance off -> share", TargetPicker.Pick(order, disabled, all, new HashSet<int> { 2 }, true, false, null) == 2);
		Check("no priority -> random among eligible", TargetPicker.Pick(order, disabled, all, null, false, false, (int n) => n - 1) == 1);
		Check("no priority still respects disabled", TargetPicker.Pick(order, new HashSet<int> { 2, 1 }, all, null, false, false, (int n) => 0) == 3);
		// Two research desks, both cabinets eligible: they end up on different cabinets.
		HashSet<int> claimed = new HashSet<int>();
		int d1 = TargetPicker.Pick(new List<int> { 1, 2 }, null, all, claimed, true, true, null);
		claimed.Add(d1);
		int d2 = TargetPicker.Pick(new List<int> { 1, 2 }, null, all, claimed, true, true, null);
		Check("two desks, two cabinets", d1 == 1 && d2 == 2);
	}

	private static void Choice()
	{
		List<int> options = new List<int> { 500, 501 };
		Check("valid choice forced", TargetPicker.ResolveChoice(501, 100, 100, options) == 501);
		Check("no choice -> random", TargetPicker.ResolveChoice(0, 0, 100, options) == 0);
		Check("choice for another blueprint ignored", TargetPicker.ResolveChoice(501, 99, 100, options) == 0);
		Check("choice not in options ignored", TargetPicker.ResolveChoice(777, 100, 100, options) == 0);
		DeskModel m = Model(2);
		m.Choose(1, false, 501);
		Check("choose records the blueprint", m.Get(1).ChosenUpgrade == 501 && m.Get(1).ChosenFor == 100);
		m.Choose(1, true, 600);
		Check("upgrade and enchant choice coexist", m.Get(1).ChosenUpgrade == 501 && m.Get(1).ChosenEnchant == 600);
		m.Choose(1, false, 0);
		m.Choose(1, true, 0);
		Check("clearing both resets ChosenFor", m.Get(1).ChosenFor == 0);
		m.Choose(1, false, 501);
		m.Observe(1, 0, 0, 100, 10, Upgradable, 0);
		Check("same blueprint keeps the choice", m.Get(1).ChosenUpgrade == 501);
		int pos = m.OrderOf(DeskKind.Research).IndexOf(1);
		m.Observe(1, 0, 0, 101, 10, Upgradable, 0);
		Check("blueprint changed drops choice, keeps priority", m.Get(1).ChosenUpgrade == 0 && m.OrderOf(DeskKind.Research).IndexOf(1) == pos && m.IsEnabled(DeskKind.Research, 1));
		m.Choose(2, false, 777);
		m.OnChosenApplied(2);
		Check("decision 1: one-shot choice cleared", m.Get(2).ChosenUpgrade == 0 && m.Get(2).ChosenFor == 0);
		Check("decision 1: greyed for research and enchant", !m.IsEnabled(DeskKind.Research, 2) && !m.IsEnabled(DeskKind.Enchant, 2));
		Check("decision 1: copy / discount untouched", m.IsEnabled(DeskKind.Copy, 2) && m.IsEnabled(DeskKind.Discount, 2));
		m.SetEnabled(DeskKind.Research, 2, true);
		Check("player can re-enable", m.IsEnabled(DeskKind.Research, 2));
		Reserve();
		Confirm();
	}

	/// <summary>Decision 9: a cabinet with only one of the two results chosen is left to that desk kind.</summary>
	private static void Reserve()
	{
		DeskModel m = Model(1);
		CabinetInfo c = m.Get(1);
		c.Flags |= CabFlags.CanEnchant;
		Check("reserve: nothing chosen, both kinds may", !DeskRules.LeftForOtherDesk(DeskKind.Research, c) && !DeskRules.LeftForOtherDesk(DeskKind.Enchant, c));
		m.Choose(1, false, 501);
		Check("reserve: upgrade chosen, enchanting desk skips", DeskRules.LeftForOtherDesk(DeskKind.Enchant, c) && !DeskRules.LeftForOtherDesk(DeskKind.Research, c));
		Check("reserve: icons follow (no enchant flask, research flask)", !CabinetIcons.Eligible(DeskKind.Enchant, c) && CabinetIcons.Eligible(DeskKind.Research, c));
		CabinetIcons.ReserveApplies = () => false;
		Check("reserve: icons ignore the rule when chosen results are off", CabinetIcons.Eligible(DeskKind.Enchant, c));
		CabinetIcons.ReserveApplies = () => true;
		Check("reserve: copy / discount unaffected", !DeskRules.LeftForOtherDesk(DeskKind.Copy, c) && !DeskRules.LeftForOtherDesk(DeskKind.Discount, c));
		m.Choose(1, true, 600);
		Check("reserve: both chosen, both kinds may", !DeskRules.LeftForOtherDesk(DeskKind.Research, c) && !DeskRules.LeftForOtherDesk(DeskKind.Enchant, c));
		m.Choose(1, false, 0);
		Check("reserve: enchant chosen only, research desk skips", DeskRules.LeftForOtherDesk(DeskKind.Research, c) && !DeskRules.LeftForOtherDesk(DeskKind.Enchant, c));
		m.Observe(1, 0, 0, 999, 10, Upgradable | CabFlags.CanEnchant, 0);
		Check("reserve: other blueprint, no reserve", !DeskRules.LeftForOtherDesk(DeskKind.Research, c) && !DeskRules.LeftForOtherDesk(DeskKind.Enchant, c));
		m.Choose(1, false, 1001);
		m.OnChosenApplied(1);
		Check("reserve: ends with the one-shot choice", !DeskRules.LeftForOtherDesk(DeskKind.Enchant, c) && !m.IsEnabled(DeskKind.Enchant, 1));
		Check("reserve: null cabinet", !DeskRules.LeftForOtherDesk(DeskKind.Enchant, null));
	}

	private static void Confirm()
	{
		EditConfirm e = new EditConfirm();
		Check("confirm: idle never expires", !e.Pending && !e.Expired(1000f));
		e.Sent(10f);
		e.Sent(12f);
		Check("confirm: oldest edit sets the deadline", e.Pending && !e.Expired(10f + EditConfirm.Timeout) && e.Expired(10.01f + EditConfirm.Timeout));
		Check("confirm: expiry fires once", !e.Expired(100f) && !e.Pending);
		e.Sent(20f);
		e.Confirmed();
		Check("confirm: snapshot answers", !e.Pending && !e.Expired(100f));
	}

	private static void Rules()
	{
		CabinetInfo c = new CabinetInfo { Flags = CabFlags.InUse };
		Check("copy normal", DeskRules.CopyStateOf(c) == CopyState.Normal);
		c.Flags = CabFlags.InUse | CabFlags.OrigIsCopy;
		Check("copy original-is-copy = yellow", DeskRules.CopyStateOf(c) == CopyState.OriginalIsCopy);
		c.Flags = CabFlags.InUse | CabFlags.OrigIsCopy | CabFlags.Copied;
		Check("copy full wins (red)", DeskRules.CopyStateOf(c) == CopyState.Full);
		Check("discount halves rounding up", DeskRules.DiscountedPrice(81, 100, false) == 41);
		Check("discount desk-nerf floor", DeskRules.DiscountedPrice(30, 200, true) == 50);
		c.Flags = CabFlags.InUse | CabFlags.Upgraded;
		Check("done tonight", DeskRules.DoneTonight(DeskKind.Research, c) && !DeskRules.DoneTonight(DeskKind.Discount, c));
	}

	private static void Codec()
	{
		DeskOp[] ops = { DeskOp.Move(DeskKind.Copy, 3, 7), DeskOp.Enable(DeskKind.Enchant, 2, false), DeskOp.Choose(5, true, -123456), DeskOp.SetAll(DeskKind.Discount, true), DeskOp.Reset(DeskKind.Research) };
		bool all = true;
		foreach (DeskOp op in ops)
		{
			string s = DeskCodec.EncodeOp(op);
			all &= s.StartsWith(DeskCodec.Prefix) && DeskCodec.TryDecodeOp(s, out var back) && back.Type == op.Type && back.Kind == op.Kind && back.Cab == op.Cab && back.Arg == op.Arg && back.Arg2 == op.Arg2;
		}
		Check("op round trip", all);
		Check("bad op rejected", !DeskCodec.TryDecodeOp("desk.op|9|0|1|0|0", out _) && !DeskCodec.TryDecodeOp("desk.op|1|7|1|0|0", out _) && !DeskCodec.TryDecodeOp("x|1|0|1|0|0", out _) && !DeskCodec.TryDecodeOp(null, out _));
		DeskModel m = Model(3);
		m.Move(DeskKind.Research, 3, 1);
		m.SetEnabled(DeskKind.Copy, 2, false);
		m.Choose(1, false, -42);
		m.DesksPresent = DeskKinds.Bit(DeskKind.Research) | DeskKinds.Bit(DeskKind.Enchant);
		m.Get(2).TargetedBy = DeskKinds.Bit(DeskKind.Research);
		string snap = DeskCodec.EncodeSnapshot(m);
		bool ok = DeskCodec.TryDecodeSnapshot(snap, out var back2);
		Check("snapshot round trip", ok && DeskCodec.EncodeSnapshot(back2) == snap && back2.Version == m.Version && back2.Get(1).ChosenUpgrade == -42 && !back2.IsEnabled(DeskKind.Copy, 2) && Ids(back2.OrderOf(DeskKind.Research)) == "3,1,2");
		Check("empty snapshot round trip", DeskCodec.TryDecodeSnapshot(DeskCodec.EncodeSnapshot(new DeskModel()), out var empty) && empty.Cabinets.Count == 0);
		Check("truncated snapshot rejected", !DeskCodec.TryDecodeSnapshot(snap.Substring(0, snap.Length / 2), out _));
		DeskModel client = back2.Clone();
		DeskOps.Apply(client, DeskOp.Enable(DeskKind.Research, 1, false));
		DeskOps.Apply(m, DeskCodec.TryDecodeOp(DeskCodec.EncodeOp(DeskOp.Enable(DeskKind.Research, 1, false)), out var sent) ? sent : default(DeskOp));
		DeskCodec.TryDecodeSnapshot(DeskCodec.EncodeSnapshot(m), out var fresh);
		Check("client optimistic edit == host result", DeskCodec.EncodeSnapshot(fresh).Split('|').Skip(4).SequenceEqual(DeskCodec.EncodeSnapshot(client).Split('|').Skip(4)));
		Check("snapshot is small", DeskCodec.EncodeSnapshot(Model(30)).Length < 2000, DeskCodec.EncodeSnapshot(Model(30)).Length + " chars");
	}

	private static void Sidecar()
	{
		DeskModel m = Model(4);
		m.Move(DeskKind.Research, 4, 1);
		m.SetEnabled(DeskKind.Copy, 2, false);
		m.Choose(3, false, 999);
		DeskSidecar file = new DeskSidecar { Fingerprint = "seed \"x\"\\y" };
		file.Put(DeskSnapshot.Capture(m, 5));
		string json = file.ToJson();
		DeskSidecar back = DeskSidecar.FromJson(json);
		Check("side file JSON round trip", back != null && back.Fingerprint == file.Fingerprint && back.ToJson() == json);
		Check("side file uses CRLF", json.Contains("\r\n") && !json.Replace("\r\n", "").Contains("\n"));
		Check("bad JSON -> null", DeskSidecar.FromJson("{\"format\": 1, ") == null && DeskSidecar.FromJson("") == null && DeskSidecar.FromJson("{\"format\": 2}") == null);
		// Reload: new session ids, cabinets registered in a different order; one cabinet gone, one new.
		DeskModel live = new DeskModel();
		int c3 = live.AddCabinet(2, 0, NewCabinetPolicy.AppendEnabled);
		int c1 = live.AddCabinet(0, 0, NewCabinetPolicy.AppendEnabled);
		int c4 = live.AddCabinet(3, 0, NewCabinetPolicy.AppendEnabled);
		int cNew = live.AddCabinet(7, 7, NewCabinetPolicy.AppendEnabled);
		int matched = back.Pick(5).RestoreInto(live);
		Check("bind by tile", matched == 3, matched + " matched");
		Check("order restored, missing dropped, new at end", Ids(live.OrderOf(DeskKind.Research)) == Ids(new[] { c4, c1, c3, cNew }), Ids(live.OrderOf(DeskKind.Research)));
		Check("choice restored", live.Get(c3).ChosenUpgrade == 999 && live.Get(c3).ChosenFor == 102);
		Check("disabled restored (only existing)", live.DisabledOf(DeskKind.Copy).Count == 0);
		DeskModel live2 = Model(4);
		back.Pick(5).RestoreInto(live2);
		Check("disabled restored", !live2.IsEnabled(DeskKind.Copy, 2) && live2.IsEnabled(DeskKind.Copy, 1));
		DeskSidecar days = new DeskSidecar();
		foreach (int d in new[] { 1, 2, 3, 4, 3 })
		{
			days.Put(new DeskSnapshot { Day = d });
		}
		Check("keeps the 3 latest days, no duplicates", Ids(days.Snapshots.Select((DeskSnapshot s) => s.Day)) == "4,3,2");
		Check("pick exact day", days.Pick(3).Day == 3);
		Check("pick closest day", days.Pick(9).Day == 4 && days.Pick(1).Day == 2);
		Check("file name is sanitised", DeskSidecar.FileNameFor("a/b:c d") == "restaurant-a_b_c_d.json" && DeskSidecar.FileNameFor("") == "restaurant-unknown.json");
	}

	private static IconSource Managed(DeskKind kind, CabIcon effect, bool inScope = true, bool active = true)
	{
		return new IconSource { Kind = kind, Managed = true, Active = active, Effect = effect, InScope = inScope };
	}

	private static IconSource Vanilla(CabIcon effect, bool inRange = true, bool active = true, DeskKind? kind = null)
	{
		return new IconSource { Kind = kind, Managed = false, Active = active, Effect = effect, VanillaInRange = inRange };
	}

	/// <summary>Cabinet indicators (flask / copier / discount): a managed desk lights a cabinet iff it would respond to it.</summary>
	private static void Icons()
	{
		DeskModel m = Model(4);
		// 1 = adjacent but greyed, 2 = far and enabled, 3 = far and greyed, 4 = far, enabled, not upgradable, price 1.
		foreach (DeskKind k in new[] { DeskKind.Research, DeskKind.Copy, DeskKind.Discount })
		{
			m.SetEnabled(k, 1, on: false);
			m.SetEnabled(k, 3, on: false);
		}
		m.Observe(4, 3, 0, 200, 1, CabFlags.InUse, 0);
		IconSource research = Managed(DeskKind.Research, CabIcon.Upgrade);
		IconSource copy = Managed(DeskKind.Copy, CabIcon.Copy);
		IconSource discount = Managed(DeskKind.Discount, CabIcon.MakeFree);
		IconSource[] desks = { research, copy, discount };
		CabIcon all = CabIcon.Upgrade | CabIcon.Copy | CabIcon.MakeFree;
		Check("icons: adjacent greyed cabinet is dark", CabinetIcons.Compute(CabIcon.None, desks, m, 1) == CabIcon.None);
		Check("icons: far enabled cabinet shows all three", CabinetIcons.Compute(CabIcon.None, desks, m, 2) == all);
		Check("icons: far greyed cabinet is dark", CabinetIcons.Compute(CabIcon.None, desks, m, 3) == CabIcon.None);
		Check("icons: not upgradable / price 1 -> copier only", CabinetIcons.Compute(CabIcon.None, desks, m, 4) == CabIcon.Copy, CabinetIcons.Compute(CabIcon.None, desks, m, 4).ToString());
		Check("icons: unknown cabinet (not in the model yet) is dark for managed desks", CabinetIcons.Compute(CabIcon.None, desks, m, 99) == CabIcon.None);
		Check("icons: cabinet defaults stay", CabinetIcons.Compute(CabIcon.Copy, desks, m, 1) == CabIcon.Copy);
		m.SetEnabled(DeskKind.Research, 1, on: true);
		Check("icons: re-enabled kind lights only its icon", CabinetIcons.Compute(CabIcon.None, desks, m, 1) == CabIcon.Upgrade);
		m.SetEnabled(DeskKind.Copy, 2, on: false);
		Check("icons: greying one kind turns only its icon off", CabinetIcons.Compute(CabIcon.None, desks, m, 2) == (CabIcon.Upgrade | CabIcon.MakeFree));
		Check("icons: priority order does not matter", m.Move(DeskKind.Research, 2, 1) && CabinetIcons.Compute(CabIcon.None, desks, m, 2) == (CabIcon.Upgrade | CabIcon.MakeFree));
		Check("icons: out of scope -> dark", CabinetIcons.Compute(CabIcon.None, new[] { Managed(DeskKind.Research, CabIcon.Upgrade, inScope: false) }, m, 2) == CabIcon.None);
		Check("icons: inactive (held) desk -> dark", CabinetIcons.Compute(CabIcon.None, new[] { Managed(DeskKind.Research, CabIcon.Upgrade, active: false) }, m, 2) == CabIcon.None);
		Check("icons: desk without a cabinet effect lights nothing", CabinetIcons.Compute(CabIcon.None, new[] { Managed(DeskKind.Research, CabIcon.None) }, m, 2) == CabIcon.None);
		// Unmanaged sources (kind switched off, another mod's desk, other effects): vanilla range.
		Check("icons: unmanaged in range lights even a greyed cabinet", CabinetIcons.Compute(CabIcon.None, new[] { Vanilla(CabIcon.Copy, kind: DeskKind.Copy) }, m, 3) == CabIcon.Copy);
		Check("icons: unmanaged out of range -> dark", CabinetIcons.Compute(CabIcon.None, new[] { Vanilla(CabIcon.Copy, inRange: false) }, m, 2) == CabIcon.None);
		Check("icons: unmanaged inactive -> dark", CabinetIcons.Compute(CabIcon.None, new[] { Vanilla(CabIcon.Copy, active: false) }, m, 2) == CabIcon.None);
		Check("icons: managed flag without a kind falls back to vanilla", CabinetIcons.Contribution(new IconSource { Managed = true, Active = true, Effect = CabIcon.Upgrade, VanillaInRange = true }, m, 3) == CabIcon.Upgrade);
		Check("icons: mixed sources combine", CabinetIcons.Compute(CabIcon.None, new[] { research, Vanilla(CabIcon.MakeFree) }, m, 3) == CabIcon.MakeFree);
		Check("icons: no sources -> defaults", CabinetIcons.Compute(CabIcon.MakeFree, null, m, 2) == CabIcon.MakeFree);
		Check("icons: Of maps the three flags", CabinetIcons.Of(true, false, true) == (CabIcon.Upgrade | CabIcon.MakeFree) && CabinetIcons.Of(false, true, false) == CabIcon.Copy);
		DeskModel made = Model(1);
		made.Observe(1, 0, 0, 100, 10, Upgradable | CabFlags.MadeFree, 0);
		Check("icons: already discounted -> no discount icon (the desk will not pick it)", CabinetIcons.Compute(CabIcon.None, desks, made, 1) == (CabIcon.Upgrade | CabIcon.Copy));
		Check("icons: page still shows the discounted cabinet", DeskRules.Visible(DeskKind.Discount, made.Get(1)));
		DeskModel done = Model(5);
		done.Observe(1, 0, 0, 100, 10, Upgradable | CabFlags.Upgraded, 0);
		done.Observe(2, 1, 0, 100, 10, Upgradable | CabFlags.Copied, 0);
		done.Observe(3, 2, 0, 100, 10, Upgradable | CabFlags.OrigIsCopy, 0);
		done.Observe(4, 3, 0, 100, 10, Upgradable | CabFlags.Held, 0);
		done.Observe(5, 4, 0, 100, 10, CabFlags.InUse | CabFlags.CanEnchant | CabFlags.Upgraded, 0);
		Check("icons: upgraded tonight -> no flask", CabinetIcons.Compute(CabIcon.None, desks, done, 1) == (CabIcon.Copy | CabIcon.MakeFree));
		Check("icons: copied -> no copier", CabinetIcons.Compute(CabIcon.None, desks, done, 2) == (CabIcon.Upgrade | CabIcon.MakeFree));
		Check("icons: original is a copy -> no copier", CabinetIcons.Compute(CabIcon.None, desks, done, 3) == (CabIcon.Upgrade | CabIcon.MakeFree));
		Check("icons: held cabinet -> dark", CabinetIcons.Compute(CabIcon.None, desks, done, 4) == CabIcon.None);
		Check("icons: enchanted tonight -> no flask from the enchanting desk", CabinetIcons.Compute(CabIcon.None, new[] { Managed(DeskKind.Enchant, CabIcon.Upgrade) }, done, 5) == CabIcon.None);
		Check("icons: done-tonight cabinet still lit by an unmanaged source in range", CabinetIcons.Compute(CabIcon.None, new[] { Vanilla(CabIcon.Copy) }, done, 2) == CabIcon.Copy);
		Check("icons: Eligible matches the targeting", CabinetIcons.Eligible(DeskKind.Copy, done.Get(1)) && !CabinetIcons.Eligible(DeskKind.Research, done.Get(1)) && !CabinetIcons.Eligible(DeskKind.Copy, null));
		DeskModel empty = Model(1);
		empty.Observe(1, 0, 0, 0, 0, CabFlags.None, 0);
		Check("icons: empty cabinet is dark", CabinetIcons.Compute(CabIcon.None, desks, empty, 1) == CabIcon.None);
		Check("icons: null model -> managed desks light nothing", CabinetIcons.Compute(CabIcon.None, desks, null, 1) == CabIcon.None);
		DeskModel enchant = Model(1);
		enchant.Observe(1, 0, 0, 100, 10, CabFlags.InUse | CabFlags.CanEnchant, 0);
		Check("icons: enchanting desk follows the Enchant page", CabinetIcons.Compute(CabIcon.None, new[] { Managed(DeskKind.Enchant, CabIcon.Upgrade) }, enchant, 1) == CabIcon.Upgrade && CabinetIcons.Compute(CabIcon.None, new[] { research }, enchant, 1) == CabIcon.None);
		enchant.SetEnabled(DeskKind.Enchant, 1, on: false);
		Check("icons: greyed for enchanting -> dark", CabinetIcons.Compute(CabIcon.None, new[] { Managed(DeskKind.Enchant, CabIcon.Upgrade) }, enchant, 1) == CabIcon.None);
		// Scope geometry (same as the targeting).
		Check("scope: adjacent = 8 neighbours, same room", CabinetIcons.InScope(DeskScope.Adjacent, 1, 1, sameRoom: true) && CabinetIcons.InScope(DeskScope.Adjacent, -1, 0, sameRoom: true) && !CabinetIcons.InScope(DeskScope.Adjacent, 2, 0, sameRoom: true) && !CabinetIcons.InScope(DeskScope.Adjacent, 0, 0, sameRoom: true) && !CabinetIcons.InScope(DeskScope.Adjacent, 1, 0, sameRoom: false));
		Check("scope: room", CabinetIcons.InScope(DeskScope.Room, 9, 9, sameRoom: true) && !CabinetIcons.InScope(DeskScope.Room, 1, 0, sameRoom: false));
		Check("scope: restaurant", CabinetIcons.InScope(DeskScope.Restaurant, 30, -30, sameRoom: false));
	}
}
