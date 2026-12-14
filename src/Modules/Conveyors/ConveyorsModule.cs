using System;
using KitchenData;
using KitchenMods;
using PlateUpQoL.Conveyors.Ecs;
using PlateUpQoL.Conveyors.Gdo;
using PlateUpQoL.Conveyors.UI;
using PlateUpQoL.Core;
using PlateUpQoL.Core.Gdo;
using PlateUpQoL.Core.Modules;
using UnityEngine;

namespace PlateUpQoL.Conveyors;

/// <summary>
/// Entry of the conveyors module (WP12, design §2 B):
/// <list type="bullet">
/// <item>B1: L on a smart grabber → filter grid (item pictures + names, search, this run / all, clear); the clear needs the
/// <see cref="ConveyItemsViewClearPatch"/> view fix;</item>
/// <item>B2: L on a corner grabber → four-sided bubble (left click = out / blue, right click = in / red);</item>
/// <item>B3: the smart corner grabber (<see cref="SmartCornerAppliance"/>, fixed id), saved as a vanilla corner grabber through
/// <see cref="QolGdoSaveSwap"/>, in the shop (Automation, smart grabber price / rarity) and in the upgrade lists of the smart and the
/// corner grabber while the module is on.</item>
/// </list>
/// Everything is written into vanilla components (no new save component). Hot (decision 7): with the gate closed the ping handler,
/// <c>conv.set</c> and the listener are off (vanilla ping / info card), the smart corner leaves the shop and the upgrade lists;
/// placed ones keep working like any appliance, filters and directions already set stay.
/// The [HarmonyPatch] classes of this namespace are applied by <see cref="ModuleRegistry"/>.
/// </summary>
public sealed class ConveyorsModule : IQolModule
{
	public const string LogPrefix = "[QoL/Conveyors] ";

	public const string SwapKey = "conveyors.smartCorner";

	public string Id => ModuleIds.Conveyors;

	public string Namespace => "PlateUpQoL.Conveyors";

	/// <summary>Id of the registered smart corner (0 = registration failed).</summary>
	public static int SmartCornerId { get; private set; }

	public void PostActivate(Main main, Mod mod)
	{
		try
		{
			SmartCornerAppliance gdo = main.AddGameDataObject<SmartCornerAppliance>();
			SmartCornerId = gdo.ID;
			QolGdoSaveSwap.Register(SmartCornerId, SmartCornerAppliance.GrabberRotatable, SwapKey);
		}
		catch (Exception ex)
		{
			Warn("smart corner grabber registration failed: " + ex);
		}
		ConveyorsHost.Register();
		ConveyorUi.Listen();
		SelfTest.ConveyorsSelfTest.StartIfRequested();
		Log("initialised (smart corner id " + SmartCornerId + ")");
	}

	public void OnGameDataBuilt(GameData data)
	{
		ConveyorCatalog.ResetNames();
		try
		{
			SmartCornerShop.Apply(QolGate.Conveyors);
		}
		catch (Exception ex)
		{
			Warn("smart corner shop links failed: " + ex.Message);
		}
	}

	internal static void Log(string message)
	{
		Debug.Log(LogPrefix + message);
	}

	internal static void Warn(string message)
	{
		Debug.LogWarning(LogPrefix + message);
	}
}
