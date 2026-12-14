namespace PlateUpQoL.Core.L10n;

/// <summary>Texts of the card choice screen (grey reroll card, its setting and reasons), en / zh-Hans / de (zh-Hant generated).</summary>
public static partial class QolText
{
	private static void AddCardPick()
	{
		Def("page.cards/pick", "Card choice", "选卡界面", "Kartenwahl");
		Def("unit.coins", "{0} coins", "{0} 金币", "{0} Münzen");
		Def("set.cards.pick.rerollCost", "Reroll cost (card choice)", "选卡重新随机费用", "Kosten Karten-Neuwurf");
		Def("set.cards.pick.rerollCost.info", "Coins paid for the grey \"Reroll\" card.\nGives two cards different from the current two.", "点击灰色“重新随机”卡片的花费。\n换成两张与当前不同的卡片。", "Preis der grauen Karte „Neu würfeln“.\nGibt zwei andere Karten als die aktuellen.");

		Def("pick.reroll.title", "Reroll", "重新随机", "Neu würfeln");
		Def("pick.reroll.cost", "Costs {0} coins", "花费 {0} 金币", "Kostet {0} Münzen");
		Def("pick.reroll.desc", "Two cards different from these two.", "换成两张与当前不同的卡片。", "Zwei andere Karten als diese beiden.");
		Def("pick.reroll.wait", "Rerolling…", "正在重新随机…", "Wird neu gewürfelt…");

		Def("pick.reason.off", "Cards module is off.", "卡片模块已关闭。", "Kartenmodul ist aus.");
		Def("pick.reason.none", "No card choice open.", "当前没有选卡。", "Keine Kartenwahl offen.");
		Def("pick.reason.single", "Only one card here: nothing to reroll.", "只有一张卡片，无法重新随机。", "Nur eine Karte: nichts neu zu würfeln.");
		Def("pick.reason.special", "This choice cannot be rerolled.", "这次选卡不能重新随机。", "Diese Wahl kann nicht neu gewürfelt werden.");
		Def("pick.reason.nocards", "No other cards available.", "没有其他可选的卡片。", "Keine anderen Karten verfügbar.");
		Def("pick.reason.money", "Not enough coins.", "金币不足。", "Nicht genug Münzen.");
		Def("pick.reason.stale", "The cards changed, try again.", "卡片已变化，请重试。", "Karten haben sich geändert, nochmal.");
		Def("pick.reason.busy", "Waiting for the host…", "等待房主…", "Warte auf den Host…");
		Def("pick.reason.nohost", "The host does not have this feature.", "房主没有此功能。", "Der Host hat diese Funktion nicht.");
	}
}
