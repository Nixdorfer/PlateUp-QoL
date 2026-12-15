using System;
using System.Collections.Generic;
using PlateUpQoL.Builder.Collision;
using PlateUpQoL.Builder.DayEnd;

namespace PlateUpQoL.Builder.Options;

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
	Page,
	/// <summary>Camera centring of one camera mode: Auto / Map / Player (preference key, int 0-2).</summary>
	Centre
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

	public bool IsOption => Kind == OptionKind.Toggle || Kind == OptionKind.Arm || Kind == OptionKind.Collision || Kind == OptionKind.Centre;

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
/// holds page buttons and a short note.
/// Every option is shown the vanilla way: a label with its name, then a box with only the value
/// ("On", "3 tiles"), because "Name: value" in one box made TMP auto-size shrink the text. An info
/// box has room for one line at its maximum size; two lines shrink it to a fixed smaller size (en
/// 1.55, zh 1.70, ru 1.80 vs 2.0). So every description element is exactly two short lines ("\n",
/// each within <see cref="InfoLimit"/>): all descriptions of all pages share that one size.
/// Pages have no title line (the button that opens a page names it).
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

	public const string KeyItemSwap = ItemSwap.ItemSwapRules.OptionKey;

	/// <summary>Centring of normal play / the F8 editor (each saved on its own; see CameraControl.CentreMath).</summary>
	public const string KeyCentrePlay = "cameraCentrePlay";

	/// <summary>
	/// Build-8's build-mode centring. Build mode is always building-centred now (round 13): no menu
	/// option, only a hidden PreferenceSystem property so an old stored value is migrated to Map.
	/// </summary>
	public const string KeyCentreBuild = "cameraCentreBuild";

	public const string KeyCentreEditor = "cameraCentreEditor";

	/// <summary>Old PreferenceSystem key of the softcore toggle (the old menu layout keeps it; F1 has the game mode choice builder.gameMode since batch 3).</summary>
	public const string KeySoftcore = "softcoreMode";

	/// <summary>Text keys ("ptr.&lt;key&gt;") of the centring values, in stored order (0 Auto, 1 Map, 2 Player).</summary>
	public static readonly string[] CentreValueKeys = new string[3] { "centreAuto", "centreMap", "centrePlayer" };

	/// <summary>
	/// Elements a page may hold, Back button included. The old single page showed about 22 rows
	/// before the cut at 1280×720 and 1920×1080 (the menu scales with the screen height); the
	/// in-game self-test measures the real extent (options.pages.ingame.*.fits).
	/// </summary>
	public const double MaxRows = 17.0;

	/// <summary>
	/// Widest heading / option name label in em (<see cref="Em"/>). Calibrated in game: labels keep
	/// their normal size (zh 2.40, en 2.15) up to "碰撞（全员共享）" 8 em / "Collisions (shared)" 8.97 em.
	/// </summary>
	public const double MaxLabelEm = 9.1;

	/// <summary>Widest page / Back button text in em ("Collisions (shared)" kept the vanilla size).</summary>
	public const double MaxButtonEm = 9.1;

	/// <summary>
	/// Widest option value in em: the value box is narrower (arrows); "Players: On" (5.3 em) kept
	/// size 3, "Customers: On" (6.3 em) shrank to 2.75.
	/// </summary>
	public const double MaxValueEm = 5.3;

	/// <summary>
	/// Widest description line in em, CJK text ("厨师能触及多远。1 = 身边 8 格。" 14.5 em kept the full
	/// info size 2.0). Latin / Cyrillic lines use <see cref="MaxInfoLineEmLatin"/>.
	/// </summary>
	public const double MaxInfoLineEm = 14.6;

	/// <summary>Widest Latin / Cyrillic description line in em (13.8 em lines shrank to 1.90).</summary>
	public const double MaxInfoLineEmLatin = 13.0;

	/// <summary>Width limit of one description line (CJK lines are estimated wider than they render).</summary>
	public static double InfoLimit(string s)
	{
		foreach (char c in s ?? "")
		{
			if (c >= '\u2E80' && (c < '\uFF61' || c > '\uFFDC'))
			{
				return MaxInfoLineEm;
			}
		}
		return MaxInfoLineEmLatin;
	}

	private static OptionItem L(string key) => new OptionItem(OptionKind.Label, key);

	private static OptionItem I(string key) => new OptionItem(OptionKind.Info, key);

	private static OptionItem T(string key) => new OptionItem(OptionKind.Toggle, key);

	private static OptionItem C(string key) => new OptionItem(OptionKind.Centre, key);

	public static readonly OptionPage[] Pages = new OptionPage[5]
	{
		new OptionPage
		{
			Id = "pointer",
			ButtonKey = "title",
			Items = new OptionItem[8]
			{
				T(KeyFacing),
				I("facingInfo"),
				new OptionItem(OptionKind.Arm, KeyArm),
				I("armInfo"),
				T(KeyObstacles),
				T(KeyWalkThrough),
				T(KeyItemSwap),
				I("swapInfo")
			}
		},
		new OptionPage
		{
			Id = "camera",
			ButtonKey = "camTitle",
			Items = new OptionItem[7]
			{
				T(KeyCentred),
				I("centredInfo"),
				C(KeyCentrePlay),
				C(KeyCentreEditor),
				I("centreInfo"),
				I("centreBuildInfo"),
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
			Items = new OptionItem[3]
			{
				T(KeySoftcore),
				I("softcoreInfo"),
				I("softcoreInfo2")
			}
		},
		new OptionPage
		{
			Id = "dayflow",
			ButtonKey = "dayFlow",
			Items = new OptionItem[3]
			{
				T(DayEndRules.Key),
				I("dayEndInfo"),
				I("dayEndInfo2")
			}
		}
	};

	/// <summary>Top page: one button per page, then the multiplayer note.</summary>
	public static readonly OptionItem[] Top = TopItems();

	/// <summary>
	/// Text of the original-mod element: the heading "collOriginal" and, on its second line, the
	/// groups the original mods run (<paramref name="groups"/>, e.g. "Players, Doors").
	/// </summary>
	public static string OriginalsText(string heading, string groups) => heading + "\n" + groups;

	private static OptionItem[] CollisionItems()
	{
		List<OptionItem> items = new List<OptionItem>();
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
		items.Add(I("mpInfo2"));
		return items.ToArray();
	}

	/// <summary>Menu elements one item becomes: an option = name label + value box; original-mod lines only when shown.</summary>
	public static int Elements(OptionItem item, bool originalsShown)
	{
		if (item.IsOption)
		{
			return 2;
		}
		return item.Kind == OptionKind.Originals && !originalsShown ? 0 : 1;
	}

	/// <summary>Menu elements of a list of items (Back button not counted).</summary>
	public static int Elements(IEnumerable<OptionItem> items, bool originalsShown)
	{
		int n = 0;
		foreach (OptionItem item in items)
		{
			n += Elements(item, originalsShown);
		}
		return n;
	}

	/// <summary>Text key of an option's name label ("ptr.&lt;key&gt;").</summary>
	public static string NameKey(OptionItem item) => item.Kind == OptionKind.Arm ? "arm" : ToggleLabelKey(item.Key);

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
			KeyItemSwap => "swap",
			KeyCentrePlay => "centrePlay",
			KeyCentreBuild => "centreBuild",
			KeyCentreEditor => "centreEditor",
			KeySoftcore => "softcore",
			DayEndRules.Key => "dayEnd",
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

	/// <summary>Rows of a page: one per menu element, plus the Back button PreferenceSystem adds.</summary>
	public static double Rows(IEnumerable<OptionItem> items, bool originalsShown) => Elements(items, originalsShown) + 1;

	/// <summary>Lines of every info element (all descriptions get the same, two-line size).</summary>
	public const int MaxInfoLines = 2;

	/// <summary>
	/// Checks every page in one language. <paramref name="t"/> = shown text of a "ptr.*" key (for
	/// "collOriginal" the whole original-mod element), <paramref name="values"/> = the value
	/// strings of an option key. Returns the problems (empty = fits).
	/// </summary>
	public static List<string> Problems(Func<string, string> t, Func<OptionItem, IEnumerable<string>> values, bool originalsShown)
	{
		List<string> problems = new List<string>();
		void Info(string where, string s)
		{
			string[] lines = (s ?? "").Split('\n');
			if (lines.Length != MaxInfoLines)
			{
				problems.Add(where + " lines=" + lines.Length);
			}
			foreach (string line in lines)
			{
				Wide(where, line, InfoLimit(line));
			}
		}
		void Wide(string where, string s, double max)
		{
			if (Em(s) > max)
			{
				problems.Add(where + " \"" + s + "\" em=" + Em(s).ToString("0.00", System.Globalization.CultureInfo.InvariantCulture) + ">" + max);
			}
		}
		void CheckItems(string name, OptionItem[] items)
		{
			double rows = Rows(items, originalsShown);
			if (rows > MaxRows)
			{
				problems.Add(name + " rows=" + rows);
			}
			foreach (OptionItem item in items)
			{
				string where = name + "/" + item.Key;
				switch (item.Kind)
				{
				case OptionKind.Label:
					Wide(where, t(item.Key), MaxLabelEm);
					break;
				case OptionKind.Info:
					Info(where, t(item.Key));
					break;
				case OptionKind.Originals:
					if (originalsShown)
					{
						Info(where, t(item.Key));
					}
					break;
				case OptionKind.Page:
					Wide(where, t(Page(item.Key)?.ButtonKey ?? item.Key), MaxButtonEm);
					break;
				default:
					Wide(where, t(NameKey(item)), MaxLabelEm);
					foreach (string v in values(item))
					{
						Wide(where + "=", v, MaxValueEm);
					}
					break;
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
	public static readonly string[] LegacyKeys = new string[12]
	{
		KeyFacing, KeyArm, KeyObstacles, KeyWalkThrough, KeyCentred, KeyZoom, KeySoftcore,
		"collisionPlayers", "collisionCustomers", "collisionDoors", "collisionBuilding", KeyItemSwap
	};

	/// <summary>
	/// Options added after the split into pages (camera centring per mode, round 11). Build mode's
	/// (<see cref="KeyCentreBuild"/>) left the menu in round 13: build mode is always building-centred.
	/// </summary>
	public static readonly string[] CentreKeys = new string[2] { KeyCentrePlay, KeyCentreEditor };

	/// <summary>Options added after the camera centring (round 12: manual day end on the page "Day flow").</summary>
	public static readonly string[] DayFlowKeys = new string[1] { DayEndRules.Key };

	/// <summary>Every saved option key the menu must hold: the legacy ones plus the newer ones.</summary>
	public static string[] AllKeys()
	{
		string[] all = new string[LegacyKeys.Length + CentreKeys.Length + DayFlowKeys.Length];
		LegacyKeys.CopyTo(all, 0);
		CentreKeys.CopyTo(all, LegacyKeys.Length);
		DayFlowKeys.CopyTo(all, LegacyKeys.Length + CentreKeys.Length);
		return all;
	}

}
