using System;
using System.Collections.Generic;
using System.Text;

namespace PlateUpQoL.Core.Net;

/// <summary>
/// The request / push channel of every module (batch 3 contract, WP01; moved from Builder's NetChannel, which stays as a thin
/// wrapper). Pure C# (no Unity, no game types): the offline tests (tests/Core/NetTests) run all of it; the transport lives in
/// <see cref="QolNetHost"/> / <see cref="QolNetView"/> (Core/Net/QolNetTransport.cs).
/// <list type="bullet">
/// <item>Any player calls <see cref="Send"/> (request + reply) or <see cref="Notify"/> (fire-and-forget, coalesced per key); the host
/// runs the handler registered for the op inside its ECS update and answers with <see cref="QolNetRequest.Reply"/>.</item>
/// <item>The host broadcasts with <see cref="Push"/>; every player (host included) listens with <see cref="Subscribe"/>.</item>
/// <item>Every handler / listener belongs to a module: while that module's <see cref="QolGate"/> is closed its requests are refused
/// ("module off") or dropped (notifications) and its pushes are not delivered, so a switched-off module stays vanilla
/// (decision 7). Module "core" (or null) is never switched off.</item>
/// <item>Topic / op names: <c>&lt;module tag&gt;.&lt;op&gt;</c> (lower-case tag, dot, op), see <see cref="QolNetTopics"/>.</item>
/// </list>
/// All players need the same mod version.
/// </summary>
public static class QolNet
{
	public const float ReplyTimeout = 15f;

	/// <summary>Most requests a client keeps queued (beyond = refused, Send returns null).</summary>
	public const int MaxOutbox = 256;

	/// <summary>Most distinct coalescing keys waiting at once.</summary>
	public const int MaxCoalesced = 64;

	/// <summary>Reply error of a request whose module is switched off on the host.</summary>
	public const string ModuleOffError = "module off";

	/// <summary>Random per process; identifies this game instance as the sender of requests.</summary>
	public static readonly string LocalSender = Guid.NewGuid().ToString("N").Substring(0, 12);

	// ---------------------------------------------------------------- runtime hooks (QolNetTransport sets them; tests fake them)

	/// <summary>Seconds clock for reply timeouts (runtime: Time.realtimeSinceStartup).</summary>
	public static Func<float> Clock = () => 0f;

	/// <summary>The host end while this game simulates (host or single player), else null.</summary>
	public static IQolNetHost Host;

	/// <summary>True when this machine's channel view exists (a client can send).</summary>
	public static Func<bool> ViewConnected = () => false;

	/// <summary>Module gate (runtime and tests: <see cref="QolGate.IsOpen"/>).</summary>
	public static Func<string, bool> GateOpen = QolGate.IsOpen;

	/// <summary>Handler / listener exceptions (runtime: Debug.LogException).</summary>
	public static Action<Exception> LogException = _ => { };

	private sealed class Handler
	{
		public string Module;

		public Action<QolNetRequest> Run;
	}

	private sealed class Listener
	{
		public string Module;

		public Action<string> Run;
	}

	private static readonly Dictionary<string, Handler> Handlers = new Dictionary<string, Handler>(StringComparer.Ordinal);

	private static readonly Dictionary<string, List<Listener>> Subscribers = new Dictionary<string, List<Listener>>(StringComparer.Ordinal);

	private static readonly Dictionary<string, (Action<QolNetMessage> callback, float sent)> Pending = new Dictionary<string, (Action<QolNetMessage>, float)>(StringComparer.Ordinal);

	internal static readonly Queue<QolNetMessage> Outbox = new Queue<QolNetMessage>();

	/// <summary>Latest fire-and-forget notification per coalescing key (see <see cref="Notify"/>).</summary>
	internal static readonly Dictionary<string, QolNetMessage> Coalesced = new Dictionary<string, QolNetMessage>(StringComparer.Ordinal);

	internal static readonly List<string> CoalescedOrder = new List<string>();

	private static int _counter;

	/// <summary>True when this game instance runs the simulation (host or single player).</summary>
	public static bool IsAuthority => Host != null;

	/// <summary>True when requests can be delivered (authority, or the host's channel view exists here).</summary>
	public static bool Connected => IsAuthority || SafeViewConnected();

	private static bool SafeViewConnected()
	{
		try
		{
			return ViewConnected();
		}
		catch (Exception)
		{
			return false;
		}
	}

