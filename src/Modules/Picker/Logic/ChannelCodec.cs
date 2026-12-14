using System;
using System.Collections.Generic;
using System.Globalization;
using System.Text;

namespace PlateUpQoL.Picker.Logic;

/// <summary>What a player asks the host to do.</summary>
public sealed class PickerRequest
{
	public const string OpSpawn = "spawn";

	public const string OpDecor = "decor";

	public const string OpTrash = "trash";

	/// <summary>Starting loadout: add Count copies of Id (negative removes).</summary>
	public const string OpLoadoutAdd = "lo_add";

	/// <summary>Starting loadout: set the copies of Id to Count (0 removes it).</summary>
	public const string OpLoadoutSet = "lo_set";

	public const string OpLoadoutClear = "lo_clear";

	/// <summary>Starting loadout: only send the current loadout back.</summary>
	public const string OpLoadoutGet = "lo_get";

	/// <summary>Starting loadout: blueprint mode of entry Id on (Count 1) or off (Count 0).</summary>
	public const string OpLoadoutBlueprint = "lo_bp";

	/// <summary>Starting loadout: the game's own starting furniture on (Count 1) or off (Count 0).</summary>
	public const string OpLoadoutOriginal = "lo_orig";

	public static bool IsLoadoutOp(string op)
	{
		return op == OpLoadoutAdd || op == OpLoadoutSet || op == OpLoadoutClear || op == OpLoadoutGet || op == OpLoadoutBlueprint || op == OpLoadoutOriginal;
	}

	public string Op = "";

	public string RequestId = "";

	public int PlayerId;

	/// <summary>Appliance ID (spawn) or Decor ID (decor).</summary>
	public int Id;

	/// <summary>Original price instead of free.</summary>
	public bool Paid;

	/// <summary>Position reported by the requesting player (fallback when the host can't find the player).</summary>
	public float X;

	public float Y;

	public float Z;

	/// <summary>Trash zone edge length.</summary>
	public float Size;

	/// <summary>Trash zone: refund the purchase cost of what is removed.</summary>
	public bool Refund;

	/// <summary>Starting loadout: number of copies (add: delta, set: new count).</summary>
	public int Count;
}

/// <summary>The host's answer, broadcast to every player; each player only reacts to its own RequestId.</summary>
public sealed class PickerResult
{
	public string RequestId = "";

	public int PlayerId;

	public bool Ok;

	public string Message = "";

	/// <summary>The host's starting loadout (LoadoutList text) is attached; every player adopts it.</summary>
	public bool HasLoadout;

	public string Loadout = "";

	/// <summary>A spawn notice is attached (host broadcast after every spawn, so every player shows the toast).</summary>
	public bool HasNotice;

	/// <summary>Appliance ID or Decor ID that was spawned.</summary>
	public int NoticeId;

	public int NoticeCount;

	/// <summary>(int)<see cref="Placement" />.</summary>
	public int NoticePlace;

	/// <summary>Host-side sequence number: a replayed or repeated notice is shown only once.</summary>
	public int NoticeSeq;
}

/// <summary>
/// Tiny "key=value|key=value" format for the request channel. It travels inside vanilla string fields, so it has
/// to be self-contained, tolerant of unknown or missing keys, and culture independent.
/// </summary>
public static class ChannelCodec
{
	public const string Version = "apcn1";

	public static string Encode(PickerRequest r)
	{
		return Join(new Dictionary<string, string>
		{
			["k"] = "req",
			["op"] = r.Op,
			["rid"] = r.RequestId,
			["pid"] = I(r.PlayerId),
			["id"] = I(r.Id),
			["paid"] = r.Paid ? "1" : "0",
			["x"] = F(r.X),
			["y"] = F(r.Y),
			["z"] = F(r.Z),
			["size"] = F(r.Size),
			["refund"] = r.Refund ? "1" : "0",
			["n"] = I(r.Count)
		});
	}

	public static string Encode(PickerResult r)
	{
		Dictionary<string, string> map = new Dictionary<string, string>
		{
			["k"] = "res",
			["rid"] = r.RequestId,
			["pid"] = I(r.PlayerId),
			["ok"] = r.Ok ? "1" : "0",
			["msg"] = r.Message
		};
		if (r.HasLoadout)
		{
			map["lo"] = r.Loadout ?? "";
		}
		if (r.HasNotice)
		{
			map["nid"] = I(r.NoticeId);
			map["nn"] = I(r.NoticeCount);
			map["np"] = I(r.NoticePlace);
			map["ns"] = I(r.NoticeSeq);
		}
		return Join(map);
	}

	public static bool TryDecodeRequest(string text, out PickerRequest request)
	{
		request = null;
		if (!TrySplit(text, out var map) || Get(map, "k") != "req")
		{
			return false;
		}
		request = new PickerRequest
		{
			Op = Get(map, "op"),
			RequestId = Get(map, "rid"),
			PlayerId = ToInt(Get(map, "pid")),
			Id = ToInt(Get(map, "id")),
			Paid = Get(map, "paid") == "1",
			X = ToFloat(Get(map, "x")),
			Y = ToFloat(Get(map, "y")),
			Z = ToFloat(Get(map, "z")),
			Size = ToFloat(Get(map, "size")),
			Refund = Get(map, "refund") == "1",
			Count = ToInt(Get(map, "n"))
		};
		return request.Op.Length > 0;
	}

	public static bool TryDecodeResult(string text, out PickerResult result)
	{
		result = null;
		if (!TrySplit(text, out var map) || Get(map, "k") != "res")
		{
			return false;
		}
		result = new PickerResult
		{
			RequestId = Get(map, "rid"),
			PlayerId = ToInt(Get(map, "pid")),
			Ok = Get(map, "ok") == "1",
			Message = Get(map, "msg"),
			HasLoadout = map.ContainsKey("lo"),
			Loadout = Get(map, "lo"),
			HasNotice = map.ContainsKey("nid"),
			NoticeId = ToInt(Get(map, "nid")),
			NoticeCount = ToInt(Get(map, "nn")),
			NoticePlace = ToInt(Get(map, "np")),
			NoticeSeq = ToInt(Get(map, "ns"))
		};
		return true;
	}

	private static string Join(Dictionary<string, string> map)
	{
		StringBuilder sb = new StringBuilder(Version);
		foreach (KeyValuePair<string, string> pair in map)
		{
			sb.Append('|').Append(Escape(pair.Key)).Append('=').Append(Escape(pair.Value ?? ""));
		}
		return sb.ToString();
	}

	private static bool TrySplit(string text, out Dictionary<string, string> map)
	{
		map = new Dictionary<string, string>();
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
	public static string Escape(string s)
	{
		return (s ?? "").Replace("%", "%25").Replace("|", "%7C").Replace("=", "%3D");
	}

	public static string Unescape(string s)
	{
		return (s ?? "").Replace("%3D", "=").Replace("%7C", "|").Replace("%25", "%");
	}

	private static string I(int v)
	{
		return v.ToString(CultureInfo.InvariantCulture);
	}

	private static string F(float v)
	{
		return v.ToString("R", CultureInfo.InvariantCulture);
	}

	private static int ToInt(string s)
	{
		return int.TryParse(s, NumberStyles.Integer, CultureInfo.InvariantCulture, out var v) ? v : 0;
	}

	private static float ToFloat(string s)
	{
		return float.TryParse(s, NumberStyles.Float, CultureInfo.InvariantCulture, out var v) && !float.IsNaN(v) && !float.IsInfinity(v) ? v : 0f;
	}
}
