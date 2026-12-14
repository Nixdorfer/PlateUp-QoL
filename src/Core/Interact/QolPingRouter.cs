using System;
using System.Collections.Generic;
using Controllers;
using Kitchen;
using Platforms;
using PlateUpQoL.Core.Net;
using Unity.Entities;
using UnityEngine;

namespace PlateUpQoL.Core.Interact;

/// <summary>
/// A module's reaction to the L key (ping) on something it opens a window for (design §1 "Ping 路由", WP10). Runs on the host
/// inside <see cref="QolPingSystem"/> (Notify interaction, any mode, before the vanilla appliance info card). With the pointer
/// (keyboard + mouse, "ping at the pointer" on) the target is whatever is under the mouse at any distance, through walls.
/// </summary>
public interface IQolPingHandler
{
	/// <summary>Module id (<see cref="ModuleIds"/>): while its <see cref="QolGate"/> is closed the handler is skipped (vanilla ping).</summary>
	string Module { get; }

	/// <summary>Kind sent in <c>ping.open</c> (1..32 of [a-z0-9._-], e.g. "conv", "sushi"); one handler per kind.</summary>
	string Kind { get; }

	/// <summary>Higher first; equal = registered first wins.</summary>
	int Priority { get; }

	/// <summary>
	/// Host: does this ping belong to the handler? <paramref name="target"/> = the interaction target (may be Entity.Null: empty
	/// floor / something without CIsInteractive under the pointer); <paramref name="tile"/> = the target's tile, else the ping tile.
	/// Must not change anything.
	/// </summary>
	bool Matches(EntityContext ctx, Entity target, IntVector3 tile);

	/// <summary>
	/// Host: the ping is taken (the vanilla info card / other Notify systems do not run for it). Returns the state for the
	/// <c>ping.open</c> push (null = ""); the push goes to every player, the owner of <paramref name="player"/> opens the window.
	/// Throwing = the ping is not taken (vanilla info card), reported once per kind.
	/// </summary>
	string Open(EntityContext ctx, Entity player, Entity target, IntVector3 tile);
}

/// <summary>
/// Registry + client wiring of the ping route (design §1, WP10). Modules call <see cref="Register"/> (host side, at load on every
/// game instance) and <see cref="Listen"/> (client side). One <see cref="QolPingSystem"/> asks the handlers in priority order;
/// a hit marks the interaction Performed and pushes <c>ping.open {player, tile, kind, state}</c>.
/// </summary>
public static class QolPingRouter
{
	private sealed class DelegateHandler : IQolPingHandler
	{
		public string Module { get; set; }

		public string Kind { get; set; }

		public int Priority { get; set; }

		public Func<EntityContext, Entity, IntVector3, bool> MatchFn;

		public Func<EntityContext, Entity, Entity, IntVector3, string> OpenFn;

		public bool Matches(EntityContext ctx, Entity target, IntVector3 tile) => MatchFn(ctx, target, tile);

		public string Open(EntityContext ctx, Entity player, Entity target, IntVector3 tile) => OpenFn?.Invoke(ctx, player, target, tile);
	}

	private static readonly List<IQolPingHandler> Handlers = new List<IQolPingHandler>();

	/// <summary>Client-side listener table (every player).</summary>
	public static readonly QolPingListeners Listeners = new QolPingListeners();

	private static bool Subscribed;

	private static readonly HashSet<string> Faulty = new HashSet<string>();

	/// <summary>
	/// Host: true when the player's last Notify target came from the mouse pointer (keyboard + mouse, ping at pointer on); set by
	/// the Builder pointer feature. Handlers that only make sense with a pointer (e.g. far-away windows) can read it through
	/// <see cref="LastViaPointer"/>.
	/// </summary>
	public static Func<int, bool> ViaPointer = _ => false;

	/// <summary>
	/// Host: whether the ping being handled right now was aimed with the pointer (valid inside Matches / Open). False does NOT mean
	/// gamepad: a keyboard + mouse player with the pointer / "ping at the pointer" off, or with the Builder module off, pings the
	/// vanilla way too. For the design rule "手柄玩家不开" use <see cref="LastViaGamepad"/> (host) and the keyboard-only
	/// <see cref="Listen"/> (default, holds for remote players as well).
	/// </summary>
	public static bool LastViaPointer { get; internal set; }

	/// <summary>
	/// Host: the ping being handled right now comes from a player of this game instance who plays with a gamepad (valid inside
	/// Matches / Open). A handler whose window needs the mouse returns false from Matches then, so that player keeps the vanilla info
	/// card. Remote players: <see cref="RemoteUsesGamepad"/> (unknown = false; their own instance still drops the window through the
	/// keyboard-only listeners, but then nobody shows the vanilla card).
	/// </summary>
	public static bool LastViaGamepad { get; internal set; }

	/// <summary>
	/// Host: the input of a player of another game instance as some module knows it: true = gamepad, false = keyboard + mouse,
	/// null = unknown (default; counts as keyboard). The Builder module answers from the keyboard heartbeat its clients send.
	/// </summary>
	public static Func<int, bool?> RemoteUsesGamepad = _ => null;

	/// <summary>Host: true when the player plays with a gamepad: a local one by the input source, a remote one by <see cref="RemoteUsesGamepad"/>.</summary>
	public static bool IsGamepad(int playerId)
	{
		if (IsLocalPlayer(playerId))
		{
			return UsesGamepad(playerId);
		}
		return RemoteUsesGamepad(playerId) == true;
	}

	/// <summary>Controller check of a local player (true = gamepad). Default: the game's input source.</summary>
	public static Func<int, bool> UsesGamepad = DefaultUsesGamepad;

