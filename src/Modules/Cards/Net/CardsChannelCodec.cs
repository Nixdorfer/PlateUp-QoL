using System;
using System.Collections.Generic;
using System.Globalization;
using System.Text;

namespace PlateUpQoL.Cards.Net;

/// <summary>What a player asks the host's Cards Manager to do.</summary>
internal sealed class CardsRequest
{
	/// <summary>Enable / disable cards (<see cref="Ids" />, <see cref="Value" />).</summary>
	internal const string OpEnable = "enable";

	/// <summary>Auto-add on / off for cards (<see cref="Ids" />, <see cref="Value" />).</summary>
	internal const string OpAutoAdd = "auto";

	/// <summary>Add one card (<see cref="Ids" />[0]) to the current restaurant.</summary>
	internal const string OpRunAdd = "run.add";

	/// <summary>Remove one card (<see cref="Ids" />[0]) from the current restaurant.</summary>
	internal const string OpRunRemove = "run.remove";

	/// <summary>Change one shared setting (<see cref="Key" /> = <see cref="Text" />), see <see cref="SharedPrefs" />.</summary>
	internal const string OpPref = "pref";

	/// <summary>Settings → Reset card settings.</summary>
	internal const string OpReset = "reset";

	/// <summary>Ask the host to send its current state again (a player's channel just came up).</summary>
	internal const string OpSync = "sync";

	/// <summary>Card choice screen: pay the reroll cost and replace the two cards on screen (<see cref="Ids" /> = that pair).</summary>
	internal const string OpPickReroll = "pick.reroll";

	internal string Op = "";

	internal string RequestId = "";

	/// <summary>Random per game instance; replies are only acted on by the instance that sent the request.</summary>
	internal string Sender = "";

	internal List<int> Ids = new List<int>();

	internal bool Value;

	internal string Key = "";

	internal string Text = "";
}

/// <summary>The host's answer to one request (broadcast; only the sender reacts).</summary>
internal sealed class CardsResult
{
	internal string RequestId = "";

	internal string Sender = "";

	internal string Op = "";

	internal bool Ok;

	/// <summary>CMText key for a failure the receiver localises itself (invalid request, save failed…).</summary>
	internal string ErrorKey = "";

	/// <summary>Host text in both languages (see <see cref="Bilingual" />).</summary>
	internal string Message = "";

	/// <summary>Number of cards whose setting changed.</summary>
	internal int Changed;
}

/// <summary>A queued add / remove finished on the host (broadcast; only the requester reacts).</summary>
internal sealed class CardsDone
{
	/// <summary>Unique per host and completion, so a replayed message is handled once.</summary>
	internal string Seq = "";

	internal string Sender = "";

	internal int Id;

	internal bool Ok;

	internal string Message = "";
}

/// <summary>The host's card settings and restaurant state, mirrored on every player.</summary>
internal sealed class CardsState
{
	internal bool InKitchen;

	/// <summary>The host could read the cards of the current restaurant.</summary>
	internal bool RunKnown;

	internal HashSet<int> Run = new HashSet<int>();

	/// <summary>Cards with an add / remove waiting on the host.</summary>
	internal HashSet<int> Pending = new HashSet<int>();

	internal HashSet<int> Enabled = new HashSet<int>();

	internal HashSet<int> AutoAdd = new HashSet<int>();

	/// <summary>Shared settings (<see cref="SharedPrefs" />) as invariant text.</summary>
	internal Dictionary<string, string> Prefs = new Dictionary<string, string>(StringComparer.Ordinal);

	/// <summary>Card choice reroll: "" = possible, otherwise the QolText reason key (host's CardPickHost.Reason).</summary>
	internal string PickReason = "";

	/// <summary>Card choice reroll cost in coins (host setting cards.pick.rerollCost).</summary>
	internal int PickCost;
}

/// <summary>The settings every player edits together (Cards window mode switch, Settings menu).</summary>
internal static class SharedPrefs
{
	internal const string Mode = "Mode";

	internal const string ResetMode = "ResetMode";

	internal const string CardGroups = "CardGroupsEnabled";

