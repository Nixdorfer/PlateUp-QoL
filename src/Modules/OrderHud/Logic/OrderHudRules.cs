using System;
using System.Collections.Generic;

namespace PlateUpQoL.OrderHud;

/// <summary>One vanilla <c>CWaitingForItem</c> row of a group, as the pure rules need it.</summary>
public struct OrderHudRequest
{
	/// <summary>Stable key of the request (the request item entity), part of the cell id.</summary>
	public string Key;

	public int Member;

	/// <summary>Requested item id (the ordered dish).</summary>
	public int ItemId;

	/// <summary>Components of the requested item (multiset; order does not matter). Current state: the icon variant.</summary>
	public int[] Components;

	/// <summary>
	/// Sharing key when it differs from the current item: the original order of a piecemeal dish that was partly served
	/// (vanilla COriginalOrderBeforePiecemeal, which SatisfySimilarOrders compares instead of the shrunk CItem.Items).
	/// 0 / null = use <see cref="ItemId"/> / <see cref="Components"/>.
	/// </summary>
	public int OriginalItemId;

	public int[] OriginalComponents;

	public int KeyItemId => OriginalItemId != 0 ? OriginalItemId : ItemId;

	public int[] KeyComponents => OriginalItemId != 0 ? OriginalComponents ?? OrderHudEntry.NoComponents : Components;

	public bool Satisfied;

	/// <summary>Extra item of this order (0 = none) and its state (vanilla Extra / ExtraRequested / ExtraSatisfied).</summary>
	public int Extra;

	public bool ExtraRequested;

	public bool ExtraSatisfied;
}

/// <summary>Colour band of a cell (design: &gt;0.5 green, 0.25–0.5 yellow, &lt;0.25 red).</summary>
public enum OrderHudBand
{
	Green = 0,
	Yellow = 1,
	Red = 2
}

/// <summary>
/// The pure rules of the order bar (WP13, design §2 G2 + user U4). Pure C#: offline tests and the in-game Mono checks run them.
/// <para>
/// Sharing (U4, vanilla <c>SatisfySimilarOrders</c>): when a dish is served to member M of a group, up to S more unsatisfied requests of the
/// same group for an equivalent item (same id, same component multiset) from members other than M are satisfied too, S =
/// max(Item.MaxOrderSharers, CCustomerSettings.Ordering.MinimumShare). So the cook makes one dish per chunk: the first open request leads
/// a chunk and takes up to S later equivalent requests of other members. S = 0 → one cell per request. Extras the group asked for while
/// eating (ExtraRequested and not ExtraSatisfied) are cells of their own.
/// </para>
/// </summary>
public static class OrderHudRules
{
	/// <summary>Most entries the host pushes (the F1 maximum of orderHud.maxCells).</summary>
	public const int MaxPushed = 24;

	/// <summary>Host collection period (s) and the period of a push when nothing structural changed (design: 0.5 s).</summary>
	public const float CollectPeriod = 0.1f;

	public const float PushPeriod = 0.5f;

	/// <summary>Clients extrapolate the patience at most this long after the last push (then the bar stands still).</summary>
	public const float MaxExtrapolate = 1.5f;

	/// <summary>A snapshot older than this is not drawn (host paused, gone, or left the restaurant).</summary>
	public const float StaleAfter = 3f;

	public static OrderHudBand Band(float ratio)
	{
		if (ratio > 0.5f)
		{
			return OrderHudBand.Green;
		}
		return ratio >= 0.25f ? OrderHudBand.Yellow : OrderHudBand.Red;
	}

	/// <summary>Same multiset of component ids (vanilla ItemList.IsEquivalent).</summary>
	public static bool SameComponents(int[] a, int[] b)
	{
		a = a ?? OrderHudEntry.NoComponents;
		b = b ?? OrderHudEntry.NoComponents;
		if (a.Length != b.Length)
		{
			return false;
		}
		int[] x = (int[])a.Clone();
		int[] y = (int[])b.Clone();
		Array.Sort(x);
		Array.Sort(y);
		for (int i = 0; i < x.Length; i++)
		{
			if (x[i] != y[i])
			{
				return false;
			}
		}
		return true;
	}

