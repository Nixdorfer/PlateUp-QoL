using System;

namespace RestaurantFreeBuild.Collision;

/// <summary>The four collision groups that can be switched off independently (all on = vanilla).</summary>
public enum CollisionKind
{
	/// <summary>Chef vs chef.</summary>
	Players = 0,
	/// <summary>Chef vs customers.</summary>
	Customers = 1,
	/// <summary>Chef vs door panels (doors swing out of the way when off).</summary>
	Doors = 2,
	/// <summary>Chef vs the building: appliances / furniture and walls, hatches, illusion walls (not door panels).</summary>
	Building = 3
}

/// <summary>
/// One value per <see cref="CollisionKind"/>; true = collides (vanilla). Pure value type so it can be
/// tested offline and sent over the request channel as a short string ("1111").
/// </summary>
public struct CollisionFlags : IEquatable<CollisionFlags>
{
	public const int Count = 4;

	public bool Players;

	public bool Customers;

	public bool Doors;

	public bool Building;

	public static CollisionFlags Vanilla => new CollisionFlags
	{
		Players = true,
		Customers = true,
		Doors = true,
		Building = true
	};

	public bool IsVanilla => Players && Customers && Doors && Building;

	public bool Get(CollisionKind kind)
	{
		return kind switch
		{
			CollisionKind.Players => Players,
			CollisionKind.Customers => Customers,
			CollisionKind.Doors => Doors,
			CollisionKind.Building => Building,
			_ => true,
		};
	}

	public CollisionFlags With(CollisionKind kind, bool collide)
	{
		CollisionFlags f = this;
		switch (kind)
		{
		case CollisionKind.Players:
			f.Players = collide;
			break;
		case CollisionKind.Customers:
			f.Customers = collide;
			break;
		case CollisionKind.Doors:
			f.Doors = collide;
			break;
		case CollisionKind.Building:
			f.Building = collide;
			break;
		}
		return f;
	}

	/// <summary>"1111" = all on, in <see cref="CollisionKind"/> order.</summary>
	public string Encode()
	{
		char[] c = new char[Count];
		for (int i = 0; i < Count; i++)
		{
			c[i] = Get((CollisionKind)i) ? '1' : '0';
		}
		return new string(c);
	}

	public static bool TryDecode(string s, out CollisionFlags flags)
	{
		flags = Vanilla;
		if (s == null || s.Length != Count)
		{
			return false;
		}
		CollisionFlags f = Vanilla;
		for (int i = 0; i < Count; i++)
		{
			if (s[i] != '0' && s[i] != '1')
			{
				return false;
			}
			f = f.With((CollisionKind)i, s[i] == '1');
		}
		flags = f;
		return true;
	}

	public bool Equals(CollisionFlags o)
	{
		return Players == o.Players && Customers == o.Customers && Doors == o.Doors && Building == o.Building;
	}

	public override bool Equals(object obj) => obj is CollisionFlags o && Equals(o);

	public override int GetHashCode() => (Players ? 1 : 0) | (Customers ? 2 : 0) | (Doors ? 4 : 0) | (Building ? 8 : 0);

	public override string ToString() => Encode();
}

/// <summary>Pure helpers of the collision feature (offline-tested in tests/PointerMathTests).</summary>
public static class CollisionMath
{
	/// <summary>A door starts swinging when a chef is this close to its centre (metres, XZ).</summary>
	public const float PushRadius = 1f;

	/// <summary>An open door stays open while a chef is within this distance.</summary>
	public const float HoldRadius = 1.35f;

	/// <summary>Seconds without a chef nearby before an open door starts closing.</summary>
	public const float ReleaseDelay = 0.15f;

	/// <summary>A door that opened stays open at least this long.</summary>
	public const float MinimumOpen = 0.4f;

	/// <summary>The door stays see-through this long after the last chef left.</summary>
	public const float GhostLinger = 0.4f;

	public const float DefaultOpenAngle = 70f;

	/// <summary>Option keys, in <see cref="CollisionKind"/> order.</summary>
	public static readonly string[] OptionKeys = new string[CollisionFlags.Count] { "collisionPlayers", "collisionCustomers", "collisionDoors", "collisionBuilding" };

	/// <summary>Assembly names of the Workshop mods this feature reimplements, in <see cref="CollisionKind"/> order (null = none).</summary>
	public static readonly string[] OriginalAssemblies = new string[CollisionFlags.Count] { "NoTeammateCollision", "NoCustomerCollision", "DoorNoCollision", null };

	/// <summary>Which collision group an original mod's assembly replaces, or null.</summary>
	public static CollisionKind? KindOfOriginal(string assemblyName)
	{
		if (string.IsNullOrEmpty(assemblyName))
		{
			return null;
		}
		for (int i = 0; i < OriginalAssemblies.Length; i++)
		{
			if (OriginalAssemblies[i] != null && string.Equals(OriginalAssemblies[i], assemblyName, StringComparison.OrdinalIgnoreCase))
			{
				return (CollisionKind)i;
			}
		}
		return null;
	}

	/// <summary>
	/// Whether this mod runs a group on this machine. While the original mod for the group is loaded
	/// and active it keeps the collision off itself and owns it; this mod then neither ignores nor
	/// restores it.
	/// </summary>
	public static bool Manages(CollisionKind kind, bool originalActive) => !originalActive;

