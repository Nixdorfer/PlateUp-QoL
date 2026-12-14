using System;
using System.Collections.Generic;
using PlateUpQoL.Core.Settings;

namespace PlateUpQoL.OrderHud;

/// <summary>A decoded <c>orders.hud</c> push.</summary>
public sealed class OrderHudSnapshot
{
	/// <summary>The most urgent entries (at most <see cref="OrderHudRules.MaxPushed"/>), sorted.</summary>
	public readonly List<OrderHudEntry> Entries = new List<OrderHudEntry>();

	/// <summary>All open orders on the host (≥ Entries.Count; the rest are only counted in "+N").</summary>
	public int Total;

	/// <summary>Host push counter.</summary>
	public long Seq;
}

/// <summary>
/// Wire format of the host push <c>orders.hud</c> (QolNetTopics.OrdersHud): <c>{"v":1,"n":seq,"t":total,"e":[[id,item,[components],remain,
/// totalSec,rate,kind,share,extra],...]}</c>, seconds rounded to 0.01. Pure (MiniJson); unknown versions decode to null.
/// </summary>
public static class OrderHudCodec
{
	public const int Version = 1;

	public static string Encode(IList<OrderHudEntry> sorted, int total, long seq)
	{
		List<object> rows = new List<object>();
		int n = sorted == null ? 0 : Math.Min(sorted.Count, OrderHudRules.MaxPushed);
		for (int i = 0; i < n; i++)
		{
			OrderHudEntry e = sorted[i];
			List<object> comps = new List<object>();
			foreach (int c in e.Components ?? OrderHudEntry.NoComponents)
			{
				comps.Add((long)c);
			}
			rows.Add(new List<object>
			{
				e.Id ?? "",
				(long)e.ItemId,
				comps,
				Round(e.RemainSec),
				Round(e.TotalSec),
				Round(e.Rate),
				(long)e.Kind,
				(long)Math.Max(1, e.ShareCount),
				e.IsExtra ? 1L : 0L
			});
		}
		Dictionary<string, object> root = new Dictionary<string, object>
		{
			["v"] = (long)Version,
			["n"] = seq,
			["t"] = (long)Math.Max(total, n),
			["e"] = rows
		};
		return MiniJson.Serialize(root);
	}

	private static double Round(float v)
	{
		if (float.IsNaN(v) || float.IsInfinity(v))
		{
			return 0d;
		}
		return Math.Round(v, 2);
	}

	/// <summary>Null on malformed input or another version.</summary>
	public static OrderHudSnapshot Decode(string json)
	{
		if (!MiniJson.TryParseObject(json, out Dictionary<string, object> root))
		{
			return null;
		}
		if (Long(root, "v") != Version || !(root.TryGetValue("e", out object eo) && eo is List<object> rows))
		{
			return null;
		}
		OrderHudSnapshot snap = new OrderHudSnapshot { Seq = Long(root, "n") };
		foreach (object ro in rows)
		{
			if (!(ro is List<object> r) || r.Count < 9 || !(r[0] is string id) || !(r[2] is List<object> co))
			{
				return null;
			}
			int[] comps = new int[co.Count];
			for (int i = 0; i < co.Count; i++)
			{
				comps[i] = (int)Num(co[i]);
			}
			int kind = (int)Num(r[6]);
			snap.Entries.Add(new OrderHudEntry
			{
				Id = id,
				ItemId = (int)Num(r[1]),
				Components = comps.Length == 0 ? OrderHudEntry.NoComponents : comps,
				RemainSec = Math.Max(0f, (float)Num(r[3])),
				TotalSec = Num(r[4]) > 0d ? (float)Num(r[4]) : 1f,
				Rate = Math.Max(0f, (float)Num(r[5])),
				Kind = kind == 1 ? OrderHudKind.Takeout : OrderHudKind.DineIn,
				ShareCount = Math.Max(1, (int)Num(r[7])),
				IsExtra = Num(r[8]) != 0d
			});
		}
		snap.Total = (int)Math.Max(snap.Entries.Count, Long(root, "t"));
		return snap;
	}

	private static long Long(Dictionary<string, object> d, string key) => d.TryGetValue(key, out object v) ? (long)Num(v) : 0L;

	private static double Num(object v)
	{
		switch (v)
		{
			case long l:
				return l;
			case double d:
				return double.IsNaN(d) || double.IsInfinity(d) ? 0d : d;
			case int i:
				return i;
			default:
				return 0d;
		}
	}
}

/// <summary>
/// Every player's view of the host's orders: the last push and when it arrived; <see cref="Current"/> extrapolates the patience
/// between pushes (design: the bars do not stall). Pure; the view keeps one instance.
/// </summary>
public sealed class OrderHudClientState
{
	public OrderHudSnapshot Last { get; private set; }

	public float ReceivedAt { get; private set; } = -1f;

	public int Received { get; private set; }

	public void Apply(OrderHudSnapshot snap, float now)
	{
		if (snap == null)
		{
			return;
		}
		Last = snap;
		ReceivedAt = now;
		Received++;
	}

	public void Clear()
	{
		Last = null;
		ReceivedAt = -1f;
	}

	public bool IsStale(float now) => Last == null || now - ReceivedAt > OrderHudRules.StaleAfter;

	/// <summary>Total open orders (0 when stale).</summary>
	public int Total(float now) => IsStale(now) ? 0 : Last.Total;

	/// <summary>The pushed entries with extrapolated seconds, re-sorted (empty when stale).</summary>
	public List<OrderHudEntry> Current(float now)
	{
		List<OrderHudEntry> list = new List<OrderHudEntry>();
		if (IsStale(now))
		{
			return list;
		}
		float elapsed = now - ReceivedAt;
		foreach (OrderHudEntry e in Last.Entries)
		{
			OrderHudEntry c = e.Clone();
			c.RemainSec = OrderHudRules.Extrapolate(e, elapsed);
			list.Add(c);
		}
		OrderHudRules.Sort(list);
		return list;
	}
}
