namespace PlateUpQoL.Core.L10n;

/// <summary>
/// WP09 texts (design §I, user U2 / U8): F8 wall group = wall / half wall / door with right-drag removal, merged rooms share one
/// floor, lot size limit and new-restaurant padding. Contract shape <c>Def(key, en, zhHans, de)</c> (WP02). Rows with the "fb:" prefix
/// replace the WP02 builder rows of the same key (this table runs after <c>AddBuilderTexts</c>).
/// </summary>
public static partial class QolText
{
	private static void AddBuilderEdit()
	{
		// F1: Gameplay › Starting setup (builder/map) and Build › Layout editor (builder/editor).
		Def("page.builder/map", "Map size", "地图尺寸", "Kartengröße");
		Def("set." + "builder.editor.unifyFloor", "Connected rooms share one floor", "连通的房间统一地板", "Verbundene Räume: ein Boden");
		Def("set." + "builder.editor.unifyFloor.info", "Opening rooms into one: the whole room takes the floor and wallpaper of the largest.", "房间打通成一个时，整个房间采用其中最大房间的地板和墙纸。", "Räume verbunden: der ganze Raum bekommt Boden und Tapete des größten.");
		Def("set." + "builder.map.maxSize", "Largest lot (F8)", "最大用地（F8）", "Größtes Grundstück (F8)");
		Def("set." + "builder.map.maxSize.info", "Largest side in the F8 size panel. Above 32 is experimental:\nfloor shading and rain only cover the middle 32 × 32 tiles.", "F8 尺寸面板的最大边长。超过 32 为实验功能：\n地面明暗与雨水遮罩只覆盖中间 32 × 32 格。", "Größte Seite im F8-Größenfeld. Über 32 experimentell:\nBodenschattierung und Regen nur in den mittleren 32 × 32 Feldern.");
		Def("set." + "builder.map.maxSize.30", "30 × 30", "30 × 30", "30 × 30");
		Def("set." + "builder.map.maxSize.32", "32 × 32", "32 × 32", "32 × 32");
		Def("set." + "builder.map.maxSize.48", "48 × 48 (experimental)", "48 × 48（实验）", "48 × 48 (experimentell)");
		Def("set." + "builder.map.maxSize.64", "64 × 64 (experimental)", "64 × 64（实验）", "64 × 64 (experimentell)");
		Def("set." + "builder.map.startPadding", "Extra ground for a new restaurant", "新开局额外用地", "Zusatzgelände beim Start");
		Def("set." + "builder.map.startPadding.info", "Outdoor tiles added on the left, right and back of a new restaurant (street side unchanged).\n0 = vanilla.", "新餐厅开局时在左、右、后三侧各加的室外格数（临街一侧不变）。\n0 = 原版。", "Außenfelder links, rechts und hinten bei einem neuen Restaurant (Straßenseite bleibt).\n0 = Original.");

		// F8 editor (UiText keys, prefix fb:).
		Fb("tool.hatch", "Hatch", "半墙", "Durchreiche");
		Fb("edge.hatch", "Hatch", "半墙", "Durchreiche");
		Fb("hint.wall", "Builds a wall between two tiles. Hold and drag: one straight wall, placed on release. Right-drag: remove.", "在两格之间砌墙。按住拖动：拉出一道直墙，松开左键才放置。右键拖动：拆除。", "Baut eine Wand zwischen zwei Feldern. Halten und ziehen: eine gerade Wand, gesetzt beim Loslassen. Rechts ziehen: abreißen.");
		Fb("hint.door", "Connects rooms with a door. Right-drag: remove.", "用门连接房间。右键拖动：拆除。", "Verbindet Räume mit einer Tür. Rechts ziehen: abreißen.");
		Fb("hint.hatch", "Pass dishes through. Not walkable. Right-drag: remove.", "半墙：可隔着递菜，不可通行。右键拖动：拆除。", "Zum Durchreichen. Nicht begehbar. Rechts ziehen: abreißen.");
		Fb("hint.passage", "Removes the wall, door or hatch.", "拆除墙、门或半墙。", "Entfernt Wand, Tür oder Durchreiche.");
		Fb("hud.keys", "LMB click/drag · RMB drag remove walls (wall tools) / revert piece · Wheel height · WASD move · 1–9 tools · Ctrl+Z / Ctrl+Y · Esc exit", "左键点击/拖动 · 右键拖动拆墙（墙体工具）/ 撤销该处 · 滚轮高度 · WASD 移动 · 1–9 切换工具 · Ctrl+Z / Ctrl+Y · Esc 退出", "LMT klicken/ziehen · RMT ziehen: abreißen (Wände) / Teil zurück · Rad Höhe · WASD · 1–9 · Strg+Z / Strg+Y · Esc Ende");
		Fb("msg.removeCancelled", "Removal cancelled", "已取消本次拆除", "Abreißen abgebrochen");
		Fb("err.sizeLimit", "The building size is out of range (3 tiles up to the F1 limit per side).", "建筑尺寸超出范围（每边 3 格到 F1 设定的上限）。", "Gebäudegröße außerhalb des Bereichs (3 Felder bis zur F1-Grenze pro Seite).");
		Fb("err.sizeLimitN", "The building size must be 3–{0} tiles per side.", "建筑尺寸每边需在 3–{0} 格之间。", "Die Größe muss 3–{0} Felder pro Seite betragen.");
		Fb("top.roomsOver", "over {0} rooms: wallpaper / floor decor may be lost", "超过 {0} 个房间：墙纸 / 地板装修可能丢失", "über {0} Räume: Tapete / Boden können verloren gehen");
		Fb("top.experimentalLot", "lot over 32: experimental", "用地超过 32：实验功能", "Grundstück über 32: experimentell");
	}
}