	private static bool Open(string module)
	{
		if (module == null || module == "core")
		{
			return true;
		}
		try
		{
			return GateOpen(module);
		}
		catch (Exception)
		{
			return true;
		}
	}

	// ---------------------------------------------------------------- registration

	/// <summary>Registers the host-side handler of <paramref name="op"/> for <paramref name="module"/> (replaces an older one). Runs on the host's main thread inside ECS update.</summary>
	public static void RegisterHandler(string module, string op, Action<QolNetRequest> handler)
	{
		if (string.IsNullOrEmpty(op) || handler == null)
		{
			throw new ArgumentException("op and handler are required");
		}
		Handlers[op] = new Handler { Module = module, Run = handler };
	}

	public static bool UnregisterHandler(string op) => op != null && Handlers.Remove(op);

	public static bool HasHandler(string op) => op != null && Handlers.ContainsKey(op);

	/// <summary>Module of the handler of <paramref name="op"/>, or null.</summary>
	public static string HandlerModule(string op) => op != null && Handlers.TryGetValue(op, out Handler h) ? h.Module : null;

	/// <summary>Listens to host pushes on a topic (called on every player, including the host). The same delegate is added once.</summary>
	public static void Subscribe(string module, string topic, Action<string> listener)
	{
		if (string.IsNullOrEmpty(topic) || listener == null)
		{
			throw new ArgumentException("topic and listener are required");
		}
		if (!Subscribers.TryGetValue(topic, out List<Listener> list))
		{
			list = new List<Listener>();
			Subscribers[topic] = list;
		}
		foreach (Listener l in list)
		{
			if (l.Run == listener)
			{
				return;
			}
		}
		list.Add(new Listener { Module = module, Run = listener });
	}

	public static bool Unsubscribe(string topic, Action<string> listener)
	{
		if (topic == null || !Subscribers.TryGetValue(topic, out List<Listener> list))
		{
			return false;
		}
		return list.RemoveAll(l => l.Run == listener) > 0;
	}

	// ---------------------------------------------------------------- sending

	/// <summary>Sends a request to the host. Returns the request id, or null if the channel is down / the queue is full.</summary>
	public static string Send(string op, string payload, Action<QolNetMessage> onReply = null)
	{
		if (!Connected)
		{
			return null;
		}
		QolNetMessage msg = new QolNetMessage
		{
			Kind = QolNetMessage.Request,
			Id = LocalSender + ":" + (++_counter).ToString(System.Globalization.CultureInfo.InvariantCulture),
			Op = op,
			Payload = payload ?? "",
			Sender = LocalSender
		};
		if (IsAuthority)
		{
			Pending[msg.Id] = (onReply, Clock());
			Host.Receive(msg);
			return msg.Id;
		}
		if (Outbox.Count >= MaxOutbox)
		{
			return null;
		}
		Pending[msg.Id] = (onReply, Clock());
		Outbox.Enqueue(msg);
		return msg.Id;
	}

	/// <summary>
	/// Fire-and-forget request: no reply, no pending entry, no timeout. Messages with the same <paramref name="coalesceKey"/> that
	/// have not left yet are replaced by the newest one, so high-rate state (e.g. a player's pointer) never floods the channel.
	/// Handlers must not reply. Returns false when the channel is down.
	/// </summary>
	public static bool Notify(string op, string payload, string coalesceKey = null)
	{
		if (!Connected)
		{
			return false;
		}
		QolNetMessage msg = new QolNetMessage
		{
			Kind = QolNetMessage.Request,
			Id = "",
			Op = op,
			Payload = payload ?? "",
			Sender = LocalSender
		};
		if (IsAuthority)
		{
			Host.Receive(msg);
			return true;
		}
		return QueueNotification(msg, coalesceKey);
	}

	internal static bool QueueNotification(QolNetMessage msg, string coalesceKey)
	{
		string key = msg.Op + "|" + (coalesceKey ?? "");
		if (!Coalesced.ContainsKey(key))
		{
			if (CoalescedOrder.Count >= MaxCoalesced)
			{
				return false;
			}
			CoalescedOrder.Add(key);
		}
		Coalesced[key] = msg;
		return true;
	}