	internal const string DayInterval = "CardDayInterval";

	internal const string ValidityCheck = "AddRemoveValidityCheck";

	internal static readonly string[] Keys = new string[5] { Mode, ResetMode, CardGroups, DayInterval, ValidityCheck };

	internal static bool IsShared(string key)
	{
		return Array.IndexOf(Keys, key) >= 0;
	}

	/// <summary>Normalises a value for <paramref name="key" /> to its invariant text; false when the key or value is not allowed.</summary>
	internal static bool TryNormalise(string key, string text, out string normalised)
	{
		normalised = null;
		text = (text ?? "").Trim();
		switch (key)
		{
		case Mode:
		case ResetMode:
			if (TryInt(text, out var mode) && mode >= 0 && mode <= 2)
			{
				normalised = mode.ToString(CultureInfo.InvariantCulture);
			}
			break;
		case DayInterval:
			if (TryInt(text, out var days) && days >= -1 && days <= 10)
			{
				normalised = days.ToString(CultureInfo.InvariantCulture);
			}
			break;
		case CardGroups:
			if (text == "ALL" || text == "VANILLA" || text == "MODDED")
			{
				normalised = text;
			}
			break;
		case ValidityCheck:
			if (TryBool(text, out var check))
			{
				normalised = (check ? "1" : "0");
			}
			break;
		}
		return normalised != null;
	}

	/// <summary>Formats a typed preference value as text (bool → 1 / 0).</summary>
	internal static string Format(object value)
	{
		if (value is bool b)
		{
			return b ? "1" : "0";
		}
		if (value is IFormattable formattable)
		{
			return formattable.ToString(null, CultureInfo.InvariantCulture);
		}
		return value?.ToString() ?? "";
	}

	/// <summary>Converts mirrored text back to the type the caller reads (int, bool or string).</summary>
	internal static bool TryConvert<T>(string text, out T value)
	{
		value = default(T);
		if (text == null)
		{
			return false;
		}
		object result = null;
		if (typeof(T) == typeof(int))
		{
			if (TryInt(text, out var i))
			{
				result = i;
			}
		}
		else if (typeof(T) == typeof(bool))
		{
			if (TryBool(text, out var b))
			{
				result = b;
			}
		}
		else if (typeof(T) == typeof(string))
		{
			result = text;
		}
		if (result == null)
		{
			return false;
		}
		value = (T)result;
		return true;
	}

	private static bool TryInt(string s, out int v)
	{
		return int.TryParse(s, NumberStyles.Integer, CultureInfo.InvariantCulture, out v);
	}

	private static bool TryBool(string s, out bool v)
	{
		switch ((s ?? "").Trim().ToLowerInvariant())
		{
		case "1":
		case "true":
			v = true;
			return true;
		case "0":
		case "false":
			v = false;
			return true;
		default:
			v = false;
			return false;
		}
	}
}

/// <summary>
/// Host messages are produced in every QoL language so each player reads them in their own game language:
/// a translated piece is wrapped as <c>\u0001english\u0002chinese\u0002german\u0003</c> (zh-Hant is converted from the Chinese
/// part on the receiver); plain text around it (card names, IDs) is kept as is. A piece without the German part (two parts) shows
/// English in German.
/// </summary>
internal static class Bilingual
{
	private const char Start = '\u0001';

	private const char Split = '\u0002';

	private const char End = '\u0003';

	internal static string Mark(string english, string chinese, string german = null)
	{
		english = Clean(english);
		chinese = string.IsNullOrEmpty(chinese) ? english : Clean(chinese);
		german = string.IsNullOrEmpty(german) ? english : Clean(german);
		return Start + english + Split + chinese + Split + german + End;
	}

	/// <summary>Two-way form kept for older callers: Chinese or English.</summary>
	internal static string Resolve(string text, bool chinese) => Resolve(text, chinese ? Chinese : English);

	internal const int English = 0;

	internal const int Chinese = 1;

	internal const int German = 2;

