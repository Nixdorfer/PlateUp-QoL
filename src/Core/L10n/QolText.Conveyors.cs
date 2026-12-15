namespace PlateUpQoL.Core.L10n;

/// <summary>
/// WP12 texts: conveyors (filter grid, corner bubble, smart corner grabber). Contract shape <c>Def(key, en, zhHans, de)</c> (WP02).
/// </summary>
public static partial class QolText
{
	private static void AddConveyors()
	{
		Def("page.conveyors/grid", "Filter grid", "物品筛选", "Filterraster");
		Def("set.conveyors.filterGrid.relevantOnly", "Filter grid: only this run's items", "筛选网格只列本局相关物品", "Filterraster: nur Zutaten dieses Laufs");
		Def("set.conveyors.filterGrid.relevantOnly.info", "Menu, ingredients, providers and what they turn into. \"Show all\" in the grid lists every item.", "菜单、可用食材、供应设备及其加工产物。网格里点“显示全部”可列出所有物品。", "Menü, Zutaten, Spender und was daraus wird. \"Alle zeigen\" im Raster listet alles.");

		Def("conv.grid.title", "Smart grabber filter", "智能传送带筛选", "Filter des smarten Greifers");
		Def("conv.grid.search", "Search…", "搜索…", "Suchen…");
		Def("conv.grid.showAll", "Show all", "显示全部", "Alle zeigen");
		Def("conv.grid.showRelevant", "This run only", "只看本局", "Nur dieser Lauf");
		Def("conv.grid.clear", "Clear filter", "清除筛选", "Filter löschen");
		Def("conv.grid.cancel", "Cancel", "取消", "Abbrechen");
		Def("conv.grid.current", "Current: {0}", "当前：{0}", "Aktuell: {0}");
		Def("conv.grid.none", "no filter", "无筛选", "kein Filter");
		Def("conv.grid.empty", "No item matches.", "没有匹配的物品。", "Kein Treffer.");
		Def("conv.grid.truncated", "This run has many items: every item is listed.", "本局物品过多：已列出全部物品。", "Viele Zutaten: alle werden gezeigt.");

		Def("conv.bubble.title", "Corner direction", "拐弯方向", "Eckrichtung");
		Def("conv.bubble.hint", "Left click = out (blue)\nRight click = in (red)", "左键 = 出口（蓝）\n右键 = 入口（红）", "Linksklick = raus (blau)\nRechtsklick = rein (rot)");
		Def("conv.bubble.ok", "OK", "确定", "OK");
		Def("conv.bubble.needOne", "Pick one red and one blue side", "请选一个红色入口和一个蓝色出口", "Je eine rote und blaue Seite wählen");
		Def("conv.bubble.filter", "Filter", "筛选", "Filter");

		Def("conv.err.gone", "The conveyor is no longer there.", "该传送带已不在原处。", "Das Förderband ist nicht mehr da.");
		Def("conv.err.notSmart", "This grabber has no filter.", "该传送带没有筛选功能。", "Dieser Greifer hat keinen Filter.");
		Def("conv.err.notCorner", "This grabber cannot turn.", "该传送带不能拐弯。", "Dieser Greifer kann nicht abbiegen.");
		Def("conv.err.badItem", "The host does not know this item.", "主机上没有这个物品。", "Der Host kennt dieses Teil nicht.");
		Def("conv.err.badDirection", "Pick one red and one blue side.", "请选一个红色入口和一个蓝色出口。", "Je eine rote und blaue Seite wählen.");
		Def("conv.err.badRequest", "The change was not understood.", "无法识别这次修改。", "Die Änderung war ungültig.");
		Def("conv.err.moduleOff", "The conveyors module is off.", "传送带模块已关闭。", "Das Förderband-Modul ist aus.");
		Def("conv.err.noGame", "No game is running.", "当前没有进行中的游戏。", "Kein Spiel läuft.");
		Def("conv.err.noConnection", "No connection to the host.", "未连接到主机。", "Keine Verbindung zum Host.");
		Def("conv.err.timeout", "The host did not answer.", "主机没有响应。", "Der Host antwortet nicht.");
		Def("conv.err.failed", "Could not change the conveyor: {0}", "无法修改传送带：{0}", "Förderband nicht geändert: {0}");

		Def("conv.app.name", "Smart Corner Grabber", "智能筛选拐弯传送带", "Smarter Eckgreifer");
		Def("conv.app.desc", "A corner grabber that only takes the chosen item. Press L on it to set its sides and filter.", "只抓取指定物品的拐弯传送带。对它按 L 可设置进出方向和筛选。", "Ein Eckgreifer, der nur das gewählte Teil nimmt. L drücken: Seiten und Filter setzen.");
		Def("conv.app.section", "Filter + turn", "筛选 + 拐弯", "Filter + Kurve");
		Def("conv.app.section.desc", "Takes only the filtered item and can push it left, right or straight on.", "只抓取筛选的物品，可向左、向右或直行推出。", "Nimmt nur das gefilterte Teil und schiebt es links, rechts oder geradeaus.");
	}
}
