using System;
using System.Collections.Generic;
using System.Globalization;
using KitchenData;
using TMPro;
using UnityEngine;

namespace PlateUpQoL.Cards;

internal static class CMText
{
	private readonly struct Translation
	{
		internal readonly string English;

		internal readonly string Chinese;

		internal Translation(string english, string chinese)
		{
			English = english;
			Chinese = chinese;
		}
	}

	private static readonly Dictionary<string, Translation> Text = new Dictionary<string, Translation>(StringComparer.Ordinal)
	{
		["settings"] = new Translation("Settings", "设置"),
		["back"] = new Translation("Back", "返回"),
		["cancel"] = new Translation("Cancel", "取消"),
		["confirm"] = new Translation("Confirm", "确认"),
		["default"] = new Translation("Default", "默认"),
		["mode"] = new Translation("Mode", "模式"),
		["mode.vanilla"] = new Translation("Vanilla", "原版"),
		["mode.blacklist"] = new Translation("Blacklist", "黑名单"),
		["mode.whitelist"] = new Translation("Whitelist", "白名单"),
		["mode.vanilla.help"] = new Translation("The game chooses cards normally. Saved card preferences are kept.", "按照游戏原本规则选卡；已保存的卡片设置会保留。"),
		["mode.blacklist.help"] = new Translation("Disabled cards are excluded from card choices.", "抽卡时排除已禁用的卡片。"),
		["mode.whitelist.help"] = new Translation("Only enabled cards are allowed in card choices.", "抽卡时只使用已启用的卡片。"),
		["cards.open"] = new Translation("Open Cards Window (F7)", "打开卡片窗口（F7）"),
		["rules"] = new Translation("Card Rules", "卡片规则"),
		["reset.mode"] = new Translation("Reset mode to Vanilla", "自动恢复原版模式"),
		["reset.never"] = new Translation("Never", "从不"),
		["reset.newrun"] = new Translation("When starting a new run", "开始新餐厅时"),
		["reset.hq"] = new Translation("When entering HQ", "进入大厅时"),
		["groups"] = new Translation("Enabled card groups", "卡片来源"),
		["groups.all"] = new Translation("All cards", "全部卡片"),
		["groups.vanilla"] = new Translation("Vanilla cards only", "仅原版卡片"),
		["groups.modded"] = new Translation("Modded cards only", "仅模组卡片"),
		["day.interval"] = new Translation("Card day interval", "抽卡天数间隔"),
		["day.none"] = new Translation("No card days", "不进行抽卡"),
		["combination"] = new Translation("Impossible card combinations", "不兼容的卡片组合"),
		["combination.prevent"] = new Translation("Prevent", "阻止"),
		["combination.allow"] = new Translation("Allow", "允许"),
		["combination.help"] = new Translation("Allowing incompatible combinations can break a run. ID, duplicate and removal safety checks still apply.", "允许不兼容的组合可能影响餐厅运行；有效 ID、重复请求和删除保护仍会检查。"),
		["cards.reset"] = new Translation("Reset Card Settings", "重置卡片设置"),
		["cards.reset.title"] = new Translation("Reset card settings?", "重置卡片设置？"),
		["cards.reset.help"] = new Translation("Restore card availability, auto-add selections and card rules to defaults. Cards in the current restaurant and favourites are unchanged.", "恢复卡片启用状态、自动添加选项和卡片规则的默认值。当前餐厅的卡片和收藏保持不变。"),
		["cards.reset.accept"] = new Translation("Reset to defaults", "恢复默认设置"),
		["cards.reset.complete"] = new Translation("Card settings restored to defaults.", "卡片设置已恢复默认值。"),
		["empty"] = new Translation("No cards on this page", "此分组暂无卡片"),
		["enabled"] = new Translation("Enabled", "已启用"),
		["disabled"] = new Translation("Disabled", "已禁用"),
		["autoadd"] = new Translation("Auto-add", "自动添加"),
		["current"] = new Translation("In this restaurant", "当前卡片"),
		["requires"] = new Translation("Requires", "前置卡片"),
		["blockedby"] = new Translation("Blocked by", "冲突卡片"),
		["all"] = new Translation("All", "全部"),
		["on"] = new Translation("On", "开启"),
		["off"] = new Translation("Off", "关闭"),
		["heat"] = new Translation("Heat", "热力卡"),
		["chill"] = new Translation("Chill", "清凉卡"),
		["host.only"] = new Translation("Adding / removing cards needs the host to run the same Cards Manager version.", "加卡/删卡需要房主安装相同版本的卡片管理器。"),
		["pending"] = new Translation("Request queued", "请求已受理"),
		["complete"] = new Translation("Completed", "操作完成"),
		["modal.title"] = new Translation("Cards Manager", "卡片管理器"),
		["title.version"] = new Translation("Cards Manager {0}", "卡片管理器 {0}"),
		["last.details"] = new Translation("Last operation details", "上次操作详情"),
		["launcher.opened"] = new Translation("The cards window is open.", "卡片窗口已打开。"),
		["search.placeholder"] = new Translation("Search cards (name, description or ID)…", "搜索卡片（名称、描述或 ID）…"),
		["cat.enabled"] = new Translation("Enabled", "已启用"),
		["cat.all"] = new Translation("All", "全部"),
		["cat.fav"] = new Translation("★ Favourites", "★ 收藏"),
		["cat.run"] = new Translation("In this run", "本局卡片"),
		["cat.autoadd"] = new Translation("Auto-add", "自动添加"),
		["cat.disabled"] = new Translation("Disabled", "已禁用"),
		["cat.head.dishes"] = new Translation("Dishes", "菜品"),
		["cat.main"] = new Translation("Mains", "主菜"),
		["cat.side"] = new Translation("Sides", "配菜"),
		["cat.starter"] = new Translation("Starters", "前菜"),
		["cat.dessert"] = new Translation("Desserts", "甜点"),
		["cat.extra"] = new Translation("Extras", "配料"),
		["cat.otherdish"] = new Translation("Other dishes", "其他菜品"),
		["cat.head.cards"] = new Translation("Cards", "卡片"),
		["cat.customers"] = new Translation("Customers", "顾客"),
		["cat.effects"] = new Translation("Effects", "效果"),
		["cat.themes"] = new Translation("Themes", "主题"),
		["cat.franchise"] = new Translation("Franchise", "连锁店"),
		["cat.heatchill"] = new Translation("Heat / Chill", "热力 / 清凉"),
		["cat.halloween"] = new Translation("Halloween", "万圣节"),
		["cat.settings"] = new Translation("Setting cards", "场景卡"),
		["cat.other"] = new Translation("Other", "其他"),
		["cat.head.mods"] = new Translation("Mods", "模组"),
		["cat.modded"] = new Translation("Modded", "模组"),
		["batch.enable"] = new Translation("Enable all", "全部启用"),
		["batch.disable"] = new Translation("Disable all", "全部禁用"),
		["batch.confirm"] = new Translation("Click again ({0})", "再点一次（{0} 张）"),
		["batch.done"] = new Translation("{0}: {1} cards changed", "{0}：已更新 {1} 张"),
		["availability"] = new Translation("Card availability", "卡片启用状态"),
		["status.count"] = new Translation("Showing {0} / {1} cards", "显示 {0} / {1} 张卡片"),
		["status.search"] = new Translation("{0} results for \"{1}\"", "搜索「{1}」：{0} 个结果"),
		["status.hint"] = new Translation("Click: enable / disable · Right-click or ☆: favourite · Ctrl+Z / Ctrl+Y: undo / redo · F7 / Esc: close", "点击：启用/禁用 · 右键或 ☆：收藏 · Ctrl+Z / Ctrl+Y：撤销/重做 · F7 / Esc：关闭"),
		["status.client"] = new Translation("The host does not run this Cards Manager version: changes here stay on this computer, and only the host's settings affect card choices.", "房主没有安装相同版本的卡片管理器：这里的修改只保存在本机，只有房主的设置会影响抽卡。"),
		["status.shared"] = new Translation("Shared with the host: every player edits the same card settings.", "与房主同步：所有玩家编辑的是同一份卡片设置。"),
		["net.unavailable"] = new Translation("Cannot reach the host's Cards Manager right now. Try again in a moment.", "暂时无法连接房主的卡片管理器，请稍后重试。"),
		["net.timeout"] = new Translation("The host did not answer. Try again.", "房主没有响应，请重试。"),
		["net.invalid"] = new Translation("The host rejected the request. All players need the same Cards Manager version.", "房主拒绝了请求。所有玩家需要使用相同版本的卡片管理器。"),
		["net.nocards"] = new Translation("The host does not have these cards (different mods?).", "房主那边没有这些卡片（模组不同？）。"),
		["net.failed"] = new Translation("The host could not apply the change.", "房主未能应用此修改。"),
		["net.ok"] = new Translation("Done", "完成"),
		["net.connecting"] = new Translation("Still waiting for the host's card settings. Try again in a moment.", "正在等待房主的卡片设置，请稍后再试。"),
		["net.waiting"] = new Translation("Waiting for the host to answer…", "正在等待房主响应……"),
		["status.connecting"] = new Translation("Connecting to the host's Cards Manager… Changes are possible once its settings have arrived.", "正在连接房主的卡片管理器……收到房主的设置后才能修改。"),
		["status.loading"] = new Translation("Card data is not loaded yet.", "卡片数据尚未加载。"),
		["badge.run"] = new Translation("In this run", "本局"),
		["btn.autoadd"] = new Translation("Auto", "自动"),
		["btn.run.add"] = new Translation("+ Run", "+ 本局"),
		["btn.run.remove"] = new Translation("- Run", "- 本局"),
		["tip.source"] = new Translation("Source", "来源"),
		["tip.vanilla"] = new Translation("Vanilla", "原版"),
		["tip.category"] = new Translation("Category", "分类"),
		["tip.state"] = new Translation("State", "状态"),
		["tip.favourite"] = new Translation("Favourite", "已收藏"),
		["tip.notunlockable"] = new Translation("Not normally offered as a card choice.", "通常不会出现在抽卡选项中。"),
		["tip.click"] = new Translation("Click: enable / disable · Right-click: favourite", "点击：启用/禁用 · 右键：收藏"),
		["tip.autoadd.button"] = new Translation("Auto-add at the start of the next restaurant", "下次开局时自动添加"),
		["tip.run.add"] = new Translation("Add this card to the current restaurant. Appliances it cannot work without and the kitchen lacks are delivered to the front door", "将此卡片加入当前餐厅。厨房里缺少的、此卡片必需的家具会送到门口"),
		["tip.run.remove"] = new Translation("Remove this card from the current restaurant (appliances already delivered stay)", "将此卡片移出当前餐厅（已送来的家具会保留）"),
		["tip.autoadd.colours"] = new Translation("Button colour: green = ready · yellow = a required card is missing · red = blocked", "按钮颜色：绿 = 就绪 · 黄 = 缺少前置卡 · 红 = 有冲突"),
		["tip.mode"] = new Translation("Choose how card choices use your enabled / disabled cards", "选择抽卡时如何使用已启用 / 已禁用的卡片"),
		["save.failed"] = new Translation("Settings could not be saved. The change was cancelled.", "设置保存失败，已取消此次修改。"),
		["save.failed.restore"] = new Translation("Settings could not be saved or fully restored. Check that the preferences file is writable.", "无法保存或完整恢复设置，请检查配置文件是否可写。"),
		["notice.mode"] = new Translation("Mode: {0}", "模式：{0}"),
		["notice.fav.on"] = new Translation("Added to favourites: {0}", "已收藏：{0}"),
		["notice.fav.off"] = new Translation("Removed from favourites: {0}", "已取消收藏：{0}"),
		["undo.done"] = new Translation("Undone: {0}", "已撤销：{0}"),
		["redo.done"] = new Translation("Redone: {0}", "已重做：{0}"),
		["undo.failed"] = new Translation("Cannot undo: {0}", "无法撤销：{0}"),
		["redo.failed"] = new Translation("Cannot redo: {0}", "无法重做：{0}"),
		["undo.none"] = new Translation("Nothing to undo", "没有可撤销的操作"),
		["redo.none"] = new Translation("Nothing to redo", "没有可重做的操作"),
		["undo.dropped"] = new Translation(" — removed from the undo history", " — 已从撤销记录中移除"),
		["undo.cards"] = new Translation("{0}: {1} card(s) · {2}", "{0}：{1} 张 · {2}"),
		["run.pending"] = new Translation("An operation is already pending for {0}", "此卡片已有操作等待完成：{0}"),
		["undo.run.parcels"] = new Translation(" (delivered appliances stay)", "（已送达的家具保留）"),
		["undo.busy"] = new Translation("Wait for the previous operation to finish", "请等待上一个操作完成"),
		["undo.run.already.in"] = new Translation("{0} is already in this run", "{0} 已在本局中"),
		["undo.run.already.out"] = new Translation("{0} is no longer in this run", "{0} 已不在本局中")
	};

