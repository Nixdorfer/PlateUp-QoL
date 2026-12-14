using System;
using System.Collections.Generic;
using System.Globalization;
using System.Linq;
using System.Text;
using PlateUpQoL.Core.Settings;

namespace PlateUpQoL.Core.Gdo;

/// <summary>One registered custom GDO: saved as <see cref="VanillaId" />, restored from the side file (design §1 contract, WP03).</summary>
public sealed class QolGdoSwapRule
{
	public readonly int CustomId;

	public readonly int VanillaId;

	/// <summary>Short owner key ("takeout.shelf", "dish.cabinet"): labels the side-file records, never an id.</summary>
	public readonly string SidecarKey;

	public QolGdoSwapRule(int customId, int vanillaId, string sidecarKey)
	{
		CustomId = customId;
		VanillaId = vanillaId;
		SidecarKey = sidecarKey;
	}

	public override string ToString() => SidecarKey + " " + CustomId + " -> " + VanillaId;
}

/// <summary>
/// The swap table (pure, offline-tested). One rule per custom id; a custom id is never a vanilla id of another rule (a saved
/// id must be vanilla), and a vanilla id is never itself registered as custom.
/// </summary>
public sealed class QolGdoSwapRegistry
{
	private readonly Dictionary<int, QolGdoSwapRule> _rules = new Dictionary<int, QolGdoSwapRule>();

	public int Count => _rules.Count;

	public IEnumerable<QolGdoSwapRule> Rules => _rules.Values;

	/// <summary>
	/// Adds or replaces the rule of <paramref name="customId" />. Throws <see cref="ArgumentException" /> on 0 ids, equal ids, an
	/// empty key, or a chain (the vanilla id is registered as custom / the custom id is another rule's vanilla id).
	/// </summary>
	public QolGdoSwapRule Register(int customId, int vanillaId, string sidecarKey)
	{
		if (customId == 0 || vanillaId == 0)
		{
			throw new ArgumentException("GDO swap: ids must be non-zero (" + customId + " -> " + vanillaId + ")");
		}
		if (customId == vanillaId)
		{
			throw new ArgumentException("GDO swap: custom id equals vanilla id " + customId);
		}
		if (string.IsNullOrWhiteSpace(sidecarKey))
		{
			throw new ArgumentException("GDO swap: empty sidecar key for " + customId);
		}
		if (_rules.ContainsKey(vanillaId))
		{
			throw new ArgumentException("GDO swap: vanilla id " + vanillaId + " is itself a registered custom id");
		}
		foreach (QolGdoSwapRule r in _rules.Values)
		{
			if (r.VanillaId == customId)
			{
				throw new ArgumentException("GDO swap: custom id " + customId + " is the vanilla id of " + r);
			}
		}
		QolGdoSwapRule rule = new QolGdoSwapRule(customId, vanillaId, sidecarKey.Trim());
		_rules[customId] = rule;
		return rule;
	}

	public bool Unregister(int customId) => _rules.Remove(customId);

	public void Clear() => _rules.Clear();

	public bool IsCustom(int id) => _rules.ContainsKey(id);

	public bool TryGet(int customId, out QolGdoSwapRule rule) => _rules.TryGetValue(customId, out rule);

	/// <summary>The id as saved: the vanilla id of a registered custom id, else the id itself.</summary>
	public int ToVanilla(int id) => _rules.TryGetValue(id, out QolGdoSwapRule r) ? r.VanillaId : id;
}

/// <summary>One id-carrying component value of a persisted entity: kind ("app", "bp", ...), position key, id.</summary>
public struct QolGdoSlotEntry
{
	public string Kind;

	public string Pos;

	public int Id;

	public QolGdoSlotEntry(string kind, string pos, int id)
	{
		Kind = kind;
		Pos = pos;
		Id = id;
	}

	public string Text => Kind + "@" + Pos + "=" + Id.ToString(CultureInfo.InvariantCulture);
}

