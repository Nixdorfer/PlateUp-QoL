namespace PlateUpQoL.Core.L10n;

/// <summary>
/// Batch 3 WP08 texts: night shop right column (not ready / coins / cart cost), blueprint desk half price, renovation
/// shop (window, categories, settings). Contract shape <c>Def(key, en, zhHans, de)</c> (WP02; zh-Hant generated from zh-Hans).
/// </summary>
public static partial class QolText
{
	private static void AddShopBatch3()
	{
		// ---- night shop window ("fs:" + English, FreeBuyText.T)
		Fs("Not ready: {0}", "未就绪：{0}", "Nicht bereit: {0}");
		Fs("Coins: {0}", "当前金币：{0}", "Münzen: {0}");
		Fs("Cart cost: {0}", "购物车花费：{0}", "Warenkorb kostet: {0}");
		Fs("Cart cost: {0} (random prices tonight)", "购物车花费：{0}（今晚价格随机）", "Warenkorb kostet: {0} (heute Zufallspreise)");
		Fs("Cart cost: {0} (rolls the coins do not cover are not delivered)", "购物车花费：{0}（金币不够付的墙纸 / 地板卷不会送达）", "Warenkorb kostet: {0} (nicht bezahlbare Rollen werden nicht geliefert)");
		Fs("Renovation shop · day {0}", "装修商店 · 第 {0} 天", "Renovierungsladen · Tag {0}");
		Fs("Renovation night: wallpapers, floors and decorations. The letters and rolls arrive at the door when everyone is ready.",
			"装修日：墙纸、地板和装饰。所有人就绪后，蓝图信件和墙纸 / 地板卷会出现在门口。",
			"Renovierungsnacht: Tapeten, Böden und Deko. Briefe und Rollen kommen an die Tür, wenn alle bereit sind.");

		// ---- night shop categories ("pk:" + English, Picker L10n.T)
		Pk("Wallpapers", "墙纸", "Tapeten");
		Pk("Floors", "地板", "Böden");

		// ---- F1
		Def("page.picker/renovation", "Renovation shop", "装修商店", "Renovierungsladen");
		Def("set.picker.nightShop.deskHalfPrice", "Blueprint desk: half price at night", "蓝图桌：夜间半价", "Bauplan-Schreibtisch: nachts halber Preis");
		Def("set.picker.nightShop.deskHalfPrice.info", "Every night, the blueprint letter the desk\nhands out costs half (rounded up).",
			"每天夜里，蓝图桌发出的那封蓝图信件\n半价（向上取整）。",
			"Jede Nacht kostet der Bauplanbrief des\nSchreibtischs die Hälfte (aufgerundet).");
		Def("set.picker.renovation.mode", "Renovation night", "装修日", "Renovierungsnacht");
		Def("set.picker.renovation.mode.vanilla", "Vanilla", "原版", "Original");
		Def("set.picker.renovation.mode.shop", "Renovation shop", "装修商店", "Renovierungsladen");
		Def("set.picker.renovation.mode.info", "Shop: every 5th night everyone buys wallpapers, floors and\ndecorations in the shop window; other nights sell none.",
			"装修商店：每第 5 天的夜晚，所有人在商店窗口里选购墙纸、地板\n和装饰；其它夜晚不再出售这些。",
			"Laden: jede 5. Nacht kaufen alle Tapeten, Böden und Deko\nim Ladenfenster; andere Nächte verkaufen keine.");
		Def("set.picker.renovation.decorFree", "Wallpapers and floors are free", "墙纸和地板免费", "Tapeten und Böden gratis");
		Def("set.picker.renovation.decorFree.info", "Off: each roll costs 30 (with the shop discounts),\npaid when it arrives.",
			"关闭：每卷 30 金币（享受商店折扣），\n送到时扣除。",
			"Aus: jede Rolle kostet 30 (mit Ladenrabatt),\nbezahlt bei Lieferung.");
	}
}
