using System;
using KitchenData;
using KitchenMods;
using PlateUpQoL.Core;
using PlateUpQoL.Core.Gdo;
using PlateUpQoL.Core.Modules;
using UnityEngine;

namespace PlateUpQoL.Dishes;

/// <summary>
/// Entry of the dishes module (WP19, design §2.K.3 / K-U4): the Dish Cabinet, an upright dishwasher for 8 plates. A KitchenLib
/// custom appliance (<see cref="DishCabinetAppliance"/>, registered at start-up whatever the switch says: a custom GDO cannot
/// come and go at runtime), saved as the vanilla Dish Washer by <see cref="QolGdoSaveSwap"/>, plus three host systems in
/// <c>PlateUpQoL.Dishes.Ecs</c> (wash duration + start when full, unload to a plate stack, shop filter). Module off: not sold, no
/// Dish Washer upgrade, the systems stop; placed cabinets keep working with vanilla components (same rule as the smart corner).
/// No save component, no network topic (vanilla views sync the provider and the progress bar).
/// </summary>
public sealed class DishesModule : IQolModule
{
	public const string LogPrefix = "[QoL/Dishes] ";

	/// <summary>Side-file key of the save swap (design §2.K.3).</summary>
	public const string SidecarKey = "dish.cabinet";

	public string Id => ModuleIds.Dishes;

	public string Namespace => "PlateUpQoL.Dishes";

	public void PostActivate(Main main, Mod mod)
	{
		try
		{
			DishCabinetAppliance cabinet = main.AddGameDataObject<DishCabinetAppliance>();
			DishCabinetGdo.Id = cabinet.ID;
			QolGdoSaveSwap.Register(cabinet.ID, DishCabinetGdo.DishWasherId, SidecarKey);
			Debug.Log(LogPrefix + "Dish Cabinet registered, id " + cabinet.ID);
		}
		catch (Exception ex)
		{
			Debug.LogError(LogPrefix + "Dish Cabinet registration failed: " + ex);
		}
		SelfTest.DishSelfTest.StartIfRequested();
	}

	public void OnGameDataBuilt(GameData data)
	{
		if (DishCabinetGdo.Id != 0 && data != null && data.TryGet<Appliance>(DishCabinetGdo.Id, out Appliance gdo, warn_if_fail: false))
		{
			DishCabinetGdo.Registered = gdo;
			// Appliance.SetupForGame clears IsAnUpgrade and SetupFinal only marks upgrades already listed then (the link comes after).
			gdo.IsAnUpgrade = true;
		}
		DishCabinetGdo.SyncUpgrade(QolGate.Dishes);
		Debug.Log(LogPrefix + "game data built: cabinet " + (DishCabinetGdo.Registered != null) + ", vanilla wash " + DishCabinetGdo.VanillaTotal + " s, upgrade link " + DishCabinetGdo.UpgradeLinked + ", prefab model " + DishCabinetPrefab.ModelAttached + " slots " + DishCabinetPrefab.Slots + (DishCabinetPrefab.Problem.Length > 0 ? " (" + DishCabinetPrefab.Problem + ")" : ""));
	}
}
