using System;
using System.Collections.Generic;
using RestaurantFreeBuild.Collision;
using RestaurantFreeBuild.Softcore;

namespace RestaurantFreeBuild.Options;

/// <summary>What one line of the options menu is.</summary>
public enum OptionKind
{
	/// <summary>Heading (text key).</summary>
	Label,
	/// <summary>Description (text key).</summary>
	Info,
	/// <summary>On / off option (preference key).</summary>
	Toggle,
	/// <summary>Arm length 1–10 (preference key).</summary>
	Arm,
	/// <summary>Shared collision on / off option (preference key).</summary>
	Collision,
	/// <summary>"Original mod detected" line (only when one is loaded).</summary>
	Originals,
	/// <summary>Button opening a sub-page (page id).</summary>
	Page
}

public readonly struct OptionItem
{
	public readonly OptionKind Kind;

	public readonly string Key;

	public OptionItem(OptionKind kind, string key)
	{
		Kind = kind;
		Key = key;
	}

	public bool IsOption => Kind == OptionKind.Toggle || Kind == OptionKind.Arm || Kind == OptionKind.Collision;

	public override string ToString() => Kind + ":" + Key;
}

public sealed class OptionPage
{
	/// <summary>Stable sub-menu key (PreferenceSystem builds the sub-menu's type key from it).</summary>
	public string Id;

	/// <summary>Text key ("ptr.&lt;key&gt;") of the button on the top page that opens this page.</summary>
	public string ButtonKey;

	public OptionItem[] Items;
}

/// <summary>
/// Page structure of the PreferenceSystem options menu. Pure (no Unity / PreferenceSystem), so the
/// offline tests (tests/PointerMathTests) and the self-test check the same layout the menu is built
/// from. One long page did not fit on screen (the list was cut at the bottom), so the top page only
/// holds page buttons and a short note; every page stays well under <see cref="MaxRows"/>.
/// Option keys (= saved preference keys) never change, so stored values are kept.
/// </summary>
public static class OptionLayout
{
	public const string KeyFacing = "pointerFacing";

	public const string KeyCentred = "pointerCentredCamera";

	public const string KeyZoom = "pointerZoom";

	public const string KeyArm = "pointerArmLength";

	public const string KeyObstacles = "pointerObstacles";

	public const string KeyWalkThrough = "pointerWalkThroughWalls";

	/// <summary>
	/// Rows a page may use, Back button included (estimated with <see cref="Rows"/>). The old single
	/// page showed about 22 rows before the cut at 1280×720 and 1920×1080 (the menu scales with the
	/// screen height, so both show the same rows); 12 leaves a wide margin.
	/// </summary>
	public const double MaxRows = 12.0;

	/// <summary>
	/// Widest option / button text ("Label: value", longest value) before the menu falls back to a
	/// smaller font, in em (see <see cref="Em"/>). "墙壁阻挡交互：开" (8 em) kept the normal size,
	/// "人物居中镜头（X 键）：开" (11.85 em) shrank.
	/// </summary>
	public const double MaxLabelEm = 11.0;

	/// <summary>Estimated width of one line of a description, in em.</summary>
	public const double InfoLineEm = 22.0;

	/// <summary>Descriptions longer than this many lines are too long for a page.</summary>
	public const int MaxInfoLines = 4;

	private static OptionItem L(string key) => new OptionItem(OptionKind.Label, key);

	private static OptionItem I(string key) => new OptionItem(OptionKind.Info, key);

	private static OptionItem T(string key) => new OptionItem(OptionKind.Toggle, key);