	/// <summary>Self-test: the local players count as keyboard + mouse.</summary>
	public static bool TestForceKeyboard;

	/// <summary>Host: Notify attempts the router saw but refused for the player state (crane / build mode, captured input); diagnostics.</summary>
	public static int GuardedCount { get; internal set; }

	/// <summary>Host: player id of the ping being handled right now (valid inside Matches / Open).</summary>
	public static int LastPlayerId { get; internal set; }

	/// <summary>Last ping a handler took on this host (self-test / diagnostics).</summary>
	public static QolPingOpen? LastOpened { get; internal set; }

	public static int Count => Handlers.Count;

	/// <summary>Registers (or replaces, same kind) a handler. Idempotent per kind; the registration order of a kind is kept on replace.</summary>
	public static void Register(IQolPingHandler handler)
	{
		if (handler == null || !QolPingRules.ValidKind(handler.Kind))
		{
			throw new ArgumentException("handler with a valid kind is required");
		}
		for (int i = 0; i < Handlers.Count; i++)
		{
			if (Handlers[i].Kind == handler.Kind)
			{
				Handlers[i] = handler;
				return;
			}
		}
		Handlers.Add(handler);
	}

	/// <summary>Delegate form of <see cref="Register(IQolPingHandler)"/>.</summary>
	public static IQolPingHandler Register(string module, string kind, int priority, Func<EntityContext, Entity, IntVector3, bool> matches, Func<EntityContext, Entity, Entity, IntVector3, string> open)
	{
		if (matches == null)
		{
			throw new ArgumentException("matches is required");
		}
		DelegateHandler h = new DelegateHandler
		{
			Module = module,
			Kind = kind,
			Priority = priority,
			MatchFn = matches,
			OpenFn = open
		};
		Register(h);
		return h;
	}

	public static bool Unregister(string kind)
	{
		return Handlers.RemoveAll(h => h.Kind == kind) > 0;
	}

	public static bool IsRegistered(string kind)
	{
		return Handlers.Exists(h => h.Kind == kind);
	}

	/// <summary>
	/// Client: opens the module's window when a ping of <paramref name="kind"/> by a local player arrives.
	/// <paramref name="keyboardOnly"/> (default): not for a local player who plays with a gamepad (design: "手柄玩家不开").
	/// </summary>
	public static void Listen(string module, string kind, Action<QolPingOpen> listener, bool keyboardOnly = true)
	{
		EnsureSubscribed();
		Listeners.Listen(module, kind, listener, keyboardOnly);
	}

	public static bool Unlisten(string kind, Action<QolPingOpen> listener)
	{
		return Listeners.Unlisten(kind, listener);
	}

	/// <summary>Adds a local "no ping window now" condition (the F8 editor, …).</summary>
	public static void AddClientBlocker(Func<bool> blocked)
	{
		Listeners.AddBlocker(blocked);
	}

	/// <summary>Subscribes the listener table to <c>ping.open</c> (module core: never gated; each listener is gated by its own module).</summary>
	public static void EnsureSubscribed()
	{
		if (Subscribed)
		{
			return;
		}
		Subscribed = true;
		Listeners.IsLocalPlayer = IsLocalPlayer;
		Listeners.IsLocalGamepad = IsLocalGamepad;
		Listeners.LogException = Debug.LogException;
		QolNet.Subscribe("core", QolNetTopics.PingOpen, Deliver);
	}

	private static void Deliver(string payload)
	{
		Listeners.Deliver(payload);
	}

	/// <summary>True when the player id belongs to this game instance.</summary>
	public static bool IsLocalPlayer(int playerId)
	{
		Players players = Players.Main;
		// Players.Get of an unknown id returns a default entry that counts as local: check Has first.
		if (players == null || !players.Has(playerId))
		{
			return false;
		}
		return players.Get(playerId).IsLocalUser;
	}

	/// <summary>True when the player belongs to this game instance and plays with a gamepad.</summary>
	public static bool IsLocalGamepad(int playerId)
	{
		return IsLocalPlayer(playerId) && UsesGamepad(playerId);
	}

	private static bool DefaultUsesGamepad(int playerId)
	{
		if (TestForceKeyboard)
		{
			return false;
		}
		BaseInputSource source = InputSourceIdentifier.DefaultInputSource;
		if (source == null)
		{
			return false;
		}
		// Unknown input source / no controller = treat as keyboard (never hide a window by mistake).
		ControllerType c = source.GetCurrentController(playerId);
		const ControllerType pads = ControllerType.Xbox | ControllerType.Playstation | ControllerType.SwitchJoyConL | ControllerType.SwitchJoyConR | ControllerType.SwitchFull;
		return (c & pads) != 0 && (c & (ControllerType.Keyboard | ControllerType.Mouse)) == 0;
	}

	/// <summary>Host: the handler that takes this ping, or null.</summary>
	internal static IQolPingHandler Choose(EntityContext ctx, Entity target, IntVector3 tile)
	{
		if (Handlers.Count == 0)
		{
			return null;
		}
		int i = QolPingRules.Pick(Handlers, h => h.Priority, h => h.Module, QolGate.IsOpen, h => h.Matches(ctx, target, tile), Report);
		return i >= 0 ? Handlers[i] : null;
	}

	internal static void Report(IQolPingHandler handler, Exception ex)
	{
		string kind = handler?.Kind ?? "?";
		if (Faulty.Add(kind))
		{
			Debug.LogError("[QoL] ping handler '" + kind + "' failed (further errors of it are not logged): " + ex);
		}
	}
}
