using System;
using System.Collections.Generic;
using System.Globalization;

namespace PlateUpQoL.Core.L10n;

/// <summary>Languages of QoL's own texts. The game language picks one (<see cref="QolLocale"/>); there is no language option.</summary>
public enum QolLang
{
	En = 0,
	ZhHans = 1,
	ZhHant = 2,
	Ru = 3,
	De = 4
}

/// <summary>
/// Key → text table of Core (F1, F5 chrome, toasts) and every setting label (merge-plan §2.7). Pure (no
/// Unity), offline-tested. Fallback: zh-Hant → zh-Hans → en; ru / de → en; missing key → the key.
/// zh-Hant is filled from zh-Hans by tools/gen_hant.py at WP-9 (same as ModsCN); ru / de at WP-9 too.
/// The current language comes from <see cref="LangProvider"/> (runtime: game locale, see QolLocale).
/// </summary>
public static partial class QolText
{
	private const int LangCount = 5;

	private static readonly Dictionary<string, string[]> Table = new Dictionary<string, string[]>(StringComparer.Ordinal);

	/// <summary>Current language (runtime: follows Localisation.CurrentLocale every call).</summary>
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

	static QolText()
	{
		AddCore();
		AddSettings();
		AddDesks();
		AddCardPick();
		AddRuDe();
		AddFacility();
		AddPointer();
		AddGameMode();
		AddTables();
	}

	public static void Add(string key, string en, string zhHans, string ru = null, string de = null, string zhHant = null)
	{
		Table[key] = new string[LangCount] { en, zhHans, zhHant, ru, de };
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
		string s = row[(int)lang];
		if (string.IsNullOrEmpty(s) && lang == QolLang.ZhHant)
		{
			s = row[(int)QolLang.ZhHans];
		}
		return string.IsNullOrEmpty(s) ? row[(int)QolLang.En] ?? key : s;
	}

	/// <summary>Text or null when the key is missing (optional info lines).</summary>
	public static string TOrNull(string key, QolLang lang) => Has(key) ? T(key, lang) : null;

	public static string F(string key, params object[] args) => string.Format(CultureInfo.InvariantCulture, T(key), args);

	/// <summary>Every language's text of a key (search matches all of them, merge-plan §3.6).</summary>
	public static IEnumerable<string> AllLanguages(string key)
	{
		if (key == null || !Table.TryGetValue(key, out string[] row))
		{
			yield break;
		}
		foreach (string s in row)
		{
			if (!string.IsNullOrEmpty(s))
			{
				yield return s;
			}
		}
	}

	public static IEnumerable<string> Keys => Table.Keys;