	/// <param name="part">0 English, 1 Chinese (Simplified), 2 German; a missing part falls back to English.</param>
	internal static string Resolve(string text, int part)
	{
		if (string.IsNullOrEmpty(text) || text.IndexOf(Start) < 0)
		{
			return text ?? "";
		}
		StringBuilder sb = new StringBuilder(text.Length);
		int i = 0;
		while (i < text.Length)
		{
			int start = text.IndexOf(Start, i);
			if (start < 0)
			{
				sb.Append(text, i, text.Length - i);
				break;
			}
			int end = text.IndexOf(End, start + 1);
			int split = end < 0 ? -1 : text.IndexOf(Split, start + 1, end - start - 1);
			if (split < 0 || end < 0)
			{
				// Broken marker: keep the text, drop the control characters.
				sb.Append(Clean(text.Substring(i)));
				break;
			}
			sb.Append(text, i, start - i);
			string[] parts = text.Substring(start + 1, end - start - 1).Split(Split);
			sb.Append(part < parts.Length && (part == 0 || parts[part].Length > 0) ? parts[part] : parts[0]);
			i = end + 1;
		}
		return sb.ToString();
	}

	private static string Clean(string s)
	{
		return (s ?? "").Replace(Start.ToString(), "").Replace(Split.ToString(), "").Replace(End.ToString(), "");
	}
}

/// <summary>
/// Client-side copy of the host's state. Local edits are shown at once (optimistic) and replaced by the
/// next host state; a failed request reverts to the last host state.
/// </summary>
internal sealed class CardsMirror
{
	private CardsState _host;

	internal bool Valid { get; private set; }

	internal bool InKitchen { get; private set; }

	/// <summary>Host's card choice reroll status ("" = possible) and cost.</summary>
	internal string PickReason { get; private set; } = "";

	internal int PickCost { get; private set; }

	internal bool RunKnown { get; private set; }

	internal HashSet<int> Run { get; private set; } = new HashSet<int>();

	internal HashSet<int> Pending { get; private set; } = new HashSet<int>();

	internal HashSet<int> Enabled { get; private set; } = new HashSet<int>();

	internal HashSet<int> AutoAdd { get; private set; } = new HashSet<int>();

	internal Dictionary<string, string> Prefs { get; private set; } = new Dictionary<string, string>(StringComparer.Ordinal);

	internal void Apply(CardsState state)
	{
		if (state == null)
		{
			return;
		}
		_host = state;
		Revert();
	}

	internal void Revert()
	{
		if (_host == null)
		{
			return;
		}
		Valid = true;
		InKitchen = _host.InKitchen;
		RunKnown = _host.RunKnown;
		Run = new HashSet<int>(_host.Run);
		Pending = new HashSet<int>(_host.Pending);
		Enabled = new HashSet<int>(_host.Enabled);
		AutoAdd = new HashSet<int>(_host.AutoAdd);
		Prefs = new Dictionary<string, string>(_host.Prefs, StringComparer.Ordinal);
		PickReason = _host.PickReason ?? "";
		PickCost = _host.PickCost;
	}

	internal void Clear()
	{
		_host = null;
		Valid = false;
		InKitchen = false;
		RunKnown = false;
		Run.Clear();
		Pending.Clear();
		Enabled.Clear();
		AutoAdd.Clear();
		Prefs.Clear();
		PickReason = "";
		PickCost = 0;
	}

	/// <summary>Shows a request's effect before the host confirms it.</summary>
	internal void ApplyOptimistic(CardsRequest request)
	{
		if (!Valid || request == null)
		{
			return;
		}
		switch (request.Op)
		{
		case CardsRequest.OpEnable:
		case CardsRequest.OpAutoAdd:
		{
			HashSet<int> set = (request.Op == CardsRequest.OpEnable) ? Enabled : AutoAdd;
			foreach (int id in request.Ids)
			{
				if (request.Value)
				{
					set.Add(id);
				}
				else
				{
					set.Remove(id);
				}
			}
			break;
		}
		case CardsRequest.OpPref:
			if (SharedPrefs.TryNormalise(request.Key, request.Text, out var value))
			{
				Prefs[request.Key] = value;
			}
			break;
		case CardsRequest.OpRunAdd:
		case CardsRequest.OpRunRemove:
			Pending.UnionWith(request.Ids);
			break;
		}
	}

