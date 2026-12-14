namespace PlateUpQoL.Core.L10n;

/// <summary>Labels, info lines and choice names of every registered setting (offline test: no key without a label).</summary>
public static partial class QolText
{
	private static void S(string key, string en, string zh) => Add("set." + key, en, zh);

	private static void I(string key, string en, string zh) => Add("set." + key + ".info", en, zh);

	private static void C(string key, string choice, string en, string zh) => Add("set." + key + "." + choice, en, zh);

	private static void A(string id, string en, string zh) => Add("act." + id, en, zh);

	private static void AddSettings()
	{
		// ---------------------------------------------------------------- general
		S("general.module.builder", "Builder (free build, pointer, camera, collisions …)", "建造（自由建造、指针、镜头、碰撞 …）");
		S("general.module.picker", "Appliances (picker, loadout, night shop …)", "家具（选择器、开局配置、夜间商店 …）");
		S("general.module.cards", "Cards manager", "卡片管理");
		S("general.module.desks", "Desks & blueprint cabinets", "桌子与蓝图柜");
		I("general.module.builder", "Off = the game behaves like vanilla at once.\nNo restart needed.", "关闭 = 立即恢复原版行为。\n无需重启。");
		S("general.hotkeys.settings", "Settings (this window)", "设置（本窗口）");
		S("general.hotkeys.desks", "Desks window", "桌子窗口");
		S("general.hotkeys.picker", "Appliance picker", "家具选择器");
		S("general.hotkeys.cards", "Cards window", "卡片窗口");
		S("general.hotkeys.editor", "Layout editor", "布局编辑器");
		S("general.hotkeys.centreCamera", "Centre camera on chef / building", "镜头居中：人物 / 建筑");
		S("general.hotkeys.facingPointer", "Face the mouse pointer", "面朝鼠标指针");
		S("general.hotkeys.buildMode", "Build mode", "建造模式");
		S("general.hotkeys.deleterZone", "Place delete zone", "放置删除区");
		S("general.hotkeys.deleterDelete", "Delete inside the zone", "删除区内全部删除");
		S("general.ui.scale", "Window scale", "窗口缩放");
		I("general.ui.scale", "Applies to F1, F5, F6 and F7.\n1.0 = automatic for the screen.", "作用于 F1、F5、F6、F7。\n1.0 = 按屏幕自动。");
		S("general.toast.seconds", "Notification time", "通知时长");
		S("general.toast.position", "Notification position", "通知位置");
		C("general.toast.position", "topRight", "Top right", "右上");
		C("general.toast.position", "bottomRight", "Bottom right", "右下");
		S("general.net.clientsEdit", "Players may change host settings", "客机可修改房主设置");
		I("general.net.clientsEdit", "Shared settings are always editable.\nHost settings only when this is on.", "共享设置任何人都可改；\n房主设置仅在此项开启时可改。");
		S("general.debug.verboseLog", "Detailed log", "详细日志");
		A("general.openFolder", "Open settings folder", "打开设置文件夹");
		A("general.resetAll", "Reset every setting", "恢复全部默认");

		// ---------------------------------------------------------------- builder
		S("builder.pointer.enabled", "Mouse pointer", "鼠标指针");
		I("builder.pointer.enabled", "Chef faces and reaches toward the mouse.\nOff = vanilla facing and reach.", "厨师面朝并指向鼠标。\n关闭 = 原版朝向与交互距离。");
		S("builder.pointer.facing", "Face the pointer (C)", "面朝指针（C）");
		S("builder.pointer.armLength", "Arm length", "手臂长度");
		I("builder.pointer.armLength", "How far the chef reaches.\n1 = the 8 tiles around.", "厨师能触及多远。\n1 = 身边 8 格。");
		S("builder.pointer.wallsBlockReach", "Walls block reach", "墙壁阻挡交互");
		S("builder.pointer.walkThroughWalls", "Walk through walls", "穿墙行走");
		I("builder.pointer.walkThroughWalls", "Your chef passes walls, hatches and doors\n(appliances still block). Only for you.", "自己的厨师可穿过墙壁、窗口和门\n（家具仍会阻挡）。只对自己生效。");
		S("builder.itemSwap.enabled", "Left-click item swap", "左键交换物品");
		I("builder.itemSwap.enabled", "Grab swaps the held item with the target's\nwhen vanilla would do nothing.", "原版无反应时，抓取会交换\n手上与目标的物品。");
		S("builder.camera.playerCentredFeature", "Player camera (X)", "人物居中镜头（X）");
		S("builder.camera.centre.play", "Centring in play", "游戏中居中方式");
		S("builder.camera.centre.editor", "Centring in the editor", "编辑器居中方式");
		foreach (string k in new[] { "builder.camera.centre.play", "builder.camera.centre.editor" })
		{
			C(k, "auto", "Automatic", "自动");
			C(k, "map", "Building", "建筑");
			C(k, "player", "Chef", "人物");
		}
		I("builder.camera.centre.play", "Build mode is always building-centred.\nAutomatic = chef when the building is large.", "建造模式总是建筑居中。\n自动 = 建筑较大时跟随人物。");
		S("builder.camera.autoCentreWidth", "Automatic: wider than", "自动：宽度超过");
		S("builder.camera.autoCentreHeight", "Automatic: deeper than", "自动：深度超过");
		S("builder.camera.transitionMs", "Camera move time", "镜头切换时间");
		S("builder.camera.wheelZoom", "Mouse wheel zoom", "滚轮缩放");
		S("builder.camera.zoomMin", "Closest zoom", "最近缩放");
		S("builder.camera.zoomMax", "Farthest zoom", "最远缩放");
		S("builder.collision.players", "Players collide", "玩家之间碰撞");
		S("builder.collision.customers", "Customers collide", "顾客碰撞");
		S("builder.collision.doors", "Doors collide", "房门碰撞");
		S("builder.collision.doorOpenAngle", "Door opening angle", "开门角度");
		I("builder.collision.doorOpenAngle", "Used when doors do not collide:\ndoors swing out of the way.", "房门无碰撞时生效：\n门自动让开的角度。");
		S("builder.softcore.enabled", "Softcore mode", "软核模式");
		I("builder.softcore.enabled", "A lost day can always be retried\n(vanilla: only days 1–3).", "失败的一天总能重来\n（原版只有第 1–3 天）。");
		S("builder.dayEnd.manual", "End the day manually", "手动结束营业");
		I("builder.dayEnd.manual", "“Closed for today” banner; keep working,\nhold K to go to preparation.", "显示“今日打烊”，可继续操作，\n按住 K 进入准备阶段。");
		S("builder.editor.enabled", "Layout editor (F8)", "布局编辑器（F8）");
		S("builder.editor.chargeCosts", "Charge for construction", "施工收费");
		S("builder.editor.layer.furniture", "Furniture layer", "家具图层");
		C("builder.editor.layer.furniture", "hidden", "Hidden", "隐藏");
		C("builder.editor.layer.furniture", "ghost", "Ghost", "半透明");
		C("builder.editor.layer.furniture", "normal", "Normal", "正常");
		S("builder.editor.layer.rooms", "Show rooms", "显示房间");
		S("builder.editor.layer.draft", "Draft view", "草稿视图");
		C("builder.editor.layer.draft", "original", "Original", "原始");
		C("builder.editor.layer.draft", "compare", "Compare", "对比");
		C("builder.editor.layer.draft", "draft", "Draft", "草稿");
		S("builder.editor.backups.keep", "Layout backups kept", "布局备份保留份数");
		I("builder.editor.backups.keep", "Newest backups kept in FreeBuildBackups.\n0 = keep all.", "FreeBuildBackups 中保留最新的份数。\n0 = 全部保留。");
		S("builder.buildMode.enabled", "Build mode changes", "建造模式增强");
		I("builder.buildMode.enabled", "Off = vanilla build mode (hold L,\nHQ upgrade, excavator).", "关闭 = 原版建造模式（长按 L、\n总部升级、挖掘机）。");
		S("builder.buildMode.autoEnter", "Start preparation in build mode", "准备阶段默认进入建造模式");
		I("builder.buildMode.autoEnter", "Each player's own choice in multiplayer.", "多人游戏中每位玩家各自生效。");
		S("builder.buildMode.tabToggle", "Tab toggles build mode", "Tab 切换建造模式");
		S("builder.buildMode.readyWithK", "K readies in build mode", "建造模式中 K 准备");
		S("builder.buildMode.wasdPan", "WASD pans the camera", "WASD 平移镜头");
		S("builder.buildMode.keyboardPingOnly", "Holding L only pings (keyboard)", "键鼠长按 L 只标记");
		S("builder.buildMode.noExcavator", "No excavator by the door", "门口不放挖掘机");

		// ---------------------------------------------------------------- picker
		S("picker.window.enabled", "Appliance picker (F6)", "家具选择器（F6）");
		S("picker.window.viewMode", "List view", "列表视图");
		C("picker.window.viewMode", "categories", "Categories", "分类");
		C("picker.window.viewMode", "alphabetical", "Alphabetical", "字母");
		S("picker.window.pageSize", "Items per page", "每页数量");
		A("picker.clearFavourites", "Clear favourites", "清空收藏");
		S("picker.spawn.originalPrice", "Spawn at the original price", "按原价生成");
		I("picker.spawn.originalPrice", "Off = spawned appliances are free.", "关闭 = 生成的家具免费。");
		S("picker.spawn.doorStack", "Stack at the door when full", "满了就在门口堆叠");
		I("picker.spawn.doorStack", "Door area → inside → stacked on the\ntiles in front of the door. Never dropped.", "门口 → 室内空地 → 门前格子堆叠，\n绝不丢弃。");
		S("picker.spawn.toasts", "Spawn notifications", "生成通知");
		S("picker.deleter.enabled", "Deleter (Home / Delete)", "删除区（Home / Delete）");
		S("picker.deleter.refund", "Refund the purchase cost", "退还购买费用");
		S("picker.deleter.size", "Zone size", "区域大小");
		S("picker.loadout.enabled", "Starting loadout", "开局配置");
		I("picker.loadout.enabled", "Every new run starts with these blueprints.\nEdit the list in F6.", "每局开始时送这些蓝图。\n在 F6 里编辑列表。");
		S("picker.loadout.originalFurniture", "Keep the original starting furniture", "保留原版初始家具");
		I("picker.loadout.originalFurniture", "Off = a new run gets no counters, tables …\n(the dish's own appliances stay).", "关闭 = 新开局不生成原本的台面、桌子等\n（菜品必需的家具保留）。");
		S("picker.loadout.paidBlueprints", "Original-price blueprints", "生成原价蓝图");
		I("picker.loadout.paidBlueprints", "Loadout blueprints cost the original price; without the original\nfurniture its counters, tables … come as such blueprints. Off = free.", "开局配置的蓝图按原价出售；不保留原版家具时，\n原本的台面、桌子等也改为原价蓝图发放。关闭 = 免费。");
		S("picker.loadout.maxPerEntry", "Max per appliance", "每种上限");
		S("picker.loadout.maxTotal", "Max in total", "总数上限");
		S("picker.nightShop.mode", "Night blueprints", "夜间蓝图");
		C("picker.nightShop.mode", "random", "Random (vanilla)", "随机（原版）");
		C("picker.nightShop.mode", "freePurchase", "Free purchase", "自由购买");
		I("picker.nightShop.mode", "Free purchase: everyone shops in the night\nshop; an empty cart skips.", "自由购买：所有人在夜间商店挑选；\n空购物车即跳过。");
		S("picker.nightShop.maxPerItem", "Cart: max per item", "购物车：每项上限");
		S("picker.nightShop.maxTotal", "Cart: max in total", "购物车：总上限");
		S("picker.nightShop.closeWhenAllReady", "Close when everyone is ready", "全员就绪后关闭");
		S("picker.nightShop.autoOpen", "Open the shop by itself at night", "夜间自动打开商店");

		// ---------------------------------------------------------------- cards
		S("cards.mode", "Mode", "模式");
		C("cards.mode", "vanilla", "Vanilla", "原版");
		C("cards.mode", "blacklist", "Blacklist", "黑名单");
		C("cards.mode", "whitelist", "Whitelist", "白名单");
		S("cards.resetMode", "Back to vanilla", "恢复原版时机");
		C("cards.resetMode", "never", "Never", "从不");
		C("cards.resetMode", "newRun", "On a new run", "新开一局");
		C("cards.resetMode", "hq", "Back in the HQ", "回到总部");
		S("cards.groups", "Card groups", "卡组");
		C("cards.groups", "all", "All", "全部");
		C("cards.groups", "vanilla", "Vanilla", "原版");
		C("cards.groups", "modded", "Modded", "模组");
		S("cards.dayInterval", "Card every N days", "每 N 天发卡");
		I("cards.dayInterval", "-1 = game default, 0 = no cards.", "-1 = 游戏默认，0 = 不发卡。");
		S("cards.preventInvalidCombos", "Prevent invalid combinations", "阻止冲突组合");
		S("cards.window.enabled", "Cards window (F7)", "卡片窗口（F7）");
		S("cards.window.dishGrouping", "Dish grouping", "菜品分组");
		C("cards.window.dishGrouping", "byGroup", "By group", "按卡组");
		C("cards.window.dishGrouping", "byDishType", "By dish type", "按菜品类型");
		A("cards.openWindow", "Open the cards window", "打开卡片窗口");
		A("cards.clearFavourites", "Clear favourites", "清空收藏");
		S("cards.hold.enableDisable", "Hold: enable / disable", "按住：启用 / 停用");
		S("cards.hold.addRemove", "Hold: add / remove", "按住：添加 / 移除");
		S("cards.hold.autoAdd", "Hold: auto add", "按住：自动添加");
		A("cards.resetAll", "Reset every card setting", "重置全部卡片设置");

		// ---------------------------------------------------------------- desks
		S("desks.targeting.enabled", "Desk targeting (range & priority)", "桌子目标（范围与优先级）");
		I("desks.targeting.enabled", "Off = desks pick cabinets like vanilla.", "关闭 = 桌子按原版规则选柜子。");
		S("desks.range", "Desk range", "桌子范围");
		C("desks.range", "adjacent", "Adjacent (vanilla)", "相邻（原版）");
		C("desks.range", "room", "Same room", "同一房间");
		C("desks.range", "restaurant", "Whole restaurant", "全餐厅");
		S("desks.priority.enabled", "Use the priority list", "使用优先级");
		S("desks.priority.noSharedTarget", "Desks of a kind never share a cabinet", "同类桌子不抢同一个柜子");
		S("desks.priority.newCabinet", "New cabinets", "新柜子");
		C("desks.priority.newCabinet", "appendEnabled", "Last, enabled", "末尾启用");
		C("desks.priority.newCabinet", "appendDisabled", "Last, disabled", "末尾禁用");
		C("desks.priority.newCabinet", "top", "First", "置顶");
		S("desks.upgradeChoice.enabled", "Choose upgrade results", "选择升级结果");
		I("desks.upgradeChoice.enabled", "One-shot: after the upgrade the cabinet\nstops answering research desks.", "一次性：升级后该柜子\n不再响应研究桌。");
		S("desks.type.research", "Research desk", "研究桌");
		S("desks.type.discount", "Discount desk", "折扣桌");
		S("desks.type.copy", "Copying desk", "复印桌");
		S("desks.type.enchant", "Enchanting desk", "附魔桌");
		S("desks.net.clientsEdit", "Players may change desk settings", "客机可修改桌子设置");
	}
}
