using System;
using System.Collections.Generic;
using System.Globalization;
using System.Linq;
using PlateUpQoL.Core.Gdo;

namespace GdoSwapTests;

/// <summary>Offline checks of the GDO save swap core (WP03). The simulated world mirrors QolGdoSaveSwapSystem's save / load steps.</summary>
public static class Program
{
	private static int _pass;

	private static int _fail;

	private const int Shelf = 1000001;

	private const int Counter = -1248669347;

	private const int Corner = 1000002;

	private const int Rotatable = -331651461;

	private static void Check(bool ok, string name, string detail = "")
	{
		if (ok)
		{
			_pass++;
		}
		else
		{
			_fail++;
		}
		Console.WriteLine((ok ? "PASS " : "FAIL ") + name + (detail.Length > 0 ? " | " + detail : ""));
	}

	private static bool Throws(Action a)
	{
		try
		{
			a();
			return false;
		}
		catch (ArgumentException)
		{
			return true;
		}
	}

	public static int Main()
	{
		foreach (string culture in new[] { "en-US", "de-DE" })
		{
			CultureInfo.CurrentCulture = new CultureInfo(culture);
			Console.WriteLine("== culture " + culture);
			Registry(culture);
			Positions(culture);
			Signature(culture);
			Sidecar(culture);
			Matcher(culture);
			RoundTrips(culture);
		}
		Console.WriteLine();
		Console.WriteLine(_fail == 0 ? "ALL " + _pass + " CHECKS PASSED" : _fail + " CHECK(S) FAILED, " + _pass + " passed");
		return _fail == 0 ? 0 : 1;
	}

	// ---------------------------------------------------------------- swap table

	private static void Registry(string c)
	{
		QolGdoSwapRegistry r = new QolGdoSwapRegistry();
		QolGdoSwapRule rule = r.Register(Shelf, Counter, " takeout.shelf ");
		Check(r.Count == 1 && r.IsCustom(Shelf) && !r.IsCustom(Counter) && r.ToVanilla(Shelf) == Counter && r.ToVanilla(Counter) == Counter && r.ToVanilla(5) == 5 && rule.SidecarKey == "takeout.shelf", c + " registry.basic");
		Check(Throws(() => r.Register(0, Counter, "x")) && Throws(() => r.Register(Corner, 0, "x")), c + " registry.zero-ids");
		Check(Throws(() => r.Register(Corner, Corner, "x")), c + " registry.equal-ids");
		Check(Throws(() => r.Register(Corner, Rotatable, "  ")) && Throws(() => r.Register(Corner, Rotatable, null)), c + " registry.empty-key");
		Check(Throws(() => r.Register(Corner, Shelf, "x")), c + " registry.vanilla-is-custom", "a stand-in must be vanilla");
		Check(Throws(() => r.Register(Counter, Rotatable, "x")), c + " registry.custom-is-a-stand-in", "a saved id must never be swapped again");
		r.Register(Corner, Rotatable, "conv.corner");
		r.Register(Shelf, Rotatable, "takeout.shelf2");
		Check(r.Count == 2 && r.ToVanilla(Shelf) == Rotatable && r.TryGet(Shelf, out QolGdoSwapRule again) && again.SidecarKey == "takeout.shelf2", c + " registry.re-register-replaces");
		Check(r.Unregister(Shelf) && !r.IsCustom(Shelf) && !r.Unregister(Shelf) && r.Count == 1, c + " registry.unregister");
		r.Clear();
		Check(r.Count == 0 && r.Rules.Count() == 0, c + " registry.clear");
	}

	// ---------------------------------------------------------------- position keys

	private static void Positions(string c)
	{
		Check(QolGdoPos.Key(1.5f, 0f, -2f) == "1500,0,-2000", c + " pos.milli", QolGdoPos.Key(1.5f, 0f, -2f));
		Check(QolGdoPos.Key(-0.0001f, 0.0004f, 2.0004f) == "0,0,2000" && QolGdoPos.Key(0.0005f, -0.0005f, 3.9996f) == "1,-1,4000", c + " pos.rounding", QolGdoPos.Key(-0.0001f, 0.0004f, 2.0004f) + " / " + QolGdoPos.Key(0.0005f, -0.0005f, 3.9996f));
		Check(QolGdoPos.Key(0.5f, 0f, 0.25f) != QolGdoPos.Key(0.5f, 0f, 0f), c + " pos.half-tiles-distinct");
	}

