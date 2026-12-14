using System;
using System.Collections.Generic;
using System.Globalization;
using System.Text;

namespace PlateUpQoL.Desks.Logic;

/// <summary>One saved state of the desk settings (cabinets by tile position; order / disabled by index into Cabs).</summary>
public sealed class DeskSnapshot
{
	public sealed class Cab
	{
		public int X;

		public int Z;

		public int ChosenUpgrade;

		public int ChosenEnchant;

		public int ChosenFor;
	}

	public int Day;

	public readonly List<Cab> Cabs = new List<Cab>();

	public readonly List<int>[] Order = new List<int>[DeskKinds.Count];

	public readonly List<int>[] Disabled = new List<int>[DeskKinds.Count];

	public DeskSnapshot()
	{
		for (int k = 0; k < DeskKinds.Count; k++)
		{
			Order[k] = new List<int>();
			Disabled[k] = new List<int>();
		}
	}

	public static DeskSnapshot Capture(DeskModel model, int day)
	{
		DeskSnapshot snap = new DeskSnapshot { Day = day };
		Dictionary<int, int> index = new Dictionary<int, int>();
		List<int> ids = new List<int>(model.Cabinets.Keys);
		ids.Sort();
		foreach (int id in ids)
		{
			CabinetInfo c = model.Cabinets[id];
			index[id] = snap.Cabs.Count;
			snap.Cabs.Add(new Cab { X = c.PosX, Z = c.PosZ, ChosenUpgrade = c.ChosenUpgrade, ChosenEnchant = c.ChosenEnchant, ChosenFor = c.ChosenFor });
		}
		for (int k = 0; k < DeskKinds.Count; k++)
		{
			foreach (int id in model.Order[k])
			{
				if (index.TryGetValue(id, out var i))
				{
					snap.Order[k].Add(i);
				}
			}
			foreach (int id in model.Disabled[k])
			{
				if (index.TryGetValue(id, out var i))
				{
					snap.Disabled[k].Add(i);
				}
			}
			snap.Disabled[k].Sort();
		}
		return snap;
	}

	/// <summary>
	/// Applies a saved state to a model whose live cabinets are already registered. Cabinets are matched by exact tile;
	/// unmatched live cabinets keep their current place after the restored ones; saved entries with no cabinet are dropped.
	/// Returns how many cabinets were matched.
	/// </summary>
	public int RestoreInto(DeskModel model)
	{
		Dictionary<long, int> liveByPos = new Dictionary<long, int>();
		foreach (CabinetInfo c in model.Cabinets.Values)
		{
			long key = PosKey(c.PosX, c.PosZ);
			if (!liveByPos.ContainsKey(key) || c.Id < liveByPos[key])
			{
				liveByPos[key] = c.Id;
			}
		}
		int[] bound = new int[Cabs.Count];
		HashSet<int> used = new HashSet<int>();
		int matched = 0;
		for (int i = 0; i < Cabs.Count; i++)
		{
			if (liveByPos.TryGetValue(PosKey(Cabs[i].X, Cabs[i].Z), out var id) && used.Add(id))
			{
				bound[i] = id;
				matched++;
				CabinetInfo live = model.Cabinets[id];
				live.ChosenUpgrade = Cabs[i].ChosenUpgrade;
				live.ChosenEnchant = Cabs[i].ChosenEnchant;
				live.ChosenFor = Cabs[i].ChosenFor;
			}
		}
		for (int k = 0; k < DeskKinds.Count; k++)
		{
			List<int> order = new List<int>();
			foreach (int i in Order[k])
			{
				if (i >= 0 && i < bound.Length && bound[i] != 0 && !order.Contains(bound[i]))
				{
					order.Add(bound[i]);
				}
			}
			foreach (int id in model.Order[k])
			{
				if (!order.Contains(id))
				{
					order.Add(id);
				}
			}
			model.Order[k].Clear();
			model.Order[k].AddRange(order);
			HashSet<int> disabled = new HashSet<int>();
			foreach (int id in model.Disabled[k])
			{
				if (!used.Contains(id))
				{
					disabled.Add(id);
				}
			}
			foreach (int i in Disabled[k])
			{
				if (i >= 0 && i < bound.Length && bound[i] != 0)
				{
					disabled.Add(bound[i]);
				}
			}
			model.Disabled[k].Clear();
			model.Disabled[k].UnionWith(disabled);
		}
		model.Touch();
		return matched;
	}

	private static long PosKey(int x, int z)
	{
		return ((long)x << 32) ^ (uint)z;
	}
}

/// <summary>
/// The side file next to the save (never inside it): PlateUpQoL/desks/&lt;restaurant&gt;.json. It keeps the last few
/// snapshots by day so restarting a day or loading a backup finds the matching one.
/// </summary>
public sealed class DeskSidecar
{
	public const int Format = 1;

	public const int Keep = 3;

	/// <summary>Restaurant fingerprint (seed + setting); a file whose fingerprint differs is ignored.</summary>
	public string Fingerprint = "";