	/// <summary>Vanilla sharing equivalence: same id and component multiset, on the original order when a piecemeal dish was partly served.</summary>
	public static bool Equivalent(OrderHudRequest a, OrderHudRequest b) => a.KeyItemId == b.KeyItemId && SameComponents(a.KeyComponents, b.KeyComponents);

	/// <summary>
	/// The cells of one dine-in group. <paramref name="sharersOf"/> = S of an item id (see the class remarks). Every cell gets the group's
	/// patience (remain / total / rate). Order: request order of the leaders, extras after.
	/// </summary>
	public static List<OrderHudEntry> BuildDineIn(string groupKey, IList<OrderHudRequest> requests, Func<int, int> sharersOf, float remainSec, float totalSec, float rate)
	{
		List<OrderHudEntry> cells = new List<OrderHudEntry>();
		if (requests == null)
		{
			return cells;
		}
		float total = totalSec > 0f && !float.IsNaN(totalSec) && !float.IsInfinity(totalSec) ? totalSec : 1f;
		float remain = float.IsNaN(remainSec) ? 0f : Math.Max(0f, Math.Min(total, remainSec));
		float r = float.IsNaN(rate) || float.IsInfinity(rate) ? 0f : Math.Max(0f, rate);
		bool[] used = new bool[requests.Count];
		for (int i = 0; i < requests.Count; i++)
		{
			OrderHudRequest lead = requests[i];
			if (lead.Satisfied || used[i])
			{
				continue;
			}
			used[i] = true;
			int sharers = 0;
			try
			{
				sharers = Math.Max(0, sharersOf?.Invoke(lead.ItemId) ?? 0);
			}
			catch (Exception)
			{
				sharers = 0;
			}
			int share = 1;
			for (int j = i + 1; j < requests.Count && share - 1 < sharers; j++)
			{
				OrderHudRequest other = requests[j];
				if (used[j] || other.Satisfied || other.Member == lead.Member || !Equivalent(lead, other))
				{
					continue;
				}
				used[j] = true;
				share++;
			}
			cells.Add(new OrderHudEntry
			{
				Id = "d" + groupKey + "." + (lead.Key ?? i.ToString(System.Globalization.CultureInfo.InvariantCulture)),
				ItemId = lead.ItemId,
				Components = lead.Components ?? OrderHudEntry.NoComponents,
				RemainSec = remain,
				TotalSec = total,
				Rate = r,
				Kind = OrderHudKind.DineIn,
				ShareCount = share
			});
		}
		for (int i = 0; i < requests.Count; i++)
		{
			OrderHudRequest q = requests[i];
			if (q.Extra == 0 || !q.ExtraRequested || q.ExtraSatisfied)
			{
				continue;
			}
			cells.Add(new OrderHudEntry
			{
				Id = "x" + groupKey + "." + (q.Key ?? i.ToString(System.Globalization.CultureInfo.InvariantCulture)),
				ItemId = q.Extra,
				Components = OrderHudEntry.NoComponents,
				RemainSec = remain,
				TotalSec = total,
				Rate = r,
				Kind = OrderHudKind.DineIn,
				ShareCount = 1,
				IsExtra = true
			});
		}
		return cells;
	}

	/// <summary>Most urgent first: fewer seconds left, then dine-in before takeout, then id (deterministic).</summary>
	public static int Compare(OrderHudEntry a, OrderHudEntry b)
	{
		int c = a.RemainSec.CompareTo(b.RemainSec);
		if (c != 0)
		{
			return c;
		}
		c = ((int)a.Kind).CompareTo((int)b.Kind);
		return c != 0 ? c : string.CompareOrdinal(a.Id, b.Id);
	}

	public static void Sort(List<OrderHudEntry> entries)
	{
		entries?.Sort(Compare);
	}

	/// <summary>
	/// Cells drawn for <paramref name="count"/> orders when at most <paramref name="maxCells"/> fit (F1 orderHud.maxCells, also limited
	/// by the screen width): all of them, or maxCells − 1 orders plus a "+N" cell (N = the rest). maxCells &lt; 1 → nothing.
	/// </summary>
	public static void Visible(int count, int maxCells, out int shown, out int overflow)
	{
		count = Math.Max(0, count);
		if (maxCells < 1)
		{
			shown = 0;
			overflow = count;
			return;
		}
		if (count <= maxCells)
		{
			shown = count;
			overflow = 0;
			return;
		}
		shown = maxCells - 1;
		overflow = count - shown;
	}

