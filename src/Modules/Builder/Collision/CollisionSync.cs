using System;
using PlateUpQoL.Builder.Options;
using UnityEngine;

namespace PlateUpQoL.Builder.Collision;

/// <summary>
/// Shared collision settings. The host's options decide for everyone: the host pushes them on
/// <see cref="Topic"/> whenever they change (and every few seconds); any player may change one via
/// <see cref="SetOp"/> on the request channel, without approval. Player movement is simulated on
/// each player's own machine, so every machine applies the same pushed flags to its own physics.
/// While a client is connected its menu mirrors the host's values; its own values are kept aside
/// and put back when it hosts / plays alone again, or after a minute without a host (also after a
/// restart). Scene changes keep the host's flags. A group run by an original mod on the host is
/// shared as off (see <see cref="CollisionSession.Shared"/>).
/// </summary>
public static class CollisionSync
{
	public const string Topic = "fb.coll.state";

	public const string SetOp = "fb.coll.set";

	public const string GetOp = "fb.coll.get";

	/// <summary>Host re-push interval (late joiners, lost packets).</summary>
	public const float PushInterval = 5f;

	private const string OwnPrefsKey = "FreeBuild.CollisionOwn";

	/// <summary>Self-test override of the effective flags (null = normal behaviour).</summary>
	public static CollisionFlags? TestOverride;

	/// <summary>Pure state (offline-tested): host flags, menu mirroring, own values.</summary>
	public static readonly CollisionSession Session = new CollisionSession(new GamePrefs())
	{
		OriginalActive = CollisionRules.OriginalActive
	};

	/// <summary>Client: last state pushed by the host.</summary>
	public static CollisionFlags Remote => Session.Remote;

	public static bool RemoteReceived => Session.RemoteReceived;

	public static int PushCount { get; private set; }

	private static CollisionFlags LastPushed;

	private static float NextPush;

	private static bool Registered;

	public static void Register()
	{
		if (Registered)
		{
			return;
		}
		Registered = true;
		NetChannel.RegisterHandler(SetOp, HandleSet);
		NetChannel.RegisterHandler(GetOp, HandleGet);
		NetChannel.Subscribe(Topic, OnPush);
		PointerOptions.CollisionOptionChanged = OnLocalOption;
	}

	/// <summary>True when this game instance is a client of another host.</summary>
	public static bool IsClient => !NetChannel.IsAuthority && NetChannel.Connected;

	/// <summary>Flags in force on this machine right now.</summary>
	public static CollisionFlags Effective => TestOverride ?? Session.Effective(NetChannel.IsAuthority, NetChannel.Connected);

	/// <summary>This player's stored options (host: the shared settings before originals are applied).</summary>
	public static CollisionFlags OwnFlags() => Session.OwnFlags();

	/// <summary>What the host pushes to everyone.</summary>
	public static CollisionFlags SharedFlags() => Session.Shared(Session.OwnFlags());

	/// <summary>Called every frame by <see cref="CollisionRules"/>.</summary>
	public static void Tick()
	{
		float now = Time.realtimeSinceStartup;
		if (!NetChannel.IsAuthority)
		{
			switch (Session.ClientTick(NetChannel.Connected, now))
			{
			case CollisionSession.ClientAction.RequestState:
				NetChannel.Send(GetOp, "", OnReply);
				break;
			case CollisionSession.ClientAction.Left:
				Debug.Log("[FreeBuild] Collision: no host for " + CollisionSession.LeaveAfter + " s, back to this player's own options " + Session.OwnFlags());
				break;
			}
			return;
		}
		if (Session.RemoteReceived || PlayerPrefs.HasKey(OwnPrefsKey))
		{
			if (Session.Leave(out CollisionFlags own))
			{
				Debug.Log("[FreeBuild] Collision options restored to this player's own values " + own);
			}
		}
		CollisionFlags flags = SharedFlags(); // never a self-test override
		if (!flags.Equals(LastPushed) || now >= NextPush || PushCount == 0)
		{
			Push(flags);
		}
	}

	private static void Push(CollisionFlags flags)
	{
		LastPushed = flags;
		NextPush = Time.realtimeSinceStartup + PushInterval;
		PushCount++;
		NetChannel.Push(Topic, flags.Encode());
	}

	private static void HandleSet(NetRequest req)
	{
		if (!CollisionMath.TryParseSet(req.Payload, out CollisionKind kind, out bool collide))
		{
			req.Reply(ok: false, null, "bad collision request");
			return;
		}
		if (kind == CollisionKind.Building && !collide)
		{
			// The "walls & appliances" switch was removed (2026-12-14, overlapped with walk through walls): always on.
			req.Reply(ok: false, null, "building collision is always on");
			return;
		}
		Session.Fallback = Session.Fallback.With(kind, collide);
		PointerOptions.SetCollisionPref(kind, collide);
		CollisionFlags flags = SharedFlags();
		Debug.Log("[FreeBuild] Collision " + kind + " set to " + (collide ? "on" : "off") + " by " + (req.Sender == NetChannel.LocalSender ? "host" : "a player") + " -> " + flags);
		Push(flags);
		req.Reply(ok: true, flags.Encode());
	}

	private static void HandleGet(NetRequest req)
	{
		CollisionFlags flags = SharedFlags();
		Push(flags);
		req.Reply(ok: true, flags.Encode());
	}

	private static void OnReply(NetMessage m)
	{
		if (m.Ok)
		{
			OnPush(m.Payload);
		}
	}

	private static void OnPush(string payload)
	{
		if (NetChannel.IsAuthority || !CollisionFlags.TryDecode(payload, out CollisionFlags flags))
		{
			return;
		}
		Session.Received(flags, Time.realtimeSinceStartup);
	}

	/// <summary>The player changed an option in the menu (already de-duplicated by <see cref="PointerOptions"/>).</summary>
	private static void OnLocalOption(CollisionKind kind, bool collide)
	{
		Session.Fallback = Session.Fallback.With(kind, collide);
		if (!IsClient)
		{
			return; // host / single player: the stored option is the shared value, Tick pushes it.
		}
		if (NetChannel.Send(SetOp, CollisionMath.FormatSet(kind, collide), OnReply) == null)
		{
			Debug.LogWarning("[FreeBuild] Collision option not sent: channel to the host is down.");
		}
	}

	/// <summary>PreferenceSystem options + one PlayerPrefs key for the own values.</summary>
	private sealed class GamePrefs : ICollisionPrefs
	{
		public bool Available => PointerOptions.PreferenceSystemAvailable;

		public bool? Get(CollisionKind kind) => PointerOptions.GetCollisionPref(kind);

		public void Set(CollisionKind kind, bool collide) => PointerOptions.SetCollisionPref(kind, collide);

		public string SavedOwn => PlayerPrefs.HasKey(OwnPrefsKey) ? PlayerPrefs.GetString(OwnPrefsKey, "") : null;

		public void SaveOwn(string encoded)
		{
			PlayerPrefs.SetString(OwnPrefsKey, encoded);
			PlayerPrefs.Save();
		}

		public void DeleteOwn()
		{
			PlayerPrefs.DeleteKey(OwnPrefsKey);
			PlayerPrefs.Save();
		}
	}

	/// <summary>Any player: asks the host to change one setting (the host also uses this path).</summary>
	public static string Request(CollisionKind kind, bool collide, Action<NetMessage> onReply = null)
	{
		return NetChannel.Send(SetOp, CollisionMath.FormatSet(kind, collide), delegate(NetMessage m)
		{
			OnReply(m);
			onReply?.Invoke(m);
		});
	}
}
