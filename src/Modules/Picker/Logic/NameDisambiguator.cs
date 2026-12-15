using System;
using System.Collections.Generic;
using System.Linq;
using System.Text.RegularExpressions;

namespace PlateUpQoL.Picker.Logic;

/// <summary>One picker card's names, as input for <see cref="NameDisambiguator" />.</summary>
public struct NameCandidate
{
	public int Id;

	/// <summary>Name in the current language (what the card shows).</summary>
	public string Display;

	/// <summary>English name.</summary>
	public string English;

	/// <summary>Asset name (without "Source - ").</summary>
	public string Asset;

	/// <summary>Qualifier in the current language (e.g. <see cref="NameDisambiguator.ChineseQualifier" />), or null.</summary>
	public string Local;

	/// <summary>Decoration series in the current language (e.g. "实惠" / "Affordable"), or null.</summary>
	public string Series;
}

/// <summary>
/// The game gives several appliances the same name (six "托盘架" in Chinese, two "Neon Sign" in English, and
/// "Source - Strawberry" is called "玉米" like Corn). Names shared by several cards get a qualifier in the UI's own
/// language so every card can be told apart, tried in this order: the local qualifier (Chinese: what the item is
/// for), the decoration series, then — only when the UI is in English (<c>allowForeign</c>) — the English and the
/// asset name. When none of them is unique within the group, the series (if any) plus a number: "画作 (雅致 2)".
/// A Chinese UI therefore never shows English where the game has a Chinese name.
/// </summary>
public static class NameDisambiguator
{
	/// <summary>
	/// What the Chinese name leaves out, by asset name (without "Source - "): the game calls all of these by one
	/// shared name. A qualifier equal to the game's own name means "the plain one" (no qualifier shown).
	/// </summary>
	private static readonly Dictionary<string, string> Chinese = new Dictionary<string, string>
	{
		{ "Big Cake Tin", "蛋糕" },
		{ "Brownie Tray", "布朗尼" },
		{ "Cookie Tray", "曲奇" },
		{ "Cupcake Tray", "纸杯蛋糕" },
		{ "Doughnut Tray", "甜甜圈" },
		{ "Tray Stand", "托盘架" },
		{ "Meat", "肉" },
		{ "Boned Meat", "带骨肉" },
		{ "Corn", "玉米" },
		{ "Strawberry", "草莓" },
		{ "Ghost Rolling Pin", "幽灵擀面杖" },
		{ "Ghost Scrubber", "刷洗" },
		{ "Pot Stack", "锅架" },
		{ "Provider - Mixing Bowls", "搅拌碗" }
	};

	/// <summary>
	/// German qualifiers for the same assets (WP17): only shown when the game's German names of several cards collide (same rule as
	/// Chinese: a qualifier equal to the game's own name means "the plain one").
	/// </summary>
	private static readonly Dictionary<string, string> German = new Dictionary<string, string>
	{
		{ "Big Cake Tin", "Kuchen" },
		{ "Brownie Tray", "Brownies" },
		{ "Cookie Tray", "Kekse" },
		{ "Cupcake Tray", "Cupcakes" },
		{ "Doughnut Tray", "Donuts" },
		{ "Tray Stand", "Tablettständer" },
		{ "Meat", "Fleisch" },
		{ "Boned Meat", "Fleisch mit Knochen" },
		{ "Corn", "Mais" },
		{ "Strawberry", "Erdbeeren" },
		{ "Ghost Rolling Pin", "Geister-Nudelholz" },
		{ "Ghost Scrubber", "Schrubben" },
		{ "Pot Stack", "Topfstapel" },
		{ "Provider - Mixing Bowls", "Rührschüsseln" }
	};

	private static readonly Regex Spaces = new Regex("\\s+");

	/// <summary>Chinese qualifier for an asset name (without "Source - "), or null.</summary>
	public static string ChineseQualifier(string asset)
	{
		string key = Spaces.Replace(asset ?? "", " ").Trim();
		return Chinese.TryGetValue(key, out var value) ? value : null;
	}