	private static readonly HashSet<string> MissingKeys = new HashSet<string>(StringComparer.Ordinal);

	private static bool LocaleRead;

	private static Locale LastLocale;

	private static bool Chinese;

	private static int LanguageRevision;

	private static bool FontWarningLogged;

	/// <summary>True when the game's language is Chinese (Simplified or Traditional). There is no manual override.</summary>
	internal static bool IsChinese
	{
		get
		{
			RefreshLanguage();
			return Chinese;
		}
	}

	/// <summary>Increments whenever the game language changes, so UI can rebuild its text.</summary>
	internal static int Revision
	{
		get
		{
			RefreshLanguage();
			return LanguageRevision;
		}
	}

	/// <summary>The UI language always follows the game: Simplified and Traditional Chinese both use the Chinese text.</summary>
	internal static bool ResolveChinese(Locale gameLocale)
	{
		if (gameLocale != Locale.ChineseSimplified)
		{
			return gameLocale == Locale.ChineseTraditional;
		}
		return true;
	}

	internal static bool RefreshLanguage()
	{
		Locale currentLocale = Localisation.CurrentLocale;
		if (LocaleRead && LastLocale == currentLocale)
		{
			return false;
		}
		LocaleRead = true;
		LastLocale = currentLocale;
		Chinese = ResolveChinese(currentLocale);
		LanguageRevision++;
		return true;
	}