	public readonly List<DeskSnapshot> Snapshots = new List<DeskSnapshot>();

	/// <summary>Replaces the snapshot of the same day and keeps only the <see cref="Keep" /> latest days.</summary>
	public void Put(DeskSnapshot snap)
	{
		Snapshots.RemoveAll((DeskSnapshot s) => s.Day == snap.Day);
		Snapshots.Add(snap);
		Snapshots.Sort((DeskSnapshot a, DeskSnapshot b) => b.Day.CompareTo(a.Day));
		while (Snapshots.Count > Keep)
		{
			Snapshots.RemoveAt(Snapshots.Count - 1);
		}
	}

	/// <summary>The snapshot for <paramref name="day" />, else the closest day (ties: the earlier one).</summary>
	public DeskSnapshot Pick(int day)
	{
		DeskSnapshot best = null;
		foreach (DeskSnapshot s in Snapshots)
		{
			if (best == null)
			{
				best = s;
				continue;
			}
			int d = Math.Abs(s.Day - day);
			int bd = Math.Abs(best.Day - day);
			if (d < bd || (d == bd && s.Day < best.Day))
			{
				best = s;
			}
		}
		return best;
	}

	public static string FileNameFor(string fingerprint)
	{
		StringBuilder sb = new StringBuilder();
		foreach (char ch in fingerprint ?? "")
		{
			sb.Append((char.IsLetterOrDigit(ch) || ch == '-' || ch == '_') ? ch : '_');
		}
		if (sb.Length == 0)
		{
			sb.Append("unknown");
		}
		return "restaurant-" + sb + ".json";
	}

	// ------------------------------------------------------------------ JSON

	public string ToJson()
	{
		StringBuilder sb = new StringBuilder();
		sb.Append("{\r\n  \"format\": ").Append(Format).Append(",\r\n  \"fingerprint\": ").Append(MiniJson.Quote(Fingerprint)).Append(",\r\n  \"snapshots\": [");
		for (int s = 0; s < Snapshots.Count; s++)
		{
			DeskSnapshot snap = Snapshots[s];
			sb.Append((s > 0) ? ",\r\n    {" : "\r\n    {");
			sb.Append("\"day\": ").Append(I(snap.Day)).Append(", \"cabs\": [");
			for (int i = 0; i < snap.Cabs.Count; i++)
			{
				DeskSnapshot.Cab c = snap.Cabs[i];
				if (i > 0)
				{
					sb.Append(", ");
				}
				sb.Append("[").Append(I(c.X)).Append(",").Append(I(c.Z)).Append(",").Append(I(c.ChosenUpgrade)).Append(",").Append(I(c.ChosenEnchant)).Append(",").Append(I(c.ChosenFor)).Append("]");
			}
			sb.Append("], \"order\": ").Append(Lists(snap.Order)).Append(", \"disabled\": ").Append(Lists(snap.Disabled)).Append("}");
		}
		sb.Append("\r\n  ]\r\n}\r\n");
		return sb.ToString();
	}

	public static DeskSidecar FromJson(string json)
	{
		if (!(MiniJson.Parse(json) is Dictionary<string, object> root))
		{
			return null;
		}
		if (!root.TryGetValue("format", out var format) || Convert.ToInt32(format, CultureInfo.InvariantCulture) != Format)
		{
			return null;
		}
		DeskSidecar file = new DeskSidecar { Fingerprint = (root.TryGetValue("fingerprint", out var fp) ? (fp as string) : null) ?? "" };
		if (root.TryGetValue("snapshots", out var snaps) && snaps is List<object> list)
		{
			foreach (object o in list)
			{
				if (!(o is Dictionary<string, object> s))
				{
					continue;
				}
				DeskSnapshot snap = new DeskSnapshot { Day = Int(s, "day") };
				if (s.TryGetValue("cabs", out var cabs) && cabs is List<object> cabList)
				{
					foreach (object c in cabList)
					{
						List<int> v = Ints(c);
						if (v.Count >= 5)
						{
							snap.Cabs.Add(new DeskSnapshot.Cab { X = v[0], Z = v[1], ChosenUpgrade = v[2], ChosenEnchant = v[3], ChosenFor = v[4] });
						}
					}
				}
				ReadLists(s, "order", snap.Order);
				ReadLists(s, "disabled", snap.Disabled);
				file.Snapshots.Add(snap);
			}
		}
		return file;
	}

	private static string Lists(List<int>[] lists)
	{
		StringBuilder sb = new StringBuilder("[");
		for (int k = 0; k < lists.Length; k++)
		{
			if (k > 0)
			{
				sb.Append(", ");
			}
			sb.Append("[");
			for (int i = 0; i < lists[k].Count; i++)
			{
				if (i > 0)
				{
					sb.Append(",");
				}
				sb.Append(I(lists[k][i]));
			}
			sb.Append("]");
		}
		return sb.Append("]").ToString();
	}

