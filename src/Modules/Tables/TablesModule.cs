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
/// overlay. No new save component: the facing is the vanilla CPosition.Rotation. The vanilla table sets are saved, though, and
/// vanilla never re-merges existing sets: with QoL loaded and the rule off, TablesAxisSplit dissolves every set once (also right
/// after loading) so the game regroups them like vanilla; after uninstalling QoL a set split by the rule stays split until one of
/// its tables is moved. Hot (decision 7): with the gate or the rule off, every patch and system is vanilla.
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