	private static void AddCore()
	{
		Add("ui.title", "PlateUp QoL", "PlateUp QoL");
		Add("ui.search", "Search settings…", "搜索设置…");
		Add("ui.on", "On", "开");
		Add("ui.off", "Off", "关");
		Add("ui.reset", "Reset", "恢复默认");
		Add("ui.resetPage", "Reset this page", "恢复本页默认");
		Add("ui.badge.host", "Host", "房主");
		Add("ui.badge.shared", "Shared", "共享");
		Add("ui.badge.perPlayer", "Per player", "每人");
		Add("ui.hostDecides", "Set by the host", "由房主决定");
		Add("ui.confirm", "Click again to confirm", "再次点击确认");
		Add("ui.noResults", "Nothing matches.", "没有匹配的设置。");
		Add("ui.status", "{0} / Esc closes · changes apply at once", "{0} / Esc 关闭 · 修改立即生效");
		Add("ui.pressKey", "Press a key… (Esc cancels)", "请按一个键…（Esc 取消）");
		Add("ui.keyTaken", "{0} is already used by “{1}”", "{0} 已被“{1}”占用");
		Add("ui.keyReserved", "{0} is a game key", "{0} 是游戏按键");
		Add("ui.notWired", "Not available yet", "暂不可用");
		Add("ui.moduleOff", "Module switched off", "模块已关闭");
		Add("ui.parentOff", "Needs “{0}”", "需要先开启“{0}”");
		Add("ui.rejected", "The host refused: {0}", "房主拒绝了修改：{0}");
		Add("ui.searchResults", "Search", "搜索结果");
		Add("unit.seconds", "{0} s", "{0} 秒");
		Add("unit.tiles", "{0} tiles", "{0} 格");
		Add("unit.times", "{0}×", "{0}×");
		Add("unit.ms", "{0} ms", "{0} 毫秒");
		Add("unit.degrees", "{0}°", "{0}°");

		Add("page.general", "General", "通用");
		Add("page.general/modules", "Modules", "模块");
		Add("page.general/hotkeys", "Hotkeys", "热键");
		Add("page.general/ui", "Interface", "界面");
		Add("page.general/net", "Multiplayer", "联机");
		Add("page.general/diagnostics", "Diagnostics", "诊断");
		Add("page.general/maintenance", "Maintenance", "维护");
		Add("page.builder", "Builder", "建造");
		Add("page.builder/pointer", "Pointer & interaction", "指针与交互");
		Add("page.builder/itemSwap", "Item swap", "左键交换");
		Add("page.builder/camera", "Camera", "镜头");
		Add("page.builder/collision", "Collisions", "碰撞");
		Add("page.builder/softcore", "Softcore", "软核模式");
		Add("page.builder/dayEnd", "Day end", "结束营业");
		Add("page.builder/editor", "Layout editor (F8)", "布局编辑器（F8）");
		Add("page.builder/buildMode", "Build mode", "建造模式");
		Add("page.picker", "Appliances", "家具");
		Add("page.picker/window", "Picker window (F6)", "家具窗口（F6）");
		Add("page.picker/spawn", "Spawning", "生成");
		Add("page.picker/deleter", "Deleter", "删除区");
		Add("page.picker/loadout", "Starting loadout", "开局配置");
		Add("page.picker/nightShop", "Night shop", "夜间商店");
		Add("page.cards", "Cards", "卡片设置");
		Add("page.cards/rules", "Mode & rules", "模式与规则");
		Add("page.cards/window", "Cards window (F7)", "卡片窗口（F7）");
		Add("page.cards/hold", "Hold times", "按住时长");
		Add("page.cards/maintenance", "Reset", "重置");
		Add("page.desks", "Desks", "桌子");
		Add("page.desks/targeting", "Range & priority", "范围与优先级");
		Add("page.desks/upgrade", "Upgrade choice", "升级选择");
		Add("page.desks/types", "Desk types", "桌子种类");
		Add("page.desks/net", "Multiplayer", "联机");
		Add("ui.openWindow", "Open", "打开界面");

		// F1 layout (SettingsLayout, user 2026-12-14): tabs and their sections.
		Add("page.system", "System", "系统设置");
		Add("page.gameplay", "Gameplay", "游戏玩法");
		Add("page.character", "Character", "人物设置");
		Add("page.build", "Building", "建造设置");
		Add("page.system/modules", "Modules", "模块");
		Add("page.system/hotkeys", "Hotkeys", "热键");
		Add("page.system/ui", "Interface", "界面");
		Add("page.system/net", "Multiplayer", "联机");
		Add("page.system/maintenance", "Maintenance", "维护");
		Add("page.gameplay/general", "General", "通用");
		Add("page.gameplay/nightShop", "Night shop", "夜间商店");
		Add("page.gameplay/loadout", "Start configuration", "开局配置");
		Add("page.gameplay/desks", "Desks", "桌子");
		Add("page.character/pointer", "Pointer & interaction", "指针与交互");
		Add("page.character/collision", "Collisions", "碰撞");
		Add("page.character/camera", "Camera", "镜头");
		Add("page.build/buildMode", "Build mode", "建造模式");
		Add("page.build/editor", "Layout editor (F8)", "布局编辑器（F8）");
		Add("page.build/picker", "Appliance picker (F6)", "家具选择器（F6）");
		Add("page.build/deleter", "Deleter", "删除区");
	}
}
