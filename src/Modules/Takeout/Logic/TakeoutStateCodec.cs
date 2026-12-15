using System;
using System.Collections.Generic;
using System.Globalization;
using System.Text;

namespace PlateUpQoL.Takeout.Logic;

/// <summary>One open takeout order as the players see it (rider + bubble cell).</summary>
public sealed class TakeoutOrderState
{
	/// <summary>Stable id while the order exists (a new id = a new rider).</summary>
	public string Id = "";

	/// <summary>Cell / rider 0..3 of the shelf.</summary>
	public int Slot;

	public int ItemId;

	/// <summary>Components of the requested dish (icon variant). Never null.</summary>
	public int[] Components = new int[0];

	public float RemainSec;

	public float TotalSec = 1f;

	/// <summary>Seconds of patience lost per real second (0 = paused); clients extrapolate with it.</summary>
	public float Rate;

	public float Ratio => TakeoutRules.Ratio(RemainSec, TotalSec);

	public TakeoutOrderState Clone() => (TakeoutOrderState)MemberwiseClone();

	public override string ToString() => Id + "@" + Slot + "(item " + ItemId + " " + RemainSec.ToString("0.0", CultureInfo.InvariantCulture) + "/" + TotalSec.ToString("0", CultureInfo.InvariantCulture) + "s)";
}

/// <summary>A shelf with its open orders (tile coordinates).</summary>
public sealed class TakeoutShelfState
{
	public int X;

	public int Z;

	public List<TakeoutOrderState> Orders = new List<TakeoutOrderState>();
}

/// <summary>One <c>takeout.state</c> push: every shelf that has open orders.</summary>
public sealed class TakeoutSnapshot
{
	public long Seq;

	public List<TakeoutShelfState> Shelves = new List<TakeoutShelfState>();

	public int OrderCount
	{
		get
		{
			int n = 0;
			foreach (TakeoutShelfState s in Shelves)
			{
				n += s.Orders.Count;
			}
			return n;
		}
	}

	public TakeoutShelfState Find(int x, int z)
	{
		foreach (TakeoutShelfState s in Shelves)
		{
			if (s.X == x && s.Z == z)
			{
				return s;
			}
		}
		return null;
	}
}

/// <summary>
/// Wire format of <c>takeout.state</c> (host → every player; pure, offline-tested). Lines: <c>takeout1 &lt;seq&gt;</c>, then per shelf
/// <c>S x z</c> followed by its orders <c>O slot id item comps remain total rate</c> (comps = <c>-</c> or ids joined with <c>.</c>).
/// Invariant culture; unknown lines are skipped (a newer host may add some).
/// </summary>
public static class TakeoutStateCodec
{
	public const string Header = "takeout1";

	public static string Encode(TakeoutSnapshot snap)
	{
		StringBuilder sb = new StringBuilder();
		sb.Append(Header).Append(' ').Append(snap.Seq.ToString(CultureInfo.InvariantCulture)).Append('\n');
		foreach (TakeoutShelfState s in snap.Shelves)
		{
			sb.Append("S ").Append(I(s.X)).Append(' ').Append(I(s.Z)).Append('\n');
			foreach (TakeoutOrderState o in s.Orders)
			{
				sb.Append("O ").Append(I(o.Slot)).Append(' ').Append(Clean(o.Id)).Append(' ').Append(I(o.ItemId)).Append(' ');
				if (o.Components == null || o.Components.Length == 0)
				{
					sb.Append('-');
				}
				else
				{
					for (int i = 0; i < o.Components.Length; i++)
					{
						if (i > 0)
						{
							sb.Append('.');
						}
						sb.Append(I(o.Components[i]));
					}
				}
				sb.Append(' ').Append(F(o.RemainSec)).Append(' ').Append(F(o.TotalSec)).Append(' ').Append(F(o.Rate)).Append('\n');
			}
		}
		return sb.ToString();
	}