	internal static string Escape(string value)
	{
		return (value ?? string.Empty).Replace("<", "＜").Replace(">", "＞");
	}

	private static int _captureDepth;

	/// <summary>
	/// While the returned scope is open, <see cref="Choose" /> returns both languages (see
	/// <see cref="Net.Bilingual" />), so a host message can be shown to each player in their own language.
	/// Turn the result into display text with <see cref="Resolve" />.
	/// </summary>
	internal static CaptureScope CaptureBoth()
	{
		_captureDepth++;
		return new CaptureScope(true);
	}

	internal readonly struct CaptureScope : IDisposable
	{
		private readonly bool _active;

		internal CaptureScope(bool active)
		{
			_active = active;
		}

		public void Dispose()
		{
			if (_active && _captureDepth > 0)
			{
				_captureDepth--;
			}
		}
	}

	/// <summary>Plain single-language text again until the returned scope is disposed (e.g. while UI listeners run).</summary>
	internal static SuspendScope SuspendCapture()
	{
		SuspendScope scope = new SuspendScope(_captureDepth);
		_captureDepth = 0;
		return scope;
	}

	internal readonly struct SuspendScope : IDisposable
	{
		private readonly int _depth;

		internal SuspendScope(int depth)
		{
			_depth = depth;
		}

		public void Dispose()
		{
			_captureDepth = _depth;
		}
	}