/// <summary>Position keys: milli-units, invariant ("1500,0,-2000"); entities without a position share <see cref="None" />.</summary>
public static class QolGdoPos
{
	public const string None = "-";

	public static string Key(float x, float y, float z)
	{
		return Milli(x) + "," + Milli(y) + "," + Milli(z);
	}

	private static string Milli(float v)
	{
		long m = (long)Math.Round(v * 1000.0, MidpointRounding.AwayFromZero);
		return m.ToString(CultureInfo.InvariantCulture);
	}
}

/// <summary>A swapped value: where it was, what it is saved as, what it really is, and the owner's extra state.</summary>
public sealed class QolGdoRecord
{
	public string Kind;

	public string Pos;

	public int VanillaId;

	public int CustomId;

	public string Key;

	/// <summary>Owner state from its save hook (may be null).</summary>
	public string Extra;

	public QolGdoRecord Clone() => (QolGdoRecord)MemberwiseClone();
}

/// <summary>
/// World signature: FNV-1a 64 over the sorted entry texts of every id-carrying persisted value (as saved, i.e. vanilla ids),
/// plus the sorted FNV-1a 32 hash of each entry (for the near match). The world that is loaded is the world that was saved,
/// so the load computes the same signature and finds its snapshot exactly.
/// </summary>
public static class QolGdoSignature
{
	public static ulong Compute(IEnumerable<QolGdoSlotEntry> entries, out uint[] hashes)
	{
		List<string> texts = entries.Select(e => e.Text).ToList();
		texts.Sort(StringComparer.Ordinal);
		ulong h = 14695981039346656037UL;
		List<uint> list = new List<uint>(texts.Count);
		foreach (string t in texts)
		{
			foreach (byte b in Encoding.UTF8.GetBytes(t))
			{
				h ^= b;
				h *= 1099511628211UL;
			}
			h ^= 0x0A;
			h *= 1099511628211UL;
			list.Add(Hash32(t));
		}
		list.Sort();
		hashes = list.ToArray();
		return h;
	}

	public static uint Hash32(string text)
	{
		uint h = 2166136261u;
		foreach (byte b in Encoding.UTF8.GetBytes(text))
		{
			h ^= b;
			h *= 16777619u;
		}
		return h;
	}

	/// <summary>Size of the symmetric difference of two sorted multisets.</summary>
	public static int SymmetricDifference(uint[] a, uint[] b)
	{
		a = a ?? new uint[0];
		b = b ?? new uint[0];
		int i = 0;
		int j = 0;
		int diff = 0;
		while (i < a.Length && j < b.Length)
		{
			if (a[i] == b[j])
			{
				i++;
				j++;
			}
			else if (a[i] < b[j])
			{
				diff++;
				i++;
			}
			else
			{
				diff++;
				j++;
			}
		}
		return diff + (a.Length - i) + (b.Length - j);
	}
}

/// <summary>One save: its signatures (before / after the other systems' save hooks), seed, time, world hashes and swapped records.</summary>
public sealed class QolGdoSnapshot
{
	public string Seed = "";

	/// <summary>Unix seconds of the save.</summary>
	public long Saved;

	public readonly List<ulong> Signatures = new List<ulong>();

	public uint[] World = new uint[0];

	public readonly List<QolGdoRecord> Records = new List<QolGdoRecord>();

	public bool Matches(ulong signature) => Signatures.Contains(signature);
}

/// <summary>
/// The side file (<c>PlateUpQoL/gdo-swap.json</c>): the newest <see cref="Capacity" /> snapshots of every restaurant. Pure and
/// offline-tested; the game adapter reads / writes it around each full-world save / load.
/// </summary>
public sealed class QolGdoSidecar
{
	public const int Capacity = 64;

	public const int Version = 1;

	public readonly List<QolGdoSnapshot> Snapshots = new List<QolGdoSnapshot>();

