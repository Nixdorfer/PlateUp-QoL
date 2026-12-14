// Builder code keeps its old names for the moved channel types (batch 3 WP01: NetChannel → Core QolNet).
global using NetMessage = PlateUpQoL.Core.Net.QolNetMessage;
global using NetRequest = PlateUpQoL.Core.Net.QolNetRequest;
global using NetBatch = PlateUpQoL.Core.Net.QolNetBatch;
using System;
using PlateUpQoL.Core;
using PlateUpQoL.Core.Net;

namespace PlateUpQoL.Builder;

/// <summary>
/// Thin Builder wrapper of the Core channel <see cref="QolNet"/> (moved to Core in batch 3, WP01). Every handler / listener
/// registered here belongs to the Builder module: while Builder is switched off its requests are refused and its pushes are not
/// delivered (as before, when the whole channel was a Builder system). Op names are unchanged.
/// </summary>
public static class NetChannel
{
	public const float ReplyTimeout = QolNet.ReplyTimeout;

	/// <summary>Random per process; identifies this game instance as the sender of requests.</summary>
	public static string LocalSender => QolNet.LocalSender;

	/// <summary>True when this game instance runs the simulation (host or single player).</summary>
	public static bool IsAuthority => QolNet.IsAuthority;

	/// <summary>True when requests can be delivered (authority, or the host's channel view exists).</summary>
	public static bool Connected => QolNet.Connected;

	public static void InstallAssemblyResolve() => AssemblyResolve.Install();

	/// <summary>Registers a host-side Builder handler. Handlers run on the host's main thread inside ECS update.</summary>
	public static void RegisterHandler(string op, Action<NetRequest> handler) => QolNet.RegisterHandler(ModuleIds.Builder, op, handler);

	/// <summary>Listens to host pushes on a topic (called on every player, including the host).</summary>
	public static void Subscribe(string topic, Action<string> listener) => QolNet.Subscribe(ModuleIds.Builder, topic, listener);

	/// <summary>Sends a request to the host. Returns the request id, or null if the channel is down.</summary>
	public static string Send(string op, string payload, Action<NetMessage> onReply = null) => QolNet.Send(op, payload, onReply);

	/// <summary>Fire-and-forget request, coalesced per key (see <see cref="QolNet.Notify"/>).</summary>
	public static bool Notify(string op, string payload, string coalesceKey = null) => QolNet.Notify(op, payload, coalesceKey);

	/// <summary>Host only: broadcasts a message on a topic to every player (delivered locally at once).</summary>
	public static void Push(string topic, string payload) => QolNet.Push(topic, payload);

	/// <summary>Expires requests that never got an answer (the Core host ticks it every frame as well).</summary>
	public static void Tick() => QolNetTransport.Tick();

	/// <summary>In-game self-test: notifications are coalesced per key, carry no id and get no reply.</summary>
	public static void RunNotifyTests()
	{
		QolNet.Coalesced.Clear();
		QolNet.CoalescedOrder.Clear();
		try
		{
			NetMessage Make(string payload) => new NetMessage { Kind = NetMessage.Request, Id = "", Op = "test.notify", Payload = payload, Sender = QolNet.LocalSender };
			QolNet.QueueNotification(Make("a1"), "a");
			QolNet.QueueNotification(Make("b1"), "b");
			QolNet.QueueNotification(Make("a2"), "a");
			NetBatch batch = QolNet.TakeOutgoing(32);
			if (batch == null || batch.Items.Count != 2 || batch.Items[0].Payload != "a2" || batch.Items[1].Payload != "b1")
			{
				throw new Exception("Notifications not coalesced: " + (batch == null ? "null" : string.Join(",", batch.Items.ConvertAll(m => m.Payload))));
			}
			if (QolNet.TakeOutgoing(32) != null)
			{
				throw new Exception("Notification queue not drained");
			}
			NetBatch back = NetBatch.Parse(batch.ToJson());
			if (back == null || !string.IsNullOrEmpty(back.Items[0].Id) || back.Items[0].Payload != "a2")
			{
				throw new Exception("Notification JSON roundtrip");
			}
			string got = null;
			bool replied = false;
			RegisterHandler("test.notify", r =>
			{
				got = r.Payload;
				r.Reply(ok: true);
				replied = r.Replied;
			});
			QolNet.Dispatch(back.Items[0]);
			QolNet.UnregisterHandler("test.notify");
			if (got != "a2" || replied)
			{
				throw new Exception("Notification not dispatched or replied to");
			}
			QolNet.Dispatch(Make("unknown-op-is-silent"));
		}
		finally
		{
			QolNet.Coalesced.Clear();
			QolNet.CoalescedOrder.Clear();
			QolNet.UnregisterHandler("test.notify");
		}
	}

	/// <summary>In-game self-test: carrier types survive the game's MessagePack serializer with the Core HandleType.</summary>
	public static void RunTests() => QolNetTransport.RunCarrierTests();
}
