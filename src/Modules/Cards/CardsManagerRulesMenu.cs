using Kitchen.Modules;
using UnityEngine;

namespace KitchenCardsManager;

internal sealed class CardsManagerRulesMenu : CardsManagerLocalizedMenu
{
	internal CardsManagerRulesMenu(Transform container, ModuleList moduleList)
		: base(container, moduleList)
	{
	}

	protected override void BuildMenu()
	{
		AddLabel(CMText.Get("rules"));
		Setting("reset.mode", "ResetMode", new int[3] { 0, 1, 2 }, CardsManagerLocalizedMenu.Labels("reset.never", "reset.newrun", "reset.hq"));
		Setting("groups", "CardGroupsEnabled", new string[3] { "ALL", "VANILLA", "MODDED" }, CardsManagerLocalizedMenu.Labels("groups.all", "groups.vanilla", "groups.modded"));
		int[] values = new int[12]
		{
			-1, 0, 1, 2, 3, 4, 5, 6, 7, 8,
			9, 10
		};
		string[] labels = new string[12]
		{
			CMText.Get("default"),
			CMText.Get("day.none"),
			"1",
			"2",
			"3",
			"4",
			"5",
			"6",
			"7",
			"8",
			"9",
			"10"
		};
		Setting("day.interval", "CardDayInterval", values, labels);
		Setting("combination", "AddRemoveValidityCheck", new bool[2] { true, false }, CardsManagerLocalizedMenu.Labels("combination.prevent", "combination.allow"));
		AddInfo(CMText.Get("combination.help"));
		Back();
	}
}
