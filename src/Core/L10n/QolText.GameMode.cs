namespace PlateUpQoL.Core.L10n;

/// <summary>
/// Batch 3 WP07 texts: game mode (vanilla / softcore / long run), long-run coin penalty, softcore retry popup.
/// Contract shape <c>Def(key, en, zhHans, de)</c> (WP02; user U3: no Russian / Italian; zh-Hant generated from zh-Hans).
/// </summary>
public static partial class QolText
{
	private static void AddGameMode()
	{
		Def("page.builder/gameMode", "Game mode", "游戏模式", "Spielmodus");

		Def("set.builder.gameMode", "Game mode", "游戏模式", "Spielmodus");
		Def("set.builder.gameMode.info", "Vanilla: days 1–3 can be retried. Softcore: every day.\nLong run: unhappy customers just leave, the run never ends.",
			"原版：第 1–3 天失败可重来；软核：每天都可重来。\n长线运营：没服务好的顾客只会离开，不结束、不重来。",
			"Original: Tag 1–3 wiederholbar. Softcore: jeder Tag.\nLangzeit: unzufriedene Gäste gehen nur, der Lauf endet nie.");
		Def("set.builder.gameMode.vanilla", "Vanilla", "原版", "Original");
		Def("set.builder.gameMode.softcore", "Softcore", "软核", "Softcore");
		Def("set.builder.gameMode.longrun", "Long run", "长线运营", "Langzeitbetrieb");

		Def("set.builder.gameMode.longRunPenalty", "Long run: coin penalty", "长线运营：金币惩罚", "Langzeit: Münzstrafe");
		Def("set.builder.gameMode.longRunPenalty.info", "A table that leaves unserved pays its meal × N\n(0 = no penalty; coins never go below 0).",
			"没服务好就离开的一桌扣除本餐菜金 × N\n（0 = 不扣；金币不会扣成负数）。",
			"Ein unbedienter Tisch zahlt sein Essen × N\n(0 = keine Strafe; Münzen nie unter 0).");

		// Softcore: vanilla's "retry the day?" popup (PopupType.RestartRestaurantAfterFailure) without the day numbers of vanilla's text.
		Def("gameMode.retry.title", "Want to try again?", "你想再重来一次吗？", "Noch einmal versuchen?");
		Def("gameMode.retry.body", "The restaurant didn't make it. Restart from the start of today?", "餐厅撑不下去了。要从今天开始前重新来过吗？",
			"Das Restaurant hat es nicht geschafft. Ab dem Beginn des heutigen Tages neu starten?");
	}
}