	/// <summary>Client: takes queued notifications (first) and requests for one outgoing batch, or null when nothing waits.</summary>
	public static QolNetBatch TakeOutgoing(int max)
	{
		if (Outbox.Count == 0 && CoalescedOrder.Count == 0)
		{
			return null;
		}
		QolNetBatch batch = new QolNetBatch();
		while (CoalescedOrder.Count > 0 && batch.Items.Count < max)
		{
			string key = CoalescedOrder[0];
			CoalescedOrder.RemoveAt(0);
			if (Coalesced.TryGetValue(key, out QolNetMessage m))
			{
				Coalesced.Remove(key);
				batch.Items.Add(m);
			}
		}
		while (Outbox.Count > 0 && batch.Items.Count < max)
		{
			batch.Items.Add(Outbox.Dequeue());
		}
		return batch;
	}

	/// <summary>Host only: broadcasts a message on a topic to every player (delivered locally at once). No-op on a client.</summary>
	public static void Push(string topic, string payload)
	{
		if (!IsAuthority)
		{
			return;
		}
		QolNetMessage msg = new QolNetMessage
		{
			Kind = QolNetMessage.PushKind,
			Op = topic,
			Payload = payload ?? "",
			Sender = LocalSender
		};
		DeliverPush(msg);
		Host.QueueBroadcast(msg);
	}

	// ---------------------------------------------------------------- receiving

	/// <summary>Host: runs the handler of one request / notification (the host system calls this inside its update).</summary>
	public static void Dispatch(QolNetMessage req)
	{
		QolNetRequest request = new QolNetRequest(req);
		bool notification = request.IsNotification;
		if (!Handlers.TryGetValue(req.Op ?? "", out Handler handler))
		{
			if (!notification)
			{
				request.Reply(ok: false, null, "Unknown request: " + req.Op);
			}
			return;
		}
		if (!Open(handler.Module))
		{
			if (!notification)
			{
				request.Reply(ok: false, null, ModuleOffError);
			}
			return;
		}
		try
		{
			handler.Run(request);
		}
		catch (Exception ex)
		{
			LogException(ex);
			if (!request.Replied && !notification)
			{
				request.Reply(ok: false, null, ex.Message);
			}
		}
	}

	internal static void DeliverReply(QolNetMessage reply)
	{
		if (reply.Sender != LocalSender || !Pending.TryGetValue(reply.Id ?? "", out (Action<QolNetMessage> callback, float sent) p))
		{
			return;
		}
		Pending.Remove(reply.Id);
		try
		{
			p.callback?.Invoke(reply);
		}
		catch (Exception ex)
		{
			LogException(ex);
		}
	}

	private static void DeliverPush(QolNetMessage push)
	{
		if (!Subscribers.TryGetValue(push.Op ?? "", out List<Listener> list))
		{
			return;
		}
		foreach (Listener listener in list.ToArray())
		{
			if (!Open(listener.Module))
			{
				continue;
			}
			try
			{
				listener.Run(push.Payload);
			}
			catch (Exception ex)
			{
				LogException(ex);
			}
		}
	}

	/// <summary>Every player: a batch the host broadcast (replies for this sender, pushes on a client).</summary>
	public static void DeliverBatch(string json)
	{
		QolNetBatch batch = QolNetBatch.Parse(json);
		if (batch == null)
		{
			return;
		}
		foreach (QolNetMessage m in batch.Items)
		{
			if (m.Kind == QolNetMessage.ReplyKind)
			{
				DeliverReply(m);
			}
			else if (m.Kind == QolNetMessage.PushKind && !IsAuthority)
			{
				DeliverPush(m);
			}
		}
	}

	/// <summary>Requests still waiting for an answer (diagnostics / tests).</summary>
	public static int PendingCount => Pending.Count;

	/// <summary>Expires requests that never got an answer (reply Ok=false, Error "timeout"). Call once per frame.</summary>
	public static void Tick()
	{
		if (Pending.Count == 0)
		{
			return;
		}
		float now = Clock();
		List<string> expired = null;
		foreach (KeyValuePair<string, (Action<QolNetMessage> callback, float sent)> p in Pending)
		{
			if (now - p.Value.sent > ReplyTimeout)
			{
				(expired ?? (expired = new List<string>())).Add(p.Key);
			}
		}
		if (expired == null)
		{
			return;
		}
		foreach (string id in expired)
		{
			DeliverReply(new QolNetMessage
			{
				Kind = QolNetMessage.ReplyKind,
				Id = id,
				Sender = LocalSender,
				Ok = false,
				Error = "timeout"
			});
		}
	}

	/// <summary>Drops every queued / pending message (leaving a game; tests).</summary>
	public static void ClearQueues()
	{
		Outbox.Clear();
		Coalesced.Clear();
		CoalescedOrder.Clear();
		Pending.Clear();
	}
}