	/// <summary>Adds a snapshot (newest last); one with a shared signature is replaced; the oldest beyond <see cref="Capacity" /> are dropped.</summary>
	public void Put(QolGdoSnapshot snap)
	{
		Snapshots.RemoveAll(s => s.Signatures.Any(snap.Matches));
		Snapshots.Add(snap);
		while (Snapshots.Count > Capacity)
		{
			Snapshots.RemoveAt(0);
		}
	}

	/// <summary>
	/// Whether a save writes a snapshot. Always with records. Without records only when the saved world holds a vanilla stand-in
	/// value (<paramref name="hasStandIn" />) and an older snapshot of this restaurant exists (same <paramref name="seed" />; any
	/// snapshot when the seed is unknown): the empty snapshot then replaces / outranks it, so a vanilla counter placed where a
	/// custom shelf stood is not turned back into the shelf on load (WP03 review #1).
	/// </summary>
	public bool ShouldWrite(string seed, int records, bool hasStandIn)
	{
		if (records > 0)
		{
			return true;
		}
		if (!hasStandIn)
		{
			return false;
		}
		return string.IsNullOrEmpty(seed) ? Snapshots.Count > 0 : Snapshots.Any(s => s.Seed == seed);
	}

	/// <summary>The newest snapshot with this exact world signature, or null.</summary>
	public QolGdoSnapshot FindExact(ulong signature)
	{
		for (int i = Snapshots.Count - 1; i >= 0; i--)
		{
			if (Snapshots[i].Matches(signature))
			{
				return Snapshots[i];
			}
		}
		return null;
	}

	/// <summary>
	/// The snapshot of the same restaurant (<paramref name="seed" />, non-empty) whose world differs from <paramref name="world" /> by
	/// at most <paramref name="maxDiff" /> entries (smallest difference, then newest), or null. A fallback for a world that another
	/// save hook changed after ours ran; the adapter still requires every record to find its value.
	/// </summary>
	public QolGdoSnapshot FindNear(string seed, uint[] world, int maxDiff, out int diff)
	{
		diff = int.MaxValue;
		QolGdoSnapshot best = null;
		if (string.IsNullOrEmpty(seed))
		{
			return null;
		}
		for (int i = Snapshots.Count - 1; i >= 0; i--)
		{
			QolGdoSnapshot s = Snapshots[i];
			if (s.Seed != seed)
			{
				continue;
			}
			int d = QolGdoSignature.SymmetricDifference(s.World, world);
			if (d <= maxDiff && d < diff)
			{
				diff = d;
				best = s;
			}
		}
		return best;
	}

	public string ToJson()
	{
		List<object> snaps = new List<object>();
		foreach (QolGdoSnapshot s in Snapshots)
		{
			List<object> recs = new List<object>();
			foreach (QolGdoRecord r in s.Records)
			{
				recs.Add(new List<object> { r.Kind, r.Pos, (long)r.VanillaId, (long)r.CustomId, r.Key ?? "", r.Extra });
			}
			StringBuilder world = new StringBuilder(s.World.Length * 8);
			foreach (uint w in s.World)
			{
				world.Append(w.ToString("x8", CultureInfo.InvariantCulture));
			}
			snaps.Add(new Dictionary<string, object>(StringComparer.Ordinal)
			{
				["seed"] = s.Seed ?? "",
				["saved"] = s.Saved,
				["sigs"] = s.Signatures.Select(x => (object)x.ToString("x16", CultureInfo.InvariantCulture)).ToList(),
				["world"] = world.ToString(),
				["records"] = recs
			});
		}
		Dictionary<string, object> doc = new Dictionary<string, object>(StringComparer.Ordinal)
		{
			["_comment"] = "PlateUp QoL: custom appliances saved as vanilla ones (QolGdoSaveSwap). Records: [kind, position, saved id, real id, owner, extra]. Safe to delete (custom appliances then load as their vanilla stand-ins).",
			["version"] = (long)Version,
			["snapshots"] = snaps
		};
		return MiniJson.Serialize(doc, pretty: true);
	}

