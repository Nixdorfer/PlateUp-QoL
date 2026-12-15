namespace PlateUpQoL.Core.L10n;

/// <summary>
/// Appliance picker (F6) / starting loadout texts (was Picker/Localization + Picker/LoadoutText; key = "pk:" + the English text) and
/// night shop texts (was Picker/FreeBuy/FreeBuyText; key = "fs:" + the English text). <c>Picker.L10n.T</c>, <c>LoadoutText.T</c> and
/// <c>FreeBuyText.T</c> read them; an English text without a row is shown as it is.
/// </summary>
public static partial class QolText
{
	public const string PickerPrefix = "pk:";

	public const string ShopPrefix = "fs:";

	private static void Pk(string en, string zh, string de) => Def(PickerPrefix + en, en, zh, de);

	private static void Fs(string en, string zh, string de) => Def(ShopPrefix + en, en, zh, de);

	private static void AddPickerTexts()
	{
		Pk("Dory's Appliance Picker", "Dory 家具选择器", "Dorys Geräteauswahl");
		Pk("View Mode", "浏览方式", "Ansicht");
		Pk("Default (Categories)", "按分类", "Kategorien");
		Pk("Alphabetical", "按字母", "Alphabetisch");
		Pk("Dev Options", "开发选项", "Dev-Optionen");
		Pk("Appliance Picker", "家具选择器", "Geräteauswahl");
		Pk("Number of appliances shown per page in the picker's category lists.", "分类列表中每页显示的家具数量。", "Geräte pro Seite in den Kategorielisten der Auswahl.");
		Pk("Small (10)", "少（10）", "Klein (10)");
		Pk("Large (15)", "多（15）", "Groß (15)");
		Pk("Whether spawned appliances arrive free, or with their real purchase cost.", "生成的家具蓝图是免费，还是按原价购买。", "Ob erzeugte Geräte gratis sind oder ihren echten Kaufpreis kosten.");
		Pk("Free", "免费", "Gratis");
		Pk("Original Price", "原价", "Originalpreis");
		Pk("Appliance Deleter", "家具删除器", "Geräte-Löscher");
		Pk("Disabled", "关闭", "Aus");
		Pk("Enabled", "开启", "An");
		Pk("No Refund", "不退款", "Keine Erstattung");
		Pk("Refund Purchase Cost", "退还购买费用", "Kaufpreis erstatten");
		Pk("Home = drop a 3x3 clear zone at your position. Delete = remove everything inside it.", "Home = 在你的位置放置 3×3 清除区域。Delete = 删除区域内的所有家具。", "Home = 3x3-Löschzone an deiner Position. Delete = alles darin entfernen.");
		Pk("Automation", "自动化", "Automatisierung");
		Pk("All", "全部", "Alle");
		Pk("★ Favourites", "★ 收藏", "★ Favoriten");
		Pk("Favourites", "收藏", "Favoriten");
		Pk("Spawn: Free", "生成：免费", "Erzeugen: gratis");
		Pk("Spawn: Original Price", "生成：原价", "Erzeugen: Originalpreis");
		Pk("Search appliances…", "搜索家具（中文或英文名）…", "Geräte suchen…");
		Pk("No preview", "无预览", "Keine Vorschau");
		Pk("Spawned: {0} (free)", "已生成：{0}（免费）", "Erzeugt: {0} (gratis)");
		Pk("Spawned: {0} (price {1})", "已生成：{0}（原价 {1}）", "Erzeugt: {0} (Preis {1})");
		Pk("Failed to spawn {0}: {1}", "生成失败：{0} — {1}", "{0} nicht erzeugt: {1}");
		Pk("Now spawning for free", "已切换为免费生成", "Erzeugen jetzt gratis");
		Pk("Now spawning at original price", "已切换为原价生成", "Erzeugen jetzt zum Originalpreis");
		Pk("Appliance list not loaded yet", "家具列表尚未加载", "Geräteliste noch nicht geladen");
		Pk("{0} results for \"{1}\"", "搜索「{1}」：{0} 个结果", "{0} Treffer für \"{1}\"");
		Pk("Showing {0} / {1} appliances", "显示 {0} / {1} 个家具", "{0} / {1} Geräte angezeigt");
		Pk("0-9 / Symbols", "数字/符号", "0-9 / Symbole");
		Pk("Ingredients", "食材", "Zutaten");
		Pk("Kitchen", "厨房", "Küche");
		Pk("Dining", "餐厅", "Speisesaal");
		Pk("Research", "研究", "Forschung");
		Pk("Other Decorations", "其他装饰", "Andere Deko");
		Pk("Beautify", "美化", "Verschönern");
		Pk("{0} Decor", "{0}装饰", "Deko: {0}");
		Pk("Showing {0} / {1} items", "显示 {0} / {1} 项", "{0} / {1} angezeigt");
		Pk("Price: {0}", "价格：{0}", "Preis: {0}");
		Pk("Floor covering for a whole room.", "铺满整个房间的地板。", "Bodenbelag für einen ganzen Raum.");
		Pk("Wallpaper for a whole room.", "贴满整个房间的墙纸。", "Tapete für einen ganzen Raum.");
		Pk("Free (wallpapers and floors have no price)", "免费（墙纸和地板没有价格）", "Gratis (Tapeten und Böden kosten nichts)");
		Pk("Pick it up and press interact inside a room to apply it to the whole room.", "拿起后在室内按交互键，应用到整个房间。", "Aufheben und im Raum interagieren, um ihn auf den ganzen Raum anzuwenden.");
		Pk("Asked the host to spawn {0}…", "已请求主机生成：{0}…", "Host gebeten, {0} zu erzeugen…");
		Pk("Host could not spawn {0}: {1}", "主机无法生成 {0}：{1}", "Host konnte {0} nicht erzeugen: {1}");
		Pk("Host cleared the trash zone", "主机已清空删除区域", "Host hat die Löschzone geleert");
		Pk("The host doesn't run the same version of this mod, so you can't spawn in this game.", "主机没有安装相同版本的本 mod，无法在这局游戏中生成。", "Der Host nutzt nicht dieselbe Modversion, daher kein Erzeugen in diesem Spiel.");
		Pk("Starting Loadout", "开局配置", "Startausrüstung");
		Pk("The host doesn't run the same version of this mod, so you can't change the starting loadout in this game.", "主机没有安装相同版本的本 mod，无法在这局游戏中修改开局配置。", "Der Host nutzt nicht dieselbe Modversion, daher ist die Startausrüstung hier nicht änderbar.");
		Pk("(+{0} not in the current blueprint list: kept, not handed out; “Clear loadout” removes them)", "（另有 {0} 张不在当前蓝图列表中：已保留，但不会发放；「清空开局配置」可删除）", "(+{0} nicht in der aktuellen Bauplanliste: behalten, nicht ausgegeben; \u201cAusrüstung leeren\u201d entfernt sie)");
		Pk("+ Add to start", "+ 添至开局", "+ Zum Start");
		Pk("Clear loadout", "清空开局配置", "Ausrüstung leeren");
		Pk("Click again to clear", "再次点击以清空", "Nochmal zum Leeren");
		Pk("Added to the starting loadout: {0} (×{1})", "已添至开局：{0}（×{1}）", "Zur Startausrüstung: {0} (×{1})");
		Pk("Removed from the starting loadout: {0}", "已从开局配置移除：{0}", "Aus Startausrüstung entfernt: {0}");
		Pk("Starting loadout cleared", "已清空开局配置", "Startausrüstung geleert");
		Pk("The starting loadout is full ({0} blueprints at most, {1} of each)", "开局配置已满（最多 {0} 张，每种最多 {1} 张）", "Startausrüstung voll (max. {0} Baupläne, je {1})");
		Pk("Nothing here yet. Press “+ Add to start” on any card: every new run then starts with those blueprints, free.", "这里还没有内容。在任意卡片上点击「+ 添至开局」，之后每次新开局都会免费获得这些蓝图。", "Noch leer. Drücke \u201c+ Zum Start\u201d auf einer Karte: jeder neue Lauf beginnt dann gratis mit diesen Bauplänen.");
		Pk("Starting loadout: {0} free blueprints for every new run", "开局配置：每次新开局免费获得 {0} 张蓝图", "Startausrüstung: {0} Gratis-Baupläne für jeden neuen Lauf");
		Pk("Starting loadout (the host's, shared by every player): {0} free blueprints for every new run", "开局配置（主机的，所有玩家共享）：每次新开局免费获得 {0} 张蓝图", "Startausrüstung (vom Host, für alle Spieler): {0} Gratis-Baupläne für jeden neuen Lauf");
		Pk("Click a blueprint to spawn · ☆ favourite · + starting loadout · F6 / Esc to close", "点击蓝图生成 · ☆ 收藏 · + 添至开局 · F6 / Esc 关闭", "Bauplan klicken: erzeugen · ☆ Favorit · + Startausrüstung · F6 / Esc: schließen");
		Pk("Blueprint spawned: {0}", "已生成蓝图：{0}", "Bauplan erzeugt: {0}");
		Pk("Spawned: {0}", "已生成：{0}", "Erzeugt: {0}");
		Pk("(at the door)", "（门口）", "(an der Tür)");
		Pk("(inside, the door area is full)", "（室内空地，门口已满）", "(drinnen, an der Tür ist kein Platz)");
		Pk("(outside, no free tile left near the door)", "（门外，门口和室内都已无空位）", "(draußen, kein Platz an der Tür)");
		Pk("(stacked at the door, no free tile left)", "（叠放在门口，门口和室内都已无空位）", "(an der Tür gestapelt, kein Platz)");
		Pk("(next to you)", "（你身旁）", "(neben dir)");
		Pk("(inside)", "（室内）", "(drinnen)");
		Pk("(next to another player)", "（其他玩家身旁）", "(neben einem Mitspieler)");
		Pk("(next to {0})", "（{0}身旁）", "(neben {0})");

		// ---------------------------------------------------------------- starting loadout modes (was LoadoutText)
		Pk("Original furniture: On", "原本家具：开", "Originalmöbel: An");
		Pk("Original furniture: Off", "原本家具：关", "Originalmöbel: Aus");
		Pk("New runs get the game's own starting furniture", "新开局会生成游戏原本的家具", "Neue Läufe bekommen die Startmöbel des Spiels");
		Pk("New runs start without the game's own furniture (HQ storage items and what the dish needs still arrive)", "新开局不再生成游戏原本的家具（总部仓库带来的物品和菜品所需的家具仍会生成）", "Neue Läufe starten ohne die Möbel des Spiels (HQ-Lager und was das Gericht braucht, kommen trotzdem)");
		Pk("Blueprint mode: On", "蓝图模式：开", "Bauplanmodus: An");
		Pk("Blueprint mode: Off", "蓝图模式：关", "Bauplanmodus: Aus");
		Pk("{0}: arrives as a free blueprint at the door", "{0}：以免费蓝图送到门口", "{0}: kommt als Gratis-Bauplan an die Tür");
		Pk("{0}: placed in the restaurant, ready to use", "{0}：直接摆放在餐厅内", "{0}: im Restaurant aufgestellt, sofort nutzbar");
		Pk("Starting loadout: {0} free items for every new run", "开局配置：每次新开局免费获得 {0} 件", "Startausstattung: {0} Gratis-Teile für jeden neuen Lauf");
		Pk("Starting loadout (the host's, shared by every player): {0} free items for every new run", "开局配置（主机的，所有玩家共享）：每次新开局免费获得 {0} 件", "Startausstattung (vom Host, für alle): {0} Gratis-Teile für jeden neuen Lauf");
		Pk("Placed: {0}", "已摆放：{0}", "Aufgestellt: {0}");
		Pk("(in the restaurant)", "（餐厅内）", "(im Restaurant)");
		Pk("The host runs an older version of this mod without this setting, so nothing changed.", "主机的本模组版本较旧，没有这项设置，因此没有更改。", "Der Host nutzt eine ältere Modversion ohne diese Einstellung; nichts geändert.");
		Pk("The host refused the change to the starting loadout.", "主机拒绝了对开局配置的更改。", "Der Host hat die Änderung der Startausstattung abgelehnt.");
	}

