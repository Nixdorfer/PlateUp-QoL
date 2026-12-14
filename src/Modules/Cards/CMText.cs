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

		internal readonly string Russian;

		internal readonly string German;

		internal Translation(string english, string chinese, string russian = null, string german = null)
		{
			English = english;
			Chinese = chinese;
			Russian = russian;
			German = german;
		}
	}

	private static readonly Dictionary<string, Translation> Text = new Dictionary<string, Translation>(StringComparer.Ordinal)
	{
		["settings"] = new Translation("Settings", "设置", "Настройки", "Einstellungen"),
		["back"] = new Translation("Back", "返回", "Назад", "Zurück"),
		["cancel"] = new Translation("Cancel", "取消", "Отмена", "Abbrechen"),
		["confirm"] = new Translation("Confirm", "确认", "Принять", "Bestätigen"),
		["default"] = new Translation("Default", "默认", "По умолч.", "Standard"),
		["mode"] = new Translation("Mode", "模式", "Режим", "Modus"),
		["mode.vanilla"] = new Translation("Vanilla", "原版", "Ванилла", "Vanilla"),
		["mode.blacklist"] = new Translation("Blacklist", "黑名单", "Чёрный список", "Blacklist"),
		["mode.whitelist"] = new Translation("Whitelist", "白名单", "Белый список", "Whitelist"),
		["mode.vanilla.help"] = new Translation("The game chooses cards normally. Saved card preferences are kept.", "按照游戏原本规则选卡；已保存的卡片设置会保留。", "Игра выбирает карты как обычно. Сохранённые настройки карт остаются.", "Das Spiel wählt Karten normal. Gespeicherte Karteneinstellungen bleiben."),
		["mode.blacklist.help"] = new Translation("Disabled cards are excluded from card choices.", "抽卡时排除已禁用的卡片。", "Отключённые карты исключаются из выбора.", "Deaktivierte Karten werden nicht angeboten."),
		["mode.whitelist.help"] = new Translation("Only enabled cards are allowed in card choices.", "抽卡时只使用已启用的卡片。", "В выборе участвуют только включённые карты.", "Nur aktivierte Karten werden angeboten."),
		["cards.open"] = new Translation("Open Cards Window (F7)", "打开卡片窗口（F7）", "Открыть окно карт (F7)", "Kartenfenster öffnen (F7)"),
		["rules"] = new Translation("Card Rules", "卡片规则", "Правила карт", "Kartenregeln"),
		["reset.mode"] = new Translation("Reset mode to Vanilla", "自动恢复原版模式", "Сбрасывать режим на Ванилла", "Modus auf Vanilla zurücksetzen"),
		["reset.never"] = new Translation("Never", "从不", "Никогда", "Nie"),
		["reset.newrun"] = new Translation("When starting a new run", "开始新餐厅时", "При начале нового забега", "Beim Start eines neuen Laufs"),
		["reset.hq"] = new Translation("When entering HQ", "进入大厅时", "При входе в штаб", "Beim Betreten des HQ"),
		["groups"] = new Translation("Enabled card groups", "卡片来源", "Включённые группы карт", "Aktive Kartengruppen"),
		["groups.all"] = new Translation("All cards", "全部卡片", "Все карты", "Alle Karten"),
		["groups.vanilla"] = new Translation("Vanilla cards only", "仅原版卡片", "Только ванильные карты", "Nur Vanilla-Karten"),
		["groups.modded"] = new Translation("Modded cards only", "仅模组卡片", "Только карты модов", "Nur Mod-Karten"),
		["day.interval"] = new Translation("Card day interval", "抽卡天数间隔", "Интервал дней карт", "Kartentag-Intervall"),
		["day.none"] = new Translation("No card days", "不进行抽卡", "Без дней карт", "Keine Kartentage"),
		["combination"] = new Translation("Impossible card combinations", "不兼容的卡片组合", "Несовместимые карты", "Inkompatible Karten"),
		["combination.prevent"] = new Translation("Prevent", "阻止", "Запретить", "Verhindern"),
		["combination.allow"] = new Translation("Allow", "允许", "Разрешить", "Erlauben"),
		["combination.help"] = new Translation("Allowing incompatible combinations can break a run. ID, duplicate and removal safety checks still apply.", "允许不兼容的组合可能影响餐厅运行；有效 ID、重复请求和删除保护仍会检查。", "Несовместимые сочетания могут сломать забег. Проверки ID, дублей и удаления остаются.", "Inkompatible Kombis können einen Lauf ruinieren. ID-, Duplikat- und Entfernungsprüfungen bleiben."),
		["cards.reset"] = new Translation("Reset Card Settings", "重置卡片设置", "Сбросить настройки карт", "Karten zurücksetzen"),
		["cards.reset.title"] = new Translation("Reset card settings?", "重置卡片设置？", "Сбросить настройки карт?", "Karteneinstellungen zurücksetzen?"),
		["cards.reset.help"] = new Translation("Restore card availability, auto-add selections and card rules to defaults. Cards in the current restaurant and favourites are unchanged.", "恢复卡片启用状态、自动添加选项和卡片规则的默认值。当前餐厅的卡片和收藏保持不变。", "Вернуть доступность карт, автодобавление и правила карт к умолчанию. Карты текущего ресторана и избранное не меняются.", "Setzt Verfügbarkeit, Auto-Hinzufügen und Kartenregeln zurück. Karten im aktuellen Restaurant und Favoriten bleiben."),
		["cards.reset.accept"] = new Translation("Reset to defaults", "恢复默认设置", "Сбросить", "Zurücksetzen"),
		["cards.reset.complete"] = new Translation("Card settings restored to defaults.", "卡片设置已恢复默认值。", "Настройки карт сброшены.", "Karteneinstellungen zurückgesetzt."),
		["empty"] = new Translation("No cards on this page", "此分组暂无卡片", "Нет карт на этой странице", "Keine Karten auf dieser Seite"),
		["enabled"] = new Translation("Enabled", "已启用", "Включено", "Aktiviert"),
		["disabled"] = new Translation("Disabled", "已禁用", "Отключено", "Deaktiviert"),
		["autoadd"] = new Translation("Auto-add", "自动添加", "Автодобавление", "Auto-Hinzufügen"),
		["current"] = new Translation("In this restaurant", "当前卡片", "В этом ресторане", "In diesem Restaurant"),
		["requires"] = new Translation("Requires", "前置卡片", "Требует", "Benötigt"),
		["blockedby"] = new Translation("Blocked by", "冲突卡片", "Блокируется", "Blockiert von"),
		["all"] = new Translation("All", "全部", "Все", "Alle"),
		["on"] = new Translation("On", "开启", "Вкл", "An"),
		["off"] = new Translation("Off", "关闭", "Выкл", "Aus"),
		["heat"] = new Translation("Heat", "热力卡", "Жара", "Hitze"),
		["chill"] = new Translation("Chill", "清凉卡", "Холод", "Kälte"),
		["host.only"] = new Translation("Adding / removing cards needs the host to run the same Cards Manager version.", "加卡/删卡需要房主安装相同版本的卡片管理器。", "Для добавления / удаления карт хосту нужна та же версия Менеджера карт.", "Karten hinzufügen / entfernen erfordert dieselbe Karten-Manager-Version beim Host."),
		["pending"] = new Translation("Request queued", "请求已受理", "Запрос в очереди", "Anfrage eingereiht"),
		["complete"] = new Translation("Completed", "操作完成", "Готово", "Erledigt"),
		["modal.title"] = new Translation("Cards Manager", "卡片管理器", "Менеджер карт", "Karten-Manager"),
		["title.version"] = new Translation("Cards Manager {0}", "卡片管理器 {0}", "Менеджер карт {0}", "Karten-Manager {0}"),
		["last.details"] = new Translation("Last operation details", "上次操作详情", "Детали последней операции", "Details der letzten Aktion"),
		["launcher.opened"] = new Translation("The cards window is open.", "卡片窗口已打开。", "Окно карт открыто.", "Das Kartenfenster ist offen."),
		["search.placeholder"] = new Translation("Search cards (name, description or ID)…", "搜索卡片（名称、描述或 ID）…", "Поиск карт (имя, описание или ID)…", "Karten suchen (Name, Beschreibung oder ID)…"),
		["cat.enabled"] = new Translation("Enabled", "已启用", "Включены", "Aktiv"),
		["cat.all"] = new Translation("All", "全部", "Все", "Alle"),
		["cat.fav"] = new Translation("★ Favourites", "★ 收藏", "★ Избранное", "★ Favoriten"),
		["cat.run"] = new Translation("In this run", "本局卡片", "В забеге", "Im Lauf"),
		["cat.autoadd"] = new Translation("Auto-add", "自动添加", "Автодобавление", "Auto-Hinzufügen"),
		["cat.disabled"] = new Translation("Disabled", "已禁用", "Отключены", "Inaktiv"),
		["cat.head.dishes"] = new Translation("Dishes", "菜品", "Блюда", "Gerichte"),
		["cat.main"] = new Translation("Mains", "主菜", "Основные", "Hauptgerichte"),
		["cat.side"] = new Translation("Sides", "配菜", "Гарниры", "Beilagen"),
		["cat.starter"] = new Translation("Starters", "前菜", "Закуски", "Vorspeisen"),
		["cat.dessert"] = new Translation("Desserts", "甜点", "Десерты", "Desserts"),
		["cat.extra"] = new Translation("Extras", "配料", "Добавки", "Extras"),
		["cat.otherdish"] = new Translation("Other dishes", "其他菜品", "Другие блюда", "Andere Gerichte"),
		["cat.head.cards"] = new Translation("Cards", "卡片", "Карты", "Karten"),
		["cat.customers"] = new Translation("Customers", "顾客", "Посетители", "Kunden"),
		["cat.effects"] = new Translation("Effects", "效果", "Эффекты", "Effekte"),
		["cat.themes"] = new Translation("Themes", "主题", "Темы", "Themen"),
		["cat.franchise"] = new Translation("Franchise", "连锁店", "Франшиза", "Franchise"),
		["cat.heatchill"] = new Translation("Heat / Chill", "热力 / 清凉", "Жара / Холод", "Hitze / Kälte"),
		["cat.halloween"] = new Translation("Halloween", "万圣节", "Хэллоуин", "Halloween"),
		["cat.settings"] = new Translation("Setting cards", "场景卡", "Локации", "Schauplätze"),
		["cat.other"] = new Translation("Other", "其他", "Прочее", "Sonstige"),
		["cat.head.mods"] = new Translation("Mods", "模组", "Моды", "Mods"),
		["cat.modded"] = new Translation("Modded", "模组", "Моды", "Mods"),
		["batch.enable"] = new Translation("Enable all", "全部启用", "Включить все", "Alle aktivieren"),
		["batch.disable"] = new Translation("Disable all", "全部禁用", "Отключить все", "Alle deaktivieren"),
		["batch.confirm"] = new Translation("Click again ({0})", "再点一次（{0} 张）", "Ещё раз ({0})", "Erneut klicken ({0})"),
		["batch.done"] = new Translation("{0}: {1} cards changed", "{0}：已更新 {1} 张", "{0}: изменено карт: {1}", "{0}: {1} Karten geändert"),
		["availability"] = new Translation("Card availability", "卡片启用状态", "Доступность карт", "Kartenverfügbarkeit"),
		["status.count"] = new Translation("Showing {0} / {1} cards", "显示 {0} / {1} 张卡片", "Показано {0} / {1} карт", "{0} / {1} Karten angezeigt"),
		["status.search"] = new Translation("{0} results for \"{1}\"", "搜索「{1}」：{0} 个结果", "Найдено {0} по \"{1}\"", "{0} Treffer für \"{1}\""),
		["status.hint"] = new Translation("Click: enable / disable · Right-click or ☆: favourite · Ctrl+Z / Ctrl+Y: undo / redo · F7 / Esc: close", "点击：启用/禁用 · 右键或 ☆：收藏 · Ctrl+Z / Ctrl+Y：撤销/重做 · F7 / Esc：关闭", "ЛКМ: вкл / выкл · ПКМ или ☆: избранное · Ctrl+Z / Ctrl+Y: отмена / повтор · F7 / Esc: закрыть", "Klick: an / aus · Rechtsklick oder ☆: Favorit · Ctrl+Z / Ctrl+Y: rückgängig / wiederholen · F7 / Esc: schließen"),
		["status.client"] = new Translation("The host does not run this Cards Manager version: changes here stay on this computer, and only the host's settings affect card choices.", "房主没有安装相同版本的卡片管理器：这里的修改只保存在本机，只有房主的设置会影响抽卡。", "У хоста нет этой версии Менеджера карт: изменения остаются на этом ПК, на выбор карт влияют только настройки хоста.", "Der Host nutzt diese Karten-Manager-Version nicht: Änderungen bleiben lokal, nur die Einstellungen des Hosts zählen."),
		["status.shared"] = new Translation("Shared with the host: every player edits the same card settings.", "与房主同步：所有玩家编辑的是同一份卡片设置。", "Общие с хостом: все игроки редактируют одни и те же настройки карт.", "Mit dem Host geteilt: Alle Spieler bearbeiten dieselben Karteneinstellungen."),
		["net.unavailable"] = new Translation("Cannot reach the host's Cards Manager right now. Try again in a moment.", "暂时无法连接房主的卡片管理器，请稍后重试。", "Менеджер карт хоста сейчас недоступен. Повторите чуть позже.", "Der Karten-Manager des Hosts ist nicht erreichbar. Gleich erneut versuchen."),
		["net.timeout"] = new Translation("The host did not answer. Try again.", "房主没有响应，请重试。", "Хост не ответил. Попробуйте снова.", "Der Host hat nicht geantwortet. Erneut versuchen."),
		["net.invalid"] = new Translation("The host rejected the request. All players need the same Cards Manager version.", "房主拒绝了请求。所有玩家需要使用相同版本的卡片管理器。", "Хост отклонил запрос. Всем игрокам нужна одна версия Менеджера карт.", "Der Host hat die Anfrage abgelehnt. Alle Spieler brauchen dieselbe Karten-Manager-Version."),
		["net.nocards"] = new Translation("The host does not have these cards (different mods?).", "房主那边没有这些卡片（模组不同？）。", "У хоста нет этих карт (другие моды?).", "Der Host hat diese Karten nicht (andere Mods?)."),
		["net.failed"] = new Translation("The host could not apply the change.", "房主未能应用此修改。", "Хост не смог применить изменение.", "Der Host konnte die Änderung nicht anwenden."),
		["net.ok"] = new Translation("Done", "完成", "Готово", "Fertig"),
		["net.connecting"] = new Translation("Still waiting for the host's card settings. Try again in a moment.", "正在等待房主的卡片设置，请稍后再试。", "Ждём настройки карт хоста. Повторите чуть позже.", "Warte noch auf die Karteneinstellungen des Hosts. Gleich erneut versuchen."),
		["net.waiting"] = new Translation("Waiting for the host to answer…", "正在等待房主响应……", "Ожидание ответа хоста…", "Warte auf Antwort des Hosts…"),
		["status.connecting"] = new Translation("Connecting to the host's Cards Manager… Changes are possible once its settings have arrived.", "正在连接房主的卡片管理器……收到房主的设置后才能修改。", "Подключение к Менеджеру карт хоста… Изменения доступны после получения его настроек.", "Verbinde mit dem Karten-Manager des Hosts… Änderungen sind möglich, sobald seine Einstellungen da sind."),
		["status.loading"] = new Translation("Card data is not loaded yet.", "卡片数据尚未加载。", "Данные карт ещё не загружены.", "Kartendaten sind noch nicht geladen."),
		["badge.run"] = new Translation("In this run", "本局", "В забеге", "Im Lauf"),
		["btn.autoadd"] = new Translation("Auto", "自动", "Авто", "Auto"),
		["btn.run.add"] = new Translation("+ Run", "+ 本局", "+ Забег", "+ Lauf"),
		["btn.run.remove"] = new Translation("- Run", "- 本局", "- Забег", "- Lauf"),
		["tip.source"] = new Translation("Source", "来源", "Источник", "Quelle"),
		["tip.vanilla"] = new Translation("Vanilla", "原版", "Ванилла", "Vanilla"),
		["tip.category"] = new Translation("Category", "分类", "Категория", "Kategorie"),
		["tip.state"] = new Translation("State", "状态", "Состояние", "Status"),
		["tip.favourite"] = new Translation("Favourite", "已收藏", "В избранном", "Favorit"),
		["tip.notunlockable"] = new Translation("Not normally offered as a card choice.", "通常不会出现在抽卡选项中。", "Обычно не предлагается при выборе карт.", "Wird normalerweise nicht zur Auswahl angeboten."),
		["tip.click"] = new Translation("Click: enable / disable · Right-click: favourite", "点击：启用/禁用 · 右键：收藏", "ЛКМ: вкл / выкл · ПКМ: избранное", "Klick: an / aus · Rechtsklick: Favorit"),
		["tip.autoadd.button"] = new Translation("Auto-add at the start of the next restaurant", "下次开局时自动添加", "Автодобавление в начале следующего ресторана", "Beim Start des nächsten Restaurants automatisch hinzufügen"),
		["tip.run.add"] = new Translation("Add this card to the current restaurant. Appliances it cannot work without and the kitchen lacks are delivered to the front door", "将此卡片加入当前餐厅。厨房里缺少的、此卡片必需的家具会送到门口", "Добавить карту в текущий ресторан. Нужное ей оборудование, которого нет на кухне, доставят к входной двери", "Karte zum aktuellen Restaurant hinzufügen. Benötigte Geräte, die der Küche fehlen, kommen an die Eingangstür"),
		["tip.run.remove"] = new Translation("Remove this card from the current restaurant (appliances already delivered stay)", "将此卡片移出当前餐厅（已送来的家具会保留）", "Убрать карту из текущего ресторана (доставленное оборудование остаётся)", "Karte aus dem aktuellen Restaurant entfernen (gelieferte Geräte bleiben)"),
		["tip.autoadd.colours"] = new Translation("Button colour: green = ready · yellow = a required card is missing · red = blocked", "按钮颜色：绿 = 就绪 · 黄 = 缺少前置卡 · 红 = 有冲突", "Цвет кнопки: зелёный = готово · жёлтый = нет нужной карты · красный = блок", "Knopffarbe: grün = bereit · gelb = benötigte Karte fehlt · rot = blockiert"),
		["tip.mode"] = new Translation("Choose how card choices use your enabled / disabled cards", "选择抽卡时如何使用已启用 / 已禁用的卡片", "Как выбор карт использует включённые / отключённые карты", "Wie die Kartenwahl aktivierte / deaktivierte Karten nutzt"),
		["save.failed"] = new Translation("Settings could not be saved. The change was cancelled.", "设置保存失败，已取消此次修改。", "Не удалось сохранить настройки. Изменение отменено.", "Einstellungen nicht gespeichert. Die Änderung wurde abgebrochen."),
		["save.failed.restore"] = new Translation("Settings could not be saved or fully restored. Check that the preferences file is writable.", "无法保存或完整恢复设置，请检查配置文件是否可写。", "Не удалось сохранить или полностью восстановить настройки. Проверьте, доступен ли файл настроек для записи.", "Einstellungen nicht gespeichert oder voll wiederhergestellt. Ist die Einstellungsdatei beschreibbar?"),
		["notice.mode"] = new Translation("Mode: {0}", "模式：{0}", "Режим: {0}", "Modus: {0}"),
		["notice.fav.on"] = new Translation("Added to favourites: {0}", "已收藏：{0}", "В избранном: {0}", "Favorit hinzugefügt: {0}"),
		["notice.fav.off"] = new Translation("Removed from favourites: {0}", "已取消收藏：{0}", "Убрано из избранного: {0}", "Favorit entfernt: {0}"),
		["undo.done"] = new Translation("Undone: {0}", "已撤销：{0}", "Отменено: {0}", "Rückgängig: {0}"),
		["redo.done"] = new Translation("Redone: {0}", "已重做：{0}", "Повторено: {0}", "Wiederholt: {0}"),
		["undo.failed"] = new Translation("Cannot undo: {0}", "无法撤销：{0}", "Нельзя отменить: {0}", "Rückgängig unmöglich: {0}"),
		["redo.failed"] = new Translation("Cannot redo: {0}", "无法重做：{0}", "Нельзя повторить: {0}", "Wiederholen unmöglich: {0}"),
		["undo.none"] = new Translation("Nothing to undo", "没有可撤销的操作", "Нечего отменять", "Nichts rückgängig zu machen"),
		["redo.none"] = new Translation("Nothing to redo", "没有可重做的操作", "Нечего повторять", "Nichts zu wiederholen"),
		["undo.dropped"] = new Translation(" — removed from the undo history", " — 已从撤销记录中移除", " — удалено из истории отмены", " — aus dem Rückgängig-Verlauf entfernt"),
		["undo.cards"] = new Translation("{0}: {1} card(s) · {2}", "{0}：{1} 张 · {2}", "{0}: карт: {1} · {2}", "{0}: {1} Karte(n) · {2}"),
		["run.pending"] = new Translation("An operation is already pending for {0}", "此卡片已有操作等待完成：{0}", "Для {0} уже ожидает операция", "Für {0} läuft bereits eine Aktion"),
		["undo.run.parcels"] = new Translation(" (delivered appliances stay)", "（已送达的家具保留）", " (доставленное оборудование остаётся)", " (gelieferte Geräte bleiben)"),
		["undo.busy"] = new Translation("Wait for the previous operation to finish", "请等待上一个操作完成", "Дождитесь завершения прошлой операции", "Warte, bis die vorige Aktion fertig ist"),
		["undo.run.already.in"] = new Translation("{0} is already in this run", "{0} 已在本局中", "{0} уже в этом забеге", "{0} ist bereits in diesem Lauf"),
		["undo.run.already.out"] = new Translation("{0} is no longer in this run", "{0} 已不在本局中", "{0} больше не в этом забеге", "{0} ist nicht mehr in diesem Lauf")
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
			text = null;
			if (_captureDepth == 0)
			{
				RefreshLanguage();
				if (LastLocale == Locale.Russian && !string.IsNullOrEmpty(value.Russian))
				{
					text = value.Russian;
				}
				else if (LastLocale == Locale.German && !string.IsNullOrEmpty(value.German))
				{
					text = value.German;
				}
			}
			if (text == null)
			{
				text = Choose(value.English, value.Chinese);
			}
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
