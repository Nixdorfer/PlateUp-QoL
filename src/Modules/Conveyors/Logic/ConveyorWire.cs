using System;
using System.Collections.Generic;
using System.Globalization;
using System.Text;

namespace PlateUpQoL.Conveyors.Logic;

/// <summary>One choice of the filter grid: item id + the exact component list the grabber compares (vanilla <c>ItemList.IsEquivalent</c>).</summary>
public struct FilterEntry : IEquatable<FilterEntry>
{
	public int Id;

	/// <summary>Components; a plain item is <c>[Id]</c> (vanilla <c>new ItemList(id)</c>), never empty for a real filter.</summary>
	public int[] Comps;

	public FilterEntry(int id, int[] comps)
	{
		Id = id;
		Comps = comps == null || comps.Length == 0 ? new[] { id } : comps;
	}

	public static FilterEntry Plain(int id) => new FilterEntry(id, new[] { id });

	public bool IsPlain => Comps == null || (Comps.Length == 1 && Comps[0] == Id);

	/// <summary>Order-free key ("id" or "id:a.b.c" with sorted components).</summary>
	public string Key
	{
		get
		{
			if (IsPlain)
			{
				return Id.ToString(CultureInfo.InvariantCulture);
			}
			int[] sorted = (int[])Comps.Clone();
			Array.Sort(sorted);
			return Id.ToString(CultureInfo.InvariantCulture) + ":" + ConveyorWire.JoinInts(sorted, '.');
		}
	}

	public bool Equals(FilterEntry other) => Key == other.Key;

	public override bool Equals(object obj) => obj is FilterEntry e && Equals(e);

	public override int GetHashCode() => Key.GetHashCode();

	public override string ToString() => Key;
}

/// <summary>What the host tells the opening client about the pinged conveyor (the <c>ping.open</c> state).</summary>
public sealed class ConveyorState
{
	public int Appliance;

	/// <summary>The grabber filters (<c>GrabSpecificType</c>).</summary>
	public bool Smart;

	/// <summary>The grabber has <c>CConveyPushRotatable</c>.</summary>
	public bool Rotatable;

	/// <summary>Current filter, 0 = none.</summary>
	public int Filter;

	public int[] FilterComps = new int[0];

	/// <summary>World direction of the grabber's forward (<see cref="CornerMath"/>).</summary>
	public int Facing;

	/// <summary>Vanilla <c>CConveyPushRotatable.Target</c> (Orientation value).</summary>
	public int Target = CornerMath.OrientUp;

	/// <summary>Items relevant in this run (host computed; the client has no simulation world).</summary>
	public List<FilterEntry> Relevant = new List<FilterEntry>();

	/// <summary>The relevant list was cut to fit the ping payload (the client then shows every item).</summary>
	public bool Truncated;
}

/// <summary>A client's change request (<c>conv.set</c>): filter and / or direction of the conveyor on tile (X, Z).</summary>
public sealed class ConveyorSet
{
	public int X;

	public int Z;

	public bool HasFilter;

	/// <summary>0 = clear the filter.</summary>
	public int Filter;

	public int[] FilterComps = new int[0];

	public bool HasDirection;

	public int Input;

	public int Output;
}

/// <summary>
/// Text codecs of the conveyor messages (pure C#, offline tested): <c>key=value</c> pairs joined by ';', values are invariant
/// integers, lists joined by ',' / '.' / ':' (no value ever holds ';' or '=').
/// </summary>
public static class ConveyorWire
{
	public const string Version = "c1";

	/// <summary>Most components a filter may have (vanilla ItemList = FixedListInt64 = 15 ints).</summary>
	public const int MaxComponents = 15;

	/// <summary>Budget for the relevant list inside the ping state (the whole ping payload is limited to 16 KiB).</summary>
	public const int MaxRelevantChars = 12000;

	public static string JoinInts(IEnumerable<int> values, char separator)
	{
		StringBuilder sb = new StringBuilder();
		foreach (int v in values)
		{
			if (sb.Length > 0)
			{
				sb.Append(separator);
			}
			sb.Append(v.ToString(CultureInfo.InvariantCulture));
		}
		return sb.ToString();
	}

	public static bool TryParseInts(string text, char separator, out int[] values)
	{
		values = new int[0];
		if (string.IsNullOrEmpty(text))
		{
			return true;
		}
		string[] parts = text.Split(separator);
		List<int> list = new List<int>(parts.Length);
		foreach (string p in parts)
		{
			if (!int.TryParse(p, NumberStyles.AllowLeadingSign, CultureInfo.InvariantCulture, out int v))
			{
				return false;
			}
			list.Add(v);
		}
		values = list.ToArray();
		return true;
	}