	// ---------------------------------------------------------------- signature

	private static List<QolGdoSlotEntry> World()
	{
		return new List<QolGdoSlotEntry>
		{
			new QolGdoSlotEntry("app", "0,0,0", Counter),
			new QolGdoSlotEntry("app", "1000,0,0", Rotatable),
			new QolGdoSlotEntry("app", "2000,0,0", 555),
			new QolGdoSlotEntry("bp", "3000,0,0", Counter),
			new QolGdoSlotEntry("staple", QolGdoPos.None, 777),
			new QolGdoSlotEntry("staple", QolGdoPos.None, 777)
		};
	}

	private static void Signature(string c)
	{
		List<QolGdoSlotEntry> w = World();
		ulong a = QolGdoSignature.Compute(w, out uint[] ha);
		List<QolGdoSlotEntry> shuffled = Enumerable.Reverse(w).ToList();
		ulong b = QolGdoSignature.Compute(shuffled, out uint[] hb);
		Check(a == b && ha.SequenceEqual(hb) && ha.Length == 6, c + " signature.order-independent", a.ToString("x16"));
		Check(ha.Zip(ha.Skip(1), (x, y) => x <= y).All(v => v), c + " signature.hashes-sorted");
		List<QolGdoSlotEntry> changed = World();
		changed[2] = new QolGdoSlotEntry("app", "2000,0,0", 556);
		ulong d = QolGdoSignature.Compute(changed, out uint[] hd);
		Check(d != a && QolGdoSignature.SymmetricDifference(ha, hd) == 2, c + " signature.one-id-changes-it", "diff " + QolGdoSignature.SymmetricDifference(ha, hd));
		List<QolGdoSlotEntry> moved = World();
		moved[0] = new QolGdoSlotEntry("app", "0,0,1000", Counter);
		Check(QolGdoSignature.Compute(moved, out _) != a, c + " signature.position-changes-it");
		List<QolGdoSlotEntry> kind = World();
		kind[3] = new QolGdoSlotEntry("lbp", "3000,0,0", Counter);
		Check(QolGdoSignature.Compute(kind, out _) != a, c + " signature.kind-changes-it");
		List<QolGdoSlotEntry> fewer = World().Take(5).ToList();
		ulong f = QolGdoSignature.Compute(fewer, out uint[] hf);
		Check(f != a && QolGdoSignature.SymmetricDifference(ha, hf) == 1, c + " signature.duplicates-count", "duplicate staple counted");
		Check(QolGdoSignature.Compute(new QolGdoSlotEntry[0], out uint[] h0) != a && h0.Length == 0 && QolGdoSignature.SymmetricDifference(null, ha) == 6, c + " signature.empty");
		Check(QolGdoSignature.SymmetricDifference(new uint[] { 1, 2, 2, 5 }, new uint[] { 2, 3, 5, 5 }) == 4, c + " signature.symmetric-difference-multiset");
	}

	// ---------------------------------------------------------------- side file

	private static QolGdoSnapshot Snap(string seed, ulong sig, long saved, uint[] world = null, params QolGdoRecord[] recs)
	{
		QolGdoSnapshot s = new QolGdoSnapshot { Seed = seed, Saved = saved, World = world ?? new uint[0] };
		s.Signatures.Add(sig);
		s.Records.AddRange(recs);
		return s;
	}

	private static QolGdoRecord Rec(string kind, string pos, int vanilla, int custom, string key = "k", string extra = null)
	{
		return new QolGdoRecord { Kind = kind, Pos = pos, VanillaId = vanilla, CustomId = custom, Key = key, Extra = extra };
	}

