using System;
using System.Collections.Generic;
using System.Reflection;
using Kitchen;
using PlateUpQoL.Cards.Customs;
using PlateUpQoL.Cards.Helpers;
using KitchenData;
using KitchenLib;
using KitchenLib.Event;
using KitchenMods;
using PreferenceSystem;
using PreferenceSystem.Event;
using UnityEngine;

namespace PlateUpQoL.Cards;

/// <summary>Cards module (was Cards Manager Fix's KitchenLib BaseMod). Core.Main forwards the KitchenLib hooks; patching is done by Core.ModuleRegistry.</summary>
internal static class CardsModule
{
	internal const string MOD_GUID = "com.icedmilo.cardmanagerfix";

	private const string MOD_NAME = "Cards Manager";

	internal const string MOD_VERSION = "2.0.0";

	private const string MOD_AUTHOR = "IcedMilo";

	private const string MOD_GAMEVERSION = ">=1.1.1";

	internal const string CARDS_MANAGER_VARIABLE_PARAMETER_UNLOCK_CARD_UNIQUENAMEID = "IcedMilo.PlateUp.CardsManager:VariableParameterUnlockCard";

	internal const string CARDS_MANAGER_MODULAR_UNLOCK_PACK_UNIQUENAMEID = "IcedMilo.PlateUp.CardsManager:CardsManagerModularUnlockPack";

	internal const string CARDS_MANAGER_COMPOSITE_UNLOCK_PACK_UNIQUENAMEID = "IcedMilo.PlateUp.CardsManager:CardsManagerCompositeUnlockPack";

	internal const string CARDS_MANAGER_TURBO_MODULAR_UNLOCK_PACK_UNIQUENAMEID = "IcedMilo.PlateUp.CardsManager:CardsManagerTurboModularUnlockPack";

	internal const string CARDS_MANAGER_TURBO_COMPOSITE_UNLOCK_PACK_UNIQUENAMEID = "IcedMilo.PlateUp.CardsManager:CardsManagerTurboCompositeUnlockPack";

	internal const string CARDS_MANAGER_MODE_PREFERENCE_ID = "Mode";

	internal const string CARDS_MANAGER_RESET_MODE_PREFERENCE_ID = "ResetMode";

	internal const string CARDS_MANAGER_ADD_REMOVE_VALIDITY_CHECKING = "AddRemoveValidityCheck";

	internal const string CARDS_MANAGER_CARD_GROUPS_ENABLED = "CardGroupsEnabled";

	internal const string CARDS_MANAGER_CARD_DAY_INTERVAL = "CardDayInterval";

	internal const string CARDS_MANAGER_ADD_REMOVE_HOLD_DURATION = "AddRemoveHoldDuration";

	internal const string CARDS_MANAGER_ENABLE_DISABLE_HOLD_DURATION = "EnableDisableHoldDuration";

	internal const string CARDS_MANAGER_AUTO_ADD_HOLD_DURATION = "AutoAddHoldDuration";

	internal const string DISH_CARDS_GROUPING_ID = "dishCardsGrouping";

	/// <summary>Legacy manual language preference. Still registered so old preference files load, but ignored: the UI follows the game language.</summary>
	internal const string CARDS_MANAGER_LANGUAGE = "Language";

	/// <summary>Comma-separated IDs of favourite cards (new in 2.0; the per-card keys "&lt;ID&gt;" and "&lt;ID&gt;_AutoAdd" are unchanged).</summary>
	internal const string CARDS_MANAGER_FAVOURITES = "Favourites";

	/// <summary>Increments whenever card preferences change, so cached presentation (auto-add states, the cards window) refreshes.</summary>
	internal static int SettingsRevision { get; private set; }

	internal static PreferenceSystemManager PrefManager;

	internal static bool BlacklistModeEnabled
	{
		get
		{
			int num = PrefManager?.Get<int>("Mode") ?? 0;
			if (num != 1)
			{
				return num == 2;
			}
			return true;
		}
	}

	internal static bool WhitelistModeEnabled => (PrefManager?.Get<int>("Mode") ?? 0) == 2;

