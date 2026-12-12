using System;

namespace RestaurantFreeBuild.Collision;

/// <summary>Storage behind <see cref="CollisionSession"/> (PreferenceSystem + PlayerPrefs in game, a fake offline).</summary>
public interface ICollisionPrefs
{
	/// <summary>False when PreferenceSystem is missing: nothing is mirrored or saved.</summary>
	bool Available { get; }

	/// <summary>The stored option, or null when unknown.</summary>
	bool? Get(CollisionKind kind);

	/// <summary>Writes an option without raising the menu callback.</summary>
	void Set(CollisionKind kind, bool collide);

	/// <summary>The player's own values saved while a host's values are mirrored, or null.</summary>
	string SavedOwn { get; }

	void SaveOwn(string encoded);

	void DeleteOwn();
}

/// <summary>
/// Pure state of the shared collision settings on one machine (no Unity; offline-tested):
/// host flags received by a client, mirroring them into the client's menu (its own values kept
/// aside), giving the own values back once the client plays alone / hosts again, and which flags
/// are shared (a group run by a loaded original mod is reported as off, see <see cref="Shared"/>).
/// </summary>
public sealed class CollisionSession
{
	/// <summary>
	/// Seconds without the channel before a client counts as gone from its host. Long on purpose:
	/// scene changes (loading a day, a new restaurant) drop the channel for a while and must not
	/// reset the shared flags. Becoming host / single player ends it at once.
	/// </summary>
	public const float LeaveAfter = 60f;

	/// <summary>A client asks for the state when it has not heard from the host for this long.</summary>
	public const float StaleAfter = 15f;

	public const float RequestInterval = 3f;

	private readonly ICollisionPrefs Prefs;

	/// <summary>Used when PreferenceSystem is missing (requests still work).</summary>
	public CollisionFlags Fallback = CollisionFlags.Vanilla;

	/// <summary>Which groups an original mod runs right now on this machine (index = <see cref="CollisionKind"/>).</summary>
	public Func<CollisionKind, bool> OriginalActive = (CollisionKind _) => false;

	public CollisionFlags Remote { get; private set; } = CollisionFlags.Vanilla;

	public bool RemoteReceived { get; private set; }

	public float RemoteReceivedAt { get; private set; } = -100f;

	private float DisconnectedSince = -1f;

	private float NextRequest;

	public CollisionSession(ICollisionPrefs prefs)
	{
		Prefs = prefs;
	}

	/// <summary>This player's stored options (host: the shared settings).</summary>
	public CollisionFlags OwnFlags()
	{
		CollisionFlags f = Fallback;
		for (int i = 0; i < CollisionFlags.Count; i++)
		{
			bool? pref = Prefs.Available ? Prefs.Get((CollisionKind)i) : null;
			if (pref.HasValue)
			{
				f = f.With((CollisionKind)i, pref.Value);
			}
		}
		return f;
	}

	/// <summary>
	/// What the host shares: its own values, except that a group an original mod keeps off on the
	/// host is sent as off, so players without that mod behave like the host.
	/// </summary>
	public CollisionFlags Shared(CollisionFlags own)
	{
		CollisionFlags f = own;
		for (int i = 0; i < CollisionFlags.Count; i++)
		{
			if (OriginalActive((CollisionKind)i))
			{
				f = f.With((CollisionKind)i, collide: false);
			}
		}
		return f;
	}

	/// <summary>Flags in force on this machine.</summary>
	public CollisionFlags Effective(bool isAuthority, bool connected)
	{
		if (isAuthority)
		{
			return Shared(OwnFlags());
		}
		if (RemoteReceived)
		{
			return Remote; // kept while the channel is down between scenes
		}
		// A client uses vanilla until the host's flags arrive (never a guess from its own menu).
		return connected ? CollisionFlags.Vanilla : OwnFlags();
	}

	/// <summary>Client: the host's flags arrived.</summary>
	public void Received(CollisionFlags flags, float now)
	{
		Remote = flags;
		RemoteReceived = true;
		RemoteReceivedAt = now;
		Mirror(flags);
	}

	/// <summary>Client: shows the host's values in the menu; the player's own values are saved first (once).</summary>
	public void Mirror(CollisionFlags flags)
	{
		if (!Prefs.Available)
		{
			return;
		}
		if (Prefs.SavedOwn == null)
		{
			Prefs.SaveOwn(OwnFlags().Encode());
		}
		for (int i = 0; i < CollisionFlags.Count; i++)
		{
			CollisionKind kind = (CollisionKind)i;
			if (Prefs.Get(kind) != flags.Get(kind))
			{
				Prefs.Set(kind, flags.Get(kind));
			}
		}
	}

	/// <summary>Puts the player's own values back (after a client session, also after a restart). True when something was restored.</summary>
	public bool RestoreOwn(out CollisionFlags own)
	{
		own = CollisionFlags.Vanilla;
		if (!Prefs.Available)
		{
			return false;
		}
		string saved = Prefs.SavedOwn;
		if (saved == null)
		{
			return false;
		}
		Prefs.DeleteOwn();
		if (!CollisionFlags.TryDecode(saved, out own))
		{
			return false;
		}
		for (int i = 0; i < CollisionFlags.Count; i++)
		{
			Prefs.Set((CollisionKind)i, own.Get((CollisionKind)i));
		}
		return true;
	}

	/// <summary>Not (or no longer) a client: forget the host's flags, give the own options back.</summary>
	public bool Leave(out CollisionFlags own)
	{
		RemoteReceived = false;
		Remote = CollisionFlags.Vanilla;
		DisconnectedSince = -1f;
		return RestoreOwn(out own);
	}

	public enum ClientAction
	{
		None,
		RequestState,
		Left
	}

	/// <summary>Client tick (not authority). Says whether to ask the host for the state or that the client left.</summary>
	public ClientAction ClientTick(bool connected, float now)
	{
		if (connected)
		{
			DisconnectedSince = -1f;
			if (now >= NextRequest && (!RemoteReceived || now - RemoteReceivedAt > StaleAfter))
			{
				NextRequest = now + RequestInterval;
				return ClientAction.RequestState;
			}
			return ClientAction.None;
		}
		if (DisconnectedSince < 0f)
		{
			DisconnectedSince = now;
			return ClientAction.None;
		}
		if (now - DisconnectedSince > LeaveAfter && (RemoteReceived || Prefs.Available && Prefs.SavedOwn != null))
		{
			Leave(out _);
			return ClientAction.Left;
		}
		return ClientAction.None;
	}
}

/// <summary>
/// PreferenceSystem raises an option's callback twice per menu click (once from its own Set, once
/// from the menu event). Accepts a (key, value) once per frame.
/// </summary>
public sealed class CallbackDedupe
{
	private string LastKey;

	private bool LastValue;

	private int LastFrame = int.MinValue;

	public bool Accept(string key, bool value, int frame)
	{
		if (frame == LastFrame && key == LastKey && value == LastValue)
		{
			return false;
		}
		LastKey = key;
		LastValue = value;
		LastFrame = frame;
		return true;
	}
}
