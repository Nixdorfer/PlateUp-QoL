using System;
using PlateUpQoL.Desks.Ecs;
using PlateUpQoL.Desks.Logic;

namespace PlateUpQoL.Desks.Net;

/// <summary>
/// The pipe to the host: <see cref="CoreDeskTransport" /> (the QoL Core channel, ops "desk.*"; merge-plan §2.6).
/// </summary>
public interface IDeskTransport
{
	/// <summary>This machine joined someone else's game.</summary>
	bool IsClient { get; }

	/// <summary>Requests can reach the host (always true on the host).</summary>
	bool Connected { get; }

	/// <summary>Client -> host: one "desk.op|…" request.</summary>
	void SendToHost(string payload);

	/// <summary>Host -> every client: one "desk.snap|…" snapshot (also re-sent to late joiners by the channel).</summary>
	void Broadcast(string payload);
}

/// <summary>
/// Host-authoritative sync (desks.md §5, decision 6). The host applies every edit to <see cref="DeskHost.Model" />
/// and broadcasts a snapshot when its version moves; a client applies its own edit optimistically and then takes
/// whatever snapshot the host sends.
/// </summary>
public static class DeskNet
{
	public static IDeskTransport Transport = new CoreDeskTransport();

	private static DeskModel _remote;

	/// <summary>Client: the host's last snapshot as received (no optimistic edits in it).</summary>
	private static DeskModel _confirmed;

	private static readonly EditConfirm _confirm = new EditConfirm();

	/// <summary>The view changed (new snapshot or local edit). Main thread.</summary>
	public static event Action Changed;

	/// <summary>Client: an edit was not confirmed by the host in time and was undone. Main thread.</summary>
	public static event Action EditLost;

	/// <summary>Last snapshot sent by the host (for the channel to replay to late joiners).</summary>
	public static string LastSnapshot { get; private set; }

	public static bool IsClient
	{
		get
		{
			try
			{
				return Transport != null && Transport.IsClient;
			}
			catch
			{
				return false;
			}
		}
	}

	/// <summary>What the F5 window shows: the host's live model, or the client's copy (null outside a restaurant / before the first snapshot).</summary>
	public static DeskModel View => IsClient ? RemoteView() : (DeskHost.Live ? DeskHost.Model : null);

	private static DeskModel RemoteView()
	{
		if (_confirm.Expired(UnityEngine.Time.realtimeSinceStartup))
		{
			// No snapshot since the edit: the host never applied it. Show what the host really has.
			_remote = _confirmed?.Clone();
			DesksModule.Warn("the host did not confirm a desk edit within " + EditConfirm.Timeout + " s: undone");
			EditLost?.Invoke();
			Changed?.Invoke();
		}
		return _remote;
	}

	public static bool CanEdit => !IsClient || (Transport != null && Transport.Connected);

	/// <summary>An edit from this machine's F5 window.</summary>
	public static void Request(DeskOp op)
	{
		if (!IsClient)
		{
			if (DeskHost.Live && DeskOps.Apply(DeskHost.Model, op))
			{
				Changed?.Invoke();
			}
			return;
		}
		if (_remote != null && DeskOps.Apply(_remote, op))
		{
			Changed?.Invoke();
		}
		_confirm.Sent(UnityEngine.Time.realtimeSinceStartup);
		Transport?.SendToHost(DeskCodec.EncodeOp(op));
	}

	/// <summary>Host: a payload a client sent on the channel. True when it was a desk message (handled or refused).</summary>
	public static bool HandleHostMessage(string payload)
	{
		if (payload == null || !payload.StartsWith(DeskCodec.Prefix, StringComparison.Ordinal))
		{
			return false;
		}
		if (!DesksModule.Active || !DeskHost.Live || !DesksSettings.ClientsCanEdit)
		{
			// Refused: the next snapshot (sent now) undoes the client's optimistic edit.
			if (DeskHost.Live)
			{
				PublishFromHost(DeskHost.Model);
			}
			return true;
		}
		bool applied = DeskCodec.TryDecodeOp(payload, out var op) && DeskOps.Apply(DeskHost.Model, op);
		if (applied)
		{
			Changed?.Invoke();
			if (op.Type == DeskOpType.Choose)
			{
				DesksModule.Log("client chose cabinet " + op.Cab + (op.Arg != 0 ? " enchant " : " upgrade ") + op.Arg2);
			}
		}
		else
		{
			DesksModule.Log("client desk edit changed nothing: " + payload);
		}
		// Always answer: the snapshot confirms the edit (or undoes it on the client).
		PublishFromHost(DeskHost.Model);
		return true;
	}

	/// <summary>Client: a payload the host broadcast. True when it was a desk snapshot.</summary>
	public static bool HandleClientMessage(string payload)
	{
		if (payload == null || !payload.StartsWith(DeskCodec.SnapTag, StringComparison.Ordinal))
		{
			return false;
		}
		if (DeskCodec.TryDecodeSnapshot(payload, out var model))
		{
			_confirmed = model;
			_remote = model.Clone();
			_confirm.Confirmed();
			Changed?.Invoke();
		}
		return true;
	}

	/// <summary>Client left the game: forget the host's state.</summary>
	public static void ClearRemote()
	{
		_remote = null;
		_confirmed = null;
		_confirm.Confirmed();
		Changed?.Invoke();
	}

	internal static void PublishFromHost(DeskModel model)
	{
		LastSnapshot = DeskCodec.EncodeSnapshot(model);
		try
		{
			Transport?.Broadcast(LastSnapshot);
		}
		catch (Exception ex)
		{
			DesksModule.Warn("broadcast failed: " + ex.Message);
		}
		Changed?.Invoke();
	}
}