	/// <summary>The snapshot, or null when the payload is not a takeout state.</summary>
	public static TakeoutSnapshot Decode(string payload)
	{
		if (string.IsNullOrEmpty(payload))
		{
			return null;
		}
		string[] lines = payload.Replace("\r", "").Split('\n');
		string[] head = lines[0].Split(' ');
		if (head.Length < 2 || head[0] != Header || !long.TryParse(head[1], NumberStyles.Integer, CultureInfo.InvariantCulture, out long seq))
		{
			return null;
		}
		TakeoutSnapshot snap = new TakeoutSnapshot { Seq = seq };
		TakeoutShelfState shelf = null;
		for (int i = 1; i < lines.Length; i++)
		{
			string[] p = lines[i].Split(' ');
			if (p.Length == 3 && p[0] == "S" && TryI(p[1], out int x) && TryI(p[2], out int z))
			{
				shelf = new TakeoutShelfState { X = x, Z = z };
				snap.Shelves.Add(shelf);
			}
			else if (p.Length == 8 && p[0] == "O" && shelf != null && TryI(p[1], out int slot) && TryI(p[3], out int item) && TryComps(p[4], out int[] comps) && TryF(p[5], out float remain) && TryF(p[6], out float total) && TryF(p[7], out float rate))
			{
				shelf.Orders.Add(new TakeoutOrderState
				{
					Slot = slot,
					Id = p[2],
					ItemId = item,
					Components = comps,
					RemainSec = Math.Max(0f, remain),
					TotalSec = total > 0f ? total : 1f,
					Rate = Math.Max(0f, rate)
				});
			}
		}
		return snap;
	}

	private static string Clean(string id)
	{
		if (string.IsNullOrEmpty(id))
		{
			return "_";
		}
		return id.Replace(' ', '_').Replace('\n', '_');
	}

	private static string I(int v) => v.ToString(CultureInfo.InvariantCulture);

	private static string F(float v) => v.ToString("0.###", CultureInfo.InvariantCulture);

	private static bool TryI(string s, out int v) => int.TryParse(s, NumberStyles.Integer, CultureInfo.InvariantCulture, out v);

	private static bool TryF(string s, out float v) => float.TryParse(s, NumberStyles.Float, CultureInfo.InvariantCulture, out v) && !float.IsNaN(v) && !float.IsInfinity(v);

	private static bool TryComps(string s, out int[] comps)
	{
		comps = new int[0];
		if (s == "-")
		{
			return true;
		}
		string[] parts = s.Split('.');
		int[] all = new int[parts.Length];
		for (int i = 0; i < parts.Length; i++)
		{
			if (!TryI(parts[i], out all[i]))
			{
				return false;
			}
		}
		comps = all;
		return true;
	}
}

/// <summary>
/// What a player knows about the takeout orders (every player, the host too): the last push and when it came; remaining seconds are
/// extrapolated with each order's rate until the next push. Pure (the clock is passed in).
/// </summary>
public sealed class TakeoutClientState
{
	public TakeoutSnapshot Last { get; private set; }

	public float LastTime { get; private set; }

	public int Applied { get; private set; }

	public void Apply(TakeoutSnapshot snap, float now)
	{
		if (snap == null)
		{
			return;
		}
		if (Last != null && snap.Seq != 0 && snap.Seq < Last.Seq)
		{
			return;
		}
		Last = snap;
		LastTime = now;
		Applied++;
	}

	public void Clear()
	{
		Last = null;
	}

	/// <summary>The open orders of the shelf on tile (x, z) with extrapolated seconds (copies; empty when none).</summary>
	public List<TakeoutOrderState> For(int x, int z, float now)
	{
		List<TakeoutOrderState> list = new List<TakeoutOrderState>();
		TakeoutShelfState s = Last?.Find(x, z);
		if (s == null)
		{
			return list;
		}
		float dt = Math.Max(0f, now - LastTime);
		foreach (TakeoutOrderState o in s.Orders)
		{
			TakeoutOrderState c = o.Clone();
			c.RemainSec = Math.Max(0f, o.RemainSec - o.Rate * dt);
			list.Add(c);
		}
		return list;
	}

	public int Total => Last?.OrderCount ?? 0;
}