	private static void Sidecar(string c)
	{
		QolGdoSidecar f = new QolGdoSidecar();
		f.Put(Snap("A", 1, 10));
		f.Put(Snap("A", 2, 20));
		QolGdoSnapshot again = Snap("A", 1, 30);
		again.Signatures.Add(9);
		f.Put(again);
		Check(f.Snapshots.Count == 2 && f.FindExact(1).Saved == 30 && f.FindExact(9) == again && f.FindExact(2).Saved == 20 && f.FindExact(3) == null, c + " sidecar.put-replaces-same-signature");
		for (int i = 0; i < 70; i++)
		{
			f.Put(Snap("B", 100 + (ulong)i, 100 + i));
		}
		Check(f.Snapshots.Count == QolGdoSidecar.Capacity && f.FindExact(1) == null && f.FindExact(169) != null && f.FindExact(106) != null && f.FindExact(105) == null, c + " sidecar.capacity-drops-oldest", f.Snapshots.Count + " kept");
		QolGdoSidecar near = new QolGdoSidecar();
		near.Put(Snap("S", 1, 1, new uint[] { 1, 2, 3, 4, 5 }));
		near.Put(Snap("S", 2, 2, new uint[] { 1, 2, 3, 4, 6, 7 }));
		near.Put(Snap("T", 3, 3, new uint[] { 1, 2, 3, 4, 5, 8 }));
		QolGdoSnapshot n1 = near.FindNear("S", new uint[] { 1, 2, 3, 4, 5, 8 }, 4, out int d1);
		Check(n1 != null && n1.Saved == 1 && d1 == 1, c + " sidecar.near-smallest-difference-same-seed", "picked " + n1?.Saved + " diff " + d1);
		Check(near.FindNear("S", new uint[] { 10, 11, 12, 13, 14 }, 4, out _) == null, c + " sidecar.near-threshold");
		Check(near.FindNear("", new uint[] { 1, 2, 3, 4, 5 }, 4, out _) == null && near.FindNear("U", new uint[] { 1, 2, 3, 4, 5 }, 4, out _) == null, c + " sidecar.near-needs-same-seed");
		QolGdoSidecar tie = new QolGdoSidecar();
		tie.Put(Snap("S", 1, 1, new uint[] { 1, 2 }));
		tie.Put(Snap("S", 2, 2, new uint[] { 1, 2 }));
		Check(tie.FindNear("S", new uint[] { 1, 2, 3 }, 4, out _).Saved == 2, c + " sidecar.near-tie-newest");
		// JSON round trip
		QolGdoSidecar j = new QolGdoSidecar();
		QolGdoSnapshot full = Snap("seed \"q\"\nx", 0xF00DFACE12345678UL, 1765700000L, new uint[] { 0, 1, 0xFFFFFFFFu, 0x80000000u }, Rec("app", "1500,0,-2000", Counter, -2000000001, "takeout.shelf", "orders=[1,2];\"x\""), Rec("staple", QolGdoPos.None, Rotatable, Corner, "conv.corner", null));
		full.Signatures.Add(0x0000000000000001UL);
		j.Put(full);
		j.Put(Snap("", 5, 6));
		QolGdoSidecar back = QolGdoSidecar.FromJson(j.ToJson());
		QolGdoSnapshot b0 = back.Snapshots.FirstOrDefault();
		bool same = back.Snapshots.Count == 2 && b0 != null && b0.Seed == full.Seed && b0.Saved == full.Saved && b0.Signatures.SequenceEqual(full.Signatures) && b0.World.SequenceEqual(full.World) && b0.Records.Count == 2
			&& b0.Records[0].Kind == "app" && b0.Records[0].Pos == "1500,0,-2000" && b0.Records[0].VanillaId == Counter && b0.Records[0].CustomId == -2000000001 && b0.Records[0].Key == "takeout.shelf" && b0.Records[0].Extra == "orders=[1,2];\"x\""
			&& b0.Records[1].Pos == QolGdoPos.None && b0.Records[1].Extra == null && back.Snapshots[1].Records.Count == 0;
		Check(same, c + " sidecar.json-round-trip");
		Check(back.ToJson() == j.ToJson(), c + " sidecar.json-stable");
		Check(QolGdoSidecar.FromJson(null).Snapshots.Count == 0 && QolGdoSidecar.FromJson("not json").Snapshots.Count == 0 && QolGdoSidecar.FromJson("{\"snapshots\": 5}").Snapshots.Count == 0, c + " sidecar.damaged-file-is-empty");
		string oneBad = "{\"version\":1,\"snapshots\":[{\"seed\":\"a\",\"sigs\":[\"zz\"],\"world\":\"\",\"records\":[]},{\"seed\":\"b\",\"saved\":3,\"sigs\":[\"00000000000000ff\"],\"world\":\"0000000a\",\"records\":[[\"app\",\"0,0,0\",1,2,\"k\"]]}]}";
		QolGdoSidecar partial = QolGdoSidecar.FromJson(oneBad);
		Check(partial.Snapshots.Count == 1 && partial.FindExact(255) != null && partial.Snapshots[0].World.SequenceEqual(new uint[] { 10 }) && partial.Snapshots[0].Records[0].Extra == null, c + " sidecar.bad-snapshot-skipped");
	}