	private static void ReadLists(Dictionary<string, object> s, string key, List<int>[] into)
	{
		if (!s.TryGetValue(key, out var value) || !(value is List<object> outer))
		{
			return;
		}
		for (int k = 0; k < into.Length && k < outer.Count; k++)
		{
			into[k].AddRange(Ints(outer[k]));
		}
	}

	private static List<int> Ints(object o)
	{
		List<int> result = new List<int>();
		if (o is List<object> list)
		{
			foreach (object v in list)
			{
				if (v is double d)
				{
					result.Add((int)d);
				}
			}
		}
		return result;
	}

	private static int Int(Dictionary<string, object> s, string key)
	{
		return (s.TryGetValue(key, out var v) && v is double d) ? (int)d : 0;
	}

	private static string I(int value)
	{
		return value.ToString(CultureInfo.InvariantCulture);
	}
}

/// <summary>Tiny JSON reader (objects, arrays, numbers as double, strings, true/false/null). The game's runtime has no JSON library we can rely on.</summary>
public static class MiniJson
{
	public static object Parse(string text)
	{
		if (string.IsNullOrEmpty(text))
		{
			return null;
		}
		int i = 0;
		try
		{
			object value = Value(text, ref i);
			Skip(text, ref i);
			return (i == text.Length) ? value : null;
		}
		catch (FormatException)
		{
			return null;
		}
	}

	public static string Quote(string s)
	{
		StringBuilder sb = new StringBuilder("\"");
		foreach (char ch in s ?? "")
		{
			switch (ch)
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
				if (ch < ' ')
				{
					sb.Append("\\u").Append(((int)ch).ToString("x4", CultureInfo.InvariantCulture));
				}
				else
				{
					sb.Append(ch);
				}
				break;
			}
		}
		return sb.Append('"').ToString();
	}

	private static void Skip(string t, ref int i)
	{
		while (i < t.Length && char.IsWhiteSpace(t[i]))
		{
			i++;
		}
	}

	private static object Value(string t, ref int i)
	{
		Skip(t, ref i);
		if (i >= t.Length)
		{
			throw new FormatException("end of input");
		}
		char c = t[i];
		if (c == '{')
		{
			i++;
			Dictionary<string, object> obj = new Dictionary<string, object>();
			Skip(t, ref i);
			if (i < t.Length && t[i] == '}')
			{
				i++;
				return obj;
			}
			while (true)
			{
				Skip(t, ref i);
				string key = Str(t, ref i);
				Skip(t, ref i);
				Expect(t, ref i, ':');
				obj[key] = Value(t, ref i);
				Skip(t, ref i);
				if (i < t.Length && t[i] == ',')
				{
					i++;
					continue;
				}
				Expect(t, ref i, '}');
				return obj;
			}
		}
		if (c == '[')
		{
			i++;
			List<object> list = new List<object>();
			Skip(t, ref i);
			if (i < t.Length && t[i] == ']')
			{
				i++;
				return list;
			}
			while (true)
			{
				list.Add(Value(t, ref i));
				Skip(t, ref i);
				if (i < t.Length && t[i] == ',')
				{
					i++;
					continue;
				}
				Expect(t, ref i, ']');
				return list;
			}
		}
		if (c == '"')
		{
			return Str(t, ref i);
		}
		if (Word(t, ref i, "true"))
		{
			return true;
		}
		if (Word(t, ref i, "false"))
		{
			return false;
		}
		if (Word(t, ref i, "null"))
		{
			return null;
		}
		int start = i;
		while (i < t.Length && ("+-.eE".IndexOf(t[i]) >= 0 || char.IsDigit(t[i])))
		{
			i++;
		}
		if (start == i || !double.TryParse(t.Substring(start, i - start), NumberStyles.Float, CultureInfo.InvariantCulture, out var number))
		{
			throw new FormatException("bad value at " + start);
		}
		return number;
	}

	private static bool Word(string t, ref int i, string word)
	{
		if (string.CompareOrdinal(t, i, word, 0, word.Length) == 0)
		{
			i += word.Length;
			return true;
		}
		return false;
	}

	private static void Expect(string t, ref int i, char ch)
	{
		if (i >= t.Length || t[i] != ch)
		{
			throw new FormatException("expected " + ch + " at " + i);
		}
		i++;
	}

	private static string Str(string t, ref int i)
	{
		Expect(t, ref i, '"');
		StringBuilder sb = new StringBuilder();
		while (i < t.Length)
		{
			char ch = t[i++];
			if (ch == '"')
			{
				return sb.ToString();
			}
			if (ch != '\\')
			{
				sb.Append(ch);
				continue;
			}
			if (i >= t.Length)
			{
				break;
			}
			char e = t[i++];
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
				if (i + 4 > t.Length)
				{
					throw new FormatException("bad escape");
				}
				sb.Append((char)int.Parse(t.Substring(i, 4), NumberStyles.HexNumber, CultureInfo.InvariantCulture));
				i += 4;
				break;
			default:
				sb.Append(e);
				break;
			}
		}
		throw new FormatException("unterminated string");
	}
}
