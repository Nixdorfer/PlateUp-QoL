using System;
using Kitchen;
using KitchenMods;
using PlateUpQoL.Core.Net;
using Unity.Entities;
using UnityEngine;

namespace PlateUpQoL.Core.Interact;

/// <summary>
/// The single Notify (L key) interaction of the mod (design §1 "Ping 路由", WP10). Any interaction mode (day and night), before the
/// vanilla appliance info card: asks the registered <see cref="IQolPingHandler"/>s (module gate, priority); a hit runs the
/// handler's Open, marks the attempt Performed (so the vanilla info card and the other Notify systems skip it; the ping marker of
/// MakePing still appears on release) and pushes <c>ping.open {player, tile, kind, state}</c>. No handler matches, or the chosen
/// handler's Open throws = nothing changes (vanilla): Open runs inside IsPossible because the base class marks a Notify Performed
/// whenever IsPossible says yes. Ordered before every vanilla Notify info system (appliance, cabinet, blueprint desk).
/// No window for a player in crane (build) mode or with captured input.
/// Core: never switched off as a whole; each handler is gated by its own module (QolGate), so with every module off this system
/// never touches an attempt.
/// </summary>
[UpdateBefore(typeof(ShowPingedApplianceInfo))]
[UpdateBefore(typeof(ShowPingedCabinetInfo))]
[UpdateBefore(typeof(ShowPingedBlueprintDeskInfo))]
public class QolPingSystem : InteractionSystem, IModSystem
{
	private IQolPingHandler Chosen;

	private IntVector3 ChosenTile;

	private string ChosenState;

	private static bool LoggedError;

	protected override InteractionType RequiredType => InteractionType.Notify;

	protected override bool AllowAnyMode => true;

	protected override bool BeforeRun()
	{
		return QolPingRouter.Count > 0;
	}

	protected override bool IsPossible(ref InteractionData data)
	{
		Chosen = null;
		if (!data.ShouldAct)
		{
			return false;
		}
		try
		{
			EntityContext ctx = data.Context;
			Entity player = data.Interactor;
			bool crane = ctx.Has<CIsCraneMode>(player);
			bool captured = ctx.Has<CInputData>(player) && ctx.Get<CInputData>(player).IsCaptured;
			if (!QolPingRules.PlayerMayOpen(crane, captured))
			{
				QolPingRouter.GuardedCount++;
				return false;
			}
			Entity target = data.Target;
			Vector3 at = data.Attempt.Location;
			if (target != Entity.Null && ctx.Has<CPosition>(target))
			{
				at = ctx.Get<CPosition>(target).Position;
			}
			else
			{
				target = Entity.Null;
			}
			IntVector3 tile = new IntVector3(QolPingRules.Tile(at.x), 0, QolPingRules.Tile(at.z));
			int playerId = ctx.Has<CPlayer>(player) ? ctx.Get<CPlayer>(player).ID : 0;
			QolPingRouter.LastPlayerId = playerId;
			QolPingRouter.LastViaPointer = SafeViaPointer(playerId);
			QolPingRouter.LastViaGamepad = SafeViaGamepad(playerId);
			IQolPingHandler handler = QolPingRouter.Choose(ctx, target, tile);
			if (handler == null)
			{
				return false;
			}
			// Open here, not in Perform: a throwing Open must leave the attempt alone (vanilla info card), and the base class
			// sets Result = Performed after Perform no matter what.
			string state;
			try
			{
				state = handler.Open(ctx, player, target, tile) ?? "";
			}
			catch (Exception ex)
			{
				QolPingRouter.Report(handler, ex);
				return false;
			}
			Chosen = handler;
			ChosenTile = tile;
			ChosenState = state;
			return true;
		}
		catch (Exception ex)
		{
			LogOnce(ex);
			Chosen = null;
			return false;
		}
	}

	protected override void Perform(ref InteractionData data)
	{
		IQolPingHandler handler = Chosen;
		string state = ChosenState ?? "";
		Chosen = null;
		ChosenState = null;
		if (handler == null)
		{
			return;
		}
		QolPingOpen open = new QolPingOpen
		{
			Player = QolPingRouter.LastPlayerId,
			X = ChosenTile.x,
			Z = ChosenTile.z,
			Kind = handler.Kind,
			State = state
		};
		QolPingRouter.LastOpened = open;
		try
		{
			QolNet.Push(QolNetTopics.PingOpen, QolPingRules.Format(open));
		}
		catch (Exception ex)
		{
			LogOnce(ex);
		}
	}

	private static bool SafeViaPointer(int playerId)
	{
		try
		{
			return QolPingRouter.ViaPointer(playerId);
		}
		catch (Exception)
		{
			return false;
		}
	}

	private static bool SafeViaGamepad(int playerId)
	{
		try
		{
			return QolPingRouter.IsLocalGamepad(playerId);
		}
		catch (Exception)
		{
			return false;
		}
	}

	private static void LogOnce(Exception ex)
	{
		if (!LoggedError)
		{
			LoggedError = true;
			Debug.LogError("[QoL] ping system failed: " + ex);
		}
	}
}
