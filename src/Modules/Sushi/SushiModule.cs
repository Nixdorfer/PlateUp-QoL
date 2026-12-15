using System;
using System.Collections.Generic;
using Kitchen;
using KitchenData;
using KitchenMods;
using PlateUpQoL.Builder.Pointer;
using PlateUpQoL.Core;
using PlateUpQoL.Core.Gdo;
using PlateUpQoL.Core.Interact;
using PlateUpQoL.Core.Modules;
using PlateUpQoL.Sushi.Editor;
using PlateUpQoL.Sushi.Gdo;
using PlateUpQoL.Sushi.Runtime;
using Unity.Entities;
using UnityEngine;

namespace PlateUpQoL.Sushi;

/// <summary>
/// Entry of the conveyor sushi module (batch 3 WP14, design §H, single player P1 + P2). Three KitchenLib appliances
/// (<see cref="SushiConsoleAppliance"/> saved as the Ordering Terminal, the belt tile proxy and the belt plate, both
/// CDoNotPersist), host systems in <c>PlateUpQoL.Sushi.Ecs</c> (build / move / pushers + grabbers / customers / players), the
/// belt editor as a document of the F8 editor (<see cref="SushiEditorDocument"/>, opened by L at the console or a belt) and the
/// side file (…/PlateUpQoL/sushi). Module off (F1): the belt's proxies and plates are removed (the track is kept and validated again when switched on), pushers / grabbers / customers /
/// players behave as vanilla, the console is not sold. WP16: multiplayer (<see cref="Net.SushiNet"/>: sushi.track / sushi.phase pushes,
/// sushi.site / sushi.apply requests of a client's editor), doors the lanes pass become hatches, the F8 guard against walls / doors
/// on crossed edges and the hidden hatch walls under the belt (<see cref="Net.SushiDoors"/>, <see cref="Net.SushiHatches"/>).
/// </summary>
public sealed class SushiModule : IQolModule
{
	public const string LogPrefix = "[QoL/Sushi] ";

	/// <summary>Side-file key of the console's save swap.</summary>
	public const string ConsoleSidecarKey = "sushi.console";

	/// <summary>Ping kind (QolPingRouter): L at the console / a belt tile opens the belt editor.</summary>
	public const string PingKind = "sushi";

	public string Id => ModuleIds.Sushi;

	public string Namespace => "PlateUpQoL.Sushi";

	private static readonly HashSet<string> Warned = new HashSet<string>();

	public void PostActivate(Main main, Mod mod)
	{
		try
		{
			SushiConsoleAppliance console = main.AddGameDataObject<SushiConsoleAppliance>();
			SushiTileAppliance tile = main.AddGameDataObject<SushiTileAppliance>();
			SushiCarrierAppliance carrier = main.AddGameDataObject<SushiCarrierAppliance>();
			SushiGdo.ConsoleId = console.ID;
			SushiGdo.TileId = tile.ID;
			SushiGdo.CarrierId = carrier.ID;
			QolGdoSaveSwap.Register(console.ID, SushiGdo.OrderingTerminalId, ConsoleSidecarKey);
			Log("appliances registered: console " + console.ID + ", tile " + tile.ID + ", plate " + carrier.ID);
		}
		catch (Exception ex)
		{
			Debug.LogError(LogPrefix + "appliance registration failed: " + ex);
		}
		try
		{
			QolPingRouter.Register(ModuleIds.Sushi, PingKind, 50, PingMatches, (ctx, player, target, t) => "");
			QolPingRouter.Listen(ModuleIds.Sushi, PingKind, _ => SushiEditorDocument.Open());
			PointerInteractionSystem.TopTransparent = (em, e) => QolGate.Sushi && SushiHost.IsProxy(e);
			PointerInteractionSystem.ReachOver = (em, px, pz, tx, tz) => Ecs.SushiReach.Bonus(px, pz, tx, tz);
			PointerInteractionSystem.TopSolidAt = (em, e, x, z) => QolGate.Sushi && SushiHost.IsProxy(e) && SushiHost.Track.CoversPoint(new Geometry.SushiVec2(x, z));
		}
		catch (Exception ex)
		{
			Debug.LogError(LogPrefix + "ping / pointer hook failed: " + ex);
		}
		try
		{
			Net.SushiNet.Register();
			Net.SushiDoors.Register();
			Net.SushiClientDriver.Keep();
		}
		catch (Exception ex)
		{
			Debug.LogError(LogPrefix + "multiplayer / door hooks failed: " + ex);
		}
		SelfTest.SushiSelfTest.StartIfRequested();
		SelfTest.SushiNetSelfTest.StartIfRequested();
	}

	public void OnGameDataBuilt(GameData data)
	{
		Log("game data built: console " + (SushiGdo.Console != null) + " (topper " + SushiGdo.TopperAttached + "), tile " + (SushiGdo.Tile != null) + ", plate " + (SushiGdo.Carrier != null) + (SushiGdo.Problem.Length > 0 ? " (" + SushiGdo.Problem + ")" : ""));
	}

	/// <summary>Host: the ping targets the console or a belt tile (proxy).</summary>
	internal static bool PingMatches(EntityContext ctx, Entity target, IntVector3 tile)
	{
		if (target == Entity.Null || !ctx.Require<CAppliance>(target, out CAppliance a))
		{
			return false;
		}
		return a.ID != 0 && (a.ID == SushiGdo.ConsoleId || a.ID == SushiGdo.TileId);
	}

	public static void Log(string message)
	{
		Debug.Log(LogPrefix + message);
	}

	public static void Warn(string message)
	{
		Debug.LogWarning(LogPrefix + message);
	}

	/// <summary>Logs an exception of one place once (views / systems run every frame).</summary>
	public static void WarnOnce(string where, Exception ex)
	{
		if (Warned.Add(where))
		{
			Debug.LogError(LogPrefix + where + " failed: " + ex);
		}
	}
}
