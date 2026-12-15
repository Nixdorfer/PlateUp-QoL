using KitchenData;
using KitchenMods;
using PlateUpQoL.Core;
using PlateUpQoL.Core.Modules;
using UnityEngine;

namespace PlateUpQoL.Buffet;

/// <summary>
/// Entry of the buffet override (WP18, design §2 K + user answers K-U1..K-U6): the vanilla Buffet Counter (+ Heated) and Buffet
/// Platter, with the rules of a real buffet.
/// <list type="bullet">
/// <item>Counters (R1/R2): no plates and no plated food on a buffet; the counters take whole dishes served in portions, the platter
/// single portions (<see cref="Ecs.QolBuffetPlacePrune"/>).</item>
/// <item>Customers (K-U2/K-U3/K-U5/K-U6): a plated order is fetched in trips — a clean plate from a plate stack of the customer's room,
/// then the main portion, then each extra — only once everything is on the buffets; the plate is kept if the food runs out
/// (<see cref="Ecs.QolBuffetPlateProposals"/>, <see cref="Ecs.QolBuffetPieceAccept"/>). State = the vanilla piecemeal order data.</item>
/// <item>Tables (R5/R6): a leaving customer leaves the held plate dirty on the table; buffets no longer let customers sit at dirty
/// tables (F1).</item>
/// <item>Platter size (F1, 3–8) and the counter in the shop every season (F1).</item>
/// <item>Every player sees the held plates (<c>buffet.plates</c>, <see cref="View.BuffetPlateView"/>).</item>
/// </list>
/// Hot: with the gate off every system is vanilla, held plates are given back to their orders.
/// </summary>
public sealed class BuffetModule : IQolModule
{
	public const string LogPrefix = "[QoL/Buffet] ";

	public string Id => ModuleIds.Buffet;

	public string Namespace => "PlateUpQoL.Buffet";

	public void PostActivate(Main main, Mod mod)
	{
		View.BuffetPlateView.Subscribe();
		View.BuffetPlateView.Keep();
		SelfTest.BuffetSelfTest.StartIfRequested();
		Log("initialised");
	}

	public void OnGameDataBuilt(GameData data)
	{
		Ecs.BuffetEcs.ResetCaches();
		Ecs.BuffetShop.Reset();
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
