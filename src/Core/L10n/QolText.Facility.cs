namespace PlateUpQoL.Core.L10n;

/// <summary>
/// Batch 3 WP01 texts: the facility tab and the new F1 sections, the batch 3 module switches and the preset order-bar settings
/// (<c>Def(key, en, zhHans, de)</c>; user U3 2026-12-14: no Italian; zh-Hant is generated).
/// </summary>
public static partial class QolText
{
	private static void AddFacility()
	{
		// ---------------------------------------------------------------- F1 tab + sections (SettingsLayout)
		Def("page.facility", "Facilities", "设施设置", "Einrichtungen");
		Def("page.gameplay/renovation", "Renovation shop", "装修商店", "Renovierungsladen");
		Def("page.gameplay/extras", "Conveniences", "便利功能", "Komfortfunktionen");
		Def("page.facility/conveyors", "Conveyors", "传送带", "Förderbänder");
		Def("page.facility/tables", "Dining tables", "餐桌", "Esstische");
		Def("page.facility/takeout", "Edge Riders (takeout)", "边缘骑手", "Edge Riders (Lieferung)");
		Def("page.facility/sushi", "Conveyor sushi", "回转寿司", "Sushi-Laufband");
		Def("page.facility/buffet", "Buffet", "自助餐", "Büfett");
		Def("page.facility/dishes", "Dishwashing", "洗碗", "Geschirrspülen");

		// ---------------------------------------------------------------- module switches (System › Modules, mirrored in their section)
		Def("set.general.module.extras", "Conveniences (yard sale, put it back, counters)", "便利功能（门外甩卖、放回份量、计数）", "Komfort (Flohmarkt, Zurücklegen, Zähler)");
		Def("set.general.module.extras.info", "Off = the game behaves like vanilla at once.", "关闭 = 立即恢复原版行为。", "Aus = sofort wie im Originalspiel.");
		Def("set.general.module.tables", "Dining tables (merge only with the same facing)", "餐桌（同朝向才拼桌）", "Esstische (nur gleich ausgerichtete verbinden)");
		Def("set.general.module.tables.info", "Off = vanilla: touching tables always join.", "关闭 = 原版：相邻餐桌总会拼在一起。", "Aus = Original: angrenzende Tische verbinden sich immer.");
		Def("set.general.module.conveyors", "Conveyors (filter grid, corner direction, smart corner)", "传送带（筛选网格、拐弯方向、智能拐角）", "Förderbänder (Filterraster, Eckrichtung, smarte Ecke)");
		Def("set.general.module.conveyors.info", "Off = vanilla conveyors; settings already made stay.", "关闭 = 原版传送带；已设置的筛选/方向保留。", "Aus = Original-Förderbänder; gesetzte Filter bleiben.");
		Def("set.general.module.takeout", "Edge Riders takeout shelf", "边缘骑手外卖货架", "Edge-Riders-Lieferregal");
		Def("set.general.module.takeout.info", "Off = no takeout orders; placed shelves stay as counters.", "关闭 = 不再出外卖单；已放的货架当作台面。", "Aus = keine Lieferaufträge; Regale bleiben als Theke.");
		Def("set.general.module.sushi", "Conveyor sushi", "回转寿司", "Sushi-Laufband");
		Def("set.general.module.sushi.info", "Off = belts stop and nothing new is built.", "关闭 = 寿司带停止，不能再建造。", "Aus = Bänder stehen, nichts Neues wird gebaut.");
		Def("set.general.module.buffet", "Buffet (plates from a nearby stack, no plates on the counter)", "自助餐（从附近盘子堆取盘、台上不放盘子）", "Büfett (Teller vom Stapel in der Nähe, keine Teller auf der Theke)");
		Def("set.general.module.buffet.info", "Off = the vanilla buffet at once; food already on the counters stays.", "关闭 = 立即恢复原版自助餐；台上已有的食物不动。", "Aus = sofort das Original-Büfett; Essen auf der Theke bleibt.");
		Def("set.general.module.dishes", "Dish Cabinet (upright dishwasher)", "立式洗碗柜", "Geschirrspülschrank");
		Def("set.general.module.dishes.info", "Off = no longer sold in the shop; placed cabinets keep working.", "关闭 = 商店不再出售；已放置的柜子照常工作。", "Aus = nicht mehr im Laden; aufgestellte Schränke arbeiten weiter.");

		// ---------------------------------------------------------------- order bar (System › Interface; WP13 draws it)
		Def("set.orderHud.enabled", "Order bar at the top", "顶部订单栏", "Bestellleiste oben");
		Def("set.orderHud.enabled.info", "Open orders sorted by urgency (dine-in and takeout).", "按紧急程度排列的未完成订单（堂食与外卖）。", "Offene Bestellungen nach Dringlichkeit (vor Ort und Lieferung).");
		Def("set.orderHud.maxCells", "Order bar: most cells", "订单栏最多格数", "Bestellleiste: höchstens Felder");
		Def("set.orderHud.maxCells.info", "More orders show as “+N”.", "超出部分显示为“+N”。", "Weitere Bestellungen als „+N“.");
	}
}