	/// <summary>Card selection mode (0 Vanilla, 1 Blacklist, 2 Whitelist) as shown in the UI: the host's on a client.</summary>
	internal static int CardMode
	{
		get
		{
			int value;
			return TryGetPreference<int>("Mode", out value) ? value : 0;
		}
	}

	/// <summary>Reads a preference for the UI: the host's value on a client (request channel), the local one otherwise.</summary>
	internal static bool TryGetPreference<T>(string key, out T value)
	{
		if (Net.CardsNet.TryReadMirror<T>(key, out value))
		{
			return true;
		}
		value = default(T);
		return PrefManager != null && PrefManager.TryGet<T>(key, out value);
	}

	internal static HashSet<int> StartingUnlocks { get; private set; } = new HashSet<int>();

	internal static void OnGameDataBuilt(GameData data)
	{
		StartingUnlocks.Clear();
		foreach (RestaurantSetting item in data.Get<RestaurantSetting>())
		{
			if (item.StartingUnlock != null)
			{
				StartingUnlocks.Add(item.StartingUnlock.ID);
			}
		}
		UnlockHelpers.InvalidateCatalog();
		RegisterPreferences();
	}

	internal static void PostActivate(BaseMod owner, Mod mod)
	{
		LogWarning("com.icedmilo.cardmanagerfix v2.0.0-unofficial build in use!");
		// Created lazily (and recreated if needed) once the game is ticking, so F7 works from the start.
		CardsModal.HookSelfHeal();
		SelfTest.StartIfRequested();
		owner.AddGameDataObject<VariableParameterUnlockCard>();
		owner.AddGameDataObject<CardsManagerModularUnlockPack>();
		owner.AddGameDataObject<CardsManagerCompositeUnlockPack>();
		owner.AddGameDataObject<CardsManagerTurboModularUnlockPack>();
		owner.AddGameDataObject<CardsManagerTurboCompositeUnlockPack>();
		KitchenLib.Event.Events.BuildGameDataEvent = (EventHandler<BuildGameDataEventArgs>)Delegate.Combine(KitchenLib.Event.Events.BuildGameDataEvent, (EventHandler<BuildGameDataEventArgs>)delegate(object _, BuildGameDataEventArgs args)
		{
			ModularUnlockPack modularUnlockPack = null;
			foreach (CompositeUnlockPack item in args.gamedata.Get<CompositeUnlockPack>())
			{
				if (item?.Packs != null)
				{
					int num = -1;
					int num2 = -1;
					for (int i = 0; i < item.Packs.Count; i++)
					{
						if (!(item.Packs[i] == null))
						{
							switch (item.Packs[i].ID)
							{
							case 1355831133:
								num = i;
								break;
							case 786043106:
								if (modularUnlockPack == null && item.Packs[i] is ModularUnlockPack modularUnlockPack2)
								{
									modularUnlockPack = modularUnlockPack2;
								}
								num2 = i;
								break;
							}
							if (num != -1 && num2 != -1)
							{
								break;
							}
						}
					}
					if (num > -1 && num2 - num > 1 && modularUnlockPack != null)
					{
						item.Packs.RemoveAt(num2);
						item.Packs.Insert(num + 1, modularUnlockPack);
					}
				}
			}
			UnlockHelpers.InvalidateCatalog();
		});
	}