	// ---------------------------------------------------------------- matching

	private static void Matcher(string c)
	{
		List<QolGdoSlotEntry> cands = new List<QolGdoSlotEntry>
		{
			new QolGdoSlotEntry("app", "0,0,0", Counter),
			new QolGdoSlotEntry("app", "1000,0,0", Counter),
			new QolGdoSlotEntry("staple", "-", Rotatable),
			new QolGdoSlotEntry("staple", "-", Rotatable),
			new QolGdoSlotEntry("bp", "0,0,0", Counter)
		};
		List<QolGdoRecord> recs = new List<QolGdoRecord>
		{
			Rec("app", "1000,0,0", Counter, Shelf),
			Rec("staple", "-", Rotatable, Corner),
			Rec("staple", "-", Rotatable, Corner),
			Rec("staple", "-", Rotatable, Corner),
			Rec("app", "1000,0,0", Rotatable, Corner),
			Rec("lbp", "0,0,0", Counter, Shelf)
		};
		List<(int record, int candidate)> pairs = QolGdoMatcher.Assign(recs, cands, out int unmatched);
		Check(pairs.Count == 3 && unmatched == 3 && pairs.Contains((0, 1)) && pairs.Contains((1, 2)) && pairs.Contains((2, 3)), c + " matcher.kind-position-id-multiplicity", string.Join(" ", pairs.Select(p => p.record + "->" + p.candidate)) + ", unmatched " + unmatched);
		Check(QolGdoMatcher.Assign(new QolGdoRecord[0], cands, out int u0).Count == 0 && u0 == 0, c + " matcher.no-records");
	}

	// ---------------------------------------------------------------- simulated save / load (the system's steps)

	/// <summary>A fake persisted value: entity id + slot entry (custom ids live).</summary>
	private sealed class Value
	{
		public int Entity;

		public QolGdoSlotEntry Entry;
	}

	/// <summary>BeforeSaving + AfterSaving of the system: swap, signature, snapshot, swap back. Returns the saved (vanilla) world.</summary>
	private static List<QolGdoSlotEntry> Save(QolGdoSwapRegistry reg, QolGdoSidecar file, string seed, List<Value> world, long time)
	{
		List<QolGdoRecord> records = new List<QolGdoRecord>();
		foreach (Value v in world.OrderBy(v => v.Entry.Text, StringComparer.Ordinal).ThenBy(v => v.Entity))
		{
			if (reg.TryGet(v.Entry.Id, out QolGdoSwapRule rule))
			{
				records.Add(Rec(v.Entry.Kind, v.Entry.Pos, rule.VanillaId, rule.CustomId, rule.SidecarKey, "e" + v.Entity));
				v.Entry = new QolGdoSlotEntry(v.Entry.Kind, v.Entry.Pos, rule.VanillaId);
			}
		}
		List<QolGdoSlotEntry> saved = world.Select(v => v.Entry).ToList();
		ulong sig = QolGdoSignature.Compute(saved, out uint[] hashes);
		HashSet<int> standIns = new HashSet<int>(reg.Rules.Select(r => r.VanillaId));
		if (file.ShouldWrite(seed, records.Count, saved.Any(e => standIns.Contains(e.Id))))
		{
			file.Put(Snap(seed, sig, time, hashes, records.ToArray()));
		}
		List<QolGdoSlotEntry> cands = world.OrderBy(v => v.Entry.Text, StringComparer.Ordinal).ThenBy(v => v.Entity).Select(v => v.Entry).ToList();
		List<Value> ordered = world.OrderBy(v => v.Entry.Text, StringComparer.Ordinal).ThenBy(v => v.Entity).ToList();
		foreach ((int r, int cand) in QolGdoMatcher.Assign(records, cands, out _))
		{
			ordered[cand].Entry = new QolGdoSlotEntry(records[r].Kind, records[r].Pos, records[r].CustomId);
		}
		return saved;
	}