	/// <summary>Picks this player's language out of a two-language text (plain text is returned unchanged).</summary>
	internal static string Resolve(string text)
	{
		return Net.Bilingual.Resolve(text, IsChinese);
	}

	internal static string Choose(string english, string chinese)
	{
		if (_captureDepth > 0)
		{
			return Net.Bilingual.Mark(english ?? string.Empty, chinese);
		}
		string text;
		if (!IsChinese || string.IsNullOrEmpty(chinese))
		{
			text = english;
			if (text == null)
			{
				return string.Empty;
			}
		}
		else
		{
			text = chinese;
		}
		return text;
	}

	internal static string Get(string key, params object[] args)
	{
		if (key == null)
		{
			return string.Empty;
		}
		string text;
		if (Text.TryGetValue(key, out var value))
		{
			text = Choose(value.English, value.Chinese);
		}
		else
		{
			text = key;
			if (MissingKeys.Add(key))
			{
				CardsModule.LogWarning("Missing UI translation: " + key);
			}
		}
		if (args == null || args.Length == 0)
		{
			return text;
		}
		try
		{
			return string.Format(IsChinese ? CultureInfo.GetCultureInfo("zh-CN") : CultureInfo.InvariantCulture, text, args);
		}
		catch (FormatException)
		{
			CardsModule.LogWarning("Invalid UI translation format: " + key);
			return text;
		}
	}

