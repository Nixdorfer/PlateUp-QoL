using System;
using System.Collections.Generic;
using System.Globalization;
using System.Text;

namespace PlateUpQoL.Core.L10n;

/// <summary>
/// Languages of QoL's own texts (user U3 2026-12-14: zh-Hans / zh-Hant / de / en; no Russian, no Italian). The game language
/// picks one (<see cref="QolLocale"/>); there is no language option.
/// </summary>
public enum QolLang
{
	En = 0,
	ZhHans = 1,
	ZhHant = 2,
	De = 3
}

/// <summary>
/// The one key → text table of QoL (F1, windows, toasts, every module; module tables carry a prefix: <c>fb:</c> Builder,
/// <c>cm:</c> Cards, <c>pk:</c> Picker, <c>fs:</c> night shop, <c>desk:</c> desks). Pure (no Unity), offline-tested.
/// <list type="bullet">
/// <item>Rows are written with <see cref="Def"/> (en, zh-Hans, de); each feature keeps its rows in its own <c>QolText.&lt;Feature&gt;.cs</c>.</item>
/// <item>zh-Hant is generated: <c>tools/gen_hant.py</c> converts every Chinese string literal in <c>src/</c> (zhconv zh-tw + the
/// overrides in <c>tools/hant_overrides.json</c>) into <c>QolText.Hant.g.cs</c>; <see cref="Hant"/> looks a text up there (whole
/// string first, then character by character for texts composed at run time).</item>
/// <item>Fallback: zh-Hant → generated from zh-Hans; de → en; missing key → the key.</item>
/// </list>
/// </summary>
public static partial class QolText
{
	private const int LangCount = 4;

	private static readonly Dictionary<string, string[]> Table = new Dictionary<string, string[]>(StringComparer.Ordinal);

	/// <summary>Current language (runtime: follows Localisation.CurrentLocale every call, see <see cref="QolLocale.Install"/>).</summary>
	public static Func<QolLang> LangProvider = () => QolLang.En;

	public static QolLang Current
	{
		get
		{
			try
			{
				return LangProvider();
			}
			catch
			{
				return QolLang.En;
			}
		}
	}

	/// <summary>True for both Chinese variants.</summary>
	public static bool IsChinese(QolLang lang) => lang == QolLang.ZhHans || lang == QolLang.ZhHant;

	public static bool IsChineseNow => IsChinese(Current);

	static QolText()
	{
		AddCore();
		AddSettings();
		AddDesks();
		AddCardPick();
		AddFacility();
		AddPointer();
		AddGameMode();
		AddTables();
		AddTakeout();
		AddOrderHud();
		AddExtras();
		AddDishes();
		AddConveyors();
		AddBuffet();
		AddBuilderTexts();
		AddBuilderEdit();
		AddCardsTexts();
		AddPickerTexts();
		AddShopTexts();
		AddShopBatch3();
		AddSushi();
	}

	/// <summary>
	/// Defines a text row (the WP02 contract; the old positional <c>Add(…, ru, de)</c> is gone on purpose, so a stale call fails to
	/// compile instead of shifting a column). <paramref name="de"/> may be null / empty (falls back to English) but L10nTests
	/// "rows.every key has de" fails then (WP17: every row is translated).
	/// zh-Hant is generated from <paramref name="zhHans"/> (<see cref="Hant"/>). Defining a key again replaces it.
	/// </summary>
	public static void Def(string key, string en, string zhHans, string de = null)
	{
		Table[key] = new string[LangCount] { en, zhHans, null, string.IsNullOrEmpty(de) ? null : de };
	}

	public static bool Has(string key) => key != null && Table.ContainsKey(key);

	/// <summary>Text in the current game language.</summary>
	public static string T(string key) => T(key, Current);

	public static string T(string key, QolLang lang)
	{
		if (key == null || !Table.TryGetValue(key, out string[] row))
		{
			return key ?? "";
		}
		if (lang == QolLang.ZhHant)
		{
			string hans = row[(int)QolLang.ZhHans];
			return string.IsNullOrEmpty(hans) ? row[(int)QolLang.En] ?? key : Hant(hans);
		}
		string s = row[(int)lang];
		return string.IsNullOrEmpty(s) ? row[(int)QolLang.En] ?? key : s;
	}

	/// <summary>Text or null when the key is missing (optional info lines).</summary>
	public static string TOrNull(string key, QolLang lang) => Has(key) ? T(key, lang) : null;

	public static string F(string key, params object[] args) => Format(T(key), args);

	public static string FIn(QolLang lang, string key, params object[] args) => Format(T(key, lang), args);

	private static string Format(string text, object[] args)
	{
		try
		{
			return string.Format(CultureInfo.InvariantCulture, text, args);
		}
		catch (FormatException)
		{
			return text;
		}
	}

