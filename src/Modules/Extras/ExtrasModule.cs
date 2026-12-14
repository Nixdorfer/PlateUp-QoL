using KitchenData;
using KitchenMods;
using PlateUpQoL.Core;
using PlateUpQoL.Core.Modules;
using UnityEngine;

namespace PlateUpQoL.Extras;

/// <summary>
/// Entry of the conveniences module (WP05, design §2 A): the three Workshop mods merged, rewritten.
/// <list type="bullet">
/// <item>Yard sale (YardSale by SNG Supergirl / TrashToCash by Myles): appliances left outside are sold at the start of the day
/// (host ECS, vanilla components only; price tags drawn by every player from the <c>ys.prices</c> table).</item>
/// <item>Put it back (Put It Back! by IcedMilo): grab with a portion at its source puts it back (host interaction).</item>
/// <item>Counters (CountUp! by Swift / Nova / Penthilus): portions / supply / bin space numbers, read from vanilla view data on each
/// player's machine (Harmony postfixes, no network, no component).</item>
/// </list>
/// Hot (decision 7): with the gate or a feature's F1 switch off, every system and patch is vanilla and the labels disappear.
/// The [HarmonyPatch] classes of this namespace are applied by <see cref="ModuleRegistry"/>.
/// </summary>
public sealed class ExtrasModule : IQolModule
{
	public const string LogPrefix = "[QoL/Extras] ";

	public string Id => ModuleIds.Extras;

	public string Namespace => "PlateUpQoL.Extras";

	public void PostActivate(Main main, Mod mod)
	{
		View.YardSaleTags.Subscribe();
		View.ExtrasOverlay.Keep();
		SelfTest.ExtrasSelfTest.StartIfRequested();
		Log("initialised");
	}

	public void OnGameDataBuilt(GameData data)
	{
		View.CountUpViews.ResetCache();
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
