using System;
using System.Collections.Generic;

namespace PlateUpQoL.Core.Settings;

/// <summary>
/// Host-authority sync of host / shared settings over the Core channel (merge-plan §2.6 / §3.5). Pure
/// message logic (offline-tested); transport = <see cref="Net.CoreChannelView"/> / <see cref="Net.CoreRequestHandler"/>.
///
/// Messages are JSON objects with an "op":
/// | op            | direction       | body                                   |
/// |---------------|-----------------|----------------------------------------|
/// | cfg.snapshot  | host → everyone | rev, values {key: value} (all host-controlled settings) |
/// | cfg.set       | client → host   | req, key, value                        |
/// | cfg.reject    | host → everyone | req, key, error (the sender shows it)  |
/// The host always follows a reject with a snapshot, so the update the channel view replays to a player
/// who joins later is a snapshot (same trick as Picker's notices).
/// </summary>
public static class SettingsSync
{
	public const string OpSnapshot = "cfg.snapshot";

	public const string OpSet = "cfg.set";

	public const string OpReject = "cfg.reject";

	private static int _rev;

	private static int _req;

	private static readonly HashSet<string> MyRequests = new HashSet<string>();

	/// <summary>Host: a snapshot must go out (a host-controlled value changed). Flushed by the request handler each frame.</summary>
	public static bool SnapshotPending { get; private set; } = true;

	/// <summary>Client: last snapshot revision applied.</summary>
	public static int LastRev { get; private set; } = -1;

	/// <summary>Client: a request of ours was refused (key, reason) → toast.</summary>
	public static event Action<string, string> Rejected;

	/// <summary>Request id prefix unique to this machine (runtime: input source id).</summary>
	public static Func<string> MachineId = () => "local";

	private static void OnHostValueChanged(string key) => SnapshotPending = true;

	/// <summary>Hooks the registry: host changes schedule a snapshot; clients send cfg.set through <paramref name="send"/>.</summary>
	public static void Install(Func<string, bool> send)
	{
		QolSettings.HostValueChanged -= OnHostValueChanged;
		QolSettings.HostValueChanged += OnHostValueChanged;
		QolSettings.SendToHost = (key, value) => send(EncodeSet(key, value));
	}

	public static void RequestSnapshot() => SnapshotPending = true;

	// ---------------------------------------------------------------- encode

	public static string EncodeSnapshot()
	{
		SnapshotPending = false;
		return MiniJson.Serialize(new Dictionary<string, object>
		{
			["op"] = OpSnapshot,
			["rev"] = (long)(++_rev),
			["values"] = QolSettings.HostSnapshot()
		});
	}

	public static string EncodeSet(string key, object value)
	{
		string req = MachineId() + ":" + (++_req);
		MyRequests.Add(req);
		return MiniJson.Serialize(new Dictionary<string, object>
		{
			["op"] = OpSet,
			["req"] = req,
			["key"] = key,
			["value"] = value
		});
	}

	public static string EncodeReject(string req, string key, string error)
	{
		return MiniJson.Serialize(new Dictionary<string, object>
		{
			["op"] = OpReject,
			["req"] = req,
			["key"] = key,
			["error"] = error
		});
	}

	public static bool TryDecode(string text, out Dictionary<string, object> msg, out string op)
	{
		op = null;
		if (string.IsNullOrEmpty(text) || text[0] != '{' || !MiniJson.TryParseObject(text, out msg))
		{
			msg = null;
			return false;
		}
		op = msg.TryGetValue("op", out object o) ? o as string : null;
		return op != null;
	}

	// ---------------------------------------------------------------- host

	/// <summary>Host: one request from a client. Returns the messages to broadcast (reject + snapshot, or nothing: the change itself schedules a snapshot).</summary>
	public static List<string> HostHandle(string text)
	{
		List<string> replies = new List<string>();
		if (!TryDecode(text, out Dictionary<string, object> msg, out string op) || op != OpSet)
		{
			return replies;
		}
		string key = msg.TryGetValue("key", out object k) ? k as string : null;
		string req = msg.TryGetValue("req", out object r) ? r as string : "";
		msg.TryGetValue("value", out object value);
		if (!QolSettings.HostApplyRemote(key, value, out string error))
		{
			replies.Add(EncodeReject(req, key, error));
			replies.Add(EncodeSnapshot());
		}
		return replies;
	}

	// ---------------------------------------------------------------- client

	/// <summary>Client: a broadcast arrived. Snapshots older than the last one are ignored (replays).</summary>
	public static void ClientReceive(string text)
	{
		if (!TryDecode(text, out Dictionary<string, object> msg, out string op))
		{
			return;
		}
		switch (op)
		{
		case OpSnapshot:
		{
			int rev = msg.TryGetValue("rev", out object rv) && rv is long l ? (int)l : 0;
			if (rev <= LastRev && rev != 0)
			{
				return;
			}
			LastRev = rev;
			if (msg.TryGetValue("values", out object v) && v is Dictionary<string, object> values)
			{
				QolSettings.ApplyHostSnapshot(values);
			}
			break;
		}
		case OpReject:
		{
			string req = msg.TryGetValue("req", out object r) ? r as string : null;
			if (req != null && MyRequests.Remove(req))
			{
				Rejected?.Invoke(msg.TryGetValue("key", out object k) ? k as string : "", msg.TryGetValue("error", out object e) ? e as string : "");
			}
			break;
		}
		}
	}

	/// <summary>Channel gone / role changed: forget the host's values and revisions.</summary>
	public static void ResetClient()
	{
		LastRev = -1;
		MyRequests.Clear();
		QolSettings.ClearHostSnapshot();
	}

	/// <summary>A new host session: the host restarts its revisions, so clients must accept rev 1 again.</summary>
	public static void ResetHost()
	{
		_rev = 0;
		SnapshotPending = true;
	}
}