	/// <summary>
	/// Reads a mirrored preference: "&lt;id&gt;" (enabled), "&lt;id&gt;_AutoAdd" or a shared setting.
	/// False for anything that stays local (favourites, window-only settings).
	/// </summary>
	internal bool TryGet<T>(string key, out T value)
	{
		value = default(T);
		if (!Valid || string.IsNullOrEmpty(key))
		{
			return false;
		}
		if (Prefs.TryGetValue(key, out var text))
		{
			return SharedPrefs.TryConvert(text, out value);
		}
		if (typeof(T) != typeof(bool))
		{
			return false;
		}
		bool autoAdd = key.EndsWith("_AutoAdd", StringComparison.Ordinal);
		string idText = autoAdd ? key.Substring(0, key.Length - "_AutoAdd".Length) : key;
		if (!int.TryParse(idText, NumberStyles.AllowLeadingSign, CultureInfo.InvariantCulture, out var id) || id == 0)
		{
			return false;
		}
		value = (T)(object)(autoAdd ? AutoAdd.Contains(id) : Enabled.Contains(id));
		return true;
	}
}

/// <summary>
/// "cmgr1|key=value|…" text carried inside vanilla string fields. Self-contained, tolerant of unknown or
/// missing keys, culture independent; also validates requests before the host acts on them.
/// </summary>
internal static class CardsChannelCodec
{
	internal const string Version = "cmgr1";

	/// <summary>Most cards one request may name (Enable all / Disable all on "All").</summary>
	internal const int MaxIds = 8192;

	internal const int MaxIdLength = 64;

	/// <summary>Host or single player: edits change this computer's settings directly.</summary>
	internal const int RoleLocal = 0;

	/// <summary>Client: edits go to the host over the channel.</summary>
	internal const int RoleShared = 1;

	/// <summary>Client whose host does not run this version: edits stay on this computer (original behaviour).</summary>
	internal const int RoleLocalOnly = 2;

	/// <summary>Client that just joined and has not heard from the host yet: edits wait (neither local nor sent).</summary>
	internal const int RoleConnecting = 3;

	/// <summary>Seconds a new client waits for the host's state before deciding the host lacks this version.</summary>
	internal const float ConnectGrace = 10f;

	/// <summary>
	/// How this player edits the cards. A client only edits the host's settings once it knows them (mirror)
	/// or, after <see cref="ConnectGrace" />, when the channel is up; before that it waits instead of
	/// silently writing its own settings.
	/// </summary>
	internal static int ClientRole(bool isClient, bool channelUp, bool mirrorValid, float secondsAsClient)
	{
		if (!isClient)
		{
			return RoleLocal;
		}
		if (mirrorValid)
		{
			return RoleShared;
		}
		if (secondsAsClient < ConnectGrace)
		{
			return RoleConnecting;
		}
		return channelUp ? RoleShared : RoleLocalOnly;
	}

	/// <summary>The host answers every request except a successful sync (its answer is the state push).</summary>
	internal static bool ExpectsReply(string op)
	{
		return op != CardsRequest.OpSync;
	}

	internal static string Encode(CardsRequest r)
	{
		return Join(new List<KeyValuePair<string, string>>
		{
			Pair("k", "req"),
			Pair("op", r.Op),
			Pair("rid", r.RequestId),
			Pair("snd", r.Sender),
			Pair("ids", CardRules.FormatIds(r.Ids)),
			Pair("val", r.Value ? "1" : "0"),
			Pair("key", r.Key),
			Pair("txt", r.Text)
		});
	}

	internal static string Encode(CardsResult r)
	{
		return Join(new List<KeyValuePair<string, string>>
		{
			Pair("k", "res"),
			Pair("rid", r.RequestId),
			Pair("snd", r.Sender),
			Pair("op", r.Op),
			Pair("ok", r.Ok ? "1" : "0"),
			Pair("err", r.ErrorKey),
			Pair("msg", r.Message),
			Pair("n", I(r.Changed))
		});
	}