	internal static void ApplyFonts(Transform root)
	{
		if (root == null)
		{
			return;
		}
		bool isChinese = IsChinese;
		if (isChinese && GameData.Main?.Fonts == null)
		{
			return;
		}
		TMP_Text[] componentsInChildren = root.GetComponentsInChildren<TMP_Text>(includeInactive: true);
		foreach (TMP_Text tMP_Text in componentsInChildren)
		{
			LocalizedTextStyle localizedTextStyle = tMP_Text.GetComponent<LocalizedTextStyle>();
			if (localizedTextStyle == null)
			{
				if (!isChinese)
				{
					continue;
				}
				localizedTextStyle = tMP_Text.gameObject.AddComponent<LocalizedTextStyle>();
			}
			localizedTextStyle.Initialise(tMP_Text);
			TMP_FontAsset font = (isChinese ? (FindFont(localizedTextStyle.OriginalFont, Localisation.CurrentLocale) ?? FindFont(localizedTextStyle.OriginalFont, Locale.ChineseSimplified)) : localizedTextStyle.OriginalFont);
			localizedTextStyle.Apply(font, isChinese);
		}
	}

	private static TMP_FontAsset FindFont(TMP_FontAsset currentFont, Locale locale)
	{
		TMP_FontAsset tMP_FontAsset = null;
		foreach (FontLookup font in GameData.Main.Fonts)
		{
			if (!((UnityEngine.Object)(object)font == null) && font.Substitutions != null && ((font.Substitutions.TryGetValue(locale, out var value) && !(value == null)) || (!ResolveChinese(locale) && font.Substitutions.TryGetValue(Locale.Default, out value) && !(value == null))))
			{
				if (tMP_FontAsset == null)
				{
					tMP_FontAsset = value;
				}
				if ((font.BaseFonts != null && font.BaseFonts.Contains(currentFont)) || font.Substitutions.ContainsValue(currentFont))
				{
					return value;
				}
			}
		}
		if (tMP_FontAsset == null && locale == Locale.ChineseSimplified && !FontWarningLogged)
		{
			FontWarningLogged = true;
			CardsModule.LogWarning("The game's Chinese font is unavailable; Chinese UI glyphs may be missing.");
		}
		return tMP_FontAsset;
	}
}