	/// <summary>Same cells (ids, items, components, kind, sharing, extra) in the same order; the patience values are ignored.</summary>
	public static bool SameStructure(IList<OrderHudEntry> a, IList<OrderHudEntry> b)
	{
		if (a == null || b == null)
		{
			return a == b;
		}
		if (a.Count != b.Count)
		{
			return false;
		}
		for (int i = 0; i < a.Count; i++)
		{
			OrderHudEntry x = a[i];
			OrderHudEntry y = b[i];
			if (x.Id != y.Id || x.ItemId != y.ItemId || x.Kind != y.Kind || x.ShareCount != y.ShareCount || x.IsExtra != y.IsExtra || !SameComponents(x.Components, y.Components))
			{
				return false;
			}
		}
		return true;
	}

	/// <summary>Seconds left after <paramref name="elapsed"/> real seconds without news (capped at <see cref="MaxExtrapolate"/>).</summary>
	public static float Extrapolate(OrderHudEntry e, float elapsed)
	{
		float t = Math.Max(0f, Math.Min(MaxExtrapolate, float.IsNaN(elapsed) ? 0f : elapsed));
		return Math.Max(0f, e.RemainSec - Math.Max(0f, e.Rate) * t);
	}

	/// <summary>Icon cache key: item id + sorted components.</summary>
	public static string IconKey(int itemId, int[] components)
	{
		if (components == null || components.Length == 0)
		{
			return itemId.ToString(System.Globalization.CultureInfo.InvariantCulture);
		}
		int[] c = (int[])components.Clone();
		Array.Sort(c);
		return itemId.ToString(System.Globalization.CultureInfo.InvariantCulture) + ":" + string.Join(",", c);
	}
}

/// <summary>
/// Host: patience loss per real second of each group (the clients extrapolate with it). Observed from successive collections
/// (smoothed; a rise, e.g. a delivery bonus, counts as 0), seeded with the vanilla hint (CPatience.LastUpdateRate) on first sight.
/// </summary>
public sealed class OrderHudRateTracker
{
	private sealed class Sample
	{
		public float Remain;

		public float Time;

		public float Rate;

		public int Seen;
	}

	private readonly Dictionary<string, Sample> _samples = new Dictionary<string, Sample>(StringComparer.Ordinal);

	private int _round;

	/// <summary>Minimum seconds between two samples used for a rate (shorter gaps keep the previous rate).</summary>
	public const float MinGap = 0.2f;

	public const float MaxRate = 20f;

	public int Count => _samples.Count;

	/// <summary>Starts a collection round (keys not updated in it are dropped by <see cref="EndRound"/>).</summary>
	public void BeginRound()
	{
		_round++;
	}

	public float Update(string key, float remain, float now, float hint, bool active)
	{
		if (!active)
		{
			_samples[key] = new Sample { Remain = remain, Time = now, Rate = 0f, Seen = _round };
			return 0f;
		}
		if (!_samples.TryGetValue(key, out Sample s))
		{
			float seed = float.IsNaN(hint) || float.IsInfinity(hint) ? 0f : Math.Max(0f, Math.Min(MaxRate, hint));
			_samples[key] = new Sample { Remain = remain, Time = now, Rate = seed, Seen = _round };
			return seed;
		}
		s.Seen = _round;
		float dt = now - s.Time;
		if (dt >= MinGap)
		{
			float observed = Math.Max(0f, Math.Min(MaxRate, (s.Remain - remain) / dt));
			s.Rate = s.Rate * 0.5f + observed * 0.5f;
			if (observed == 0f && s.Remain <= remain)
			{
				// Paused or refilled: no loss at all in this window.
				s.Rate = 0f;
			}
			s.Remain = remain;
			s.Time = now;
		}
		return s.Rate;
	}

	public void EndRound()
	{
		List<string> gone = null;
		foreach (KeyValuePair<string, Sample> kv in _samples)
		{
			if (kv.Value.Seen != _round)
			{
				(gone ??= new List<string>()).Add(kv.Key);
			}
		}
		if (gone != null)
		{
			foreach (string k in gone)
			{
				_samples.Remove(k);
			}
		}
	}

	public void Clear()
	{
		_samples.Clear();
	}
}
