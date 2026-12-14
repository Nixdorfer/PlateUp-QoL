using System;
using System.Collections.Generic;
using System.Globalization;
using System.Linq;
using PlateUpQoL.Core;
using PlateUpQoL.Core.Interact;
using PlateUpQoL.Core.Net;

namespace PingTests;

/// <summary>
/// Offline checks of the pure ping route (<see cref="QolPingRules"/>, <see cref="QolPingListeners"/>) and its delivery over
/// <see cref="QolNet"/> with a fake host. Prints PASS / FAIL and "TOTAL pass=N fail=M"; exit code = failures.
/// </summary>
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
		Console.WriteLine((ok ? "PASS " : "FAIL ") + name + (ok || detail.Length == 0 ? "" : " - " + detail));
	}

	private sealed class H
	{
		public string Kind;

		public string Module;

		public int Priority;

		public Func<bool> Match = () => true;
	}

	private sealed class FakeHost : IQolNetHost
	{
		public readonly List<QolNetMessage> Broadcast = new List<QolNetMessage>();

		public void Receive(QolNetMessage msg)
		{
		}

		public void QueueBroadcast(QolNetMessage msg) => Broadcast.Add(msg);
	}

	private static int Pick(List<H> hs, Func<string, bool> gate = null, List<string> errors = null)
	{
		return QolPingRules.Pick(hs, h => h.Priority, h => h.Module, gate ?? (_ => true), h => h.Match(), (h, ex) => errors?.Add(h.Kind + ":" + ex.Message));
	}

	public static int Main()
	{
		foreach (string culture in new[] { "en-US", "de-DE" })
		{
			CultureInfo.CurrentCulture = new CultureInfo(culture);
			Console.WriteLine("# culture " + culture);
			Wire(culture);
		}
		Choice();
		Guards();
		Listeners();
		OverQolNet();
		Console.WriteLine();
		Console.WriteLine("TOTAL pass=" + _pass + " fail=" + _fail);
		return _fail;
	}

	private static void Wire(string tag)
	{
		QolPingOpen o = new QolPingOpen { Player = 7, X = -3, Z = 12, Kind = "conv", State = "{\"filter\":123,\"txt\":\"a|b \\\"q\\\" 中文\"}" };
		string json = QolPingRules.Format(o);
		Check(tag + " wire: roundtrip " + json, QolPingRules.TryParse(json, out QolPingOpen r) && r.Player == 7 && r.X == -3 && r.Z == 12 && r.Kind == "conv" && r.State == o.State);
		Check(tag + " wire: null state = \"\"", QolPingRules.TryParse(QolPingRules.Format(new QolPingOpen { Player = 1, Kind = "sushi" }), out QolPingOpen n) && n.State == "" && n.X == 0);
		Check(tag + " wire: missing state accepted", QolPingRules.TryParse("{\"player\":2,\"x\":1,\"z\":2,\"kind\":\"k\"}", out QolPingOpen m) && m.State == "" && m.Player == 2);
		Check(tag + " wire: junk rejected", !QolPingRules.TryParse(null, out _) && !QolPingRules.TryParse("", out _) && !QolPingRules.TryParse("hello", out _) && !QolPingRules.TryParse("[1,2]", out _));
		Check(tag + " wire: missing / wrong fields rejected", !QolPingRules.TryParse("{\"x\":1,\"z\":2,\"kind\":\"k\"}", out _) && !QolPingRules.TryParse("{\"player\":1.5,\"x\":1,\"z\":2,\"kind\":\"k\"}", out _) && !QolPingRules.TryParse("{\"player\":\"1\",\"x\":1,\"z\":2,\"kind\":\"k\"}", out _) && !QolPingRules.TryParse("{\"player\":1,\"x\":1,\"z\":2}", out _));
		Check(tag + " wire: out-of-range int rejected", !QolPingRules.TryParse("{\"player\":99999999999,\"x\":1,\"z\":2,\"kind\":\"k\"}", out _));
		Check(tag + " wire: bad kind rejected", !QolPingRules.TryParse("{\"player\":1,\"x\":1,\"z\":2,\"kind\":\"Conv\"}", out _) && !QolPingRules.TryParse("{\"player\":1,\"x\":1,\"z\":2,\"kind\":\"\"}", out _));
		string big = new string('x', QolPingRules.MaxStateLength + 1);
		Check(tag + " wire: oversized state dropped to \"\"", QolPingRules.TryParse(QolPingRules.Format(new QolPingOpen { Player = 1, Kind = "k", State = big }), out QolPingOpen b) && b.State == "");
		string quotes = new string('"', QolPingRules.MaxStateLength - 10);
		string qjson = QolPingRules.Format(new QolPingOpen { Player = 1, Kind = "k", State = quotes });
		Check(tag + " wire: state under the raw limit but over the payload limit once escaped -> \"\" (sender and receiver agree)", qjson.Length <= QolPingRules.MaxPayloadLength && QolPingRules.TryParse(qjson, out QolPingOpen q) && q.State == "", "len=" + qjson.Length);
		string fits = new string('"', 200) + new string('y', QolPingRules.MaxStateLength - 400);
		string fjson = QolPingRules.Format(new QolPingOpen { Player = 1, Kind = "k", State = fits });
		Check(tag + " wire: escaped state that fits is kept", fjson.Length <= QolPingRules.MaxPayloadLength && QolPingRules.TryParse(fjson, out QolPingOpen fq) && fq.State == fits, "len=" + fjson.Length);
		Check(tag + " wire: negative / large tiles", QolPingRules.TryParse(QolPingRules.Format(new QolPingOpen { Player = int.MaxValue, X = int.MinValue, Z = 40, Kind = "a" }), out QolPingOpen l) && l.Player == int.MaxValue && l.X == int.MinValue);
	}

	private static void Choice()
	{
		Check("kind: valid names", QolPingRules.ValidKind("conv") && QolPingRules.ValidKind("sushi.track") && QolPingRules.ValidKind("a-b_c9"));
		Check("kind: invalid names", !QolPingRules.ValidKind(null) && !QolPingRules.ValidKind("") && !QolPingRules.ValidKind("Conv") && !QolPingRules.ValidKind("a b") && !QolPingRules.ValidKind(new string('a', 33)) && !QolPingRules.ValidKind("中"));
		Check("tile: rounding like the pointer", QolPingRules.Tile(0.49f) == 0 && QolPingRules.Tile(0.5f) == 1 && QolPingRules.Tile(-0.5f) == 0 && QolPingRules.Tile(-0.51f) == -1 && QolPingRules.Tile(float.NaN) == 0 && QolPingRules.Tile(float.PositiveInfinity) == 0);
		List<H> hs = new List<H>
		{
			new H { Kind = "a", Module = "conveyors", Priority = 0 },
			new H { Kind = "b", Module = "sushi", Priority = 10 },
			new H { Kind = "c", Module = "takeout", Priority = 10 }
		};
		Check("pick: highest priority wins", Pick(hs) == 1);
		Check("pick: equal priority -> registered first", Pick(hs) == 1 && hs[Pick(hs)].Kind == "b");
		Check("pick: closed module skipped", Pick(hs, m => m != "sushi") == 2);
		Check("pick: all closed -> -1", Pick(hs, _ => false) == -1);
		hs[1].Match = () => false;
		Check("pick: not matching skipped", Pick(hs) == 2);
		hs[2].Match = () => false;
		Check("pick: lower priority when the higher ones do not match", Pick(hs) == 0);
		hs[0].Match = () => false;
		Check("pick: nothing matches -> -1 (vanilla)", Pick(hs) == -1);
		List<string> errors = new List<string>();
		hs[1].Match = () => throw new InvalidOperationException("boom");
		hs[0].Match = () => true;
		Check("pick: throwing handler skipped + reported", Pick(hs, null, errors) == 0 && errors.Count == 1 && errors[0] == "b:boom");
		hs[0].Module = null;
		Check("pick: null module = never gated", Pick(new List<H> { hs[0] }, _ => false) == 0);
		bool asked = false;
		List<H> lazy = new List<H> { new H { Kind = "x", Priority = 5 }, new H { Kind = "y", Priority = 1, Match = () => asked = true } };
		Check("pick: lower priority not asked once a higher one matched", Pick(lazy) == 0 && !asked);
		Check("pick: empty / null list", Pick(new List<H>()) == -1 && QolPingRules.Pick<H>(null, h => 0, h => null, _ => true, h => true) == -1);
		List<H> withNull = new List<H> { null, new H { Kind = "z" } };
		Check("pick: null entries ignored", Pick(withNull) == 1);
		Check("pick: negative priorities", Pick(new List<H> { new H { Kind = "n1", Priority = -5 }, new H { Kind = "n2", Priority = -1 } }) == 1);
	}

	private static void Guards()
	{
		Check("guard: normal player may open", QolPingRules.PlayerMayOpen(false, false));
		Check("guard: crane (build) mode -> no window", !QolPingRules.PlayerMayOpen(true, false));
		Check("guard: captured input -> no window", !QolPingRules.PlayerMayOpen(false, true) && !QolPingRules.PlayerMayOpen(true, true));
	}

	private static void Listeners()
	{
		QolPingListeners l = new QolPingListeners();
		HashSet<int> local = new HashSet<int> { 3 };
		Dictionary<string, bool> gates = new Dictionary<string, bool> { ["conveyors"] = true, ["sushi"] = true };
		l.IsLocalPlayer = id => local.Contains(id);
		l.GateOpen = m => !gates.TryGetValue(m, out bool open) || open;
		List<Exception> logged = new List<Exception>();
		l.LogException = logged.Add;
		List<QolPingOpen> conv = new List<QolPingOpen>();
		List<QolPingOpen> sushi = new List<QolPingOpen>();
		Action<QolPingOpen> onConv = o => conv.Add(o);
		l.Listen("conveyors", "conv", onConv);
		l.Listen("conveyors", "conv", onConv);
		l.Listen("sushi", "sushi", o => sushi.Add(o));
		string ping = QolPingRules.Format(new QolPingOpen { Player = 3, X = 4, Z = 5, Kind = "conv", State = "s1" });
		Check("listen: delivered to the local player's kind", l.Deliver(ping) == 1 && conv.Count == 1 && conv[0].State == "s1" && conv[0].X == 4 && sushi.Count == 0 && l.LastDropReason == "");
		Check("listen: same delegate added once", conv.Count == 1);
		Check("listen: other player's ping ignored", l.Deliver(QolPingRules.Format(new QolPingOpen { Player = 9, Kind = "conv" })) == 0 && conv.Count == 1 && l.LastDropReason == "not a local player" && l.LastReceived.HasValue && l.LastReceived.Value.Player == 9);
		gates["conveyors"] = false;
		Check("listen: module off -> no window", l.Deliver(ping) == 0 && conv.Count == 1 && l.LastDropReason == "module off");
		gates["conveyors"] = true;
		bool editing = true;
		Func<bool> blocker = () => editing;
		l.AddBlocker(blocker);
		l.AddBlocker(blocker);
		Check("listen: HasBlocker", l.HasBlocker(blocker) && !l.HasBlocker(() => true) && !l.HasBlocker(null));
		Check("listen: blocker (F8 editor) -> no window", l.Deliver(ping) == 0 && conv.Count == 1 && l.LastDropReason == "blocked");
		editing = false;
		Check("listen: blocker released -> window", l.Deliver(ping) == 1 && conv.Count == 2);
		l.AddBlocker(() => throw new InvalidOperationException("blocker"));
		Check("listen: throwing blocker = not blocked, logged", l.Deliver(ping) == 1 && conv.Count == 3 && logged.Count == 1);
		Check("listen: unknown kind -> nobody", l.Deliver(QolPingRules.Format(new QolPingOpen { Player = 3, Kind = "takeout" })) == 0 && l.LastDropReason == "no listener");
		Check("listen: bad payload", l.Deliver("{oops") == 0 && l.LastDropReason == "bad payload");
		l.Listen("sushi", "sushi", o => throw new InvalidOperationException("listener"));
		int before = logged.Count;
		Check("listen: throwing listener does not stop the others", l.Deliver(QolPingRules.Format(new QolPingOpen { Player = 3, Kind = "sushi" })) == 1 && sushi.Count == 1 && logged.Count == before + 2, "logged " + before + " -> " + logged.Count + " (the throwing blocker from above logs once per push, the listener once)");
		bool pad = true;
		List<QolPingOpen> any = new List<QolPingOpen>();
		l.IsLocalGamepad = id => pad;
		int convBefore = conv.Count;
		Check("listen: gamepad player -> keyboard-only listener skipped", l.Deliver(ping) == 0 && conv.Count == convBefore && l.LastDropReason == "gamepad");
		Action<QolPingOpen> onAny = o => any.Add(o);
		l.Listen("conveyors", "conv", onAny, keyboardOnly: false);
		Check("listen: gamepad player -> listener that allows gamepads runs", l.Deliver(ping) == 1 && any.Count == 1 && conv.Count == convBefore && l.LastDropReason == "");
		pad = false;
		Check("listen: keyboard player -> both run", l.Deliver(ping) == 2 && conv.Count == convBefore + 1 && any.Count == 2);
		l.IsLocalGamepad = _ => throw new InvalidOperationException("pad");
		int loggedPad = logged.Count;
		Check("listen: gamepad check throwing = keyboard, logged", l.Deliver(ping) == 2 && logged.Count > loggedPad);
		l.IsLocalGamepad = _ => false;
		l.Unlisten("conv", onAny);
		l.IsLocalPlayer = _ => throw new InvalidOperationException("players");
		Check("listen: local check throwing = not local", l.Deliver(ping) == 0 && l.LastDropReason == "not a local player");
		l.IsLocalPlayer = id => local.Contains(id);
		Check("listen: unlisten", l.Unlisten("conv", onConv) && !l.HasListener("conv") && l.Deliver(ping) == 0);
		bool threw = false;
		try
		{
			l.Listen("x", "Bad Kind", _ => { });
		}
		catch (ArgumentException)
		{
			threw = true;
		}
		Check("listen: invalid kind refused", threw);
		l.Clear();
		Check("listen: clear", !l.HasListener("sushi") && !l.Blocked() && !l.LastReceived.HasValue);
	}

	private static void OverQolNet()
	{
		Check("topic: same name as the reserved QolNet topic", QolPingRules.Topic == QolNetTopics.PingOpen && QolPingRules.Topic == "ping.open");
		FakeHost host = new FakeHost();
		QolNet.Host = host;
		QolNet.GateOpen = QolGate.IsOpen;
		QolPingListeners l = new QolPingListeners { IsLocalPlayer = id => id == 1 };
		QolNet.Subscribe("core", QolNetTopics.PingOpen, p => l.Deliver(p));
		List<QolPingOpen> got = new List<QolPingOpen>();
		l.Listen(ModuleIds.Conveyors, "conv", got.Add);
		QolNet.Push(QolNetTopics.PingOpen, QolPingRules.Format(new QolPingOpen { Player = 1, X = 2, Z = 3, Kind = "conv", State = "st" }));
		Check("net: host push delivered locally at once", got.Count == 1 && got[0].State == "st" && got[0].Z == 3);
		Check("net: push queued for the other players", host.Broadcast.Count == 1 && host.Broadcast[0].Op == "ping.open");
		QolGate.Set(ModuleIds.Conveyors, false);
		QolNet.Push(QolNetTopics.PingOpen, QolPingRules.Format(new QolPingOpen { Player = 1, Kind = "conv" }));
		Check("net: core topic still delivered, listener gated by its module", got.Count == 1 && l.LastDropReason == "module off" && host.Broadcast.Count == 2);
		QolGate.Set(ModuleIds.Conveyors, true);
		QolGate.Set(ModuleIds.Builder, false);
		QolNet.Push(QolNetTopics.PingOpen, QolPingRules.Format(new QolPingOpen { Player = 1, Kind = "conv" }));
		Check("net: other modules off do not matter", got.Count == 2);
		QolGate.Set(ModuleIds.Builder, true);
		QolNet.Host = null;
	}
}
