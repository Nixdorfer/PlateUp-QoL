namespace PlateUpQoL.Core.L10n;

/// <summary>
/// WP19 texts: the Dish Cabinet (Facilities › Dishwashing) and its shop card. Contract shape <c>Def(key, en, zhHans, de)</c> (WP02;
/// user U3: no Italian, zh-Hant is generated).
/// </summary>
public static partial class QolText
{
	private static void AddDishes()
	{
		Def("page.dishes/cabinet", "Dish Cabinet", "立式洗碗柜", "Geschirrspülschrank");
		Def("set." + "dishes.cabinet.speed", "Dish Cabinet wash speed", "洗碗柜清洗速度", "Spülgeschwindigkeit des Schranks");
		Def("set." + "dishes.cabinet.speed.info", "1× = as long as the vanilla Dish Washer. 0.5× = twice as long, 5× = a fifth.\nApplies from the next wash.", "1× = 与原版洗碗机相同时长。0.5× = 两倍时长，5× = 五分之一时长。\n从下一轮清洗起生效。", "1× = so lange wie die Original-Spülmaschine. 0,5× = doppelt so lange, 5× = ein Fünftel.\nGilt ab dem nächsten Spülgang.");
		Def("set." + "dishes.cabinet.autoStartWhenFull", "Start by itself when full", "装满 8 个自动开机", "Startet voll von selbst");
		Def("set." + "dishes.cabinet.autoStartWhenFull.info", "With 8 dirty plates inside the cabinet starts washing. You can always start it by hand.", "放满 8 个脏盘子后自动开始清洗。随时也可以手动开机。", "Mit 8 schmutzigen Tellern startet der Schrank. Von Hand starten geht immer.");
		Def("set." + "dishes.cabinet.autoUnload", "Unload to a plate stack next to it", "洗完自动放到旁边的盘子堆", "In einen Tellerstapel daneben ausräumen");
		Def("set." + "dishes.cabinet.autoUnload.info", "Clean plates move one by one to a plate stack beside the cabinet (door side first, then right, left, back).", "干净盘子逐个放到柜子旁边的盘子堆（先门前，再右、左、后）。", "Saubere Teller wandern einzeln in einen Tellerstapel neben dem Schrank (zuerst vor der Tür, dann rechts, links, hinten).");

		// ---------------------------------------------------------------- the appliance (shop card / info card, KitchenLib InfoList)
		Def("dishes.cabinet.name", "Dish Cabinet", "立式洗碗柜", "Geschirrspülschrank");
		Def("dishes.cabinet.description", "Washes 8 plates at once", "一次清洗 8 个盘子", "Spült 8 Teller auf einmal");
		Def("dishes.cabinet.section.wash", "Batch wash", "整批清洗", "Ganzer Spülgang");
		Def("dishes.cabinet.section.wash.text", "Holds 8 dirty plates. Interact to wash them all at once; starts by itself when full", "可放 8 个脏盘子。按互动键一次洗完全部；装满会自动开机", "Fasst 8 schmutzige Teller. Interagieren spült alle auf einmal; startet voll von selbst");
		Def("dishes.cabinet.section.unload", "Tidy", "自动收纳", "Ordentlich");
		Def("dishes.cabinet.section.unload.text", "Clean plates go to a plate stack next to it. Leftovers can be tipped into it. Never spills", "洗好的盘子自动放到旁边的盘子堆。可以把剩饭倒进去。不会洒水", "Saubere Teller kommen in einen Tellerstapel daneben. Essensreste kann man hineinkippen. Spritzt nie");
	}
}