	public static string Format(IEnumerable<KeyValuePair<string, string>> pairs)
	{
		StringBuilder sb = new StringBuilder(Version);
		foreach (KeyValuePair<string, string> kv in pairs)
		{
			sb.Append(';').Append(kv.Key).Append('=').Append(kv.Value ?? "");
		}
		return sb.ToString();
	}

	public static bool TryParse(string text, out Dictionary<string, string> pairs)
	{
		pairs = new Dictionary<string, string>(StringComparer.Ordinal);
		if (string.IsNullOrEmpty(text))
		{
			return false;
		}
		string[] parts = text.Split(';');
		if (parts[0] != Version)
		{
			return false;
		}
		for (int i = 1; i < parts.Length; i++)
		{
			int eq = parts[i].IndexOf('=');
			if (eq <= 0)
			{
				return false;
			}
			pairs[parts[i].Substring(0, eq)] = parts[i].Substring(eq + 1);
		}
		return true;
	}

	private static string I(int v) => v.ToString(CultureInfo.InvariantCulture);

	private static bool GetInt(Dictionary<string, string> d, string key, ref int value)
	{
		if (!d.TryGetValue(key, out string s))
		{
			return true;
		}
		return int.TryParse(s, NumberStyles.AllowLeadingSign, CultureInfo.InvariantCulture, out value);
	}

	// ------------------------------------------------------------------ entries

	/// <summary>"id" (plain) or "id:a.b.c", joined by ','.</summary>
	public static string FormatEntries(IEnumerable<FilterEntry> entries, int maxChars, out bool truncated)
	{
		StringBuilder sb = new StringBuilder();
		truncated = false;
		foreach (FilterEntry e in entries)
		{
			string one = e.IsPlain ? I(e.Id) : I(e.Id) + ":" + JoinInts(e.Comps, '.');
			if (sb.Length + one.Length + 1 > maxChars)
			{
				truncated = true;
				break;
			}
			if (sb.Length > 0)
			{
				sb.Append(',');
			}
			sb.Append(one);
		}
		return sb.ToString();
	}

	public static bool TryParseEntries(string text, out List<FilterEntry> entries)
	{
		entries = new List<FilterEntry>();
		if (string.IsNullOrEmpty(text))
		{
			return true;
		}
		foreach (string part in text.Split(','))
		{
			int colon = part.IndexOf(':');
			string idText = colon < 0 ? part : part.Substring(0, colon);
			if (!int.TryParse(idText, NumberStyles.AllowLeadingSign, CultureInfo.InvariantCulture, out int id) || id == 0)
			{
				return false;
			}
			int[] comps = null;
			if (colon >= 0 && (!TryParseInts(part.Substring(colon + 1), '.', out comps) || comps.Length == 0 || comps.Length > MaxComponents))
			{
				return false;
			}
			entries.Add(new FilterEntry(id, comps));
		}
		return true;
	}

	// ------------------------------------------------------------------ state (host → client)

	public static string FormatState(ConveyorState s)
	{
		string relevant = FormatEntries(s.Relevant, MaxRelevantChars, out bool truncated);
		return Format(new[]
		{
			new KeyValuePair<string, string>("app", I(s.Appliance)),
			new KeyValuePair<string, string>("sm", s.Smart ? "1" : "0"),
			new KeyValuePair<string, string>("rt", s.Rotatable ? "1" : "0"),
			new KeyValuePair<string, string>("f", I(s.Filter)),
			new KeyValuePair<string, string>("fc", JoinInts(s.FilterComps ?? new int[0], '.')),
			new KeyValuePair<string, string>("fw", I(CornerMath.Wrap(s.Facing))),
			new KeyValuePair<string, string>("tg", I(s.Target)),
			new KeyValuePair<string, string>("tr", s.Truncated || truncated ? "1" : "0"),
			new KeyValuePair<string, string>("rel", relevant)
		});
	}

