namespace PlateUpQoL.Core.L10n;

/// <summary>Texts of the card choice screen (grey reroll card, its setting and reasons), all four languages.</summary>
public static partial class QolText
{
	private static void AddCardPick()
	{
		Add("page.cards/pick", "Card choice", "选卡界面", "Выбор карты", "Kartenwahl");
		Add("unit.coins", "{0} coins", "{0} 金币", "{0} монет", "{0} Münzen");
		Add("set.cards.pick.rerollCost", "Reroll cost (card choice)", "选卡重新随机费用", "Цена перебора карт", "Kosten Karten-Neuwurf");
		Add("set.cards.pick.rerollCost.info", "Coins paid for the grey \"Reroll\" card.\nGives two cards different from the current two.", "点击灰色“重新随机”卡片的花费。\n换成两张与当前不同的卡片。", "Цена серой карты «Перебросить».\nДаёт две карты, отличные от текущих.", "Preis der grauen Karte „Neu würfeln“.\nGibt zwei andere Karten als die aktuellen.");

		Add("pick.reroll.title", "Reroll", "重新随机", "Перебросить", "Neu würfeln");
		Add("pick.reroll.cost", "Costs {0} coins", "花费 {0} 金币", "Стоит {0} монет", "Kostet {0} Münzen");
		Add("pick.reroll.desc", "Two cards different from these two.", "换成两张与当前不同的卡片。", "Две карты, отличные от этих.", "Zwei andere Karten als diese beiden.");
		Add("pick.reroll.wait", "Rerolling…", "正在重新随机…", "Перебрасываем…", "Wird neu gewürfelt…");

		Add("pick.reason.off", "Cards module is off.", "卡片模块已关闭。", "Модуль карт выключен.", "Kartenmodul ist aus.");
		Add("pick.reason.none", "No card choice open.", "当前没有选卡。", "Выбор карты не открыт.", "Keine Kartenwahl offen.");
		Add("pick.reason.single", "Only one card here: nothing to reroll.", "只有一张卡片，无法重新随机。", "Здесь одна карта: нечего перебрасывать.", "Nur eine Karte: nichts neu zu würfeln.");
		Add("pick.reason.special", "This choice cannot be rerolled.", "这次选卡不能重新随机。", "Этот выбор нельзя перебросить.", "Diese Wahl kann nicht neu gewürfelt werden.");
		Add("pick.reason.nocards", "No other cards available.", "没有其他可选的卡片。", "Других карт нет.", "Keine anderen Karten verfügbar.");
		Add("pick.reason.money", "Not enough coins.", "金币不足。", "Не хватает монет.", "Nicht genug Münzen.");
		Add("pick.reason.stale", "The cards changed, try again.", "卡片已变化，请重试。", "Карты изменились, повторите.", "Karten haben sich geändert, nochmal.");
		Add("pick.reason.busy", "Waiting for the host…", "等待房主…", "Ждём хоста…", "Warte auf den Host…");
		Add("pick.reason.nohost", "The host does not have this feature.", "房主没有此功能。", "У хоста нет этой функции.", "Der Host hat diese Funktion nicht.");
	}
}
