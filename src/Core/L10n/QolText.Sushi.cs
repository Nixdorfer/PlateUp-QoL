namespace PlateUpQoL.Core.L10n;

/// <summary>
/// Batch 3 WP14 texts: conveyor sushi (Facilities › Conveyor sushi, the belt editor, the console, the rule messages
/// <c>sushi.why.&lt;code&gt;</c> of SushiRules). Contract shape <c>Def(key, en, zhHans, de)</c> (WP02).
/// </summary>
public static partial class QolText
{
	private static void AddSushi()
	{
		Def("page.sushi/belt", "Belt", "传送带", "Band");
		Def("page.sushi/price", "Prices", "价格", "Preise");
		Def("unit.tilesPerSecond", "{0} tiles/s", "{0} 格/秒", "{0} Felder/s");
		Def("set.sushi.belt.slowSpeed", "Slow belt speed", "低速带速度", "Tempo langsames Band");
		Def("set.sushi.belt.slowSpeed.info", "How fast the slow (blue) belt moves.", "低速（蓝色）带的移动速度。", "Wie schnell das langsame (blaue) Band läuft.");
		Def("set.sushi.belt.fastMul", "Fast belt speed", "高速带速度", "Tempo schnelles Band");
		Def("set.sushi.belt.fastMul.info", "The fast (yellow) belt moves this many times as fast as the slow one.", "高速（黄色）带的速度是低速带的多少倍。", "So viel schneller als das langsame Band läuft das schnelle (gelbe).");
		Def("set.sushi.price.slow", "Price per slow lane", "低速带每格价格", "Preis je langsamem Feld");
		Def("set.sushi.price.slow.info", "Coins per lane in a tile, when building costs coins.", "建造收费时，每格每条带的金币。", "Münzen je Spur in einem Feld, wenn Bauen Geld kostet.");
		Def("set.sushi.price.fast", "Price per fast lane", "高速带每格价格", "Preis je schnellem Feld");
		Def("set.sushi.price.fast.info", "Upgrading a loop costs the difference; downgrading refunds it in full.", "升级整圈收差价；降级全额退还差价。", "Aufwerten kostet die Differenz, Abwerten erstattet sie voll.");
		Def("sushi.console.name", "Sushi Belt Console", "回转寿司控制台", "Sushi-Band-Konsole");
		Def("sushi.console.desc", "While preparing, ping (L) the console or a belt to edit the conveyor belt of the restaurant.", "准备阶段对控制台或传送带按 L（标记）即可编辑餐厅的回转寿司传送带。", "In der Vorbereitung die Konsole oder ein Band markieren (L), um das Sushi-Band des Restaurants zu bearbeiten.");
		Def("sushi.console.edit", "Edit belt", "编辑传送带", "Band bearbeiten");
		Def("sushi.console.editInfo", "Lay slow or fast lanes; each loop runs on its own.", "铺设低速或高速带，每个闭环独立运行。", "Langsame oder schnelle Spuren legen; jede Schleife läuft für sich.");
		Def("sushi.console.take", "Take and place", "取放", "Nehmen und ablegen");
		Def("sushi.console.takeInfo", "Anyone takes food from any belt; grabbers take from the nearest one.", "任何人都能从任意带上取放食物；机械臂取最近的带。", "Jeder nimmt von jedem Band; Greifer vom nächsten.");
		Def("sushi.tile.name", "Sushi Belt", "寿司传送带", "Sushi-Band");
		Def("sushi.carrier.name", "Belt Plate", "传送带托盘", "Bandteller");
		Def("sushi.edit.title", "Sushi belt", "回转寿司传送带", "Sushi-Band");
		Def("sushi.edit.slow", "Slow (blue)", "低速（蓝）", "Langsam (blau)");
		Def("sushi.edit.fast", "Fast (yellow)", "高速（黄）", "Schnell (gelb)");
		Def("sushi.edit.help", "Left drag: lay a lane (drag direction = travel). Left click a lane: whole loop to this speed. Right click / drag: remove.", "左键拖动：铺带（拖动方向 = 行进方向）。左键点击带：整圈改为此速度。右键点击/拖动：拆除。", "Links ziehen: Spur legen (Richtung = Laufrichtung). Links auf Spur: ganze Schleife auf dieses Tempo. Rechts klicken/ziehen: entfernen.");
		Def("sushi.edit.apply", "Apply", "应用", "Übernehmen");
		Def("sushi.edit.undo", "Undo", "撤销", "Rückgängig");
		Def("sushi.edit.redo", "Redo", "重做", "Wiederholen");
		Def("sushi.edit.revert", "Revert", "还原", "Verwerfen");
		Def("sushi.edit.close", "Close", "关闭", "Schließen");
		Def("sushi.edit.loops", "Loops: {0}  Lanes: {1}", "闭环：{0}  带格：{1}", "Schleifen: {0}  Spuren: {1}");
		Def("sushi.edit.cost", "Cost: {0}", "费用：{0}", "Kosten: {0}");
		Def("sushi.edit.refund", "Refund: {0}", "退款：{0}", "Erstattung: {0}");
		Def("sushi.edit.free", "Free", "免费", "Kostenlos");
		Def("sushi.edit.balance", "Coins: {0}", "金币：{0}", "Münzen: {0}");
		Def("sushi.edit.ready", "Ready to apply", "可以应用", "Bereit");
		Def("sushi.edit.nothing", "No changes", "没有改动", "Keine Änderungen");
		Def("sushi.edit.notEnoughCoins", "Not enough coins", "金币不足", "Nicht genug Münzen");
		Def("sushi.edit.balanceUnknown", "Coin balance not known yet", "金币余额未知", "Münzstand noch unbekannt");
		Def("sushi.edit.wait", "Reading the restaurant…", "正在读取餐厅…", "Restaurant wird gelesen…");
		Def("sushi.edit.applied", "Belt applied", "传送带已应用", "Band übernommen");
		Def("sushi.edit.prepOnly", "The belt can only be edited while preparing", "只能在准备阶段编辑传送带", "Das Band nur in der Vorbereitung bearbeiten");
		Def("sushi.edit.needBuilder", "The belt editor needs the Builder module (F1)", "传送带编辑器需要开启建造模块（F1）", "Der Band-Editor braucht das Modul „Bauen“ (F1)");
		Def("sushi.edit.moduleOff", "Conveyor sushi is switched off (F1)", "回转寿司已关闭（F1）", "Sushi-Band ist aus (F1)");
		Def("sushi.edit.unsaved", "Unapplied changes dropped", "未应用的改动已丢弃", "Nicht übernommene Änderungen verworfen");
		Def("sushi.why.invalidPiece", "A lane turns back on itself", "带不能原地掉头", "Eine Spur kehrt um");
		Def("sushi.why.overlap", "Lanes cross or overlap", "带交叉或重叠", "Spuren kreuzen oder überlappen");
		Def("sushi.why.tooManyInTile", "At most two lanes per tile", "每格最多两条带", "Höchstens zwei Spuren je Feld");
		Def("sushi.why.sameDirection", "Two lanes in a tile must run opposite ways", "同一格的两条带必须反向", "Zwei Spuren in einem Feld laufen gegenläufig");
		Def("sushi.why.gap", "Every lane must close into a loop", "每条带都必须连成闭环", "Jede Spur muss eine Schleife schließen");
		Def("sushi.why.branch", "A lane cannot split or merge", "带不能分叉或合并", "Spuren dürfen sich nicht teilen oder vereinen");
		Def("sushi.why.mixedSpeed", "A loop is all slow or all fast", "一个闭环只能全低速或全高速", "Eine Schleife ist ganz langsam oder ganz schnell");
		Def("sushi.why.outsideLot", "Outside the restaurant", "超出餐厅范围", "Außerhalb des Restaurants");
		Def("sushi.why.outdoor", "Belts only go indoors", "传送带只能建在室内", "Bänder nur drinnen");
		Def("sushi.why.streetPath", "Keep the customers' way to the door free", "需留出顾客进门的路", "Den Weg der Gäste zur Tür freihalten");
		Def("sushi.why.entrance", "Keep the entrance free", "需留出入口", "Eingang freihalten");
		Def("sushi.why.occupied", "Something stands there", "该处已有物品", "Dort steht etwas");
		Def("sushi.why.frontDoor", "A belt cannot pass the front door", "传送带不能穿过正门", "Ein Band kann nicht durch die Eingangstür");
		Def("sushi.why.wall", "A belt cannot pass a wall", "传送带不能穿墙", "Ein Band kann nicht durch eine Wand");
		Def("sushi.why.enclosed", "Floor would be cut off from the door", "会把部分地面与入口隔开", "Boden wäre von der Tür abgeschnitten");
		Def("sushi.why.applianceCutOff", "An appliance could no longer be reached", "会使某个设备无法到达", "Ein Gerät wäre nicht mehr erreichbar");
		Def("sushi.why.doorFirst", "Make the door a hatch first (F8) before a belt passes it", "请先在 F8 中把门改成传菜口，再让传送带穿过", "Erst die Tür in F8 zur Durchreiche machen");
		// WP16: multiplayer, doors
		Def("sushi.edit.conflict", "The belt was changed meanwhile; check the price and apply again to replace it", "传送带已被他人修改，请确认价格后再次应用以替换", "Das Band wurde inzwischen geändert; Preis prüfen und erneut anwenden, um es zu ersetzen");
		Def("sushi.edit.busy", "Another belt change is being applied; try again", "正在应用另一项传送带改动，请稍后再试", "Eine andere Banderänderung läuft; bitte erneut versuchen");
		Def("sushi.edit.noHost", "No connection to the host", "无法连接房主", "Keine Verbindung zum Host");
		Def("sushi.edit.timeout", "The host did not answer", "房主没有响应", "Der Host hat nicht geantwortet");
		Def("sushi.edit.failed", "The belt could not be applied", "传送带应用失败", "Das Band konnte nicht übernommen werden");
		Def("sushi.edit.doorsFailed", "The doors on the belt could not be made half walls; nothing was changed", "无法把传送带经过的门改成半墙，未做任何改动", "Die Türen am Band konnten nicht zu Halbwänden werden; nichts geändert");
		Def("sushi.edit.doors", "{0} door(s) on the belt become half walls", "传送带经过的 {0} 扇门将改为半墙", "{0} Tür(en) am Band werden zu Halbwänden");
		Def("sushi.edit.appliedDoors", "Belt applied; {0} door(s) became half walls", "传送带已应用，{0} 扇门已改为半墙", "Band übernommen; {0} Tür(en) wurden zu Halbwänden");
		Fb("why.sushiCrossing", "A sushi belt runs through here: only a half wall or nothing", "这里有寿司传送带经过：只能是半墙或空", "Hier läuft ein Sushi-Band durch: nur Halbwand oder nichts");
	}
}