	/// <summary>AfterLoading of the system over a loaded (vanilla) world. Returns the match kind.</summary>
	private static string Load(QolGdoSidecar file, string seed, List<QolGdoSlotEntry> loaded, out List<QolGdoSlotEntry> result)
	{
		List<QolGdoSlotEntry> world = loaded.OrderBy(e => e.Text, StringComparer.Ordinal).ToList();
		result = world.ToList();
		ulong sig = QolGdoSignature.Compute(world, out uint[] hashes);
		QolGdoSnapshot snap = file.FindExact(sig);
		string match = "exact";
		List<(int record, int candidate)> pairs = null;
		if (snap != null)
		{
			pairs = QolGdoMatcher.Assign(snap.Records, world, out _);
		}
		else
		{
			snap = file.FindNear(seed, hashes, 4, out int diff);
			match = "near:" + diff;
			if (snap != null)
			{
				pairs = QolGdoMatcher.Assign(snap.Records, world, out int unmatched);
				if (unmatched > 0)
				{
					snap = null;
				}
			}
		}
		if (snap == null)
		{
			return "none";
		}
		foreach ((int r, int cand) in pairs)
		{
			result[cand] = new QolGdoSlotEntry(world[cand].Kind, world[cand].Pos, snap.Records[r].CustomId);
		}
		return match;
	}

