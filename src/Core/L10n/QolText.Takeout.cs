namespace PlateUpQoL.Core.L10n;

/// <summary>
/// WP15 texts: Edge Riders takeout shelf (Facilities › Edge Riders, the shelf's shop card). Contract shape <c>Def(key, en, zhHans, de)</c> (WP02).
/// </summary>
public static partial class QolText
{
	private static void AddTakeout()
	{
		Def("page.takeout/orders", "Takeout orders", "外卖订单", "Lieferaufträge");
		Def("page.takeout/view", "Display", "显示", "Anzeige");
		Def("set." + "takeout.rate", "Takeout orders per dine-in group", "每桌堂食对应的外卖单数", "Lieferaufträge pro Gästegruppe");
		Def("set." + "takeout.rate.info", "Orders of a day = dine-in groups of the day × this. 0 = no takeout orders.", "每天外卖单数 = 当天堂食组数 × 该值。0 = 不出外卖单。", "Aufträge pro Tag = Gästegruppen des Tages × Wert. 0 = keine Aufträge.");
		Def("set." + "takeout.patienceSec", "Rider patience", "骑手耐心", "Geduld der Fahrer");
		Def("set." + "takeout.patienceSec.info", "Seconds a rider waits. Running out costs a life (long run: coins).", "骑手等待的秒数。超时扣一条命（长线模式：扣金币）。", "Sekunden, die ein Fahrer wartet. Ablauf kostet ein Leben (Langzeit: Münzen).");
		Def("set." + "takeout.price", "Shelf price", "货架价格", "Preis des Regals");
		Def("set." + "takeout.price.info", "Price of the takeout shelf in the shop (from the next night).", "外卖货架在商店中的价格（下一个夜晚起生效）。", "Preis des Lieferregals im Shop (ab der nächsten Nacht).");
		Def("set." + "takeout.bubbles", "Order bubbles above shelves", "货架上方的订单气泡", "Auftragsblasen über Regalen");
		Def("set." + "takeout.bubbles.info", "The ordered dishes and a patience bar above each shelf (only on your screen).", "在每个货架上方显示所点菜品和耐心条（只在你的屏幕上）。", "Bestellte Gerichte und Geduldsbalken über jedem Regal (nur bei dir).");
		Def("takeout.name", "Edge Riders Shelf", "边缘骑手外卖架", "Edge-Riders-Regal");
		Def("takeout.desc", "Riders outside order main dishes. Put the dish on the shelf to deliver it.", "门外的骑手点主菜。把菜放上货架即可交付。", "Fahrer draußen bestellen Hauptgerichte. Gericht ins Regal stellen, um zu liefern.");
		Def("takeout.info.wall", "Against an outer wall", "靠外墙摆放", "An einer Außenwand");
		Def("takeout.info.wall.text", "Only on a tile next to an outer wall (not a door). Interact to turn it in a corner.", "只能放在紧贴外墙（非门）的格子上。在墙角可交互切换朝向。", "Nur auf einem Feld an einer Außenwand (keine Tür). In Ecken per Interaktion drehen.");
		Def("takeout.info.orders", "Takeout", "外卖", "Lieferung");
		Def("takeout.info.orders.text", "Up to 4 different dishes at once. Timeout costs a life.", "同时最多 4 份不同的菜。超时扣一条命。", "Bis zu 4 verschiedene Gerichte gleichzeitig. Ablauf kostet ein Leben.");
		Def("takeout.refused", "Takeout shelves only go against an outer wall", "外卖货架只能靠外墙摆放", "Lieferregale nur an eine Außenwand");
	}
}
