using System.Globalization;

namespace PlateUpQoL.Extras.Logic;

/// <summary>
/// Pure rules of the counters (WP05, design §2 A3; behaviour of CountUp! by Swift / Nova / Penthilus, clean-room): every number is
/// computed on each player's own machine from view data the game already sends (splittable item, limited supply box, bin), so
/// nothing is synced or saved. No Unity / game references (offline tests).
/// </summary>
public static class CountUpRules
{
	/// <summary>Vanilla sends Amount 99 for a supply with no maximum (endless).</summary>
	public const int EndlessProviderAmount = 99;

	/// <summary>Supply boxes with a larger maximum are not counted (too many to matter).</summary>
	public const int MaxCountedProvider = 50;

	/// <summary>Bins with this capacity or more are not counted (effectively endless).</summary>
	public const int MaxCountedBin = 300;

	public const string Infinite = "∞";

	/// <summary>
	/// Portions left on a splittable item: the remaining count, plus one when the last portion stays behind as the item itself
	/// (the item's SplitDepletedItems contains its sub item, e.g. a wellington whose last slice is the wellington portion).
	/// </summary>
	public static int Portions(int remaining, bool lastPortionStays)
	{
		int n = remaining < 0 ? 0 : remaining;
		return lastPortionStays ? n + 1 : n;
	}

	/// <summary>The item has endless portions (no count drawn, or "∞").</summary>
	public static bool IsEndless(int total)
	{
		return total >= PutBackRules.EndlessTotal;
	}

	/// <summary>Number drawn for a splittable item, or "" (nothing).</summary>
	public static string SplitLabel(int remaining, int total, bool lastPortionStays, bool hideInfinite)
	{
		if (total <= 0)
		{
			return "";
		}
		if (IsEndless(total))
		{
			return hideInfinite ? "" : Infinite;
		}
		return Portions(remaining, lastPortionStays).ToString(CultureInfo.InvariantCulture);
	}

	/// <summary>The item's process icon text with the count appended (vanilla text unchanged when <paramref name="label"/> is empty).</summary>
	public static string ItemText(string vanillaText, string label)
	{
		vanillaText ??= "";
		if (string.IsNullOrEmpty(label))
		{
			return vanillaText;
		}
		return vanillaText.Length == 0 ? label : vanillaText + " " + label;
	}

	/// <summary>
	/// A supply box shows its amount: not endless (vanilla 99), and its maximum (from the appliance data, -1 = unknown) above 1 and at
	/// most 50. A box with a colour-blind label only when the player asked for it.
	/// </summary>
	public static bool ShowProvider(int amount, int maximum, bool hasColourblindLabel, bool colourblindAllowed)
	{
		if (amount < 0 || amount >= EndlessProviderAmount)
		{
			return false;
		}
		if (maximum >= 0 && (maximum <= 1 || maximum > MaxCountedProvider))
		{
			return false;
		}
		return !hasColourblindLabel || colourblindAllowed;
	}

	/// <summary>Space left in a bin, or -1 (not counted).</summary>
	public static int BinSpace(int current, int capacity)
	{
		if (capacity <= 0 || capacity >= MaxCountedBin)
		{
			return -1;
		}
		int left = capacity - current;
		return left < 0 ? 0 : left;
	}

	/// <summary>Sideways shift of a supply count when the box has a colour-blind label (world units).</summary>
	public const float ColourblindShift = 0.4f;
}
