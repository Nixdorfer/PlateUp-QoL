using System;
using System.Collections.Generic;
using HarmonyLib;
using Kitchen;
using Kitchen.Modules;
using UnityEngine;

namespace PlateUpQoL.Cards.Patches;

/// <summary>In a restaurant, the pause menu's "Active Cards" entry opens the cards window on "In this run".</summary>
[HarmonyPatch(typeof(PlayerPauseView), "SetupMenus")]
internal static class ActiveCardsMenu_Patch
{
	[HarmonyPostfix]
	[HarmonyPriority(0)]
	private static void RegisterCurrentCardsMenu(Dictionary<Type, Menu<MenuAction>> ___Menus, Transform ___ButtonContainer, ModuleList ___ModuleList)
	{
		if (!global::PlateUpQoL.Core.QolGate.Cards) return;
		if (___Menus.TryGetValue(typeof(CardListMenu), out var value) && CanReplaceMenu(GameInfo.CurrentScene, value?.GetType()))
		{
			___Menus[typeof(CardListMenu)] = new CardsModalLauncherMenu(___ButtonContainer, ___ModuleList, CardsModal.CategoryRun);
		}
	}

	internal static bool CanReplaceMenu(SceneType scene, Type menuType)
	{
		if (scene == SceneType.Kitchen)
		{
			return menuType == typeof(CardListMenu);
		}
		return false;
	}
}