	internal static string Encode(CardsDone d)
	{
		return Join(new List<KeyValuePair<string, string>>
		{
			Pair("k", "done"),
			Pair("seq", d.Seq),
			Pair("snd", d.Sender),
			Pair("id", I(d.Id)),
			Pair("ok", d.Ok ? "1" : "0"),
			Pair("msg", d.Message)
		});
	}

	internal static string Encode(CardsState s)
	{
		List<KeyValuePair<string, string>> list = new List<KeyValuePair<string, string>>
		{
			Pair("k", "state"),
			Pair("kit", s.InKitchen ? "1" : "0"),
			Pair("runk", s.RunKnown ? "1" : "0"),
			Pair("run", CardRules.FormatIds(s.Run)),
			Pair("pend", CardRules.FormatIds(s.Pending)),
			Pair("en", CardRules.FormatIds(s.Enabled)),
			Pair("auto", CardRules.FormatIds(s.AutoAdd)),
			Pair("pickr", s.PickReason),
			Pair("pickc", I(s.PickCost))
		};
		List<string> keys = new List<string>(s.Prefs.Keys);
		keys.Sort(StringComparer.Ordinal);
		foreach (string key in keys)
		{
			list.Add(Pair("p." + key, s.Prefs[key]));
		}
		return Join(list);
	}

	/// <summary>Kind of a host → player message: "res", "done", "state" (or null).</summary>
	internal static string KindOf(string text)
	{
		return TrySplit(text, out var map) ? Get(map, "k") : null;
	}

	internal static bool TryDecodeRequest(string text, out CardsRequest request)
	{
		request = null;
		if (!TrySplit(text, out var map) || Get(map, "k") != "req")
		{
			return false;
		}
		request = new CardsRequest
		{
			Op = Get(map, "op"),
			RequestId = Get(map, "rid"),
			Sender = Get(map, "snd"),
			Ids = new List<int>(CardRules.ParseIds(Get(map, "ids"))),
			Value = Get(map, "val") == "1",
			Key = Get(map, "key"),
			Text = Get(map, "txt")
		};
		request.Ids.Sort();
		return request.Op.Length > 0;
	}

	internal static bool TryDecodeResult(string text, out CardsResult result)
	{
		result = null;
		if (!TrySplit(text, out var map) || Get(map, "k") != "res")
		{
			return false;
		}
		result = new CardsResult
		{
			RequestId = Get(map, "rid"),
			Sender = Get(map, "snd"),
			Op = Get(map, "op"),
			Ok = Get(map, "ok") == "1",
			ErrorKey = Get(map, "err"),
			Message = Get(map, "msg"),
			Changed = ToInt(Get(map, "n"))
		};
		return true;
	}

	internal static bool TryDecodeDone(string text, out CardsDone done)
	{
		done = null;
		if (!TrySplit(text, out var map) || Get(map, "k") != "done")
		{
			return false;
		}
		done = new CardsDone
		{
			Seq = Get(map, "seq"),
			Sender = Get(map, "snd"),
			Id = ToInt(Get(map, "id")),
			Ok = Get(map, "ok") == "1",
			Message = Get(map, "msg")
		};
		return done.Id != 0;
	}

	internal static bool TryDecodeState(string text, out CardsState state)
	{
		state = null;
		if (!TrySplit(text, out var map) || Get(map, "k") != "state")
		{
			return false;
		}
		state = new CardsState
		{
			InKitchen = Get(map, "kit") == "1",
			RunKnown = Get(map, "runk") == "1",
			Run = CardRules.ParseIds(Get(map, "run")),
			Pending = CardRules.ParseIds(Get(map, "pend")),
			Enabled = CardRules.ParseIds(Get(map, "en")),
			AutoAdd = CardRules.ParseIds(Get(map, "auto")),
			// A host without the card choice reroll (older QoL) sends no "pickr": not "reroll possible".
			PickReason = map.ContainsKey("pickr") ? Get(map, "pickr") : global::PlateUpQoL.Cards.Pick.CardPickRules.ReasonNoHost,
			PickCost = ToInt(Get(map, "pickc"))
		};
		foreach (KeyValuePair<string, string> pair in map)
		{
			if (pair.Key.StartsWith("p.", StringComparison.Ordinal))
			{
				string key = pair.Key.Substring(2);
				if (SharedPrefs.TryNormalise(key, pair.Value, out var value))
				{
					state.Prefs[key] = value;
				}
			}
		}
		return true;
	}

