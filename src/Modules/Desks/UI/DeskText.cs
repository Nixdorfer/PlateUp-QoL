using System.Collections.Generic;
using KitchenData;

namespace PlateUpQoL.Desks.UI;

/// <summary>
/// F5 window text, following the game's language (no language option). Keys are English; zh-Hans (also used for
/// zh-Hant until Core generates Hant), ru, de. To be moved into Core QolText at integration.
/// </summary>
internal static class DeskText
{
	private static readonly Dictionary<string, string[]> Table = new Dictionary<string, string[]>
	{
		// key = English                                                   zh-Hans                                  ru                                                        de
		["Desks & blueprint cabinets"] = new[] { "桌子与蓝图柜", "Столы и шкафы чертежей", "Tische & Bauplanschränke" },
		["Upgrade"] = new[] { "升级", "Улучшение", "Upgrade" },
		["Research Desk"] = new[] { "研究桌", "Исследовательский стол", "Forschungstisch" },
		["Discount Desk"] = new[] { "折扣桌", "Стол скидок", "Rabatttisch" },
		["Copying Desk"] = new[] { "复印桌", "Копировальный стол", "Kopiertisch" },
		["Enchanting Desk"] = new[] { "附魔桌", "Стол зачарования", "Verzauberungstisch" },
		["Enable all"] = new[] { "全部启用", "Включить все", "Alle an" },
		["Disable all"] = new[] { "全部禁用", "Выключить все", "Alle aus" },
		["Reset order"] = new[] { "按位置重排", "Сбросить порядок", "Reihenfolge zurücksetzen" },
		["Random"] = new[] { "随机", "Случайно", "Zufällig" },
		["Upgrades"] = new[] { "升级结果", "Улучшения", "Upgrades" },
		["Enchantments"] = new[] { "附魔结果", "Зачарования", "Verzauberungen" },
		["Cancel"] = new[] { "取消", "Отмена", "Abbrechen" },
		["Only available in a restaurant"] = new[] { "仅在餐厅内可用", "Доступно только в ресторане", "Nur im Restaurant verfügbar" },
		["Waiting for the host…"] = new[] { "正在等待主机…", "Ожидание хоста…", "Warte auf den Host…" },
		["No blueprint cabinet shows here"] = new[] { "这里没有可显示的蓝图柜", "Здесь нет шкафов чертежей", "Hier wird kein Bauplanschrank angezeigt" },
		["No {0} in this restaurant yet. Settings are kept and apply once one is placed."] = new[] { "餐厅里还没有{0}。设置会保留，放下桌子后生效。", "В ресторане ещё нет: {0}. Настройки сохранятся и заработают, когда стол появится.", "Noch kein {0} im Restaurant. Die Einstellungen bleiben und gelten, sobald einer steht." },
		["Click a cabinet to choose its result · F5 / Esc to close"] = new[] { "点击柜子选择升级结果 · F5 / Esc 关闭", "Нажмите на шкаф, чтобы выбрать результат · F5 / Esc — закрыть", "Schrank anklicken, um das Ergebnis zu wählen · F5 / Esc schließt" },
		["Drag to change the priority · click to ignore / use · F5 / Esc to close"] = new[] { "拖动调整优先级 · 点击切换忽略 / 启用 · F5 / Esc 关闭", "Перетащите, чтобы изменить приоритет · нажмите, чтобы игнорировать / использовать · F5 / Esc — закрыть", "Ziehen ändert die Priorität · Klick: ignorieren / nutzen · F5 / Esc schließt" },
		["The host doesn't allow clients to edit desk settings"] = new[] { "主机不允许客机修改桌子设置", "Хост не разрешает клиентам менять настройки столов", "Der Host erlaubt Clients keine Änderungen an Tischen" },
		["Full: already copied"] = new[] { "已满：已经复印过", "Заполнен: уже скопирован", "Voll: bereits kopiert" },
		["The original is itself a copy: it can't be copied"] = new[] { "原件本身就是复印件，不能复印", "Оригинал сам является копией: копировать нельзя", "Das Original ist selbst eine Kopie: nicht kopierbar" },
		["Done tonight"] = new[] { "今晚已完成", "Сделано сегодня", "Heute erledigt" },
		["Chosen result applied; ignored by research until re-enabled"] = new[] { "已按指定结果升级；研究桌将忽略此柜，直到重新启用", "Выбранный результат применён; исследование игнорирует шкаф, пока его не включат", "Gewähltes Ergebnis angewendet; Forschung ignoriert den Schrank bis zur Reaktivierung" },
		["Ignored"] = new[] { "忽略", "Игнор", "Ignoriert" },
	};

	public static string T(string english)
	{
		int column = Column();
		if (column >= 0 && Table.TryGetValue(english, out var row) && column < row.Length && !string.IsNullOrEmpty(row[column]))
		{
			return row[column];
		}
		return english;
	}

	public static string F(string english, params object[] args)
	{
		return string.Format(T(english), args);
	}

	public static bool IsCjk
	{
		get
		{
			Locale locale = Localisation.CurrentLocale;
			return locale == Locale.ChineseSimplified || locale == Locale.ChineseTraditional || locale == Locale.Japanese || locale == Locale.Korean;
		}
	}

	private static int Column()
	{
		switch (Localisation.CurrentLocale)
		{
		case Locale.ChineseSimplified:
		case Locale.ChineseTraditional:
			return 0;
		case Locale.Russian:
			return 1;
		case Locale.German:
			return 2;
		default:
			return -1;
		}
	}
}