	public static readonly OptionPage[] Pages = new OptionPage[4]
	{
		new OptionPage
		{
			Id = "pointer",
			ButtonKey = "title",
			Items = new OptionItem[7]
			{
				L("title"),
				T(KeyFacing),
				I("facingInfo"),
				new OptionItem(OptionKind.Arm, KeyArm),
				I("armInfo"),
				T(KeyObstacles),
				T(KeyWalkThrough)
			}
		},
		new OptionPage
		{
			Id = "camera",
			ButtonKey = "camTitle",
			Items = new OptionItem[4]
			{
				L("camTitle"),
				T(KeyCentred),
				I("centredInfo"),
				T(KeyZoom)
			}
		},
		new OptionPage
		{
			Id = "collision",
			ButtonKey = "collTitle",
			Items = CollisionItems()
		},
		new OptionPage
		{
			Id = "softcore",
			ButtonKey = "softcore",
			Items = new OptionItem[2]
			{
				T(SoftcoreRules.Key),
				I("softcoreInfo")
			}
		}
	};

	/// <summary>Top page: one button per page, then the multiplayer note.</summary>
	public static readonly OptionItem[] Top = TopItems();

	private static OptionItem[] CollisionItems()
	{
		List<OptionItem> items = new List<OptionItem> { L("collTitle") };
		foreach (string key in CollisionMath.OptionKeys)
		{
			items.Add(new OptionItem(OptionKind.Collision, key));
		}
		items.Add(I("collInfo"));
		items.Add(new OptionItem(OptionKind.Originals, "collOriginal"));
		return items.ToArray();
	}

	private static OptionItem[] TopItems()
	{
		List<OptionItem> items = new List<OptionItem>();
		foreach (OptionPage page in Pages)
		{
			items.Add(new OptionItem(OptionKind.Page, page.Id));
		}
		items.Add(I("mpInfo"));
		return items.ToArray();
	}

	public static OptionPage Page(string id) => Array.Find(Pages, p => p.Id == id);

	/// <summary>Every saved option key of the menu, in menu order (each exactly once).</summary>
	public static List<string> OptionKeys()
	{
		List<string> keys = new List<string>();
		foreach (OptionPage page in Pages)
		{
			foreach (OptionItem item in page.Items)
			{
				if (item.IsOption)
				{
					keys.Add(item.Key);
				}
			}
		}
		return keys;
	}

	/// <summary>Text key of a toggle's label ("ptr.&lt;key&gt;").</summary>
	public static string ToggleLabelKey(string key)
	{
		return key switch
		{
			KeyFacing => "facing",
			KeyCentred => "centred",
			KeyZoom => "zoom",
			KeyObstacles => "obstacles",
			KeyWalkThrough => "walk",
			SoftcoreRules.Key => "softcore",
			"collisionPlayers" => "collPlayers",
			"collisionCustomers" => "collCustomers",
			"collisionDoors" => "collDoors",
			"collisionBuilding" => "collBuilding",
			_ => key,
		};
	}

	/// <summary>
	/// Rough rendered width in em: CJK / full-width = 1, Latin / Cyrillic lower case 0.5, upper case
	/// and digits 0.62, space 0.25, other punctuation 0.3.
	/// </summary>
	public static double Em(string s)
	{
		if (string.IsNullOrEmpty(s))
		{
			return 0.0;
		}
		double w = 0.0;
		foreach (char c in s)
		{
			if (c >= '⺀' || (c >= 'ᄀ' && c <= 'ᇿ'))
			{
				w += (c >= '｡' && c <= 'ￜ') ? 0.5 : 1.0;
			}
			else if (c == ' ')
			{
				w += 0.25;
			}
			else if (char.IsUpper(c) || char.IsDigit(c))
			{
				w += 0.62;
			}
			else if (char.IsLetter(c))
			{
				w += 0.5;
			}
			else
			{
				w += 0.3;
			}
		}
		return w;
	}

	public static int InfoLines(string text) => Math.Max(1, (int)Math.Ceiling(Em(text) / InfoLineEm));