	public static bool WantIgnored(CollisionFlags flags, CollisionKind kind, bool originalActive)
	{
		return Manages(kind, originalActive) && !flags.Get(kind);
	}

	/// <summary>NoTeammateCollision's config ("Enabled", "Mode" = Always / ServiceOnly / Disabled; unknown = Always).</summary>
	public static void TeammateMode(bool enabled, string mode, out bool active, out bool serviceOnly)
	{
		bool disabled = string.Equals(mode, "Disabled", StringComparison.OrdinalIgnoreCase);
		active = enabled && !disabled;
		serviceOnly = string.Equals(mode, "ServiceOnly", StringComparison.OrdinalIgnoreCase);
	}

	/// <summary>NoTeammateCollision ignores teammates right now (ServiceOnly: not during preparation).</summary>
	public static bool TeammateActive(bool configActive, bool serviceOnly, bool preparation) => configActive && !(serviceOnly && preparation);

	/// <summary>"Players=0" style request payload for one changed option.</summary>
	public static string FormatSet(CollisionKind kind, bool collide) => (int)kind + "=" + (collide ? "1" : "0");

	public static bool TryParseSet(string payload, out CollisionKind kind, out bool collide)
	{
		kind = CollisionKind.Players;
		collide = true;
		if (payload == null || payload.Length != 3 || payload[1] != '=')
		{
			return false;
		}
		int k = payload[0] - '0';
		if (k < 0 || k >= CollisionFlags.Count || (payload[2] != '0' && payload[2] != '1'))
		{
			return false;
		}
		kind = (CollisionKind)k;
		collide = payload[2] == '1';
		return true;
	}

	/// <summary>Opening angle of a door: the prefab's own angle when sensible, else 70°.</summary>
	public static float OpenAngle(float targetPosition)
	{
		float a = Math.Abs(targetPosition);
		return (a >= 25f && a <= 130f) ? a : DefaultOpenAngle;
	}

	/// <summary>Is a chef at this distance pushing the door (wider radius while it is already open)?</summary>
	public static bool Pushing(float distance, bool open)
	{
		return distance >= 0f && distance <= (open ? HoldRadius : PushRadius);
	}

	/// <summary>
	/// Rotates (x, z) about the world vertical by <paramref name="degrees"/> like Unity's
	/// Quaternion.AngleAxis(degrees, Vector3.up) (left-handed: +90° turns forward into right).
	/// <paramref name="axisUp"/> false = the hinge axis points down (angle reversed).
	/// </summary>
	public static void RotateY(double x, double z, double degrees, bool axisUp, out double rx, out double rz)
	{
		double r = degrees * Math.PI / 180.0 * (axisUp ? 1.0 : -1.0);
		double c = Math.Cos(r);
		double s = Math.Sin(r);
		rx = x * c + z * s;
		rz = -x * s + z * c;
	}

	/// <summary>
	/// Sign (+1 / -1) of the hinge target that swings the door away from the chef: the door's arm
	/// (hinge → panel centre) rotated by +angle must end on the side opposite to the chef.
	/// (normalX, normalZ) is the door's facing; without an arm the facing side decides.
	/// </summary>
	public static float SwingSign(double pusherX, double pusherZ, double centreX, double centreZ, double normalX, double normalZ, double armX, double armZ, float openAngle, bool axisUp)
	{
		double side = (pusherX - centreX) * normalX + (pusherZ - centreZ) * normalZ;
		float sign = side >= 0.0 ? -1f : 1f;
		if (armX * armX + armZ * armZ > 1e-4)
		{
			// The panel must move towards -side (away from the chef).
			double awayX = side >= 0.0 ? -normalX : normalX;
			double awayZ = side >= 0.0 ? -normalZ : normalZ;
			RotateY(armX, armZ, openAngle, axisUp, out double rx, out double rz);
			sign = (rx * awayX + rz * awayZ) >= 0.0 ? 1f : -1f;
		}
		return sign;
	}
}

/// <summary>
/// Open/closed state of one door with hysteresis: opens when a chef comes within
/// <see cref="CollisionMath.PushRadius"/>, stays open while one is within
/// <see cref="CollisionMath.HoldRadius"/>, closes after <see cref="CollisionMath.ReleaseDelay"/>
/// without anybody but never before <see cref="CollisionMath.MinimumOpen"/> seconds.
/// </summary>
public struct DoorLatch
{
	public bool Open;

	public float Sign;

	public float OpenedAt;

	public float LastNear;

	/// <summary>Returns true when the state changed.</summary>
	public bool Update(float distance, float now, Func<float> signIfOpening)
	{
		bool near = CollisionMath.Pushing(distance, Open);
		if (near)
		{
			LastNear = now;
			if (!Open)
			{
				Open = true;
				OpenedAt = now;
				Sign = signIfOpening != null ? signIfOpening() : 1f;
				return true;
			}
			return false;
		}
		if (Open && now - LastNear > CollisionMath.ReleaseDelay && now - OpenedAt > CollisionMath.MinimumOpen)
		{
			Open = false;
			return true;
		}
		return false;
	}

	/// <summary>See-through while open and shortly after.</summary>
	public bool Ghost(float now) => Open || (LastNear > 0f && now - LastNear < CollisionMath.GhostLinger);
}