	private static void RoundTrips(string c)
	{
		QolGdoSwapRegistry reg = new QolGdoSwapRegistry();
		reg.Register(Shelf, Counter, "takeout.shelf");
		reg.Register(Corner, Rotatable, "conv.corner");
		QolGdoSidecar file = new QolGdoSidecar();
		List<Value> world = new List<Value>
		{
			new Value { Entity = 1, Entry = new QolGdoSlotEntry("app", "0,0,0", Shelf) },
			new Value { Entity = 2, Entry = new QolGdoSlotEntry("app", "1000,0,0", Counter) },
			new Value { Entity = 3, Entry = new QolGdoSlotEntry("app", "2000,0,0", Corner) },
			new Value { Entity = 4, Entry = new QolGdoSlotEntry("bp", "3000,0,0", Shelf) },
			new Value { Entity = 5, Entry = new QolGdoSlotEntry("app", "4000,0,0", Rotatable) },
			new Value { Entity = 6, Entry = new QolGdoSlotEntry("staple", "-", Corner) }
		};
		List<QolGdoSlotEntry> live = world.Select(v => v.Entry).ToList();
		List<QolGdoSlotEntry> saved = Save(reg, file, "R1", world, 100);
		Check(saved.All(e => !reg.IsCustom(e.Id)) && saved.Count(e => e.Id == Counter) == 3, c + " roundtrip.saved-world-vanilla-only", string.Join(" ", saved.Select(e => e.Text)));
		Check(world.Select(v => v.Entry.Text).SequenceEqual(live.Select(e => e.Text)), c + " roundtrip.live-world-restored-after-save");
		string m = Load(file, "R1", saved, out List<QolGdoSlotEntry> loaded);
		Check(m == "exact" && Same(loaded, live), c + " roundtrip.load-exact", m + ": " + string.Join(" ", loaded.Select(e => e.Text)));
		// Without the side file (QoL removed, then back without its data): stand-ins stay vanilla.
		Check(Load(new QolGdoSidecar(), "R1", saved, out List<QolGdoSlotEntry> bare) == "none" && Same(bare, saved), c + " roundtrip.no-sidecar-stays-vanilla");
		// An older save of the same restaurant without the custom appliances: the vanilla counter / corner there stay vanilla.
		List<QolGdoSlotEntry> older = new List<QolGdoSlotEntry>
		{
			new QolGdoSlotEntry("app", "0,0,0", Counter),
			new QolGdoSlotEntry("app", "2000,0,0", Rotatable),
			new QolGdoSlotEntry("app", "9000,0,0", 42),
			new QolGdoSlotEntry("app", "9001,0,0", 43),
			new QolGdoSlotEntry("app", "9002,0,0", 44),
			new QolGdoSlotEntry("app", "9003,0,0", 45)
		};
		Check(Load(file, "R1", older, out List<QolGdoSlotEntry> o) == "none" && Same(o, older), c + " roundtrip.older-save-untouched");
		// Another restaurant with the very same appliance list never borrows R1's snapshot unless the world is identical.
		List<QolGdoSlotEntry> otherSeed = saved.Take(5).ToList();
		Check(Load(file, "R2", otherSeed, out _) == "none", c + " roundtrip.other-restaurant-no-near-match");
		// A world one value away (another save hook changed something after ours): near match, every record explained.
		List<QolGdoSlotEntry> nudged = saved.Concat(new[] { new QolGdoSlotEntry("app", "8000,0,0", 99) }).ToList();
		string nm = Load(file, "R1", nudged, out List<QolGdoSlotEntry> n);
		Check(nm == "near:1" && n.Count(e => e.Id == Shelf) == 2 && n.Count(e => e.Id == Corner) == 2, c + " roundtrip.near-match", nm);
		// Near enough but a record's value is gone (the shelf at 0,0,0 was sold): no partial restore.
		List<QolGdoSlotEntry> sold = saved.Where(e => !(e.Kind == "app" && e.Pos == "0,0,0")).ToList();
		Check(Load(file, "R1", sold, out List<QolGdoSlotEntry> s) == "none" && Same(s, sold), c + " roundtrip.near-match-needs-every-record");
		// A later save (next day: the system adds the day to the signature) where the vanilla counter became a shelf: each world finds its own snapshot.
		world[1].Entry = new QolGdoSlotEntry("app", "1000,0,0", Shelf);
		world.Add(new Value { Entity = 7, Entry = new QolGdoSlotEntry("day", "-", 2) });
		List<QolGdoSlotEntry> saved2 = Save(reg, file, "R1", world, 200);
		Check(Load(file, "R1", saved2, out List<QolGdoSlotEntry> l2) == "exact" && l2.Count(e => e.Id == Shelf) == 3 && Load(file, "R1", saved, out List<QolGdoSlotEntry> l1) == "exact" && l1.Count(e => e.Id == Shelf) == 2, c + " roundtrip.each-save-its-snapshot");
		// Known limit: two saves whose id values are identical (same day, only "vanilla counter" vs "shelf saved as counter" differ)
		// share one signature; the newest snapshot wins.
		world.RemoveAt(world.Count - 1);
		QolGdoSidecar tie = new QolGdoSidecar();
		world[1].Entry = new QolGdoSlotEntry("app", "1000,0,0", Counter);
		List<QolGdoSlotEntry> t1 = Save(reg, tie, "R1", world, 300);
		world[1].Entry = new QolGdoSlotEntry("app", "1000,0,0", Shelf);
		Save(reg, tie, "R1", world, 301);
		Check(tie.Snapshots.Count == 1 && Load(tie, "R1", t1, out List<QolGdoSlotEntry> lt) == "exact" && lt.Count(e => e.Id == Shelf) == 3, c + " roundtrip.identical-worlds-newest-wins");
		// No custom value and no older snapshot of this restaurant: nothing written.
		QolGdoSidecar empty = new QolGdoSidecar();
		Save(reg, empty, "R3", new List<Value> { new Value { Entity = 1, Entry = new QolGdoSlotEntry("app", "0,0,0", Counter) } }, 1);
		Check(empty.Snapshots.Count == 0, c + " roundtrip.no-custom-no-snapshot");
		// No stand-in value at all: nothing written either (the load leaves such a world alone, "empty").
		QolGdoSidecar noStandIn = new QolGdoSidecar();
		noStandIn.Put(Snap("R3", 1, 1));
		Save(reg, noStandIn, "R3", new List<Value> { new Value { Entity = 1, Entry = new QolGdoSlotEntry("app", "0,0,0", 42) } }, 2);
		Check(noStandIn.Snapshots.Count == 1, c + " roundtrip.no-stand-in-no-snapshot");
		// Review #1: the only shelf (saved as Counter) is replaced by a real Counter on the same tile and the same day. The new
		// save has no record, but it must still write an (empty) snapshot, else its load exactly matches the older snapshot and
		// turns the vanilla Counter into a shelf.
		QolGdoSidecar swapBack = new QolGdoSidecar();
		List<Value> r4 = new List<Value>
		{
			new Value { Entity = 1, Entry = new QolGdoSlotEntry("app", "0,0,0", Shelf) },
			new Value { Entity = 2, Entry = new QolGdoSlotEntry("app", "5000,0,0", 42) },
			new Value { Entity = 3, Entry = new QolGdoSlotEntry("day", "-", 3) }
		};
		List<QolGdoSlotEntry> s1 = Save(reg, swapBack, "R4", r4, 400);
		r4[0].Entry = new QolGdoSlotEntry("app", "0,0,0", Counter);
		List<QolGdoSlotEntry> s2 = Save(reg, swapBack, "R4", r4, 401);
		string m2 = Load(swapBack, "R4", s2, out List<QolGdoSlotEntry> l2b);
		Check(s1.Select(e => e.Text).SequenceEqual(s2.Select(e => e.Text)) && m2 == "exact" && l2b.Count(e => e.Id == Shelf) == 0 && swapBack.Snapshots.Count == 1 && swapBack.Snapshots[0].Records.Count == 0, c + " roundtrip.vanilla-replacing-custom-stays-vanilla", m2 + ", shelves " + l2b.Count(e => e.Id == Shelf) + ", snapshots " + swapBack.Snapshots.Count);
		// Same, plus a few other values changed (near threshold): the empty snapshot is the nearest one of this restaurant.
		QolGdoSidecar nearBack = new QolGdoSidecar();
		r4[0].Entry = new QolGdoSlotEntry("app", "0,0,0", Shelf);
		Save(reg, nearBack, "R4", r4, 500);
		r4[0].Entry = new QolGdoSlotEntry("app", "0,0,0", Counter);
		r4[1].Entry = new QolGdoSlotEntry("app", "5000,0,0", 43);
		List<QolGdoSlotEntry> s3 = Save(reg, nearBack, "R4", r4, 501);
		List<QolGdoSlotEntry> s3nudged = s3.Concat(new[] { new QolGdoSlotEntry("app", "8000,0,0", 99) }).ToList();
		string m3 = Load(nearBack, "R4", s3nudged, out List<QolGdoSlotEntry> l3);
		Check(nearBack.Snapshots.Count == 2 && m3.StartsWith("near:", StringComparison.Ordinal) && l3.Count(e => e.Id == Shelf) == 0, c + " roundtrip.vanilla-replacing-custom-near", m3 + ", shelves " + l3.Count(e => e.Id == Shelf));
	}

	private static bool Same(List<QolGdoSlotEntry> a, List<QolGdoSlotEntry> b)
	{
		return a.Select(e => e.Text).OrderBy(x => x, StringComparer.Ordinal).SequenceEqual(b.Select(e => e.Text).OrderBy(x => x, StringComparer.Ordinal));
	}
}
