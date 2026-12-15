using System;
using System.Collections.Generic;
using System.Globalization;
using System.Text;

namespace PlateUpQoL.Extras.Logic;

/// <summary>What the host knows about one appliance at the start of the day (pure data).</summary>
public struct YardSaleFacts
{
	/// <summary>Vanilla marked it (<c>CDestroyApplianceAtDay</c>): it stands outside and is deleted this frame.</summary>
	public bool MarkedForDeletion;

	/// <summary>The vanilla bin icon is hidden for it (<c>CDestroyApplianceAtDay.HideBin</c>): deleted silently, never sold.</summary>
	public bool HideBin;

	/// <summary>A decor applicator (<c>CApplyDecor</c>): never sold (renovation items).</summary>
	public bool IsDecor;

	/// <summary>A blueprint / item for sale (<c>CForSale</c>, <c>CApplianceBlueprint</c>), not a bought appliance.</summary>
	public bool IsForSale;

	/// <summary>Immovable or unsellable (<c>CImmovable</c>, <c>CUnsellableAppliance</c>), held by a chef (<c>CHeldAppliance</c>).</summary>
	public bool Excluded;

	/// <summary>The appliance's data exists (<c>Appliance</c> GDO).</summary>
	public bool Known;

	public int PurchaseCost;

	/// <summary>Lowest blueprint price seen for this kind, or null (none tracked yet).</summary>
	public int? TrackedMin;
}

/// <summary>
/// Pure rules of the yard sale (WP05, design §2 A1; idea of YardSale by SNG Supergirl, based on TrashToCash by Myles, MIT — no code
/// copied): at the start of the day every appliance the game is about to delete outside the restaurant is sold for
/// <c>floor(min(purchase cost, lowest blueprint price of its kind) × percent / 100)</c>. The price tag at night and the sale use the
/// same <see cref="SellPrice(in YardSaleFacts, int)"/>. The host broadcasts the per-kind prices of the marked appliances
/// (<see cref="FormatTable"/>, topic <c>ys.prices</c>), so a client draws the same tags without any extra component.
/// No Unity / game references (offline tests).
/// </summary>
public static class YardSaleRules
{
	/// <summary>The end-of-day money row identifier: the Bin appliance (vanilla shows its name; the row is renamed "Yard sale").</summary>
	public const int MoneyRowId = 1551609169;

	public const int MinPercent = 0;

	public const int MaxPercent = 150;

	public const string TableTag = "YS1";

	/// <summary>Most kinds in one broadcast table (more are dropped: a tag is only a hint).</summary>
	public const int MaxTableKinds = 256;

	/// <summary>Seconds between repeats of an unchanged table (late joiners, lost messages).</summary>
	public const float RepeatSeconds = 5f;

	public static int ClampPercent(int percent)
	{
		return Math.Max(MinPercent, Math.Min(MaxPercent, percent));
	}

	/// <summary>Price of one appliance kind: the lower of purchase cost and lowest tracked blueprint price, times percent, rounded down.</summary>
	public static int SellPrice(int purchaseCost, int? trackedMin, int percent)
	{
		long baseCost = Math.Max(0, purchaseCost);
		if (trackedMin.HasValue)
		{
			baseCost = Math.Min(baseCost, Math.Max(0, trackedMin.Value));
		}
		return (int)Math.Min(int.MaxValue, baseCost * ClampPercent(percent) / 100);
	}

	/// <summary>Price of one appliance at the start of the day, 0 = not sold (vanilla just deletes it).</summary>
	public static int SellPrice(in YardSaleFacts f, int percent)
	{
		if (!Sellable(in f))
		{
			return 0;
		}
		return SellPrice(f.PurchaseCost, f.TrackedMin, percent);
	}

	/// <summary>The appliance is one the yard sale may sell (price aside).</summary>
	public static bool Sellable(in YardSaleFacts f)
	{
		return f.MarkedForDeletion && !f.HideBin && !f.IsDecor && !f.IsForSale && !f.Excluded && f.Known;
	}

	/// <summary>Lowest price per kind: a new blueprint price lowers the tracked one, never raises it.</summary>
	public static int Track(int? current, int blueprintPrice)
	{
		int p = Math.Max(0, blueprintPrice);
		return current.HasValue ? Math.Min(current.Value, p) : p;
	}

	/// <summary>Sum of a sale, saturating at int.MaxValue.</summary>
	public static int Sum(IEnumerable<int> prices)
	{
		long s = 0;
		foreach (int p in prices)
		{
			s += Math.Max(0, p);
		}
		return (int)Math.Min(int.MaxValue, s);
	}

	// ---------------------------------------------------------------- broadcast table "YS1|<percent>|<kind>:<price>,..."

	public static string FormatTable(int percent, IDictionary<int, int> prices)
	{
		StringBuilder sb = new StringBuilder(TableTag).Append('|').Append(ClampPercent(percent).ToString(CultureInfo.InvariantCulture)).Append('|');
		List<int> kinds = new List<int>(prices.Keys);
		kinds.Sort();
		int n = 0;
		foreach (int kind in kinds)
		{
			if (n >= MaxTableKinds)
			{
				break;
			}
			if (n > 0)
			{
				sb.Append(',');
			}
			sb.Append(kind.ToString(CultureInfo.InvariantCulture)).Append(':').Append(Math.Max(0, prices[kind]).ToString(CultureInfo.InvariantCulture));
			n++;
		}
		return sb.ToString();
	}

	public static bool TryParseTable(string text, out int percent, out Dictionary<int, int> prices)
	{
		percent = 0;
		prices = new Dictionary<int, int>();
		if (string.IsNullOrEmpty(text) || text.Length > 64 + MaxTableKinds * 24)
		{
			return false;
		}
		string[] parts = text.Split('|');
		if (parts.Length != 3 || parts[0] != TableTag || !int.TryParse(parts[1], NumberStyles.Integer, CultureInfo.InvariantCulture, out percent) || percent != ClampPercent(percent))
		{
			percent = 0;
			return false;
		}
		if (parts[2].Length == 0)
		{
			return true;
		}
		foreach (string pair in parts[2].Split(','))
		{
			int colon = pair.IndexOf(':');
			if (colon <= 0 || !int.TryParse(pair.Substring(0, colon), NumberStyles.Integer, CultureInfo.InvariantCulture, out int kind) || !int.TryParse(pair.Substring(colon + 1), NumberStyles.Integer, CultureInfo.InvariantCulture, out int price) || price < 0 || prices.ContainsKey(kind) || prices.Count >= MaxTableKinds)
			{
				prices.Clear();
				percent = 0;
				return false;
			}
			prices[kind] = price;
		}
		return true;
	}

	/// <summary>Price tag text ("$12"); empty for 0 (no tag: nothing is paid).</summary>
	public static string TagText(int price)
	{
		return price > 0 ? "$" + price.ToString(CultureInfo.InvariantCulture) : "";
	}
}
