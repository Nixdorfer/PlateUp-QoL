using System.Collections.Generic;
using KitchenData;
using KitchenMods;
using PlateUpQoL.Core.Modules;
using PlateUpQoL.Core.Net;
using UnityEngine;

namespace PlateUpQoL.OrderHud;

/// <summary>
/// Entry of the top order bar (WP13, design §2 G2, user U4). Not a switchable module (ModuleIds.Ungated, design §4.2 "门控 Core"): the
/// host collector (<see cref="OrderHudCollector"/>) only reads vanilla orders and pushes <c>orders.hud</c>; every player draws the bar
/// (<see cref="OrderHudView"/>) and hides it with the per-player F1 switch <c>orderHud.enabled</c> (System › Interface, with
/// <c>orderHud.maxCells</c>). Other modules add cells through <see cref="OrderHudSources"/> (takeout, WP15). No Harmony patch, no
/// component, no save data. Found by <see cref="ModuleRegistry"/> (id outside the module table, so no F1 module row).
/// </summary>
public sealed class OrderHudModule : IQolModule
{
	public const string Id = "orderHud";

	public const string LogPrefix = "[QoL/OrderHud] ";

	private static readonly HashSet<string> Warned = new HashSet<string>();

	string IQolModule.Id => Id;

	public string Namespace => "PlateUpQoL.OrderHud";

	public void PostActivate(Main main, Mod mod)
	{
		// Topic owner "core" (QolNetTopics.Reserved): the bar is never switched off by a module gate.
		QolNet.Subscribe("core", QolNetTopics.OrdersHud, OrderHudView.OnPush);
		OrderHudView.Keep();
		SelfTest.OrderHudSelfTest.StartIfRequested();
		Debug.Log(LogPrefix + "initialised");
	}

	public void OnGameDataBuilt(GameData data)
	{
	}

	/// <summary>Logs a warning once per key.</summary>
	internal static void WarnOnce(string key, string message)
	{
		if (Warned.Add(key))
		{
			Debug.LogWarning(LogPrefix + message);
		}
	}
}
