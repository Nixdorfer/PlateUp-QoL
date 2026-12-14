using System;
using System.Collections.Generic;
using System.Globalization;
using PlateUpQoL.Core.Settings;

namespace PlateUpQoL.Core.Interact;

/// <summary>
/// One <c>ping.open</c> push (design §1 "Ping 路由", WP10): host → every player, "player <see cref="Player"/> pinged (L) tile
/// (<see cref="X"/>, <see cref="Z"/>) and the handler of <see cref="Kind"/> took it"; <see cref="State"/> is the handler's own
/// payload (what the window shows first, e.g. the current conveyor filter). Only the game instance that owns the player opens a window.
/// </summary>
public struct QolPingOpen
{
	public int Player;

	public int X;

	public int Z;

	public string Kind;

	public string State;

	public override string ToString()
	{
		return "ping.open{player=" + Player + " tile=" + X + "," + Z + " kind=" + Kind + " state=" + (State ?? "") + "}";
	}
}

/// <summary>
/// Pure part of the ping router (no Unity, no game types; linked into tests/Core/PingTests): the <c>ping.open</c> wire format, the
/// handler choice (module gate, priority, registration order, faulty handlers skipped), the per-player guards and the client-side
/// listener table. The ECS side is <see cref="QolPingRouter"/> / <see cref="QolPingSystem"/>.
/// </summary>
public static class QolPingRules
{
	/// <summary>Topic of the push (= <c>QolNetTopics.PingOpen</c>).</summary>
	public const string Topic = "ping.open";

	/// <summary>Longest kind name (kinds are short module tags such as "conv", "sushi").</summary>
	public const int MaxKindLength = 32;

	/// <summary>Largest state payload a handler may send (bigger = dropped to "", the window then asks the host itself).</summary>
	public const int MaxStateLength = 16 * 1024;

	/// <summary>
	/// Largest whole <c>ping.open</c> payload (after JSON escaping). <see cref="Format"/> never produces a longer one (the state is
	/// dropped to "" instead) and <see cref="TryParse"/> rejects longer ones, so sender and receivers agree.
	/// </summary>
	public const int MaxPayloadLength = MaxStateLength + 512;

	/// <summary>Kind names: 1..32 of [a-z0-9._-].</summary>
	public static bool ValidKind(string kind)
	{
		if (string.IsNullOrEmpty(kind) || kind.Length > MaxKindLength)
		{
			return false;
		}
		foreach (char c in kind)
		{
			if (!((c >= 'a' && c <= 'z') || (c >= '0' && c <= '9') || c == '.' || c == '_' || c == '-'))
			{
				return false;
			}
		}
		return true;
	}

	/// <summary>World coordinate → tile (same rounding as the pointer: floor(v + 0.5)).</summary>
	public static int Tile(float v)
	{
		if (float.IsNaN(v) || float.IsInfinity(v))
		{
			return 0;
		}
		return (int)Math.Floor(v + 0.5f);
	}

	/// <summary>
	/// The push payload. A state longer than <see cref="MaxStateLength"/>, or one whose JSON escaping makes the payload longer than
	/// <see cref="MaxPayloadLength"/> (many quotes / control characters), is sent as "" (the window then asks the host itself).
	/// </summary>
	public static string Format(QolPingOpen o)
	{
		string state = o.State ?? "";
		if (state.Length > MaxStateLength)
		{
			state = "";
		}
		string json = Serialize(o, state);
		if (json.Length > MaxPayloadLength && state.Length > 0)
		{
			json = Serialize(o, "");
		}
		return json;
	}

	private static string Serialize(QolPingOpen o, string state)
	{
		return MiniJson.Serialize(new Dictionary<string, object>
		{
			["player"] = (long)o.Player,
			["x"] = (long)o.X,
			["z"] = (long)o.Z,
			["kind"] = o.Kind ?? "",
			["state"] = state
		});
	}

