using System;
using System.Collections.Generic;
using KitchenData;
using KitchenMods;
using PlateUpQoL.Core;
using PlateUpQoL.Core.Gdo;
using PlateUpQoL.Core.Modules;
using PlateUpQoL.Core.Net;
using PlateUpQoL.OrderHud;
using PlateUpQoL.Takeout.Ecs;
using PlateUpQoL.Takeout.Gdo;
using PlateUpQoL.Takeout.View;
using UnityEngine;

namespace PlateUpQoL.Takeout;

/// <summary>
/// Entry of the Edge Riders takeout module (WP15, design §2 G, user U1 / U7). A KitchenLib custom appliance (<see cref="TakeoutShelfAppliance"/>,
/// registered at start-up whatever the switch says), saved as a vanilla Countertop by <see cref="QolGdoSaveSwap"/>; host systems in
/// <c>PlateUpQoL.Takeout.Ecs</c> (placement, orders, patience, delivery, night check, shop); every player shows riders, the hidden wall and
/// order bubbles from the <c>takeout.state</c> push. Module off (F1 hot switch): no orders (open ones are cancelled without a penalty),
/// the shelf is not sold, placed shelves work as plain counters, the Leftovers Bag Station is sold again. No save component of its own.
/// </summary>
public sealed class TakeoutModule : IQolModule
{
	public const string LogPrefix = "[QoL/Takeout] ";

	/// <summary>Side-file key of the save swap.</summary>
	public const string SidecarKey = "takeout.shelf";

	private static readonly HashSet<string> Warned = new HashSet<string>();

	public string Id => ModuleIds.Takeout;

	public string Namespace => "PlateUpQoL.Takeout";

	public void PostActivate(Main main, Mod mod)
	{
		try
		{
			TakeoutShelfAppliance shelf = main.AddGameDataObject<TakeoutShelfAppliance>();
			TakeoutShelfGdo.Id = shelf.ID;
			QolGdoSaveSwap.Register(shelf.ID, TakeoutGame.CountertopId, SidecarKey);
			Debug.Log(LogPrefix + "takeout shelf registered, id " + shelf.ID);
		}
		catch (Exception ex)
		{
			Debug.LogError(LogPrefix + "takeout shelf registration failed: " + ex);
		}
		QolNet.Subscribe(ModuleIds.Takeout, QolNetTopics.TakeoutState, TakeoutClient.OnPush);
		OrderHudSources.Register(ModuleIds.Takeout, TakeoutHudSource.Instance);
		TakeoutBubbles.Keep();
		SelfTest.TakeoutSelfTest.StartIfRequested();
	}

	public void OnGameDataBuilt(GameData data)
	{
		if (TakeoutShelfGdo.Id != 0 && data != null && data.TryGet<Appliance>(TakeoutShelfGdo.Id, out Appliance gdo, warn_if_fail: false))
		{
			TakeoutShelfGdo.Registered = gdo;
		}
		int price = TakeoutShelfGdo.ApplyPrice();
		Debug.Log(LogPrefix + "game data built: shelf " + (TakeoutShelfGdo.Registered != null) + ", price " + price + ", model " + TakeoutShelfPrefab.ModelAttached + ", colliders replaced " + TakeoutShelfPrefab.CollidersReplaced + ", hold point moved " + TakeoutShelfPrefab.HoldPointMoved + (TakeoutShelfPrefab.Problem.Length > 0 ? " (" + TakeoutShelfPrefab.Problem + ")" : ""));
	}

	/// <summary>Logs a warning once per message.</summary>
	internal static void Warn(string message)
	{
		if (Warned.Add(message))
		{
			Debug.LogWarning(LogPrefix + message);
		}
	}
}
