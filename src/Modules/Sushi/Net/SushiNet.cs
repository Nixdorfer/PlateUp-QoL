using System;
using System.Collections.Generic;
using PlateUpQoL.Core;
using PlateUpQoL.Core.L10n;
using PlateUpQoL.Core.Net;
using PlateUpQoL.Sushi.Geometry;
using PlateUpQoL.Sushi.Logic;
using PlateUpQoL.Sushi.Net.Logic;
using PlateUpQoL.Sushi.Runtime;

namespace PlateUpQoL.Sushi.Net;

/// <summary>
/// Multiplayer of the conveyor sushi (WP16, design §H "联机", P3). Every player runs the belt's views from
/// <see cref="SushiHost"/>: the host fills it itself, a client gets a copy over QolNet:
/// <list type="bullet">
/// <item><c>sushi.track</c> (host push, on change and every 3 s for late joiners): the applied track → <see cref="SushiHost.Set"/> on
/// a client (tile views, plate identity: a plate view finds its loop / slot from its rest position, so no <c>sushi.carriers</c>
/// table is needed);</item>
/// <item><c>sushi.phase</c> (host push, 2 Hz while running, every 2 s otherwise): the loops' phases; the client moves its copy
/// itself and corrects smoothly (<see cref="SushiPhaseSync"/>); plate positions are never sent per plate;</item>
/// <item><c>sushi.site</c> / <c>sushi.apply</c> (client requests): the client's belt editor validates against the host's
/// restaurant and applies through the host's apply (same rules, coins, door conversion) on the track it was drawn on
/// (a newer belt = refused, <see cref="KeyConflict"/>).</item>
/// </list>
/// Module off: QolNet refuses the requests and drops the pushes (vanilla); the views are gated too.
/// </summary>
public static class SushiNet
{
	public const string KeyConflict = "sushi.edit.conflict";

	public const string KeyBusy = "sushi.edit.busy";

	public const string KeyNoHost = "sushi.edit.noHost";

	public const string KeyTimeout = "sushi.edit.timeout";

	/// <summary>Self-test: the belt editor takes the client path (requests over QolNet) even on the host.</summary>
	public static bool ForceRemote;

	/// <summary>The client's phase copy (also used for the self-test's mirror checks).</summary>
	public static readonly SushiPhaseSync Sync = new SushiPhaseSync();

	/// <summary>Host: site requests waiting for <see cref="SushiNetSystem"/> (it has the world).</summary>
	internal static readonly List<QolNetRequest> SiteRequests = new List<QolNetRequest>();

	private static bool _registered;

	private static string _lastTrack;

	private static uint _mirrorHash = SushiWire.Hash(new SushiTrack());

	public static class Stats
	{
		public static int TrackPushesHeard;

		public static int PhasePushesHeard;

		public static int MirrorSets;

		public static int BadPushes;

		public static int RemoteApplies;

		public static int SiteReplies;

		public static int SiteRequestsSent;
	}

	/// <summary>True when this game instance mirrors the host (a client): pushes are applied here.</summary>
	public static bool Mirroring => !QolNet.IsAuthority;

	/// <summary>This game instance joined someone else's game (vanilla session state).</summary>
	public static bool IsClientSession
	{
		get
		{
			try
			{
				return !QolNet.IsAuthority && Kitchen.Session.NetworkedPlayState == Platforms.NetworkedPlayState.Client;
			}
			catch (Exception)
			{
				return false;
			}
		}
	}

	/// <summary>The belt editor talks to the host over QolNet (a client, or the self-test on the host).</summary>
	public static bool Remote => ForceRemote || IsClientSession;

	public static void Register()
	{
		if (_registered)
		{
			return;
		}
		_registered = true;
		QolNet.RegisterHandler(ModuleIds.Sushi, QolNetTopics.SushiApply, HandleApply);
		QolNet.RegisterHandler(ModuleIds.Sushi, QolNetTopics.SushiSite, HandleSite);
		QolNet.Subscribe(ModuleIds.Sushi, QolNetTopics.SushiTrack, OnTrack);
		QolNet.Subscribe(ModuleIds.Sushi, QolNetTopics.SushiPhase, OnPhase);
	}

	// ---------------------------------------------------------------- host handlers

	private static void HandleSite(QolNetRequest r)
	{
		if (SiteRequests.Count >= 16)
		{
			r.Reply(ok: false, null, KeyBusy);
			return;
		}
		SiteRequests.Add(r);
	}

	private static void HandleApply(QolNetRequest r)
	{
		if (!SushiWire.TryDecodeApply(r.Payload, out uint baseHash, out SushiTrack track))
		{
			r.Reply(ok: false, null, SushiApplyRules.KeyFailed);
			return;
		}
		if (baseHash != SushiWire.Hash(SushiHost.Track))
		{
			r.Reply(ok: false, null, KeyConflict);
			return;
		}
		if (SushiHost.Pending != null)
		{
			r.Reply(ok: false, null, KeyBusy);
			return;
		}
		Stats.RemoteApplies++;
		SushiHost.Pending = new SushiHost.ApplyRequest
		{
			Track = track,
			OnDone = delegate(SushiHost.ApplyRequest a)
			{
				if (a.Result == null)
				{
					r.Reply(ok: true, SushiWire.EncodeApplyResult(a.Net, a.DoorsConverted, SushiHost.Track));
				}
				else
				{
					r.Reply(ok: false, null, a.Result);
				}
			}
		};
	}