	public static bool TryParse(string payload, out QolPingOpen o)
	{
		o = default(QolPingOpen);
		if (string.IsNullOrEmpty(payload) || payload.Length > MaxPayloadLength || !MiniJson.TryParseObject(payload, out Dictionary<string, object> d))
		{
			return false;
		}
		if (!Int(d, "player", out int player) || !Int(d, "x", out int x) || !Int(d, "z", out int z))
		{
			return false;
		}
		if (!d.TryGetValue("kind", out object k) || !(k is string kind) || !ValidKind(kind))
		{
			return false;
		}
		string state = d.TryGetValue("state", out object s) && s is string str ? str : "";
		o = new QolPingOpen
		{
			Player = player,
			X = x,
			Z = z,
			Kind = kind,
			State = state
		};
		return true;
	}

	private static bool Int(Dictionary<string, object> d, string key, out int value)
	{
		value = 0;
		if (!d.TryGetValue(key, out object v) || !(v is long l) || l < int.MinValue || l > int.MaxValue)
		{
			return false;
		}
		value = (int)l;
		return true;
	}

	/// <summary>
	/// Host guard of the pinging player: no window while the player is in (night) build / crane mode or its input is captured by a
	/// vanilla popup (design §1: "夜间 crane/编辑模式下不开窗"); the vanilla ping (marker, info card) still happens.
	/// </summary>
	public static bool PlayerMayOpen(bool craneMode, bool inputCaptured)
	{
		return !craneMode && !inputCaptured;
	}

	/// <summary>
	/// The handler that takes a ping: among handlers whose module is open and that match, the highest priority wins, ties go to
	/// the one registered first. A handler that throws counts as "no match" (reported through <paramref name="onError"/>).
	/// Returns the index in <paramref name="handlers"/>, or -1.
	/// </summary>
	public static int Pick<T>(IReadOnlyList<T> handlers, Func<T, int> priority, Func<T, string> module, Func<string, bool> gateOpen, Func<T, bool> matches, Action<T, Exception> onError = null)
	{
		if (handlers == null)
		{
			return -1;
		}
		int best = -1;
		int bestPriority = int.MinValue;
		for (int i = 0; i < handlers.Count; i++)
		{
			T h = handlers[i];
			if (h == null)
			{
				continue;
			}
			int p;
			try
			{
				p = priority(h);
				if (best >= 0 && p <= bestPriority)
				{
					continue;
				}
				string m = module(h);
				if (m != null && gateOpen != null && !gateOpen(m))
				{
					continue;
				}
				if (!matches(h))
				{
					continue;
				}
			}
			catch (Exception ex)
			{
				onError?.Invoke(h, ex);
				continue;
			}
			best = i;
			bestPriority = p;
		}
		return best;
	}
}

/// <summary>
/// Client side of <c>ping.open</c> (every player, host included): modules listen per kind; a push opens a window only on the game
/// instance that owns the pinging player (<see cref="IsLocalPlayer"/>), only while the listener's module is on and no local blocker
/// (F8 editor, a modal window) says no. Keyboard-only listeners (the default) skip a local player who plays with a gamepad
/// (<see cref="IsLocalGamepad"/>; design: "手柄玩家不开"): the owning instance is the only one that knows the controller, so this
/// is where the gamepad rule holds for remote players too. Pure: the runtime wires the callbacks to <c>Players.Main</c> / the input source.
/// </summary>
public sealed class QolPingListeners
{
	private sealed class Entry
	{
		public string Module;

		public string Kind;

		public bool KeyboardOnly;

		public Action<QolPingOpen> Run;
	}

	private readonly List<Entry> Entries = new List<Entry>();

	private readonly List<Func<bool>> Blockers = new List<Func<bool>>();

	/// <summary>True when the player id belongs to this game instance (runtime: <c>Players.Main.Get(id).IsLocalUser</c>).</summary>
	public Func<int, bool> IsLocalPlayer = _ => false;

	/// <summary>True when the local player of this id plays with a gamepad (runtime: the game's input source; false = keyboard / unknown).</summary>
	public Func<int, bool> IsLocalGamepad = _ => false;

	/// <summary>Module gate (runtime: <see cref="QolGate.IsOpen"/>).</summary>
	public Func<string, bool> GateOpen = QolGate.IsOpen;

	/// <summary>Listener exceptions (runtime: Debug.LogException).</summary>
	public Action<Exception> LogException = _ => { };

