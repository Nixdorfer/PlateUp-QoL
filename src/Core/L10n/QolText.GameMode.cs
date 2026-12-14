namespace PlateUpQoL.Core.L10n;

/// <summary>
/// Batch 3 WP07 texts: game mode (vanilla / softcore / long run), long-run coin penalty, softcore retry popup.
/// Contract shape <c>D(key, en, zhHans, de, ru)</c> of WP01 (user U3: no Italian; zh-Hant generated from zh-Hans; WP02 drops the ru column).
/// </summary>
public static partial class QolText
{
	private static void AddGameMode()
	{
		D("page.builder/gameMode", "Game mode", "游戏模式", "Spielmodus", "Режим игры");

		D("set.builder.gameMode", "Game mode", "游戏模式", "Spielmodus", "Режим игры");
		D("set.builder.gameMode.info", "Vanilla: days 1–3 can be retried. Softcore: every day.\nLong run: unhappy customers just leave, the run never ends.",
			"原版：第 1–3 天失败可重来；软核：每天都可重来。\n长线运营：没服务好的顾客只会离开，不结束、不重来。",
			"Original: Tag 1–3 wiederholbar. Softcore: jeder Tag.\nLangzeit: unzufriedene Gäste gehen nur, der Lauf endet nie.",
			"Оригинал: дни 1–3 можно повторить. Мягкий: любой день.\nДолгая игра: недовольные гости просто уходят, забег не кончается.");
		D("set.builder.gameMode.vanilla", "Vanilla", "原版", "Original", "Оригинал");
		D("set.builder.gameMode.softcore", "Softcore", "软核", "Softcore", "Мягкий");
		D("set.builder.gameMode.longrun", "Long run", "长线运营", "Langzeitbetrieb", "Долгая игра");

		D("set.builder.gameMode.longRunPenalty", "Long run: coin penalty", "长线运营：金币惩罚", "Langzeit: Münzstrafe", "Долгая игра: штраф монет");
		D("set.builder.gameMode.longRunPenalty.info", "A table that leaves unserved pays its meal × N\n(0 = no penalty; coins never go below 0).",
			"没服务好就离开的一桌扣除本餐菜金 × N\n（0 = 不扣；金币不会扣成负数）。",
			"Ein unbedienter Tisch zahlt sein Essen × N\n(0 = keine Strafe; Münzen nie unter 0).",
			"Ушедший без еды стол платит цену заказа × N\n(0 = без штрафа; монеты не уходят в минус).");

		// Softcore: vanilla's "retry the day?" popup (PopupType.RestartRestaurantAfterFailure) without the day numbers of vanilla's text.
		D("gameMode.retry.title", "Want to try again?", "你想再重来一次吗？", "Noch einmal versuchen?", "Хотите попробовать ещё раз?");
		D("gameMode.retry.body", "The restaurant didn't make it. Restart from the start of today?", "餐厅撑不下去了。要从今天开始前重新来过吗？",
			"Das Restaurant hat es nicht geschafft. Ab dem Beginn des heutigen Tages neu starten?", "Ресторан не выстоял. Начать заново с начала сегодняшнего дня?");
	}
}
