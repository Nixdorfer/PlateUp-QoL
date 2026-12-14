using System;
using System.Collections.Generic;
using System.Globalization;
using System.Linq;
using System.Text;

namespace PlateUpQoL.Picker.Logic;

/// <summary>
/// The starting loadout: how many free copies of each blueprint (appliance or decor ID) a new run starts with.
/// Keeps the order in which entries were first added. Pure, so it can be tested offline.
/// Text form: "id:count,id:count" (invariant culture), then "bp:id" for every entry in blueprint mode and "orig:0"
/// when the game's own starting furniture is switched off. Older versions skip those tokens (no colon-separated
/// numbers), so a downgrade keeps the entries and only loses the two settings.
/// </summary>
public sealed class LoadoutList
{
	/// <summary>Most copies of one blueprint.</summary>
	public static int MaxPerEntry = 20;

	/// <summary>Most blueprints in the whole loadout.</summary>
	public static int MaxTotal = 100;

	private readonly List<int> _order = new List<int>();

	private readonly Dictionary<int, int> _counts = new Dictionary<int, int>();

	/// <summary>Entries that arrive as a (free) blueprint letter at the door instead of placed in the restaurant.</summary>
	private readonly HashSet<int> _blueprint = new HashSet<int>();

	private const string BlueprintToken = "bp:";

	private const string OriginalToken = "orig:0";

	/// <summary>
	/// False: a new run does not get the game's own starting furniture (counters, sinks, tables, ...); see
	/// OriginalFurnitureRules for what stays. True (default): vanilla.
	/// </summary>
	public bool OriginalFurniture { get; set; } = true;

	public int Total { get; private set; }

	public int Distinct => _order.Count;

	/// <summary>(id, count) in the order entries were added.</summary>
	public IEnumerable<KeyValuePair<int, int>> Items => _order.Select((int id) => new KeyValuePair<int, int>(id, _counts[id]));

	public int Count(int id)
	{
		return _counts.TryGetValue(id, out var n) ? n : 0;
	}

	/// <summary>True when the entry arrives as a blueprint letter at the door (false: placed in the restaurant).</summary>
	public bool IsBlueprint(int id)
	{
		return _blueprint.Contains(id);
	}

	/// <summary>Switches blueprint mode of an entry that is in the list. Returns false when nothing changed.</summary>
	public bool SetBlueprint(int id, bool on)
	{
		if (!_counts.ContainsKey(id))
		{
			return false;
		}
		return on ? _blueprint.Add(id) : _blueprint.Remove(id);
	}

	/// <summary>Sets the count of one blueprint (clamped to the limits; 0 removes it). Returns the count now stored.</summary>
	public int Set(int id, int count)
	{
		int old = Count(id);
		int limit = Math.Min(MaxPerEntry, MaxTotal - (Total - old));
		int now = Math.Max(0, Math.Min(count, limit));
		if (now == old)
		{
			return now;
		}
		if (now == 0)
		{
			_counts.Remove(id);
			_order.Remove(id);
			_blueprint.Remove(id);
		}
		else
		{
			if (old == 0)
			{
				_order.Add(id);
			}
			_counts[id] = now;
		}
		Total += now - old;
		return now;
	}

	/// <summary>Adds <paramref name="delta" /> copies (negative removes). Returns how much the count actually changed.</summary>
	public int Add(int id, int delta)
	{
		int old = Count(id);
		return Set(id, old + delta) - old;
	}

	/// <summary>Removes every entry (and their blueprint mode). The original-furniture switch is a setting and stays.</summary>
	public void Clear()
	{
		_order.Clear();
		_counts.Clear();
		_blueprint.Clear();
		Total = 0;
	}

	public LoadoutList Copy()
	{
		return Parse(Encode());
	}

	public bool SameAs(LoadoutList other)
	{
		return other != null && Encode() == other.Encode();
	}

	public string Encode()
	{
		StringBuilder sb = new StringBuilder();
		foreach (int id in _order)
		{
			if (sb.Length > 0)
			{
				sb.Append(',');
			}
			sb.Append(id.ToString(CultureInfo.InvariantCulture)).Append(':').Append(_counts[id].ToString(CultureInfo.InvariantCulture));
		}
		foreach (int id in _order)
		{
			if (_blueprint.Contains(id))
			{
				sb.Append(',').Append(BlueprintToken).Append(id.ToString(CultureInfo.InvariantCulture));
			}
		}
		if (!OriginalFurniture)
		{
			sb.Append(',').Append(OriginalToken);
		}
		return (sb.Length > 0 && sb[0] == ',') ? sb.ToString(1, sb.Length - 1) : sb.ToString();
	}

	/// <summary>Reads the text form; malformed parts are skipped and the limits applied.</summary>
	public static LoadoutList Parse(string text)
	{
		LoadoutList list = new LoadoutList();
		List<int> blueprint = new List<int>();
		foreach (string raw in (text ?? "").Split(','))
		{
			string part = raw.Trim();
			if (part == OriginalToken)
			{
				list.OriginalFurniture = false;
				continue;
			}
			if (part.StartsWith(BlueprintToken, StringComparison.Ordinal))
			{
				if (int.TryParse(part.Substring(BlueprintToken.Length), NumberStyles.Integer, CultureInfo.InvariantCulture, out var bp))
				{
					blueprint.Add(bp);
				}
				continue;
			}
			int colon = part.IndexOf(':');
			if (colon > 0 && int.TryParse(part.Substring(0, colon).Trim(), NumberStyles.Integer, CultureInfo.InvariantCulture, out var id) && int.TryParse(part.Substring(colon + 1).Trim(), NumberStyles.Integer, CultureInfo.InvariantCulture, out var count) && id != 0)
			{
				list.Add(id, count);
			}
		}
		foreach (int id in blueprint)
		{
			list.SetBlueprint(id, on: true);
		}
		return list;
	}
}