	// ---------------------------------------------------------------- client mirror

	private static void OnTrack(string payload)
	{
		Stats.TrackPushesHeard++;
		// a repeat of the last push is skipped only while the mirror still holds it: the local track may have been replaced since
		// (own save restored after leaving without ClearMirror, e.g. the session state already back to offline)
		if (!Mirroring || payload == _lastTrack && _mirrorHash == SushiWire.Hash(SushiHost.Track))
		{
			return;
		}
		if (!SushiWire.TryDecodeTrack(payload, out SushiTrack track))
		{
			Stats.BadPushes++;
			SushiModule.Warn("a sushi.track push did not decode (other mod version?)");
			return;
		}
		_lastTrack = payload;
		SetMirror(track);
	}

	private static void OnPhase(string payload)
	{
		Stats.PhasePushesHeard++;
		if (!Mirroring)
		{
			return;
		}
		if (!SushiWire.TryDecodePhase(payload, out SushiPhaseMessage m))
		{
			Stats.BadPushes++;
			return;
		}
		Sync.Receive(m, SushiHost.Layout, _mirrorHash);
	}

	private static void SetMirror(SushiTrack track)
	{
		if (!track.SameAs(SushiHost.Track))
		{
			SushiHost.Set(track);
		}
		_mirrorHash = SushiWire.Hash(SushiHost.Track);
		Sync.Reset();
		Stats.MirrorSets++;
	}

	/// <summary>Client frame: moves the mirrored loops (no-op on the host).</summary>
	public static void ClientTick(float dt)
	{
		if (Mirroring)
		{
			Sync.Tick(SushiHost.Layout, dt);
		}
	}

	/// <summary>Client left the restaurant / the game: forget the host's belt.</summary>
	public static void ClearMirror()
	{
		// a client only: the host's (single player's) belt is its own and is restored by the build system
		if (!IsClientSession)
		{
			return;
		}
		_lastTrack = null;
		SushiHost.Set(new SushiTrack());
		SushiHost.Site = null;
		SushiHost.Balance = null;
		_mirrorHash = SushiWire.Hash(SushiHost.Track);
		Sync.Reset();
	}

	// ---------------------------------------------------------------- client requests (belt editor)

	private static string _siteRequest;

	/// <summary>Asks the host for its site + coins (one at a time). False when the channel is down.</summary>
	public static bool RequestSite()
	{
		if (_siteRequest != null)
		{
			return true;
		}
		string id = QolNet.Send(QolNetTopics.SushiSite, "", delegate(QolNetMessage m)
		{
			_siteRequest = null;
			if (m.Ok && SushiWire.TryDecodeSite(m.Payload, out SushiSiteSnapshot snap))
			{
				SushiHost.Site = snap.Site;
				SushiHost.Balance = snap.Balance;
				SushiHost.SiteReads++;
				Stats.SiteReplies++;
			}
		});
		_siteRequest = id;
		if (id != null)
		{
			Stats.SiteRequestsSent++;
		}
		return id != null;
	}

	/// <summary>
	/// Sends the editor's draft (drawn on <paramref name="baseline"/>) to the host; <paramref name="req"/> is filled when the reply
	/// comes (Done, Result = null or an L10n key, Net, DoorsConverted) and, on a client, the applied track is mirrored at once.
	/// False when the channel is down.
	/// </summary>
	public static bool SendApply(SushiTrack baseline, SushiHost.ApplyRequest req)
	{
		string id = QolNet.Send(QolNetTopics.SushiApply, SushiWire.EncodeApply(SushiWire.Hash(baseline), req.Track), delegate(QolNetMessage m)
		{
			if (m.Ok && SushiWire.TryDecodeApplyResult(m.Payload, out int net, out int doors, out SushiTrack applied))
			{
				if (Mirroring)
				{
					_lastTrack = SushiWire.EncodeTrack(applied);
					SetMirror(applied);
				}
				req.Net = net;
				req.DoorsConverted = doors;
				req.Result = null;
			}
			else
			{
				req.Result = ErrorKey(m.Ok ? null : m.Error);
			}
			req.Done = true;
		});
		return id != null;
	}

	/// <summary>An L10n key for a reply error (module off / time-out / a host key; anything else = failed).</summary>
	public static string ErrorKey(string error)
	{
		if (error == QolNet.ModuleOffError)
		{
			return "sushi.edit.moduleOff";
		}
		if (error == "timeout")
		{
			return KeyTimeout;
		}
		return !string.IsNullOrEmpty(error) && QolText.Has(error) ? error : SushiApplyRules.KeyFailed;
	}
}