	/// <summary>Reads a side file; a malformed snapshot is skipped, a malformed file gives an empty side file.</summary>
	public static QolGdoSidecar FromJson(string json)
	{
		QolGdoSidecar file = new QolGdoSidecar();
		if (string.IsNullOrWhiteSpace(json) || !MiniJson.TryParseObject(json, out Dictionary<string, object> doc))
		{
			return file;
		}
		if (!(doc.TryGetValue("snapshots", out object so) && so is List<object> snaps))
		{
			return file;
		}
		foreach (object o in snaps)
		{
			try
			{
				if (!(o is Dictionary<string, object> d))
				{
					continue;
				}
				QolGdoSnapshot s = new QolGdoSnapshot
				{
					Seed = d.TryGetValue("seed", out object seed) ? seed as string ?? "" : "",
					Saved = d.TryGetValue("saved", out object saved) ? Convert.ToInt64(saved, CultureInfo.InvariantCulture) : 0L
				};
				if (d.TryGetValue("sigs", out object sigs) && sigs is List<object> sl)
				{
					foreach (object x in sl)
					{
						s.Signatures.Add(ulong.Parse((string)x, NumberStyles.HexNumber, CultureInfo.InvariantCulture));
					}
				}
				string world = d.TryGetValue("world", out object w) ? w as string ?? "" : "";
				uint[] hashes = new uint[world.Length / 8];
				for (int i = 0; i < hashes.Length; i++)
				{
					hashes[i] = uint.Parse(world.Substring(i * 8, 8), NumberStyles.HexNumber, CultureInfo.InvariantCulture);
				}
				s.World = hashes;
				if (d.TryGetValue("records", out object rs) && rs is List<object> rl)
				{
					foreach (object ro in rl)
					{
						if (ro is List<object> r && r.Count >= 5)
						{
							s.Records.Add(new QolGdoRecord
							{
								Kind = (string)r[0],
								Pos = (string)r[1],
								VanillaId = (int)Convert.ToInt64(r[2], CultureInfo.InvariantCulture),
								CustomId = (int)Convert.ToInt64(r[3], CultureInfo.InvariantCulture),
								Key = r[4] as string ?? "",
								Extra = r.Count >= 6 ? r[5] as string : null
							});
						}
					}
				}
				if (s.Signatures.Count > 0)
				{
					file.Snapshots.Add(s);
				}
			}
			catch (Exception)
			{
				// one bad snapshot does not cost the others
			}
		}
		return file;
	}
}

/// <summary>
/// Pairs records with live values: same kind + position + saved (vanilla) id; within a group records and candidates pair in
/// order. Pure; the adapter passes the candidates in a stable order.
/// </summary>
public static class QolGdoMatcher
{
	/// <summary>(record index, candidate index) pairs; <paramref name="unmatched" /> = records without a candidate.</summary>
	public static List<(int record, int candidate)> Assign(IList<QolGdoRecord> records, IList<QolGdoSlotEntry> candidates, out int unmatched)
	{
		Dictionary<string, Queue<int>> free = new Dictionary<string, Queue<int>>(StringComparer.Ordinal);
		for (int i = 0; i < candidates.Count; i++)
		{
			string key = candidates[i].Text;
			if (!free.TryGetValue(key, out Queue<int> q))
			{
				q = new Queue<int>();
				free[key] = q;
			}
			q.Enqueue(i);
		}
		List<(int, int)> pairs = new List<(int, int)>();
		unmatched = 0;
		for (int r = 0; r < records.Count; r++)
		{
			QolGdoRecord rec = records[r];
			string key = new QolGdoSlotEntry(rec.Kind, rec.Pos, rec.VanillaId).Text;
			if (free.TryGetValue(key, out Queue<int> q) && q.Count > 0)
			{
				pairs.Add((r, q.Dequeue()));
			}
			else
			{
				unmatched++;
			}
		}
		return pairs;
	}
}