	public static bool TryParseState(string text, out ConveyorState s)
	{
		s = new ConveyorState();
		if (!TryParse(text, out Dictionary<string, string> d))
		{
			return false;
		}
		int smart = 0, rot = 0, tr = 0;
		if (!GetInt(d, "app", ref s.Appliance) || !GetInt(d, "sm", ref smart) || !GetInt(d, "rt", ref rot) || !GetInt(d, "f", ref s.Filter) || !GetInt(d, "fw", ref s.Facing) || !GetInt(d, "tg", ref s.Target) || !GetInt(d, "tr", ref tr))
		{
			return false;
		}
		s.Smart = smart != 0;
		s.Rotatable = rot != 0;
		s.Truncated = tr != 0;
		s.Facing = CornerMath.Wrap(s.Facing);
		if (!TryParseInts(d.TryGetValue("fc", out string fc) ? fc : "", '.', out s.FilterComps) || s.FilterComps.Length > MaxComponents)
		{
			return false;
		}
		if (!TryParseEntries(d.TryGetValue("rel", out string rel) ? rel : "", out s.Relevant))
		{
			return false;
		}
		return true;
	}

	// ------------------------------------------------------------------ set (client → host)

	public static string FormatSet(ConveyorSet r)
	{
		List<KeyValuePair<string, string>> pairs = new List<KeyValuePair<string, string>>
		{
			new KeyValuePair<string, string>("x", I(r.X)),
			new KeyValuePair<string, string>("z", I(r.Z))
		};
		if (r.HasFilter)
		{
			pairs.Add(new KeyValuePair<string, string>("f", I(r.Filter)));
			pairs.Add(new KeyValuePair<string, string>("fc", r.Filter == 0 ? "" : JoinInts(r.FilterComps ?? new int[0], '.')));
		}
		if (r.HasDirection)
		{
			pairs.Add(new KeyValuePair<string, string>("io", I(r.Input) + "," + I(r.Output)));
		}
		return Format(pairs);
	}

	/// <summary>Parses and validates a request (sides 0..3 and different, components 1..15 for a filter, none for a clear).</summary>
	public static bool TryParseSet(string text, out ConveyorSet r, out string error)
	{
		r = new ConveyorSet();
		error = null;
		if (!TryParse(text, out Dictionary<string, string> d) || !d.ContainsKey("x") || !d.ContainsKey("z") || !GetInt(d, "x", ref r.X) || !GetInt(d, "z", ref r.Z))
		{
			error = "bad request";
			return false;
		}
		if (d.ContainsKey("f"))
		{
			r.HasFilter = true;
			if (!GetInt(d, "f", ref r.Filter) || !TryParseInts(d.TryGetValue("fc", out string fc) ? fc : "", '.', out r.FilterComps))
			{
				error = "bad filter";
				return false;
			}
			if (r.Filter == 0 ? r.FilterComps.Length != 0 : r.FilterComps.Length == 0 || r.FilterComps.Length > MaxComponents)
			{
				error = "bad filter components";
				return false;
			}
		}
		if (d.TryGetValue("io", out string io))
		{
			r.HasDirection = true;
			if (!TryParseInts(io, ',', out int[] sides) || sides.Length != 2 || sides[0] < 0 || sides[0] > 3 || sides[1] < 0 || sides[1] > 3 || sides[0] == sides[1])
			{
				error = "bad direction";
				return false;
			}
			r.Input = sides[0];
			r.Output = sides[1];
		}
		if (!r.HasFilter && !r.HasDirection)
		{
			error = "nothing to set";
			return false;
		}
		return true;
	}

	/// <summary>The same text as QolNet.ModuleOffError (Core; this file stays free of game / Core references for the offline tests).</summary>
	public const string ModuleOffCode = "module off";

	/// <summary>
	/// L10n key of a refusal code: host Apply ("gone", "not-smart", "not-corner", "bad-item", "bad-direction"), TryParseSet, the
	/// host handler ("no game"), QolNet ("module off", "timeout") and the client ("no connection"). Null = unknown (the UI then shows
	/// the generic line with the code).
	/// </summary>
	public static string ErrorKey(string error)
	{
		switch (error)
		{
			case "gone":
				return "conv.err.gone";
			case "not-smart":
				return "conv.err.notSmart";
			case "not-corner":
				return "conv.err.notCorner";
			case "bad-item":
				return "conv.err.badItem";
			case "bad-direction":
			case "bad direction":
				return "conv.err.badDirection";
			case "bad request":
			case "bad filter":
			case "bad filter components":
			case "nothing to set":
				return "conv.err.badRequest";
			case ModuleOffCode:
				return "conv.err.moduleOff";
			case "no game":
				return "conv.err.noGame";
			case "no connection":
				return "conv.err.noConnection";
			case "timeout":
				return "conv.err.timeout";
			default:
				return null;
		}
	}
}
