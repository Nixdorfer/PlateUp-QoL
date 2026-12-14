using System;
using System.Collections.Generic;
using System.Linq;
using PlateUpQoL.Core;
using PlateUpQoL.Core.Net;

namespace NetTests;

/// <summary>
/// Offline checks of <see cref="QolNet"/> with a fake host (the ECS system's queues) and a fake client view. Prints PASS / FAIL and
/// "TOTAL pass=N fail=M"; exit code = failures.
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

	/// <summary>What QolNetHost does: inbox → Dispatch on update, broadcasts collected for the view.</summary>
	private sealed class FakeHost : IQolNetHost
	{
		public readonly Queue<QolNetMessage> Inbox = new Queue<QolNetMessage>();

		public readonly List<QolNetMessage> Broadcast = new List<QolNetMessage>();

		public void Receive(QolNetMessage msg) => Inbox.Enqueue(msg);

		public void QueueBroadcast(QolNetMessage msg) => Broadcast.Add(msg);

		public void Update()
		{
			while (Inbox.Count > 0)
			{
				QolNet.Dispatch(Inbox.Dequeue());
			}
		}
	}

	private static float _now;

	public static int Main()
	{
		QolNet.Clock = () => _now;
		QolNet.LogException = ex => Console.WriteLine("INFO handler exception: " + ex.Message);
		Offline();
		HostLoopback();
		ClientQueues();
		ClientToHostToClient();
		Gating();
		Timeouts();
		Json();
		Topics();
		Console.WriteLine("TOTAL pass=" + _pass + " fail=" + _fail);
		return _fail;
	}

	private static void Reset()
	{
		QolNet.Host = null;
		QolNet.ViewConnected = () => false;
		QolNet.GateOpen = QolGate.IsOpen;
		QolNet.ClearQueues();
		foreach (string op in new[] { "t.echo", "t.notify", "t.throw", "t.late", "sushi.apply", "t.core" })
		{
			QolNet.UnregisterHandler(op);
		}
	}

	private static void Offline()
	{
		Reset();
		Check("offline: not connected, not authority", !QolNet.Connected && !QolNet.IsAuthority);
		Check("offline: Send / Notify refuse", QolNet.Send("t.echo", "x") == null && !QolNet.Notify("t.echo", "x") && QolNet.PendingCount == 0);
		QolNet.Push("t.topic", "x");
		Check("offline: Push is a no-op", true);
		QolNet.ViewConnected = () => throw new InvalidOperationException("view gone");
		Check("offline: a throwing view probe = not connected", !QolNet.Connected);
	}

	private static void HostLoopback()
	{
		Reset();
		FakeHost host = new FakeHost();
		QolNet.Host = host;
		QolNet.RegisterHandler(ModuleIds.Builder, "t.echo", r => r.Reply(true, "echo:" + r.Payload + ":" + r.IsLocal));
		QolNetMessage reply = null;
		string id = QolNet.Send("t.echo", "hi", m => reply = m);
		Check("host: Send returns an id and queues for the update", id != null && id.StartsWith(QolNet.LocalSender + ":", StringComparison.Ordinal) && host.Inbox.Count == 1 && reply == null && QolNet.PendingCount == 1);
		host.Update();
		Check("host: own request answered in-process, no broadcast", reply != null && reply.Ok && reply.Payload == "echo:hi:True" && host.Broadcast.Count == 0 && QolNet.PendingCount == 0);
		List<string> got = new List<string>();
		Action<string> listener = got.Add;
		QolNet.Subscribe(ModuleIds.Builder, "t.topic", listener);
		QolNet.Subscribe(ModuleIds.Builder, "t.topic", listener);
		QolNet.Push("t.topic", "p1");
		Check("host: Push delivered locally once + broadcast", got.SequenceEqual(new[] { "p1" }) && host.Broadcast.Count == 1 && host.Broadcast[0].Kind == QolNetMessage.PushKind);
		Check("host: Unsubscribe", QolNet.Unsubscribe("t.topic", listener) && !QolNet.Unsubscribe("t.topic", listener));
		QolNetMessage unknown = null;
		QolNet.Send("t.nothing", "", m => unknown = m);
		host.Update();
		Check("host: unknown op → error reply", unknown != null && !unknown.Ok && unknown.Error.Contains("Unknown request"));
		QolNet.RegisterHandler(ModuleIds.Builder, "t.throw", r => throw new InvalidOperationException("boom"));
		QolNetMessage thrown = null;
		QolNet.Send("t.throw", "", m => thrown = m);
		host.Update();
		Check("host: handler exception → error reply", thrown != null && !thrown.Ok && thrown.Error == "boom");
		string note = null;
		bool replied = true;
		QolNet.RegisterHandler(ModuleIds.Builder, "t.notify", r =>
		{
			note = r.Payload;
			r.Reply(true);
			replied = r.Replied;
		});
		Check("host: Notify dispatched, never replied", QolNet.Notify("t.notify", "n1", "k") && host.Inbox.Count == 1);
		host.Update();
		Check("host: notification ran without reply", note == "n1" && !replied && QolNet.PendingCount == 0 && host.Broadcast.Count == 1);
		Check("host: handler module recorded", QolNet.HandlerModule("t.notify") == ModuleIds.Builder && QolNet.HasHandler("t.echo"));
		bool threw = false;
		try
		{
			QolNet.RegisterHandler("core", "", r => { });
		}
		catch (ArgumentException)
		{
			threw = true;
		}
		Check("host: empty op refused", threw);
	}

	private static void ClientQueues()
	{
		Reset();
		QolNet.ViewConnected = () => true;
		Check("client: connected through the view, not authority", QolNet.Connected && !QolNet.IsAuthority);
		Check("client: notifications coalesce per key", QolNet.Notify("t.ptr", "a1", "a") && QolNet.Notify("t.ptr", "b1", "b") && QolNet.Notify("t.ptr", "a2", "a"));
		string id = QolNet.Send("t.echo", "r1");
		QolNetBatch batch = QolNet.TakeOutgoing(32);
		Check("client: batch = latest per key (first-queued order), then requests", batch != null && batch.Items.Select(m => m.Payload).SequenceEqual(new[] { "a2", "b1", "r1" }) && batch.Items[2].Id == id && string.IsNullOrEmpty(batch.Items[0].Id), batch == null ? "null" : string.Join(",", batch.Items.Select(m => m.Payload)));
		Check("client: drained", QolNet.TakeOutgoing(32) == null);
		for (int i = 0; i < QolNet.MaxCoalesced; i++)
		{
			QolNet.Notify("t.ptr", "x", "k" + i);
		}
		Check("client: coalescing table bounded", !QolNet.Notify("t.ptr", "x", "one-more") && QolNet.Notify("t.ptr", "y", "k0"));
		QolNet.ClearQueues();
		int ok = 0;
		for (int i = 0; i < QolNet.MaxOutbox + 5; i++)
		{
			if (QolNet.Send("t.echo", "x") != null)
			{
				ok++;
			}
		}
		Check("client: outbox bounded, refused requests leave no pending entry", ok == QolNet.MaxOutbox && QolNet.PendingCount == QolNet.MaxOutbox);
		QolNetBatch small = QolNet.TakeOutgoing(10);
		Check("client: batch size limit", small.Items.Count == 10);
		QolNet.ClearQueues();
	}

	private static void ClientToHostToClient()
	{
		// One process plays both ends: the client's batch goes through the JSON wire into the host's Dispatch, the host's broadcast
		// batch comes back through DeliverBatch (the client must take the reply addressed to its sender id).
		Reset();
		QolNet.ViewConnected = () => true;
		QolNetMessage reply = null;
		QolNet.Send("t.echo", "wire \"q\" 中", m => reply = m);
		string wire = QolNet.TakeOutgoing(32).ToJson();
		FakeHost host = new FakeHost();
		QolNet.Host = host;
		QolNet.RegisterHandler(ModuleIds.Builder, "t.echo", r => r.Reply(true, r.Payload + "!"));
		foreach (QolNetMessage m in QolNetBatch.Parse(wire).Items)
		{
			host.Receive(m);
		}
		// The request now looks remote to the host: make it so (the sender id is this process); the reply is both delivered
		// locally (pending entry) and broadcast. Use a foreign sender to exercise the broadcast path.
		QolNetMessage foreign = new QolNetMessage { Kind = QolNetMessage.Request, Id = "other:1", Op = "t.echo", Payload = "far", Sender = "other" };
		host.Receive(foreign);
		host.Update();
		Check("wire: own request answered", reply != null && reply.Ok && reply.Payload == "wire \"q\" 中!");
		Check("wire: foreign request's reply is broadcast", host.Broadcast.Count == 1 && host.Broadcast[0].Kind == QolNetMessage.ReplyKind && host.Broadcast[0].Sender == "other" && host.Broadcast[0].Payload == "far!");
		// Client side of a host broadcast: a push and a reply for someone else.
		QolNet.Host = null;
		List<string> pushes = new List<string>();
		QolNet.Subscribe("core", "t.state", pushes.Add);
		QolNetBatch b = new QolNetBatch();
		b.Items.Add(new QolNetMessage { Kind = QolNetMessage.PushKind, Op = "t.state", Payload = "s1", Sender = "host" });
		b.Items.AddRange(host.Broadcast);
		QolNet.DeliverBatch(b.ToJson());
		Check("wire: client receives pushes, ignores others' replies", pushes.SequenceEqual(new[] { "s1" }));
		QolNet.Host = host;
		QolNet.DeliverBatch(b.ToJson());
		Check("wire: the host ignores echoed pushes (already delivered locally)", pushes.Count == 1);
		QolNet.Unsubscribe("t.state", pushes.Add);
		QolNet.DeliverBatch("not json");
		QolNet.DeliverBatch("{\"V\":\"fb1\",\"Items\":[]}");
		Check("wire: garbage / old version ignored", QolNetBatch.Parse("{\"V\":\"fb1\",\"Items\":[]}") == null && QolNetBatch.Parse("[1]") == null && QolNetBatch.Parse("{\"V\":\"qn1\"") == null);
	}

	private static void Gating()
	{
		Reset();
		FakeHost host = new FakeHost();
		QolNet.Host = host;
		int runs = 0;
		QolNet.RegisterHandler(ModuleIds.Sushi, "sushi.apply", r =>
		{
			runs++;
			r.Reply(true);
		});
		QolNet.RegisterHandler("core", "t.core", r => r.Reply(true));
		List<string> heard = new List<string>();
		QolNet.Subscribe(ModuleIds.Sushi, "sushi.phase", heard.Add);
		List<string> coreHeard = new List<string>();
		QolNet.Subscribe(null, "sushi.phase", coreHeard.Add);
		QolGate.Set(ModuleIds.Sushi, false);
		QolNetMessage off = null;
		QolNet.Send("sushi.apply", "x", m => off = m);
		QolNet.Notify("sushi.apply", "n");
		QolNetMessage core = null;
		QolNet.Send("t.core", "", m => core = m);
		host.Update();
		QolNet.Push("sushi.phase", "p-off");
		Check("gate: closed module refuses requests (\"module off\"), drops notifications", off != null && !off.Ok && off.Error == QolNet.ModuleOffError && runs == 0);
		Check("gate: closed module hears no pushes; core listener does", heard.Count == 0 && coreHeard.SequenceEqual(new[] { "p-off" }));
		Check("gate: core ops unaffected", core != null && core.Ok);
		QolGate.Set(ModuleIds.Sushi, true);
		QolNetMessage on = null;
		QolNet.Send("sushi.apply", "x", m => on = m);
		host.Update();
		QolNet.Push("sushi.phase", "p-on");
		Check("gate: open again (hot) → runs and hears", on != null && on.Ok && runs == 1 && heard.SequenceEqual(new[] { "p-on" }));
		QolNet.GateOpen = _ => throw new Exception("gate probe failed");
		QolNetMessage robust = null;
		QolNet.Send("sushi.apply", "x", m => robust = m);
		host.Update();
		Check("gate: a failing gate probe counts as open", robust != null && robust.Ok);
		QolNet.GateOpen = QolGate.IsOpen;
		QolNet.Unsubscribe("sushi.phase", heard.Add);
		QolNet.Unsubscribe("sushi.phase", coreHeard.Add);
	}

	private static void Timeouts()
	{
		Reset();
		QolNet.ViewConnected = () => true;
		_now = 100f;
		QolNetMessage got = null;
		QolNet.Send("t.late", "", m => got = m);
		_now = 100f + QolNet.ReplyTimeout - 0.5f;
		QolNet.Tick();
		Check("timeout: not before " + QolNet.ReplyTimeout + " s", got == null && QolNet.PendingCount == 1);
		_now = 100f + QolNet.ReplyTimeout + 0.5f;
		QolNet.Tick();
		Check("timeout: reply Ok=false \"timeout\", entry gone", got != null && !got.Ok && got.Error == "timeout" && QolNet.PendingCount == 0);
		QolNet.ClearQueues();
	}

	private static void Json()
	{
		QolNetBatch batch = new QolNetBatch();
		batch.Items.Add(new QolNetMessage { Kind = QolNetMessage.Request, Id = "a:1", Op = "x.y", Payload = "E,0,0,1;F \"q\\ 中\n\r\t\u0001", Sender = "a", Ok = true, Error = null });
		batch.Items.Add(new QolNetMessage { Kind = QolNetMessage.ReplyKind, Id = "", Op = "", Payload = "", Sender = "", Ok = false, Error = "e" });
		QolNetBatch back = QolNetBatch.Parse(batch.ToJson());
		Check("json: round trip (escapes, unicode, control chars, null, bools)", back != null && back.Items.Count == 2 && back.Items[0].Payload == batch.Items[0].Payload && back.Items[0].Ok && back.Items[0].Error == null && back.Items[1].Error == "e" && !back.Items[1].Ok && back.V == QolNetBatch.Version);
		Check("json: wire version qn1", batch.ToJson().StartsWith("{\"V\":\"qn1\"", StringComparison.Ordinal));
	}

	private static void Topics()
	{
		List<string> names = QolNetTopics.Reserved.Select(t => t.Topic).ToList();
		// Lower bound: the names design §1 reserves; a later WP may reserve more.
		Check("topics: every name design §1 reserves", new[] { "ping.open", "conv.set", "orders.hud", "takeout.state", "sushi.track", "sushi.phase", "sushi.carriers", "sushi.apply", "ys.prices", "buffet.plates" }.All(names.Contains), string.Join(",", names));
		Check("topics: unique + well formed", names.Distinct().Count() == names.Count && names.All(QolNetTopics.IsWellFormed));
		Check("topics: owners are module ids or core", QolNetTopics.Reserved.All(t => t.Module == "core" || ModuleIds.Find(t.Module) != null) && QolNetTopics.ModuleOf("sushi.apply") == ModuleIds.Sushi && QolNetTopics.ModuleOf("ys.prices") == ModuleIds.Extras && QolNetTopics.ModuleOf("buffet.plates") == ModuleIds.Buffet && QolNetTopics.ModuleOf("nope") == null);
		Check("topics: naming check", QolNetTopics.IsWellFormed(QolNetTopics.Make("conv", "set")) && QolNetTopics.IsWellFormed("sushi.track.v2") && !QolNetTopics.IsWellFormed("Sushi.track") && !QolNetTopics.IsWellFormed("sushi") && !QolNetTopics.IsWellFormed("sushi..x") && !QolNetTopics.IsWellFormed("sushi.tr-ack") && !QolNetTopics.IsWellFormed("1x.y"));
		Check("channel: Core net id in the table", QolChannels.IsOurs(QolChannels.Net) && QolChannels.All.Any(c => c.Module == QolChannels.NetModule && c.Key == QolChannels.NetKey));
	}
}