	/// <summary>
	/// Estimated rows of a page: one per heading / option / button, one per description line, plus
	/// the Back button PreferenceSystem adds. <paramref name="text"/> gives an item's shown text
	/// (null / empty for an Originals line that is not shown).
	/// </summary>
	public static double Rows(IEnumerable<OptionItem> items, Func<OptionItem, string> text)
	{
		double rows = 1.0;
		foreach (OptionItem item in items)
		{
			string t = text(item);
			if (item.Kind == OptionKind.Info || item.Kind == OptionKind.Originals)
			{
				if (!string.IsNullOrEmpty(t))
				{
					rows += InfoLines(t);
				}
			}
			else
			{
				rows += 1.0;
			}
		}
		return rows;
	}

	/// <summary>
	/// Checks every page in one language. <paramref name="t"/> = text of a "ptr.*" key,
	/// <paramref name="toggle"/> / <paramref name="arm"/> = the option texts the menu shows.
	/// Returns the problems (empty = fits).
	/// </summary>
	public static List<string> Problems(Func<string, string> t, Func<string, bool, string> toggle, Func<int, string> arm, int maxArm, bool originalsShown)
	{
		List<string> problems = new List<string>();
		string Shown(OptionItem item)
		{
			return item.Kind switch
			{
				OptionKind.Originals => originalsShown ? t(item.Key) : null,
				OptionKind.Page => t(Page(item.Key)?.ButtonKey ?? item.Key),
				OptionKind.Toggle or OptionKind.Collision => LongerOf(toggle(ToggleLabelKey(item.Key), false), toggle(ToggleLabelKey(item.Key), true)),
				OptionKind.Arm => arm(maxArm),
				_ => t(item.Key),
			};
		}
		void CheckItems(string name, IEnumerable<OptionItem> items)
		{
			double rows = Rows(items, Shown);
			if (rows > MaxRows)
			{
				problems.Add(name + " rows=" + rows);
			}
			foreach (OptionItem item in items)
			{
				string s = Shown(item);
				if (item.Kind == OptionKind.Info || item.Kind == OptionKind.Originals)
				{
					if (s != null && InfoLines(s) > MaxInfoLines)
					{
						problems.Add(name + "/" + item.Key + " lines=" + InfoLines(s));
					}
				}
				else if (Em(s) > MaxLabelEm)
				{
					problems.Add(name + "/" + item.Key + " \"" + s + "\" em=" + Em(s).ToString("0.00", System.Globalization.CultureInfo.InvariantCulture));
				}
			}
		}
		CheckItems("top", Top);
		foreach (OptionPage page in Pages)
		{
			CheckItems(page.Id, page.Items);
		}
		return problems;
	}

	/// <summary>Structure problems: duplicate keys / page ids, options missing (empty = fine).</summary>
	public static List<string> StructureProblems(IEnumerable<string> requiredKeys)
	{
		List<string> problems = new List<string>();
		List<string> keys = OptionKeys();
		HashSet<string> seen = new HashSet<string>();
		foreach (string k in keys)
		{
			if (!seen.Add(k))
			{
				problems.Add("duplicate " + k);
			}
		}
		foreach (string k in requiredKeys)
		{
			if (!seen.Contains(k))
			{
				problems.Add("missing " + k);
			}
		}
		HashSet<string> ids = new HashSet<string>();
		foreach (OptionPage page in Pages)
		{
			if (!ids.Add(page.Id))
			{
				problems.Add("duplicate page " + page.Id);
			}
			if (Array.Exists(page.Items, i => i.Kind == OptionKind.Page))
			{
				problems.Add("nested page in " + page.Id);
			}
		}
		foreach (OptionItem item in Top)
		{
			if (item.IsOption)
			{
				problems.Add("option on top page " + item.Key);
			}
		}
		return problems;
	}

	/// <summary>The options the menu had before it was split into pages (saved keys must stay).</summary>
	public static readonly string[] LegacyKeys = new string[11]
	{
		KeyFacing, KeyArm, KeyObstacles, KeyWalkThrough, KeyCentred, KeyZoom, SoftcoreRules.Key,
		"collisionPlayers", "collisionCustomers", "collisionDoors", "collisionBuilding"
	};

	private static string LongerOf(string a, string b) => Em(a) >= Em(b) ? a : b;
}