	/// <summary>Last push this instance received (self-test / diagnostics), delivered or not.</summary>
	public QolPingOpen? LastReceived;

	/// <summary>Why the last push was not delivered ("" = delivered).</summary>
	public string LastDropReason = "";

	/// <summary>
	/// Listens to pings of <paramref name="kind"/> for <paramref name="module"/>. The same delegate is added once; a kind may have
	/// several listeners (all run, in registration order). <paramref name="keyboardOnly"/> (default): not run for a gamepad player.
	/// </summary>
	public void Listen(string module, string kind, Action<QolPingOpen> listener, bool keyboardOnly = true)
	{
		if (!QolPingRules.ValidKind(kind) || listener == null)
		{
			throw new ArgumentException("valid kind and listener are required");
		}
		foreach (Entry e in Entries)
		{
			if (e.Kind == kind && e.Run == listener)
			{
				e.Module = module;
				e.KeyboardOnly = keyboardOnly;
				return;
			}
		}
		Entries.Add(new Entry { Module = module, Kind = kind, Run = listener, KeyboardOnly = keyboardOnly });
	}

	public bool Unlisten(string kind, Action<QolPingOpen> listener)
	{
		return Entries.RemoveAll(e => e.Kind == kind && e.Run == listener) > 0;
	}

	public bool HasListener(string kind)
	{
		return Entries.Exists(e => e.Kind == kind);
	}

	/// <summary>Adds a local "no window now" condition (e.g. the F8 editor is open). Added once.</summary>
	public void AddBlocker(Func<bool> blocked)
	{
		if (blocked != null && !Blockers.Contains(blocked))
		{
			Blockers.Add(blocked);
		}
	}

	public bool HasBlocker(Func<bool> blocked)
	{
		return blocked != null && Blockers.Contains(blocked);
	}

	public bool RemoveBlocker(Func<bool> blocked)
	{
		return Blockers.Remove(blocked);
	}

	public bool Blocked()
	{
		foreach (Func<bool> b in Blockers)
		{
			try
			{
				if (b())
				{
					return true;
				}
			}
			catch (Exception ex)
			{
				LogException(ex);
			}
		}
		return false;
	}

	/// <summary>One push arrived. Returns the number of listeners that ran.</summary>
	public int Deliver(string payload)
	{
		if (!QolPingRules.TryParse(payload, out QolPingOpen o))
		{
			LastDropReason = "bad payload";
			return 0;
		}
		LastReceived = o;
		bool local;
		try
		{
			local = IsLocalPlayer(o.Player);
		}
		catch (Exception ex)
		{
			LogException(ex);
			local = false;
		}
		if (!local)
		{
			LastDropReason = "not a local player";
			return 0;
		}
		if (Blocked())
		{
			LastDropReason = "blocked";
			return 0;
		}
		int ran = 0;
		bool gated = false;
		bool padSkipped = false;
		bool? gamepad = null;
		foreach (Entry e in Entries.ToArray())
		{
			if (e.Kind != o.Kind)
			{
				continue;
			}
			if (e.KeyboardOnly)
			{
				if (!gamepad.HasValue)
				{
					try
					{
						gamepad = IsLocalGamepad != null && IsLocalGamepad(o.Player);
					}
					catch (Exception ex)
					{
						LogException(ex);
						gamepad = false;
					}
				}
				if (gamepad.Value)
				{
					padSkipped = true;
					continue;
				}
			}
			bool open;
			try
			{
				open = e.Module == null || GateOpen == null || GateOpen(e.Module);
			}
			catch (Exception)
			{
				open = true;
			}
			if (!open)
			{
				gated = true;
				continue;
			}
			try
			{
				e.Run(o);
				ran++;
			}
			catch (Exception ex)
			{
				LogException(ex);
			}
		}
		LastDropReason = ran > 0 ? "" : (gated ? "module off" : (padSkipped ? "gamepad" : "no listener"));
		return ran;
	}

	public void Clear()
	{
		Entries.Clear();
		Blockers.Clear();
		LastReceived = null;
		LastDropReason = "";
	}
}
