using System;
using KitchenMods;

namespace PlateUpQoL.Picker;

/// <summary>Picker module (was Dory's Appliance Picker's IModInitializer). Patching is done by Core.ModuleRegistry.</summary>
public static class PickerModule
{
	public const string MOD_GUID = "dory.plateup.appliancepicker";

	public const string MOD_NAME = "Dory's Appliance Picker";

	public static bool ShowMenu = false;

	public static void PostActivate(Mod mod)
	{
		try
		{
			SelfTest.StartIfRequested();
		}
		catch (Exception ex)
		{
			UnityEngine.Debug.LogError("[Dory's Appliance Picker] self-test failed to start: " + ex);
		}
	}
}
