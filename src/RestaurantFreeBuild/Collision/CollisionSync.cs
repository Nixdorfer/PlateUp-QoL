using System;
using RestaurantFreeBuild.Options;
using UnityEngine;

namespace RestaurantFreeBuild.Collision;

/// <summary>
/// Shared collision settings. The host's options decide for everyone: the host pushes them on
/// <see cref="Topic"/> whenever they change (and every few seconds); any player may change one via
/// <see cref="SetOp"/> on the request channel, without approval. Player movement is simulated on
/// each player's own machine, so every machine applies the same pushed flags to its own physics.
/// While a client is connected its menu mirrors the host's values; its own values are kept aside
/// and put back when it hosts / plays alone again (also after a restart).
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

	/// <summary>Used by the host when PreferenceSystem is missing (requests still work).</summary>
	private static CollisionFlags HostFallback = CollisionFlags.Vanilla;

	/// <summary>Client: last state pushed by the host.</summary>
	public static CollisionFlags Remote { get; private set; } = CollisionFlags.Vanilla;

	public static bool RemoteReceived { get; private set; }

	public static float RemoteReceivedAt { get; private set; } = -100f;

	public static int PushCount { get; private set; }

	private static CollisionFlags LastPushed;

	private static float NextPush;

	private static float NextRequest;

	/// <summary>When this machine lost the channel (client between scenes, or left the host).</summary>
	private static float DisconnectedSince = -1f;

	/// <summary>Seconds without any channel before a client is considered gone from its host.</summary>
	private const float LeaveAfter = 10f;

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
	public static CollisionFlags Effective
	{
		get
		{
			if (TestOverride.HasValue)
			{
				return TestOverride.Value;
			}
			if (NetChannel.IsAuthority)
			{
				return OwnFlags();
			}
			if (RemoteReceived)
			{
				return Remote;
			}
			// A client uses vanilla until the host's flags arrive (never a guess from its own menu).
			return NetChannel.Connected ? CollisionFlags.Vanilla : OwnFlags();
		}
	}

	/// <summary>This player's stored options (host: the shared settings).</summary>
	public static CollisionFlags OwnFlags()
	{
		CollisionFlags f = HostFallback;
		for (int i = 0; i < CollisionFlags.Count; i++)
		{
			bool? pref = PointerOptions.GetCollisionPref((CollisionKind)i);
			if (pref.HasValue)
			{
				f = f.With((CollisionKind)i, pref.Value);
			}
		}
		return f;
	}

	/// <summary>Called every frame by <see cref="CollisionRules"/>.</summary>
	public static void Tick()
	{
		float now = Time.realtimeSinceStartup;
		if (!NetChannel.IsAuthority)
		{
			if (NetChannel.Connected)
			{
				DisconnectedSince = -1f;
				if (now >= NextRequest && (!RemoteReceived || now - RemoteReceivedAt > PushInterval * 3f))
				{
					NextRequest = now + 3f;
					NetChannel.Send(GetOp, "", OnReply);
				}
			}
			else if (DisconnectedSince < 0f)
			{
				DisconnectedSince = now;
			}
			else if (now - DisconnectedSince > LeaveAfter)
			{
				Leave();
			}
			return;
		}
		DisconnectedSince = -1f;
		Leave();
		CollisionFlags flags = OwnFlags(); // never a self-test override
		if (!flags.Equals(LastPushed) || now >= NextPush || PushCount == 0)
		{
			Push(flags);
		}
	}

	/// <summary>Not (or no longer) a client: forget the other host's flags and give the player their own options back.</summary>
	private static void Leave()
	{
		if (RemoteReceived)
		{
			RemoteReceived = false;
			Remote = CollisionFlags.Vanilla;
		}
		RestoreOwnPrefs();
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
		HostFallback = HostFallback.With(kind, collide);
		PointerOptions.SetCollisionPref(kind, collide);
		CollisionFlags flags = OwnFlags();
		Debug.Log("[FreeBuild] Collision " + kind + " set to " + (collide ? "on" : "off") + " by " + (req.Sender == NetChannel.LocalSender ? "host" : "a player") + " -> " + flags);
		Push(flags);
		req.Reply(ok: true, flags.Encode());
	}

	private static void HandleGet(NetRequest req)
	{
		CollisionFlags flags = OwnFlags();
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
		Remote = flags;
		RemoteReceived = true;
		RemoteReceivedAt = Time.realtimeSinceStartup;
		MirrorIntoMenu(flags);
	}

	/// <summary>The player changed an option in the menu.</summary>
	private static void OnLocalOption(CollisionKind kind, bool collide)
	{
		HostFallback = HostFallback.With(kind, collide);
		if (!IsClient)
		{
			return; // host / single player: the stored option is the shared value, Tick pushes it.
		}
		if (NetChannel.Send(SetOp, CollisionMath.FormatSet(kind, collide), OnReply) == null)
		{
			Debug.LogWarning("[FreeBuild] Collision option not sent: channel to the host is down.");
		}
	}

	/// <summary>Client: shows the host's values in the menu; the player's own values are saved first.</summary>
	private static void MirrorIntoMenu(CollisionFlags flags)
	{
		if (!PointerOptions.PreferenceSystemAvailable)
		{
			return;
		}
		if (!PlayerPrefs.HasKey(OwnPrefsKey))
		{
			PlayerPrefs.SetString(OwnPrefsKey, OwnFlags().Encode());
			PlayerPrefs.Save();
		}
		for (int i = 0; i < CollisionFlags.Count; i++)
		{
			CollisionKind kind = (CollisionKind)i;
			if (PointerOptions.GetCollisionPref(kind) != flags.Get(kind))
			{
				PointerOptions.SetCollisionPref(kind, flags.Get(kind));
			}
		}
	}

	private static void RestoreOwnPrefs()
	{
		if (!PointerOptions.PreferenceSystemAvailable || !PlayerPrefs.HasKey(OwnPrefsKey))
		{
			return;
		}
		string saved = PlayerPrefs.GetString(OwnPrefsKey, "");
		PlayerPrefs.DeleteKey(OwnPrefsKey);
		PlayerPrefs.Save();
		if (CollisionFlags.TryDecode(saved, out CollisionFlags own))
		{
			for (int i = 0; i < CollisionFlags.Count; i++)
			{
				PointerOptions.SetCollisionPref((CollisionKind)i, own.Get((CollisionKind)i));
			}
			Debug.Log("[FreeBuild] Collision options restored to this player's own values " + own);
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