	/// <summary>The text a row defines for <paramref name="lang"/> without any fallback (null when empty; zh-Hant: the generated text).
	/// Offline / self-test checks use it, e.g. to list what WP17 still has to translate into German.</summary>
	public static string Cell(string key, QolLang lang)
	{
		if (key == null || !Table.TryGetValue(key, out string[] row))
		{
			return null;
		}
		if (lang == QolLang.ZhHant)
		{
			return string.IsNullOrEmpty(row[(int)QolLang.ZhHans]) ? null : Hant(row[(int)QolLang.ZhHans]);
		}
		return string.IsNullOrEmpty(row[(int)lang]) ? null : row[(int)lang];
	}

	/// <summary>
	/// A Simplified Chinese text of QoL (inline <c>Choose(en, zh)</c>, a zh-only helper table) in the current Chinese variant:
	/// unchanged unless the game runs in Traditional Chinese.
	/// </summary>
	public static string Zh(string zhHans) => Current == QolLang.ZhHant ? Hant(zhHans) : zhHans;

	/// <summary>
	/// zh-Hans → zh-Hant: the generated whole-string table (every Chinese literal in src/), else character by character (for texts
	/// composed at run time, e.g. interpolated strings). Characters that are also valid Traditional characters are left alone.
	/// </summary>
	public static string Hant(string zhHans)
	{
		if (string.IsNullOrEmpty(zhHans))
		{
			return zhHans;
		}
		if (HantStrings.TryGetValue(zhHans, out string whole))
		{
			return whole;
		}
		StringBuilder sb = null;
		for (int i = 0; i < zhHans.Length; i++)
		{
			char c = zhHans[i];
			if (c >= '⺀' && HantChars.TryGetValue(c, out char t))
			{
				sb ??= new StringBuilder(zhHans, 0, i, zhHans.Length);
				sb.Append(t);
			}
			else
			{
				sb?.Append(c);
			}
		}
		return sb?.ToString() ?? zhHans;
	}

	/// <summary>Every language's text of a key (search matches all of them, merge-plan §3.6).</summary>
	public static IEnumerable<string> AllLanguages(string key)
	{
		if (key == null || !Table.TryGetValue(key, out string[] row))
		{
			yield break;
		}
		foreach (QolLang lang in new[] { QolLang.En, QolLang.ZhHans, QolLang.ZhHant, QolLang.De })
		{
			string s = lang == QolLang.ZhHant ? (string.IsNullOrEmpty(row[1]) ? null : Hant(row[1])) : row[(int)lang];
			if (!string.IsNullOrEmpty(s))
			{
				yield return s;
			}
		}
	}

	public static IEnumerable<string> Keys => Table.Keys;