/// <summary>Host end of the channel as <see cref="QolNet"/> sees it (the ECS system, or a fake in the tests).</summary>
public interface IQolNetHost
{
	/// <summary>Queues a request / notification for <see cref="QolNet.Dispatch"/> in the host's next update.</summary>
	void Receive(QolNetMessage msg);

	/// <summary>Queues a reply / push for every player.</summary>
	void QueueBroadcast(QolNetMessage msg);
}

/// <summary>
/// Reserved topic / op names of batch 3 (design §1 "网络通道"). Naming: <c>&lt;tag&gt;.&lt;op&gt;</c>, tag = lower-case module tag,
/// op = camelCase. Each reserved name is owned by one module (its handlers / listeners register with that module).
/// </summary>
public static class QolNetTopics
{
	/// <summary>Host → everyone: a player pinged (L) something a module opens a window for {player, tile, kind, state} (WP10).</summary>
	public const string PingOpen = "ping.open";

	/// <summary>Client → host: set a conveyor's filter or direction {tile, filter | in, out} (WP12).</summary>
	public const string ConvSet = "conv.set";

	/// <summary>Host → everyone: the order HUD entries (WP13).</summary>
	public const string OrdersHud = "orders.hud";

	/// <summary>Host → everyone: takeout shelves / orders (WP15).</summary>
	public const string TakeoutState = "takeout.state";

	/// <summary>Host → everyone: sushi track while editing (WP14 / WP16).</summary>
	public const string SushiTrack = "sushi.track";

	/// <summary>Host → everyone: loop phases, 2 Hz (WP16).</summary>
	public const string SushiPhase = "sushi.phase";

	/// <summary>Reserved, unused: a plate view finds its loop / slot from its rest position and the pushed track (WP16 decision).</summary>
	public const string SushiCarriers = "sushi.carriers";

	/// <summary>Client → host: apply a track edit (WP16).</summary>
	public const string SushiApply = "sushi.apply";

	/// <summary>Client → host: the restaurant as the belt rules see it + coins, for a client's belt editor (WP16).</summary>
	public const string SushiSite = "sushi.site";

	/// <summary>Host → everyone: yard sale price table (WP05).</summary>
	public const string YsPrices = "ys.prices";

	/// <summary>Host → everyone: view ids of customers holding a plate (WP18, design §K.2 R7).</summary>
	public const string BuffetPlates = "buffet.plates";

	/// <summary>(topic, owning module id). Ping is Core (routing; each handler module checks its own gate), the HUD is Core-gated (WP13).</summary>
	public static readonly IReadOnlyList<(string Topic, string Module)> Reserved = new (string, string)[]
	{
		(PingOpen, "core"),
		(ConvSet, ModuleIds.Conveyors),
		(OrdersHud, "core"),
		(TakeoutState, ModuleIds.Takeout),
		(SushiTrack, ModuleIds.Sushi),
		(SushiPhase, ModuleIds.Sushi),
		(SushiCarriers, ModuleIds.Sushi),
		(SushiApply, ModuleIds.Sushi),
		(SushiSite, ModuleIds.Sushi),
		(YsPrices, ModuleIds.Extras),
		(BuffetPlates, ModuleIds.Buffet)
	};

	/// <summary>Builds "tag.op".</summary>
	public static string Make(string tag, string op) => tag + "." + op;

	/// <summary>True for "tag.op[.more]": tag = [a-z][a-z0-9]*, every part non-empty and [A-Za-z0-9].</summary>
	public static bool IsWellFormed(string topic)
	{
		if (string.IsNullOrEmpty(topic))
		{
			return false;
		}
		string[] parts = topic.Split('.');
		if (parts.Length < 2)
		{
			return false;
		}
		for (int p = 0; p < parts.Length; p++)
		{
			string part = parts[p];
			if (part.Length == 0)
			{
				return false;
			}
			for (int i = 0; i < part.Length; i++)
			{
				char c = part[i];
				bool lower = c >= 'a' && c <= 'z';
				bool digit = c >= '0' && c <= '9';
				bool upper = c >= 'A' && c <= 'Z';
				if (p == 0 ? !(lower || (digit && i > 0)) : !(lower || digit || upper))
				{
					return false;
				}
			}
		}
		return true;
	}

