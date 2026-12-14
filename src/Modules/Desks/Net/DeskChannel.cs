using System.Collections.Generic;
using Kitchen;
using Platforms;
using PlateUpQoL.Core.Settings;
using PlateUpQoL.Core.Settings.Net;
using PlateUpQoL.Desks.Ecs;
using PlateUpQoL.Desks.Logic;

namespace PlateUpQoL.Desks.Net;

/// <summary>
/// <see cref="IDeskTransport"/> over the QoL Core channel (merge-plan §2.6, ops "desk.*"). The desk codec's
/// text rides in a Core envelope: client → host <c>{"op":"desk.op","p":"desk.op|…"}</c>, host → everyone
/// <c>{"op":"desk.snap","p":"desk.snap|…"}</c>. A client whose channel view appears sends Core's hello; the
/// host answers with <see cref="DeskNet.LastSnapshot"/>, so late joiners see the desks at once.
/// </summary>
public sealed class CoreDeskTransport : IDeskTransport
{
	private static bool _installed;

	public bool IsClient => Session.NetworkedPlayState == NetworkedPlayState.Client;

	public bool Connected => !IsClient || CoreChannelView.IsAvailable;

	public void SendToHost(string payload)
	{
		if (!CoreChannelView.Send(ChannelEnvelope.Wrap(DeskCodec.OpTag, payload)))
		{
			DesksModule.Warn("no channel to the host: the edit stays local until the next snapshot");
		}
	}

	public void Broadcast(string payload)
	{
		if (!IsClient)
		{
			CoreChannel.Broadcast(ChannelEnvelope.Wrap(DeskCodec.SnapTag, payload));
		}
	}

	/// <summary>Makes this the transport and hooks the Core channel (once).</summary>
	public static void Install()
	{
		if (_installed)
		{
			return;
		}
		_installed = true;
		DeskNet.Transport = new CoreDeskTransport();
		CoreChannel.RegisterHostOp(DeskCodec.OpTag, text =>
		{
			if (ChannelEnvelope.TryUnwrap(text, out _, out string payload))
			{
				DeskNet.HandleHostMessage(payload);
			}
			// Replies (a refusal's snapshot) go out through Broadcast.
			return null;
		});
		CoreChannel.RegisterClientOp(DeskCodec.SnapTag, text =>
		{
			if (DeskNet.IsClient && ChannelEnvelope.TryUnwrap(text, out _, out string payload))
			{
				DeskNet.HandleClientMessage(payload);
			}
		});
		CoreChannel.RegisterJoinHandler(JoinReplay);
		CoreChannel.ChannelChanged += _ =>
		{
			// Joined someone / left / new host: the previous host's desks no longer apply.
			DeskNet.ClearRemote();
		};
	}

	private static IEnumerable<string> JoinReplay()
	{
		if (!DeskHost.Live || DeskNet.LastSnapshot == null)
		{
			return null;
		}
		return new[] { ChannelEnvelope.Wrap(DeskCodec.SnapTag, DeskNet.LastSnapshot) };
	}
}