	private static void AddCore()
	{
		Def("ui.title", "PlateUp QoL", "PlateUp QoL", "PlateUp QoL");
		Def("ui.search", "Search settings…", "搜索设置…", "Einstellungen suchen…");
		Def("ui.on", "On", "开", "An");
		Def("ui.off", "Off", "关", "Aus");
		Def("ui.reset", "Reset", "恢复默认", "Standard");
		Def("ui.resetPage", "Reset this page", "恢复本页默认", "Seite zurücksetzen");
		Def("ui.badge.host", "Host", "房主", "Host");
		Def("ui.badge.shared", "Shared", "共享", "Geteilt");
		Def("ui.badge.perPlayer", "Per player", "每人", "Pro Spieler");
		Def("ui.hostDecides", "Set by the host", "由房主决定", "Legt der Host fest");
		Def("ui.confirm", "Click again to confirm", "再次点击确认", "Zum Bestätigen erneut klicken");
		Def("ui.noResults", "Nothing matches.", "没有匹配的设置。", "Keine Treffer.");
		Def("ui.status", "{0} / Esc closes · changes apply at once", "{0} / Esc 关闭 · 修改立即生效", "{0} / Esc schließt · wirkt sofort");
		Def("ui.pressKey", "Press a key… (Esc cancels)", "请按一个键…（Esc 取消）", "Taste drücken… (Esc bricht ab)");
		Def("ui.keyTaken", "{0} is already used by “{1}”", "{0} 已被“{1}”占用", "{0} ist schon belegt: „{1}“");
		Def("ui.keyReserved", "{0} is a game key", "{0} 是游戏按键", "{0} ist eine Spieltaste");
		Def("ui.notWired", "Not available yet", "暂不可用", "Noch nicht verfügbar");
		Def("ui.moduleOff", "Module switched off", "模块已关闭", "Modul ist aus");
		Def("ui.parentOff", "Needs “{0}”", "需要先开启“{0}”", "Benötigt „{0}“");
		Def("ui.rejected", "The host refused: {0}", "房主拒绝了修改：{0}", "Host abgelehnt: {0}");
		Def("ui.searchResults", "Search", "搜索结果", "Suche");
		Def("unit.seconds", "{0} s", "{0} 秒", "{0} s");
		Def("unit.tiles", "{0} tiles", "{0} 格", "{0} Felder");
		Def("unit.times", "{0}×", "{0}×", "{0}×");
		Def("unit.ms", "{0} ms", "{0} 毫秒", "{0} ms");
		Def("unit.degrees", "{0}°", "{0}°", "{0}°");

		Def("page.general", "General", "通用", "Allgemein");
		Def("page.general/modules", "Modules", "模块", "Module");
		Def("page.general/hotkeys", "Hotkeys", "热键", "Tasten");
		Def("page.general/ui", "Interface", "界面", "Oberfläche");
		Def("page.general/net", "Multiplayer", "联机", "Mehrspieler");
		Def("page.general/diagnostics", "Diagnostics", "诊断", "Diagnose");
		Def("page.general/maintenance", "Maintenance", "维护", "Wartung");
		Def("page.builder", "Builder", "建造", "Bauen");
		Def("page.builder/pointer", "Pointer & interaction", "指针与交互", "Zeiger");
		Def("page.builder/itemSwap", "Item swap", "左键交换", "Gegenstandstausch");
		Def("page.builder/camera", "Camera", "镜头", "Kamera");
		Def("page.builder/collision", "Collisions", "碰撞", "Kollisionen");
		Def("page.builder/softcore", "Softcore", "软核模式", "Softcore");
		Def("page.builder/dayEnd", "Day end", "结束营业", "Tagesende");
		Def("page.builder/editor", "Layout editor (F8)", "布局编辑器（F8）", "Layout-Editor (F8)");
		Def("page.builder/buildMode", "Build mode", "建造模式", "Baumodus");
		Def("page.picker", "Appliances", "家具", "Geräte");
		Def("page.picker/window", "Picker window (F6)", "家具窗口（F6）", "Geräteauswahl (F6)");
		Def("page.picker/spawn", "Spawning", "生成", "Erzeugen");
		Def("page.picker/deleter", "Deleter", "删除区", "Löschzone");
		Def("page.picker/loadout", "Starting loadout", "开局配置", "Startausstattung");
		Def("page.picker/nightShop", "Night shop", "夜间商店", "Nachtladen");
		Def("page.cards", "Cards", "卡片设置", "Karten");
		Def("page.cards/rules", "Mode & rules", "模式与规则", "Modus & Regeln");
		Def("page.cards/window", "Cards window (F7)", "卡片窗口（F7）", "Kartenfenster (F7)");
		Def("page.cards/hold", "Hold times", "按住时长", "Haltezeiten");
		Def("page.cards/maintenance", "Reset", "重置", "Zurücksetzen");
		Def("page.desks", "Desks", "桌子", "Tische");
		Def("page.desks/targeting", "Range & priority", "范围与优先级", "Reichweite & Priorität");
		Def("page.desks/upgrade", "Upgrade choice", "升级选择", "Upgrade-Wahl");
		Def("page.desks/types", "Desk types", "桌子种类", "Tischarten");
		Def("page.desks/net", "Multiplayer", "联机", "Mehrspieler");
		Def("ui.openWindow", "Open", "打开界面", "Öffnen");

		// F1 layout (SettingsLayout, user 2026-12-14): tabs and their sections.
		Def("page.system", "System", "系统设置", "System");
		Def("page.gameplay", "Gameplay", "游戏玩法", "Spielablauf");
		Def("page.character", "Character", "人物设置", "Figur");
		Def("page.build", "Building", "建造设置", "Bauen");
		Def("page.system/modules", "Modules", "模块", "Module");
		Def("page.system/hotkeys", "Hotkeys", "热键", "Tasten");
		Def("page.system/ui", "Interface", "界面", "Oberfläche");
		Def("page.system/net", "Multiplayer", "联机", "Mehrspieler");
		Def("page.system/maintenance", "Maintenance", "维护", "Wartung");
		Def("page.gameplay/general", "General", "通用", "Allgemein");
		Def("page.gameplay/nightShop", "Night shop", "夜间商店", "Nachtladen");
		Def("page.gameplay/loadout", "Start configuration", "开局配置", "Startkonfiguration");
		Def("page.gameplay/desks", "Desks", "桌子", "Tische");
		Def("page.character/pointer", "Pointer & interaction", "指针与交互", "Zeiger & Interaktion");
		Def("page.character/collision", "Collisions", "碰撞", "Kollisionen");
		Def("page.character/camera", "Camera", "镜头", "Kamera");
		Def("page.build/buildMode", "Build mode", "建造模式", "Baumodus");
		Def("page.build/editor", "Layout editor (F8)", "布局编辑器（F8）", "Layout-Editor (F8)");
		Def("page.build/picker", "Appliance picker (F6)", "家具选择器（F6）", "Geräteauswahl (F6)");
		Def("page.build/deleter", "Deleter", "删除区", "Löschzone");
	}
}
