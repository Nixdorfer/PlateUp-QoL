using KitchenData;
using KitchenMods;
using PlateUpQoL.Core;
using PlateUpQoL.Core.Modules;
using PlateUpQoL.Core.Settings.Registry;
using UnityEngine;

namespace PlateUpQoL.Tables;

/// <summary>
/// Entry of the dining tables module (WP06, design §2 D1): tables join only with the same facing axis. Everything is host ECS
/// (Harmony on AssembleTableSets.JoinTableSets and PickUpAndDropAppliance.PerformDrop, two systems) plus a client-side axis
/// overlay. Nothing is written into a save: the facing is the vanilla CPosition.Rotation, so without QoL the game simply joins
/// every touching table again. Hot (decision 7): with the gate or the rule off, every patch and system is vanilla.
/// The [HarmonyPatch] classes of this namespace are applied by <see cref="ModuleRegistry"/>.
/// </summary>
public sealed class TablesModule : IQolModule
{
	public const string LogPrefix = "[QoL/Tables] ";

	public string Id => ModuleIds.Tables;

	public string Namespace => "PlateUpQoL.Tables";

	/// <summary>The joining rule runs: module gate open and F1 "join only with the same facing" on (host setting).</summary>
	public static bool RuleOn => QolGate.Tables && TablesSettings.SameAxisOn;

	public void PostActivate(Main main, Mod mod)
	{
		View.TablesAxisOverlay.Keep();
		SelfTest.TablesSelfTest.StartIfRequested();
		Log("initialised");
	}

	public void OnGameDataBuilt(GameData data)
	{
		Ecs.TablesGame.ResetCache();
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
