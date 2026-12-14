namespace PlateUpQoL.Core.L10n;

/// <summary>F5 desks window texts (was Desks/UI/DeskText). Key = "desk:" + the English text.</summary>
public static partial class QolText
{
	public const string DeskPrefix = "desk:";

	private static void D(string en, string zh, string de) => Def(DeskPrefix + en, en, zh, de);

	private static void AddDesks()
	{
		D("Desks & blueprint cabinets", "桌子与蓝图柜", "Tische & Bauplanschränke");
		D("Upgrade", "升级", "Upgrade");
		D("Research Desk", "研究桌", "Forschungstisch");
		D("Discount Desk", "折扣桌", "Rabatttisch");
		D("Copying Desk", "复印桌", "Kopiertisch");
		D("Enchanting Desk", "附魔桌", "Verzauberungstisch");
		D("Enable all", "全部启用", "Alle an");
		D("Disable all", "全部禁用", "Alle aus");
		D("Reset order", "按位置重排", "Reihenfolge zurücksetzen");
		D("Random", "随机", "Zufällig");
		D("Upgrades", "升级结果", "Upgrades");
		D("Enchantments", "附魔结果", "Verzauberungen");
		D("Cancel", "取消", "Abbrechen");
		D("Only available in a restaurant", "仅在餐厅内可用", "Nur im Restaurant verfügbar");
		D("Waiting for the host…", "正在等待主机…", "Warte auf den Host…");
		D("No blueprint cabinet shows here", "这里没有可显示的蓝图柜", "Hier wird kein Bauplanschrank angezeigt");
		D("No {0} in this restaurant yet. Settings are kept and apply once one is placed.", "餐厅里还没有{0}。设置会保留，放下桌子后生效。", "Noch kein {0} im Restaurant. Die Einstellungen bleiben und gelten, sobald einer steht.");
		D("Click a cabinet to choose its result · F5 / Esc to close", "点击柜子选择升级结果 · F5 / Esc 关闭", "Schrank anklicken, um das Ergebnis zu wählen · F5 / Esc schließt");
		D("Drag to change the priority · click to ignore / use · F5 / Esc to close", "拖动调整优先级 · 点击切换忽略 / 启用 · F5 / Esc 关闭", "Ziehen ändert die Priorität · Klick: ignorieren / nutzen · F5 / Esc schließt");
		D("The host doesn't allow clients to edit desk settings", "主机不允许客机修改桌子设置", "Der Host erlaubt Clients keine Änderungen an Tischen");
		D("Full: already copied", "已满：已经复印过", "Voll: bereits kopiert");
		D("The original is itself a copy: it can't be copied", "原件本身就是复印件，不能复印", "Das Original ist selbst eine Kopie: nicht kopierbar");
		D("Done tonight", "今晚已完成", "Heute erledigt");
		D("Chosen result applied; ignored by research until re-enabled", "已按指定结果升级；研究桌将忽略此柜，直到重新启用", "Gewähltes Ergebnis angewendet; Forschung ignoriert den Schrank bis zur Reaktivierung");
		D("Ignored", "忽略", "Ignoriert");
		D("One improvement per night: with only the upgrade chosen, enchanting desks skip this cabinet (and the other way round).", "每晚只能改进一次：只指定了升级结果时，附魔桌会跳过此柜（只指定附魔结果时，研究桌会跳过）。", "Eine Verbesserung pro Nacht: Ist nur das Upgrade gewählt, überspringen Verzauberungstische diesen Schrank (und umgekehrt).");
		D("The host did not confirm the change; it was undone", "主机未确认此修改，已撤销", "Der Host hat die Änderung nicht bestätigt; sie wurde zurückgenommen");
	}
}
