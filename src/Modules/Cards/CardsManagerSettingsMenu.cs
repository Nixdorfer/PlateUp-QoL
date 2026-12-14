using System;
using System.Collections.Generic;
using Kitchen;
using Kitchen.Modules;
using KitchenCardsManager.Helpers;
using UnityEngine;

namespace KitchenCardsManager;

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
		if (Main.PrefManager != null && Main.CardMode != BuiltMode)
		{
			QueueRedraw();
		}
		base.Update();
	}

	protected override void BuildMenu()
	{
		BuiltMode = Main.CardMode;
		AddLabel(CMText.Get("title.version", Main.MOD_VERSION));
		Setting("mode", "Mode", new int[3] { 0, 1, 2 }, CardsManagerLocalizedMenu.Labels("mode.vanilla", "mode.blacklist", "mode.whitelist"), 1, redraw: true);
		AddInfo(CMText.Get(Main.CardMode switch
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