	private static void AddShopTexts()
	{
		Fs("Night blueprints", "夜间蓝图", "Nacht-Baupläne");
		Fs("Random", "随机刷新", "Zufällig");
		Fs("Free purchase", "自由购买", "Freier Kauf");
		Fs("Random: the game's random blueprints at the door every night.\nFree purchase: everyone shops in the night shop.", "随机刷新：每晚照常在门口随机刷新蓝图。\n自由购买：每晚由所有玩家在夜间商店中挑选。", "Zufällig: jede Nacht die zufälligen Baupläne an der Tür.\nFreier Kauf: alle kaufen im Nachtladen ein.");
		Fs("Night shop · day {0}", "夜间商店 · 第 {0} 天", "Nachtladen · Tag {0}");
		Fs("Night shop · {0}/{1} ready", "夜间商店 · {0}/{1} 就绪", "Nachtladen · {0}/{1} bereit");
		Fs("Open the night shop", "打开夜间商店", "Nachtladen öffnen");
		Fs("Search blueprints…", "搜索蓝图（中文或英文名）…", "Baupläne suchen…");
		Fs("+ Add to cart", "+ 加入购物车", "+ In den Korb");
		Fs("Cart · {0} blueprints", "购物车 · {0} 张蓝图", "Korb · {0} Baupläne");
		Fs("Empty cart", "清空", "Leeren");
		Fs("Total price: {0}", "总价：{0}", "Gesamt: {0}");
		Fs("Total price: {0} (random prices tonight)", "总价：{0}（今晚价格随机）", "Gesamt: {0} (heute Zufallspreise)");
		Fs("Ready {0}", "就绪 {0}", "Bereit {0}");
		Fs("★ Ready {0}", "★ 已就绪 {0}", "★ Bereit {0}");
		Fs("Skip {0}", "跳过 {0}", "Passen {0}");
		Fs("★ Skip {0}", "★ 已跳过 {0}", "★ Passen {0}");
		Fs("Ready: {0}", "已就绪：{0}", "Bereit: {0}");
		Fs("Waiting for: {0}", "等待：{0}", "Warte auf: {0}");
		Fs("Player", "玩家", "Spieler");
		Fs("The letters spawn when everyone is ready. Changing the cart clears every ready.", "所有人就绪后生成蓝图信件。\n修改购物车会取消所有人的就绪。", "Die Briefe kommen, wenn alle bereit sind. Korb ändern hebt jedes Bereit auf.");
		Fs("Your cart is empty. Click + on a blueprint, click again for more copies. Need nothing tonight? Press Skip.", "购物车是空的。\n点击蓝图的 + 加入，再点可多买几张。\n今晚不需要蓝图？直接点「跳过」。", "Korb ist leer. + auf einem Bauplan klicken, erneut für mehr Kopien. Heute nichts nötig? Passen drücken.");
		Fs("Adding to the cart and Ready are free. The letters arrive at the door; each blueprint is then bought at its price, as usual.", "加入购物车和就绪都是免费的。蓝图信件会出现在门口，之后照常按价格购买每张蓝图。", "Korb und Bereit sind gratis. Die Briefe kommen an die Tür; jeder Bauplan wird dann wie üblich zu seinem Preis gekauft.");
		Fs("Waiting for the game's popup / card choice…", "请先完成游戏的弹窗 / 卡牌选择…", "Warte auf Popup / Kartenwahl des Spiels…");
		Fs("No blueprint can be bought tonight.", "今晚没有可以购买的蓝图。", "Heute ist kein Bauplan kaufbar.");
		Fs("The cart is full ({0} at most, {1} of each)", "购物车已满（最多 {0} 张，每种最多 {1} 张）", "Korb voll (max. {0}, je {1})");
		Fs("The host doesn't run the same version of this mod.", "主机没有运行相同版本的本模组。", "Der Host nutzt nicht dieselbe Modversion.");
		Fs("{0} results for \"{1}\"", "搜索「{1}」：{0} 个结果", "{0} Treffer für \"{1}\"");
		Fs("The cart changed: check it and press Ready again.", "购物车有变动：请确认后再次点击就绪。", "Korb geändert: prüfen und erneut Bereit drücken.");
		Fs("The cart changed: check it and press Skip again.", "购物车有变动：请确认后再次点击跳过。", "Korb geändert: prüfen und erneut Passen drücken.");
		Fs("Controller: D-pad choose · A add · X remove one · Start Ready/Skip", "手柄：方向键选择 · A 加入 · X 减少一张 · Start 就绪/跳过", "Controller: D-pad wählen · A hinzu · X eins weg · Start Bereit/Passen");
		Fs("{0} (no window: counts as ready)", "{0}（窗口未显示，视为就绪）", "{0} (kein Fenster: gilt als bereit)");
		Fs("Finish now ({0} not ready)", "立即结束（{0} 人未就绪）", "Jetzt beenden ({0} nicht bereit)");
		Fs("Click again: finish for everyone", "再点一次：为所有人结束", "Nochmal: für alle beenden");
		Fs("End the shop for everyone now with the current cart? Not ready: {0}. Click again within {1} s to confirm.", "用当前购物车为所有人立即结束商店？未就绪：{0}。{1} 秒内再点一次确认。", "Laden jetzt für alle mit dem aktuellen Korb beenden? Nicht bereit: {0}. Innerhalb von {1} s erneut klicken.");
	}
}
