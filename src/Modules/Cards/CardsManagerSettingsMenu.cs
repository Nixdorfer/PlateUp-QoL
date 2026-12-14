using System;
using System.Collections.Generic;
using Kitchen;
using Kitchen.Modules;
using PlateUpQoL.Cards.Helpers;
using UnityEngine;

namespace PlateUpQoL.Cards;

internal sealed class CardsManagerSettingsMenu : CardsManagerLocalizedMenu
{
	internal CardsManagerSettingsMenu(Transform container, ModuleList moduleList)
		: base(container, moduleList)
	{
	}

	private int BuiltMode = int.MinValue;

	public override void Update()
	{
		// The mode can also be switched in the cards window; keep this menu in step.
		if (CardsModule.PrefManager != null && CardsModule.CardMode != BuiltMode)
		{
			QueueRedraw();
		}
		base.Update();
	}

	protected override void BuildMenu()
	{
		BuiltMode = CardsModule.CardMode;
		AddLabel(CMText.Get("title.version", CardsModule.MOD_VERSION));
		Setting("mode", "Mode", new int[3] { 0, 1, 2 }, CardsManagerLocalizedMenu.Labels("mode.vanilla", "mode.blacklist", "mode.whitelist"), 1, redraw: true);
		AddInfo(CMText.Get(CardsModule.CardMode switch
		{
			2 => "mode.whitelist.help", 
			1 => "mode.blacklist.help", 
			_ => "mode.vanilla.help", 
		}));
		string warning = TurboModeResolver.Warning;
		if (!string.IsNullOrEmpty(warning))
		{
			AddInfo(warning);
		}
		AddButton(CMText.Get("cards.open"), delegate
		{
			CardsModal.Open(null);
		});
		AddSubmenuButton(CMText.Get("last.details"), typeof(CardsManagerBrowserResultMenu));
		AddSubmenuButton(CMText.Get("rules"), typeof(CardsManagerRulesMenu));
		AddSubmenuButton(CMText.Get("cards.reset"), typeof(CardsManagerResetMenu));
		Back();
	}

	public override void CreateSubmenus(ref Dictionary<Type, Menu<MenuAction>> menus)
	{
		RegisterSubmenu(ref menus, () => new CardsManagerBrowserResultMenu(Container, ModuleList));
		RegisterSubmenu(ref menus, () => new CardsManagerRulesMenu(Container, ModuleList));
		RegisterSubmenu(ref menus, () => new CardsManagerResetMenu(Container, ModuleList));
	}
}