	/// <summary>Owning module of a reserved topic, or null.</summary>
	public static string ModuleOf(string topic)
	{
		foreach ((string t, string m) in Reserved)
		{
			if (t == topic)
			{
				return m;
			}
		}
		return null;
	}
}

[Serializable]
public class QolNetMessage
{
	public const string Request = "req";

	public const string ReplyKind = "rep";

	public const string PushKind = "push";

	public string Kind;

	public string Id;

	public string Op;

	public string Payload;

	public string Sender;

	public bool Ok;

	public string Error;
}

/// <summary>One transport frame: several messages as JSON (hand-written: Unity's JsonUtility drops nested lists of types from a runtime-loaded mod assembly).</summary>
[Serializable]
public class QolNetBatch
{
	/// <summary>Wire version ("fb1" was Builder's NetChannel; a client of the old version ignores "qn1" and vice versa).</summary>
	public const string Version = "qn1";

	public string V = Version;

	public List<QolNetMessage> Items = new List<QolNetMessage>();

	public string ToJson()
	{
		StringBuilder sb = new StringBuilder(256);
		sb.Append("{\"V\":");
		Json.Str(sb, V);
		sb.Append(",\"Items\":[");
		for (int i = 0; i < Items.Count; i++)
		{
			QolNetMessage m = Items[i];
			if (i > 0)
			{
				sb.Append(',');
			}
			sb.Append("{\"Kind\":");
			Json.Str(sb, m.Kind);
			sb.Append(",\"Id\":");
			Json.Str(sb, m.Id);
			sb.Append(",\"Op\":");
			Json.Str(sb, m.Op);
			sb.Append(",\"Payload\":");
			Json.Str(sb, m.Payload);
			sb.Append(",\"Sender\":");
			Json.Str(sb, m.Sender);
			sb.Append(",\"Ok\":").Append(m.Ok ? "true" : "false");
			sb.Append(",\"Error\":");
			Json.Str(sb, m.Error);
			sb.Append('}');
		}
		sb.Append("]}");
		return sb.ToString();
	}

	public static QolNetBatch Parse(string json)
	{
		if (string.IsNullOrEmpty(json) || json[0] != '{')
		{
			return null;
		}
		try
		{
			if (!(Json.Parse(json) is Dictionary<string, object> root) || !(root.TryGetValue("V", out object v) && v as string == Version) || !(root.TryGetValue("Items", out object items) && items is List<object> list))
			{
				return null;
			}
			QolNetBatch b = new QolNetBatch();
			foreach (object o in list)
			{
				if (o is Dictionary<string, object> d)
				{
					b.Items.Add(new QolNetMessage
					{
						Kind = Json.Get(d, "Kind"),
						Id = Json.Get(d, "Id"),
						Op = Json.Get(d, "Op"),
						Payload = Json.Get(d, "Payload"),
						Sender = Json.Get(d, "Sender"),
						Ok = d.TryGetValue("Ok", out object ok) && ok is bool flag && flag,
						Error = Json.Get(d, "Error")
					});
				}
			}
			return b;
		}
		catch (Exception)
		{
			return null;
		}
	}

	/// <summary>Minimal JSON writer / reader (objects, arrays, strings, booleans, null, numbers as text).</summary>
	private static class Json
	{
		public static void Str(StringBuilder sb, string s)
		{
			if (s == null)
			{
				sb.Append("null");
				return;
			}
			sb.Append('"');
			foreach (char c in s)
			{
				switch (c)
				{
				case '"':
					sb.Append("\\\"");
					break;
				case '\\':
					sb.Append("\\\\");
					break;
				case '\n':
					sb.Append("\\n");
					break;
				case '\r':
					sb.Append("\\r");
					break;
				case '\t':
					sb.Append("\\t");
					break;
				default:
					if (c < ' ')
					{
						sb.Append("\\u").Append(((int)c).ToString("x4"));
					}
					else
					{
						sb.Append(c);
					}
					break;
				}
			}
			sb.Append('"');
		}

		public static string Get(Dictionary<string, object> d, string key) => d.TryGetValue(key, out object v) ? v as string : null;

		public static object Parse(string json)
		{
			int i = 0;
			object v = Value(json, ref i);
			Skip(json, ref i);
			if (i != json.Length)
			{
				throw new FormatException("Trailing JSON");
			}
			return v;
		}

		private static void Skip(string s, ref int i)
		{
			while (i < s.Length && char.IsWhiteSpace(s[i]))
			{
				i++;
			}
		}

