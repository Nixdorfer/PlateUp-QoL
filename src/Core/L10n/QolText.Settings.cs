namespace PlateUpQoL.Core.L10n;

/// <summary>Labels, info lines and choice names of every registered setting (offline test: no key without a label).</summary>
public static partial class QolText
{
	private static void S(string key, string en, string zh, string de = null) => Def("set." + key, en, zh, de);

	private static void I(string key, string en, string zh, string de = null) => Def("set." + key + ".info", en, zh, de);

	private static void C(string key, string choice, string en, string zh, string de = null) => Def("set." + key + "." + choice, en, zh, de);

	private static void A(string id, string en, string zh, string de = null) => Def("act." + id, en, zh, de);

	private static void AddSettings()
	{
		// ---------------------------------------------------------------- general
		S("general.module.builder", "Builder (free build, pointer, camera, collisions …)", "建造（自由建造、指针、镜头、碰撞 …）", "Bauen (Zeiger, Kamera, Kollisionen …)");
		S("general.module.picker", "Appliances (picker, loadout, night shop …)", "家具（选择器、开局配置、夜间商店 …）", "Geräte (Auswahl, Start, Nachtladen …)");
		S("general.module.cards", "Cards manager", "卡片管理", "Karten-Manager");
		S("general.module.desks", "Desks & blueprint cabinets", "桌子与蓝图柜", "Tische & Bauplanschränke");
		I("general.module.builder", "Off = the game behaves like vanilla at once.\nNo restart needed.", "关闭 = 立即恢复原版行为。\n无需重启。", "Aus = sofort wie im Original.\nKein Neustart nötig.");
		S("general.hotkeys.settings", "Settings (this window)", "设置（本窗口）", "Einstellungen (dieses Fenster)");
		S("general.hotkeys.desks", "Desks window", "桌子窗口", "Tischfenster");
		S("general.hotkeys.picker", "Appliance picker", "家具选择器", "Geräteauswahl");
		S("general.hotkeys.cards", "Cards window", "卡片窗口", "Kartenfenster");
		S("general.hotkeys.editor", "Layout editor", "布局编辑器", "Layout-Editor");
		S("general.hotkeys.centreCamera", "Centre camera on chef / building", "镜头居中：人物 / 建筑", "Kamera: Koch / Gebäude");
		S("general.hotkeys.facingPointer", "Face the mouse pointer", "面朝鼠标指针", "Zum Mauszeiger schauen");
		S("general.hotkeys.buildMode", "Build mode", "建造模式", "Baumodus");
		S("general.hotkeys.deleterZone", "Place delete zone", "放置删除区", "Löschzone setzen");
		S("general.hotkeys.deleterDelete", "Delete inside the zone", "删除区内全部删除", "Alles in der Zone löschen");
		S("general.ui.scale", "Window scale", "窗口缩放", "Fenstergröße");
		I("general.ui.scale", "Applies to F1, F5, F6 and F7.\n1.0 = automatic for the screen.", "作用于 F1、F5、F6、F7。\n1.0 = 按屏幕自动。", "Gilt für F1, F5, F6 und F7.\n1.0 = automatisch.");
		S("general.toast.seconds", "Notification time", "通知时长", "Anzeigedauer Hinweise");
		S("general.toast.position", "Notification position", "通知位置", "Position der Hinweise");
		C("general.toast.position", "topRight", "Top right", "右上", "Oben rechts");
		C("general.toast.position", "bottomRight", "Bottom right", "右下", "Unten rechts");
		S("general.net.clientsEdit", "Players may change host settings", "客机可修改房主设置", "Spieler ändern Host-Einstellungen");
		I("general.net.clientsEdit", "Shared settings are always editable.\nHost settings only when this is on.", "共享设置任何人都可改；\n房主设置仅在此项开启时可改。", "Geteilte Einstellungen: immer änderbar.\nHost-Einstellungen nur wenn an.");
		S("general.debug.verboseLog", "Detailed log", "详细日志", "Ausführliches Log");
		A("general.openFolder", "Open settings folder", "打开设置文件夹", "Einstellungsordner öffnen");
		A("general.resetAll", "Reset every setting", "恢复全部默认", "Alles zurücksetzen");

		// ---------------------------------------------------------------- builder
		S("builder.pointer.enabled", "Mouse pointer", "鼠标指针", "Mauszeiger");
		I("builder.pointer.enabled", "Chef faces and reaches toward the mouse.\nOff = vanilla facing and reach.", "厨师面朝并指向鼠标。\n关闭 = 原版朝向与交互距离。", "Koch schaut und greift zur Maus.\nAus = wie im Original.");
		S("builder.pointer.facing", "Face the pointer (C)", "面朝指针（C）", "Zum Zeiger schauen (C)");
		S("builder.pointer.armLength", "Arm length", "手臂长度", "Armlänge");
		I("builder.pointer.armLength", "How far the chef reaches.\n1 = the 8 tiles around.", "厨师能触及多远。\n1 = 身边 8 格。", "Wie weit der Koch greift.\n1 = die 8 Felder ringsum.");
		S("builder.pointer.wallsBlockReach", "Walls block reach", "墙壁阻挡交互", "Wände blockieren Reichweite");
		S("builder.pointer.walkThroughWalls", "Walk through walls", "穿墙行走", "Durch Wände gehen");
		I("builder.pointer.walkThroughWalls", "Your chef passes walls, hatches and doors\n(appliances still block). Only for you.", "自己的厨师可穿过墙壁、窗口和门\n（家具仍会阻挡）。只对自己生效。", "Dein Koch geht durch Wände, Durchreichen und Türen\n(Geräte blockieren weiter). Nur für dich.");
		S("builder.itemSwap.enabled", "Left-click item swap", "左键交换物品", "Tausch mit Linksklick");
		I("builder.itemSwap.enabled", "Grab swaps the held item with the target's\nwhen vanilla would do nothing.", "原版无反应时，抓取会交换\n手上与目标的物品。", "Wenn sonst nichts passiert, tauscht\nGreifen die Gegenstände.");
		S("builder.camera.playerCentredFeature", "Player camera (X)", "人物居中镜头（X）", "Kamera am Koch (X)");
		S("builder.camera.centre.play", "Centring in play", "游戏中居中方式", "Zentrierung im Spiel");
		S("builder.camera.centre.editor", "Centring in the editor", "编辑器居中方式", "Zentrierung im Editor");
		foreach (string k in new[] { "builder.camera.centre.play", "builder.camera.centre.editor" })
		{
			C(k, "auto", "Automatic", "自动", "Automatisch");
			C(k, "map", "Building", "建筑", "Gebäude");
			C(k, "player", "Chef", "人物", "Koch");
		}
		I("builder.camera.centre.play", "Build mode is always building-centred.\nAutomatic = chef when the building is large.", "建造模式总是建筑居中。\n自动 = 建筑较大时跟随人物。", "Baumodus: immer am Gebäude.\nAutomatisch = Koch bei großem Gebäude.");
		S("builder.camera.autoCentreWidth", "Automatic: wider than", "自动：宽度超过", "Automatisch: breiter als");
		S("builder.camera.autoCentreHeight", "Automatic: deeper than", "自动：深度超过", "Automatisch: tiefer als");
		S("builder.camera.transitionMs", "Camera move time", "镜头切换时间", "Kamerawechsel-Dauer");
		S("builder.camera.wheelZoom", "Mouse wheel zoom", "滚轮缩放", "Zoom mit Mausrad");
		S("builder.camera.zoomMin", "Closest zoom", "最近缩放", "Nächster Zoom");
		S("builder.camera.zoomMax", "Farthest zoom", "最远缩放", "Weitester Zoom");
		S("builder.collision.players", "Players collide", "玩家之间碰撞", "Spieler kollidieren");
		S("builder.collision.customers", "Customers collide", "顾客碰撞", "Kunden kollidieren");
		S("builder.collision.doors", "Doors collide", "房门碰撞", "Türen kollidieren");
		S("builder.collision.doorOpenAngle", "Door opening angle", "开门角度", "Türöffnungswinkel");
		I("builder.collision.doorOpenAngle", "Used when doors do not collide:\ndoors swing out of the way.", "房门无碰撞时生效：\n门自动让开的角度。", "Wenn Türen nicht kollidieren:\nso weit schwingen sie auf.");
		S("builder.softcore.enabled", "Softcore mode", "软核模式", "Softcore-Modus");
		I("builder.softcore.enabled", "A lost day can always be retried\n(vanilla: only days 1–3).", "失败的一天总能重来\n（原版只有第 1–3 天）。", "Ein verlorener Tag ist immer wiederholbar\n(Original: nur Tag 1–3).");
		S("builder.dayEnd.manual", "End the day manually", "手动结束营业", "Tag manuell beenden");
		I("builder.dayEnd.manual", "“Closed for today” banner; keep working,\nhold K to go to preparation.", "显示“今日打烊”，可继续操作，\n按住 K 进入准备阶段。", "Schild „Heute geschlossen“; weiterarbeiten,\nK halten für die Vorbereitung.");
		S("builder.editor.enabled", "Layout editor (F8)", "布局编辑器（F8）", "Layout-Editor (F8)");
		S("builder.editor.chargeCosts", "Charge for construction", "施工收费", "Bau kostet Geld");
		S("builder.editor.layer.furniture", "Furniture layer", "家具图层", "Möbel-Ebene");
		C("builder.editor.layer.furniture", "hidden", "Hidden", "隐藏", "Versteckt");
		C("builder.editor.layer.furniture", "ghost", "Ghost", "半透明", "Transparent");
		C("builder.editor.layer.furniture", "normal", "Normal", "正常", "Normal");
		S("builder.editor.layer.rooms", "Show rooms", "显示房间", "Räume anzeigen");
		S("builder.editor.layer.draft", "Draft view", "草稿视图", "Entwurfsansicht");
		C("builder.editor.layer.draft", "original", "Original", "原始", "Original");
		C("builder.editor.layer.draft", "compare", "Compare", "对比", "Vergleich");
		C("builder.editor.layer.draft", "draft", "Draft", "草稿", "Entwurf");
		S("builder.editor.backups.keep", "Layout backups kept", "布局备份保留份数", "Layout-Backups");
		I("builder.editor.backups.keep", "Newest backups kept in FreeBuildBackups.\n0 = keep all.", "FreeBuildBackups 中保留最新的份数。\n0 = 全部保留。", "Neueste Backups in FreeBuildBackups.\n0 = alle behalten.");
		S("builder.buildMode.enabled", "Build mode changes", "建造模式增强", "Baumodus-Änderungen");
		I("builder.buildMode.enabled", "Off = vanilla build mode (hold L,\nHQ upgrade, excavator).", "关闭 = 原版建造模式（长按 L、\n总部升级、挖掘机）。", "Aus = Original-Baumodus (L halten,\nHQ-Upgrade, Bagger).");
		S("builder.buildMode.autoEnter", "Start preparation in build mode", "准备阶段默认进入建造模式", "Vorbereitung im Baumodus starten");
		I("builder.buildMode.autoEnter", "Each player's own choice in multiplayer.", "多人游戏中每位玩家各自生效。", "Im Mehrspieler für jeden Spieler einzeln.");
		S("builder.buildMode.tabToggle", "Tab toggles build mode", "Tab 切换建造模式", "Tab schaltet Baumodus");
		S("builder.buildMode.readyWithK", "K readies in build mode", "建造模式中 K 准备", "K = bereit im Baumodus");
		S("builder.buildMode.wasdPan", "WASD pans the camera", "WASD 平移镜头", "WASD schwenkt die Kamera");
		S("builder.buildMode.keyboardPingOnly", "Holding L only pings (keyboard)", "键鼠长按 L 只标记", "L halten markiert nur (Tastatur)");
		S("builder.buildMode.noExcavator", "No excavator by the door", "门口不放挖掘机", "Kein Bagger an der Tür");

		// ---------------------------------------------------------------- picker
		S("picker.window.enabled", "Appliance picker (F6)", "家具选择器（F6）", "Geräteauswahl (F6)");
		S("picker.window.viewMode", "List view", "列表视图", "Listenansicht");
		C("picker.window.viewMode", "categories", "Categories", "分类", "Kategorien");
		C("picker.window.viewMode", "alphabetical", "Alphabetical", "字母", "Alphabetisch");
		S("picker.window.pageSize", "Items per page", "每页数量", "Pro Seite");
		A("picker.clearFavourites", "Clear favourites", "清空收藏", "Favoriten leeren");
		S("picker.spawn.originalPrice", "Spawn at the original price", "按原价生成", "Zum Originalpreis");
		I("picker.spawn.originalPrice", "Off = spawned appliances are free.", "关闭 = 生成的家具免费。", "Aus = erzeugte Geräte sind gratis.");
		S("picker.spawn.doorStack", "Stack at the door when full", "满了就在门口堆叠", "Bei Platzmangel an der Tür stapeln");
		I("picker.spawn.doorStack", "Door area → inside → stacked on the\ntiles in front of the door. Never dropped.", "门口 → 室内空地 → 门前格子堆叠，\n绝不丢弃。", "Tür → innen → gestapelt vor der Tür.\nNichts geht verloren.");
		S("picker.spawn.toasts", "Spawn notifications", "生成通知", "Hinweise beim Erzeugen");
		S("picker.deleter.enabled", "Deleter (Home / Delete)", "删除区（Home / Delete）", "Löschzone (Home / Delete)");
		S("picker.deleter.refund", "Refund the purchase cost", "退还购买费用", "Kaufpreis erstatten");
		S("picker.deleter.size", "Zone size", "区域大小", "Zonengröße");
		S("picker.loadout.enabled", "Starting loadout", "开局配置", "Startausstattung");
		I("picker.loadout.enabled", "Every new run starts with these blueprints.\nEdit the list in F6.", "每局开始时送这些蓝图。\n在 F6 里编辑列表。", "Jeder Lauf startet mit diesen Bauplänen.\nListe in F6 bearbeiten.");
		S("picker.loadout.originalFurniture", "Keep the original starting furniture", "保留原版初始家具", "Original-Startmöbel behalten");
		I("picker.loadout.originalFurniture", "Off = a new run gets no counters, tables …\n(the dish's own appliances stay).", "关闭 = 新开局不生成原本的台面、桌子等\n（菜品必需的家具保留）。", "Aus = neuer Lauf ohne Theken, Tische …\n(Geräte für das Gericht bleiben).");
		S("picker.loadout.paidBlueprints", "Original-price blueprints", "生成原价蓝图", "Baupläne zum Originalpreis");
		I("picker.loadout.paidBlueprints", "Loadout blueprints cost the original price; without the original\nfurniture its counters, tables … come as such blueprints. Off = free.", "开局配置的蓝图按原价出售；不保留原版家具时，\n原本的台面、桌子等也改为原价蓝图发放。关闭 = 免费。", "Startbaupläne kosten den Originalpreis; ohne Original-Möbel\nkommen deren Theken, Tische … als solche Baupläne. Aus = gratis.");
		S("picker.loadout.maxPerEntry", "Max per appliance", "每种上限", "Max. pro Gerät");
		S("picker.loadout.maxTotal", "Max in total", "总数上限", "Max. insgesamt");
		S("picker.nightShop.mode", "Night blueprints", "夜间蓝图", "Nächtliche Baupläne");
		C("picker.nightShop.mode", "random", "Random (vanilla)", "随机（原版）", "Zufällig (Original)");
		C("picker.nightShop.mode", "freePurchase", "Free purchase", "自由购买", "Freier Kauf");
		I("picker.nightShop.mode", "Free purchase: everyone shops in the night\nshop; an empty cart skips.", "自由购买：所有人在夜间商店挑选；\n空购物车即跳过。", "Freier Kauf: alle kaufen im Nachtladen;\nleerer Korb = passen.");
		S("picker.nightShop.maxPerItem", "Cart: max per item", "购物车：每项上限", "Korb: max. pro Artikel");
		S("picker.nightShop.maxTotal", "Cart: max in total", "购物车：总上限", "Korb: max. insgesamt");
		S("picker.nightShop.closeWhenAllReady", "Close when everyone is ready", "全员就绪后关闭", "Schließen, wenn alle bereit");
		S("picker.nightShop.autoOpen", "Open the shop by itself at night", "夜间自动打开商店", "Laden nachts selbst öffnen");

		// ---------------------------------------------------------------- cards
		S("cards.mode", "Mode", "模式", "Modus");
		C("cards.mode", "vanilla", "Vanilla", "原版", "Original");
		C("cards.mode", "blacklist", "Blacklist", "黑名单", "Blacklist");
		C("cards.mode", "whitelist", "Whitelist", "白名单", "Whitelist");
		S("cards.resetMode", "Back to vanilla", "恢复原版时机", "Zurück zum Original");
		C("cards.resetMode", "never", "Never", "从不", "Nie");
		C("cards.resetMode", "newRun", "On a new run", "新开一局", "Neuer Lauf");
		C("cards.resetMode", "hq", "Back in the HQ", "回到总部", "Im HQ");
		S("cards.groups", "Card groups", "卡组", "Kartengruppen");
		C("cards.groups", "all", "All", "全部", "Alle");
		C("cards.groups", "vanilla", "Vanilla", "原版", "Original");
		C("cards.groups", "modded", "Modded", "模组", "Mods");
		S("cards.dayInterval", "Card every N days", "每 N 天发卡", "Karte alle N Tage");
		I("cards.dayInterval", "-1 = game default, 0 = no cards.", "-1 = 游戏默认，0 = 不发卡。", "-1 = Spielstandard, 0 = keine Karten.");
		S("cards.preventInvalidCombos", "Prevent invalid combinations", "阻止冲突组合", "Ungültige Kombis verhindern");
		S("cards.window.enabled", "Cards window (F7)", "卡片窗口（F7）", "Kartenfenster (F7)");
		S("cards.window.dishGrouping", "Dish grouping", "菜品分组", "Gerichte gruppieren");
		C("cards.window.dishGrouping", "byGroup", "By group", "按卡组", "Nach Gruppe");
		C("cards.window.dishGrouping", "byDishType", "By dish type", "按菜品类型", "Nach Gerichtart");
		A("cards.openWindow", "Open the cards window", "打开卡片窗口", "Kartenfenster öffnen");
		A("cards.clearFavourites", "Clear favourites", "清空收藏", "Favoriten leeren");
		S("cards.hold.enableDisable", "Hold: enable / disable", "按住：启用 / 停用", "Halten: an / aus");
		S("cards.hold.addRemove", "Hold: add / remove", "按住：添加 / 移除", "Halten: hinzu / weg");
		S("cards.hold.autoAdd", "Hold: auto add", "按住：自动添加", "Halten: auto. hinzufügen");
		A("cards.resetAll", "Reset every card setting", "重置全部卡片设置", "Karteneinstellungen zurücksetzen");

		// ---------------------------------------------------------------- desks
		S("desks.targeting.enabled", "Desk targeting (range & priority)", "桌子目标（范围与优先级）", "Tischziele (Reichweite & Priorität)");
		I("desks.targeting.enabled", "Off = desks pick cabinets like vanilla.", "关闭 = 桌子按原版规则选柜子。", "Aus = Tische wählen Schränke wie im Original.");
		S("desks.range", "Desk range", "桌子范围", "Tischreichweite");
		C("desks.range", "adjacent", "Adjacent (vanilla)", "相邻（原版）", "Angrenzend (Original)");
		C("desks.range", "room", "Same room", "同一房间", "Gleicher Raum");
		C("desks.range", "restaurant", "Whole restaurant", "全餐厅", "Ganzes Restaurant");
		S("desks.priority.enabled", "Use the priority list", "使用优先级", "Prioritätsliste nutzen");
		S("desks.priority.noSharedTarget", "Desks of a kind never share a cabinet", "同类桌子不抢同一个柜子", "Gleiche Tische teilen keinen Schrank");
		S("desks.priority.newCabinet", "New cabinets", "新柜子", "Neue Schränke");
		C("desks.priority.newCabinet", "appendEnabled", "Last, enabled", "末尾启用", "Ans Ende, an");
		C("desks.priority.newCabinet", "appendDisabled", "Last, disabled", "末尾禁用", "Ans Ende, aus");
		C("desks.priority.newCabinet", "top", "First", "置顶", "Zuerst");
		S("desks.upgradeChoice.enabled", "Choose upgrade results", "选择升级结果", "Upgrade-Ergebnis wählen");
		I("desks.upgradeChoice.enabled", "One-shot: after the upgrade the cabinet\nstops answering research desks.", "一次性：升级后该柜子\n不再响应研究桌。", "Einmalig: nach dem Upgrade ignoriert\nder Schrank Forschungstische.");
		S("desks.type.research", "Research desk", "研究桌", "Forschungstisch");
		S("desks.type.discount", "Discount desk", "折扣桌", "Rabatttisch");
		S("desks.type.copy", "Copying desk", "复印桌", "Kopiertisch");
		S("desks.type.enchant", "Enchanting desk", "附魔桌", "Verzauberungstisch");
		S("desks.net.clientsEdit", "Players may change desk settings", "客机可修改桌子设置", "Spieler ändern Tisch-Einstellungen");
	}
}
