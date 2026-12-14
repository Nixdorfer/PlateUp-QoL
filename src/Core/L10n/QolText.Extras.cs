namespace PlateUpQoL.Core.L10n;

/// <summary>
/// WP05 texts: conveniences (yard sale, put it back, counters). Contract shape <c>Def(key, en, zhHans, de)</c> (WP02).
/// </summary>
public static partial class QolText
{
	private static void AddExtras()
	{
		Def("unit.percent", "{0}%", "{0}%", "{0} %");
		Def("page.extras/yardSale", "Yard sale", "门外甩卖", "Flohmarkt");
		Def("page.extras/putBack", "Put it back", "放回份量", "Zurücklegen");
		Def("page.extras/countUp", "Counters", "计数", "Zähler");

		Def("set." + "extras.yardSale.enabled", "Sell appliances left outside", "卖掉放在门外的设备", "Draußen gelassene Geräte verkaufen");
		Def("set." + "extras.yardSale.enabled.info", "At the start of the day appliances outside are sold instead of just binned; a price tag shows at night.\nA free or cheap blueprint lowers the price of that kind for good.",
			"开店时门外的设备会被卖掉（原版只是扔掉），夜里头顶显示价签。\n免费或打折的蓝图会永久压低该种设备的售价。",
			"Bei Tagesbeginn werden Geräte draußen verkauft statt nur entsorgt; nachts zeigt ein Preisschild den Erlös.\nEine kostenlose oder billige Blaupause senkt den Preis dieser Art dauerhaft.");
		Def("set." + "extras.yardSale.percent", "Sale price", "售价比例", "Verkaufspreis");
		Def("set." + "extras.yardSale.percent.info", "Percent of the purchase price (or of the lowest blueprint price seen for that appliance).",
			"按购买价（或见过的该设备最低蓝图价）的百分比计算。", "Prozent vom Kaufpreis (oder vom niedrigsten gesehenen Blaupausenpreis).");
		Def("extras.yardSale.row", "Yard sale", "门外甩卖", "Flohmarkt");

		Def("set." + "extras.putBack.enabled", "Put portions back", "放回份量", "Portionen zurücklegen");
		Def("set." + "extras.putBack.enabled.info", "Grab with a portion in your hand at the dish it came from: it goes back and the count rises by one.\nNot for portions that were changed or had something added.",
			"手里拿着分出来的一份，对着原来那份按“拿取”即可放回，份数 +1。\n加工过或加了东西的份不能放回。",
			"Mit einer Portion in der Hand am Ursprungsgericht greifen: sie kommt zurück, die Anzahl steigt um eins.\nNicht für veränderte Portionen.");

		Def("set." + "extras.countUp.splits", "Show portions left", "显示剩余份数", "Verbleibende Portionen anzeigen");
		Def("set." + "extras.countUp.splits.info", "A number next to the icons of dishes that are served in portions (only on your screen).",
			"可分份的菜在图标旁显示剩余份数（只在你的屏幕上）。", "Eine Zahl neben den Symbolen portionierter Gerichte (nur bei dir).");
		Def("set." + "extras.countUp.providers", "Show supplies left", "显示供应箱余量", "Restvorrat anzeigen");
		Def("set." + "extras.countUp.providers.info", "How many items a limited supply box still holds (only on your screen).",
			"有限供应箱上显示还剩几个（只在你的屏幕上）。", "Wie viele Teile eine begrenzte Vorratskiste noch hat (nur bei dir).");
		Def("set." + "extras.countUp.bins", "Show bin space left", "显示垃圾桶剩余容量", "Freien Platz im Mülleimer anzeigen");
		Def("set." + "extras.countUp.bins.info", "How much more a bin takes before it must be emptied (only on your screen).",
			"垃圾桶在需要倒掉前还能装多少（只在你的屏幕上）。", "Wie viel ein Mülleimer noch aufnimmt (nur bei dir).");
		Def("set." + "extras.countUp.hideInfinite", "No number on endless portions", "无限份不显示数字", "Keine Zahl bei endlosen Portionen");
		Def("set." + "extras.countUp.hideInfinite.info", "Dishes with endless portions show nothing instead of ∞.", "无限份的菜不显示 ∞。", "Gerichte mit endlosen Portionen zeigen kein ∞.");
		Def("set." + "extras.countUp.colorblindProviders", "Count colour-blind boxes too", "色盲标签的供应箱也显示", "Auch Kisten mit Farbenblind-Etikett zählen");
		Def("set." + "extras.countUp.colorblindProviders.info", "Supply boxes that show a colour-blind letter get the number beside it.",
			"带色盲字母标签的供应箱，数字显示在标签旁边。", "Vorratskisten mit Farbenblind-Buchstaben bekommen die Zahl daneben.");
	}
}