		private static object Value(string s, ref int i)
		{
			Skip(s, ref i);
			if (i >= s.Length)
			{
				throw new FormatException("Unexpected end");
			}
			char c = s[i];
			if (c == '{')
			{
				i++;
				Dictionary<string, object> d = new Dictionary<string, object>();
				Skip(s, ref i);
				if (i < s.Length && s[i] == '}')
				{
					i++;
					return d;
				}
				while (true)
				{
					Skip(s, ref i);
					string key = String(s, ref i);
					Skip(s, ref i);
					Expect(s, ref i, ':');
					d[key] = Value(s, ref i);
					Skip(s, ref i);
					if (i < s.Length && s[i] == ',')
					{
						i++;
						continue;
					}
					Expect(s, ref i, '}');
					return d;
				}
			}
			if (c == '[')
			{
				i++;
				List<object> l = new List<object>();
				Skip(s, ref i);
				if (i < s.Length && s[i] == ']')
				{
					i++;
					return l;
				}
				while (true)
				{
					l.Add(Value(s, ref i));
					Skip(s, ref i);
					if (i < s.Length && s[i] == ',')
					{
						i++;
						continue;
					}
					Expect(s, ref i, ']');
					return l;
				}
			}
			if (c == '"')
			{
				return String(s, ref i);
			}
			if (string.CompareOrdinal(s, i, "true", 0, 4) == 0)
			{
				i += 4;
				return true;
			}
			if (string.CompareOrdinal(s, i, "false", 0, 5) == 0)
			{
				i += 5;
				return false;
			}
			if (string.CompareOrdinal(s, i, "null", 0, 4) == 0)
			{
				i += 4;
				return null;
			}
			int start = i;
			while (i < s.Length && "+-.eE0123456789".IndexOf(s[i]) >= 0)
			{
				i++;
			}
			if (i == start)
			{
				throw new FormatException("Bad JSON value at " + i);
			}
			return s.Substring(start, i - start);
		}

		private static void Expect(string s, ref int i, char c)
		{
			if (i >= s.Length || s[i] != c)
			{
				throw new FormatException("Expected " + c + " at " + i);
			}
			i++;
		}

		private static string String(string s, ref int i)
		{
			Expect(s, ref i, '"');
			StringBuilder sb = new StringBuilder();
			while (true)
			{
				if (i >= s.Length)
				{
					throw new FormatException("Unterminated string");
				}
				char c = s[i++];
				if (c == '"')
				{
					return sb.ToString();
				}
				if (c != '\\')
				{
					sb.Append(c);
					continue;
				}
				char e = s[i++];
				switch (e)
				{
				case 'n':
					sb.Append('\n');
					break;
				case 'r':
					sb.Append('\r');
					break;
				case 't':
					sb.Append('\t');
					break;
				case 'b':
					sb.Append('\b');
					break;
				case 'f':
					sb.Append('\f');
					break;
				case 'u':
					sb.Append((char)Convert.ToInt32(s.Substring(i, 4), 16));
					i += 4;
					break;
				default:
					sb.Append(e);
					break;
				}
			}
		}
	}
}

/// <summary>A request as seen by a host-side handler. Reply now or later (e.g. after an ECS job).</summary>
public sealed class QolNetRequest
{
	private readonly QolNetMessage Message;

	public string Id => Message.Id;

	public string Op => Message.Op;

	public string Payload => Message.Payload;

	public string Sender => Message.Sender;

	public bool Replied { get; private set; }

	internal QolNetRequest(QolNetMessage message)
	{
		Message = message;
	}

	/// <summary>True for <see cref="QolNet.Notify"/> messages (they get no reply).</summary>
	public bool IsNotification => string.IsNullOrEmpty(Message.Id);

	/// <summary>True when the request came from this machine (the host's own player).</summary>
	public bool IsLocal => Message.Sender == QolNet.LocalSender;

	public void Reply(bool ok, string payload = null, string error = null)
	{
		if (Replied || IsNotification)
		{
			return;
		}
		Replied = true;
		QolNetMessage reply = new QolNetMessage
		{
			Kind = QolNetMessage.ReplyKind,
			Id = Message.Id,
			Op = Message.Op,
			Payload = payload ?? "",
			Sender = Message.Sender,
			Ok = ok,
			Error = error ?? ""
		};
		QolNet.DeliverReply(reply);
		if (Message.Sender != QolNet.LocalSender)
		{
			QolNet.Host?.QueueBroadcast(reply);
		}
	}
}