	private static void RegisterPreferences()
	{
		PrefManager = new PreferenceSystemManager("IcedMilo.PlateUp.CardsManager", CMText.Get("modal.title"));
		PrefManager.AddProperty("Mode", 1).AddProperty("ResetMode", 0).AddProperty("CardGroupsEnabled", "ALL")
			.AddProperty("CardDayInterval", -1)
			.AddProperty("AddRemoveValidityCheck", initialValue: true)
			.AddProperty("EnableDisableHoldDuration", 1.5f)
			.AddProperty("AddRemoveHoldDuration", 3f)
			.AddProperty("AutoAddHoldDuration", 3f)
			.AddProperty("dishCardsGrouping", 0)
			.AddProperty("Language", "auto")
			.AddProperty("Favourites", string.Empty);
		AddProperties();
		PrefManager.AddSelfRegisteredSubmenu<CardsManagerSettingsMenu>(CMText.Get("settings"));
		PrefManager.RegisterMenu(PreferenceSystemManager.MenuType.PauseMenu);
		Type rootKey = typeof(PreferenceSystemManager).GetField("_topLevelTypeKey", BindingFlags.Instance | BindingFlags.NonPublic)?.GetValue(PrefManager) as Type;
		if (rootKey == null)
		{
			LogWarning("PreferenceSystem root key changed; using the Cards Manager settings bridge.");
		}
		EventHandler<PreferenceSystem.Event.PreferenceMenu_CreateSubmenusArgs<MenuAction>> b = delegate(object _, PreferenceSystem.Event.PreferenceMenu_CreateSubmenusArgs<MenuAction> args)
		{
			Dictionary<Type, Menu<MenuAction>> menus = args.Menus;
			Type key = rootKey ?? typeof(CardsManagerSettingsMenu);
			if (!menus.TryGetValue(key, out var value) || !(value is CardsManagerSettingsMenu))
			{
				CardsManagerSettingsMenu cardsManagerSettingsMenu = (CardsManagerSettingsMenu)(menus[key] = new CardsManagerSettingsMenu(args.Container, args.Module_list));
				cardsManagerSettingsMenu.CreateSubmenus(ref menus);
			}
		};
		PreferenceSystem.Event.Events.PreferenceMenu_MainMenu_CreateSubmenusEvent = (EventHandler<PreferenceSystem.Event.PreferenceMenu_CreateSubmenusArgs<MenuAction>>)Delegate.Combine(PreferenceSystem.Event.Events.PreferenceMenu_MainMenu_CreateSubmenusEvent, b);
		PreferenceSystem.Event.Events.PreferenceMenu_PauseMenu_CreateSubmenusEvent = (EventHandler<PreferenceSystem.Event.PreferenceMenu_CreateSubmenusArgs<MenuAction>>)Delegate.Combine(PreferenceSystem.Event.Events.PreferenceMenu_PauseMenu_CreateSubmenusEvent, b);
		CMText.RefreshLanguage();
	}

	internal static void NotifyPreferencesChanged()
	{
		CMText.RefreshLanguage();
		UnlockHelpers.InvalidateCatalog();
		BumpSettingsRevision();
	}

	internal static void BumpSettingsRevision()
	{
		SettingsRevision++;
	}

	internal static void ResetCardSettings()
	{
		foreach (Unlock item in UnlockHelpers.GetAllUnlocksEnumerable())
		{
			PrefManager.Set(item.ID.ToString(), UnlockHelpers.GetDefaultEnabledState(item));
			PrefManager.Set(item.ID + "_AutoAdd", value: false);
		}
		PrefManager.Set("Mode", 1);
		PrefManager.Set("ResetMode", 0);
		PrefManager.Set("CardGroupsEnabled", "ALL");
		PrefManager.Set("CardDayInterval", -1);
		PrefManager.Set("AddRemoveValidityCheck", value: true);
		NotifyPreferencesChanged();
	}

	private static void AddProperties()
	{
		foreach (Unlock item in UnlockHelpers.GetAllUnlocksEnumerable())
		{
			PrefManager.AddProperty(item.ID.ToString(), item.IsUnlockable || StartingUnlocks.Contains(item.ID));
			PrefManager.AddProperty(item.ID + "_AutoAdd", initialValue: false);
		}
	}

	internal static void ResetModeToVanilla()
	{
		LogInfo("Resetting mode to Vanilla");
		PrefManager.Set("Mode", 0);
		NotifyPreferencesChanged();
	}

	internal static void LogInfo(string _log)
	{
		Debug.Log("[Cards Manager] " + _log);
	}

	internal static void LogWarning(string _log)
	{
		Debug.LogWarning("[Cards Manager] " + _log);
	}

	internal static void LogError(string _log)
	{
		Debug.LogError("[Cards Manager] " + _log);
	}

	internal static void LogInfo(object _log)
	{
		LogInfo(_log.ToString());
	}

	internal static void LogWarning(object _log)
	{
		LogWarning(_log.ToString());
	}

	internal static void LogError(object _log)
	{
		LogError(_log.ToString());
	}
}