	/// <summary>
	/// Host-side checks before anything is applied. Returns null when the request is acceptable,
	/// otherwise the CMText key of the reason (the requester localises it).
	/// </summary>
	internal static string Validate(CardsRequest r)
	{
		if (r == null || string.IsNullOrEmpty(r.Op))
		{
			return "net.invalid";
		}
		if (string.IsNullOrEmpty(r.RequestId) || r.RequestId.Length > MaxIdLength || string.IsNullOrEmpty(r.Sender) || r.Sender.Length > MaxIdLength)
		{
			return "net.invalid";
		}
		switch (r.Op)
		{
		case CardsRequest.OpEnable:
		case CardsRequest.OpAutoAdd:
			if (r.Ids == null || r.Ids.Count == 0 || r.Ids.Count > MaxIds || r.Ids.Contains(0))
			{
				return "net.invalid";
			}
			return null;
		case CardsRequest.OpRunAdd:
		case CardsRequest.OpRunRemove:
			if (r.Ids == null || r.Ids.Count != 1 || r.Ids[0] == 0)
			{
				return "net.invalid";
			}
			return null;
		case CardsRequest.OpPref:
			if (!SharedPrefs.IsShared(r.Key) || !SharedPrefs.TryNormalise(r.Key, r.Text, out var _))
			{
				return "net.invalid";
			}
			return null;
		case CardsRequest.OpReset:
		case CardsRequest.OpSync:
			return null;
		case CardsRequest.OpPickReroll:
			if (r.Ids == null || r.Ids.Count != 2 || r.Ids.Contains(0) || r.Ids[0] == r.Ids[1])
			{
				return "net.invalid";
			}
			return null;
		default:
			return "net.invalid";
		}
	}

	private static KeyValuePair<string, string> Pair(string key, string value)
	{
		return new KeyValuePair<string, string>(key, value ?? "");
	}

	private static string Join(List<KeyValuePair<string, string>> pairs)
	{
		StringBuilder sb = new StringBuilder(Version);
		foreach (KeyValuePair<string, string> pair in pairs)
		{
			sb.Append('|').Append(Escape(pair.Key)).Append('=').Append(Escape(pair.Value));
		}
		return sb.ToString();
	}

	private static bool TrySplit(string text, out Dictionary<string, string> map)
	{
		map = new Dictionary<string, string>(StringComparer.Ordinal);
		if (string.IsNullOrEmpty(text))
		{
			return false;
		}
		string[] parts = text.Split('|');
		if (parts[0] != Version)
		{
			return false;
		}
		for (int i = 1; i < parts.Length; i++)
		{
			int eq = parts[i].IndexOf('=');
			if (eq > 0)
			{
				map[Unescape(parts[i].Substring(0, eq))] = Unescape(parts[i].Substring(eq + 1));
			}
		}
		return true;
	}

	private static string Get(Dictionary<string, string> map, string key)
	{
		return map.TryGetValue(key, out var value) ? value : "";
	}

	/// <summary>Percent-escapes the three characters the format uses.</summary>
	internal static string Escape(string s)
	{
		return (s ?? "").Replace("%", "%25").Replace("|", "%7C").Replace("=", "%3D");
	}

	internal static string Unescape(string s)
	{
		return (s ?? "").Replace("%3D", "=").Replace("%7C", "|").Replace("%25", "%");
	}

	private static string I(int v)
	{
		return v.ToString(CultureInfo.InvariantCulture);
	}

	private static int ToInt(string s)
	{
		return int.TryParse(s, NumberStyles.Integer, CultureInfo.InvariantCulture, out var v) ? v : 0;
	}
}