	/// <summary>German qualifier for an asset name (without "Source - "), or null.</summary>
	public static string GermanQualifier(string asset)
	{
		string key = Spaces.Replace(asset ?? "", " ").Trim();
		return German.TryGetValue(key, out var value) ? value : null;
	}

	/// <summary>Qualifier in <paramref name="lang"/> (English: none, the English / asset names are used instead).</summary>
	public static string Qualifier(string asset, TextLang lang) => lang == TextLang.Zh ? ChineseQualifier(asset) : lang == TextLang.De ? GermanQualifier(asset) : null;

	/// <param name="allowForeign">The UI is in English: English and asset names may be used as qualifiers.</param>
	public static Dictionary<int, string> Labels(IEnumerable<NameCandidate> items, bool allowForeign = true)
	{
		List<NameCandidate> list = items.ToList();
		Dictionary<int, string> labels = new Dictionary<int, string>();
		foreach (IGrouping<string, NameCandidate> group in list.GroupBy((NameCandidate c) => Norm(c.Display)))
		{
			List<NameCandidate> same = group.ToList();
			if (same.Count == 1)
			{
				labels[same[0].Id] = (same[0].Display ?? "").Trim();
				continue;
			}
			// Stable order for the numbers: asset name, then ID (the same in every language).
			List<NameCandidate> ordered = same.OrderBy((NameCandidate c) => c.Asset ?? "", StringComparer.Ordinal).ThenBy((NameCandidate c) => c.Id).ToList();
			foreach (NameCandidate c in same)
			{
				string display = (c.Display ?? "").Trim();
				string qualifier = Pick(same, c, (NameCandidate x) => x.Local) ?? Pick(same, c, (NameCandidate x) => x.Series);
				if (qualifier == null && allowForeign)
				{
					qualifier = Pick(same, c, (NameCandidate x) => x.English) ?? Pick(same, c, (NameCandidate x) => x.Asset);
				}
				if (qualifier == null)
				{
					string basis = NonEmpty(c.Local) ?? NonEmpty(c.Series);
					int n = ordered.Where((NameCandidate x) => Norm(NonEmpty(x.Local) ?? NonEmpty(x.Series)) == Norm(basis)).ToList().FindIndex((NameCandidate x) => x.Id == c.Id) + 1;
					labels[c.Id] = display + " (" + ((basis == null) ? "" : (basis + " ")) + n + ")";
				}
				else if (Norm(qualifier) == Norm(display))
				{
					labels[c.Id] = display;
				}
				else
				{
					labels[c.Id] = display + " (" + qualifier + ")";
				}
			}
		}
		// Mixed qualifiers can still collide in odd data; the ID always settles it.
		foreach (IGrouping<string, KeyValuePair<int, string>> clash in labels.ToList().GroupBy((KeyValuePair<int, string> p) => Norm(p.Value)).Where((IGrouping<string, KeyValuePair<int, string>> g) => g.Count() > 1))
		{
			foreach (KeyValuePair<int, string> pair in clash)
			{
				labels[pair.Key] = pair.Value + " #" + pair.Key;
			}
		}
		return labels;
	}

	/// <summary>The candidate's qualifier when it is non-empty and unique within its group, else null.</summary>
	private static string Pick(List<NameCandidate> group, NameCandidate c, Func<NameCandidate, string> field)
	{
		string value = NonEmpty(field(c));
		if (value == null)
		{
			return null;
		}
		string key = Norm(value);
		return (group.Count((NameCandidate x) => Norm(field(x)) == key) == 1) ? value : null;
	}

	private static string NonEmpty(string s)
	{
		string t = (s ?? "").Trim();
		return (t.Length == 0) ? null : t;
	}

	private static string Norm(string s)
	{
		return (s ?? "").Trim().ToLowerInvariant();
	}
}
