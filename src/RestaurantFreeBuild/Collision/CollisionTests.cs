using System;

namespace RestaurantFreeBuild.Collision;

/// <summary>
/// Pure checks of <see cref="CollisionMath"/> (no Unity): run offline by tests/PointerMathTests and
/// in-game by the self-test's offline phase.
/// </summary>
public static class CollisionTests
{
	public static void Run(Action<string, bool> check)
	{
		CollisionFlags v = CollisionFlags.Vanilla;
		check("collision flags vanilla = all on", v.IsVanilla && v.Encode() == "1111");
		CollisionFlags f = v.With(CollisionKind.Customers, false).With(CollisionKind.Appliances, false);
		check("collision flags encode", f.Encode() == "1010" && !f.IsVanilla);
		check("collision flags roundtrip", CollisionFlags.TryDecode(f.Encode(), out CollisionFlags g) && g.Equals(f));
		check("collision flags reject bad", !CollisionFlags.TryDecode("10", out _) && !CollisionFlags.TryDecode("10x1", out _) && !CollisionFlags.TryDecode(null, out CollisionFlags bad) && bad.IsVanilla);
		bool each = true;
		for (int i = 0; i < CollisionFlags.Count; i++)
		{
			CollisionKind k = (CollisionKind)i;
			CollisionFlags one = v.With(k, false);
			for (int j = 0; j < CollisionFlags.Count; j++)
			{
				each &= one.Get((CollisionKind)j) == (j != i);
			}
		}
		check("collision flags independent", each);
		bool setOk = true;
		for (int i = 0; i < CollisionFlags.Count; i++)
		{
			foreach (bool on in new[] { false, true })
			{
				setOk &= CollisionMath.TryParseSet(CollisionMath.FormatSet((CollisionKind)i, on), out CollisionKind k, out bool c) && k == (CollisionKind)i && c == on;
			}
		}
		check("collision set request roundtrip", setOk && CollisionMath.FormatSet(CollisionKind.Doors, false) == "2=0");
		check("collision set request rejects bad", !CollisionMath.TryParseSet("9=0", out _, out _) && !CollisionMath.TryParseSet("1=2", out _, out _) && !CollisionMath.TryParseSet("", out _, out _) && !CollisionMath.TryParseSet(null, out _, out _));
		check("collision option keys", CollisionMath.OptionKeys.Length == CollisionFlags.Count && Array.IndexOf(CollisionMath.OptionKeys, "collisionDoors") == (int)CollisionKind.Doors);
		check("collision originals mapped", CollisionMath.KindOfOriginal("NoTeammateCollision") == CollisionKind.Players && CollisionMath.KindOfOriginal("nocustomercollision") == CollisionKind.Customers && CollisionMath.KindOfOriginal("DoorNoCollision") == CollisionKind.Doors && CollisionMath.KindOfOriginal("RestaurantFreeBuild") == null && CollisionMath.KindOfOriginal(null) == null);
		check("collision original owns its group", !CollisionMath.WantIgnored(v.With(CollisionKind.Doors, false), CollisionKind.Doors, originalLoaded: true) && CollisionMath.WantIgnored(v.With(CollisionKind.Doors, false), CollisionKind.Doors, originalLoaded: false) && !CollisionMath.WantIgnored(v, CollisionKind.Doors, originalLoaded: false));
		check("door open angle", CollisionMath.OpenAngle(90f) == 90f && CollisionMath.OpenAngle(-70f) == 70f && CollisionMath.OpenAngle(5f) == CollisionMath.DefaultOpenAngle && CollisionMath.OpenAngle(500f) == CollisionMath.DefaultOpenAngle);
		CollisionMath.RotateY(0, 1, 90, axisUp: true, out double rx, out double rz);
		check("rotate like Unity (+90 forward = right)", Math.Abs(rx - 1) < 1e-9 && Math.Abs(rz) < 1e-9);
		CollisionMath.RotateY(0, 1, 90, axisUp: false, out rx, out rz);
		check("rotate with downward axis", Math.Abs(rx + 1) < 1e-9 && Math.Abs(rz) < 1e-9);
		// Door in the XY plane facing +Z, hinge at x=-0.5, panel centre at x=0 (arm +X).
		float signFront = CollisionMath.SwingSign(0, 1, 0, 0, 0, 1, 0.5, 0, 70f, axisUp: true);
		float signBack = CollisionMath.SwingSign(0, -1, 0, 0, 0, 1, 0.5, 0, 70f, axisUp: true);
		check("door swings away from the chef (both sides differ)", signFront == -signBack);
		check("door swings away from the chef (front)", SwingsAway(0, 1, 0.5, 0, signFront, 70f));
		check("door swings away from the chef (back)", SwingsAway(0, -1, 0.5, 0, signBack, 70f));
		check("door swings away, axis down", SwingsAwayAxis(0, 1, 0.5, 0, CollisionMath.SwingSign(0, 1, 0, 0, 0, 1, 0.5, 0, 70f, axisUp: false), 70f, axisUp: false));
		check("door swing without arm uses facing", CollisionMath.SwingSign(0, 1, 0, 0, 0, 1, 0, 0, 70f, axisUp: true) == -1f && CollisionMath.SwingSign(0, -1, 0, 0, 0, 1, 0, 0, 70f, axisUp: true) == 1f);
		check("door push radius hysteresis", CollisionMath.Pushing(0.9f, open: false) && !CollisionMath.Pushing(1.2f, open: false) && CollisionMath.Pushing(1.2f, open: true) && !CollisionMath.Pushing(1.5f, open: true) && !CollisionMath.Pushing(-1f, open: true));
		DoorLatch latch = default(DoorLatch);
		bool changed = latch.Update(0.5f, 10f, () => -1f);
		check("latch opens near", changed && latch.Open && latch.Sign == -1f && latch.Ghost(10f));
		latch.Update(5f, 10.2f, () => 1f);
		check("latch minimum open time", latch.Open);
		latch.Update(1.2f, 10.3f, () => 1f);
		check("latch holds within hold radius, keeps sign", latch.Open && latch.Sign == -1f);
		latch.Update(5f, 10.4f, () => 1f);
		check("latch release delay", latch.Open);
		changed = latch.Update(5f, 10.6f, () => 1f);
		check("latch closes after delay", changed && !latch.Open && latch.Ghost(10.6f) && !latch.Ghost(10.8f));
		check("latch never opens without chef", !default(DoorLatch).Ghost(0f) && !Closed(-1f));
	}

	private static bool Closed(float distance)
	{
		DoorLatch l = default(DoorLatch);
		l.Update(distance, 1f, () => 1f);
		return l.Open;
	}

	private static bool SwingsAway(double pusherX, double pusherZ, double armX, double armZ, float sign, float angle)
	{
		return SwingsAwayAxis(pusherX, pusherZ, armX, armZ, sign, angle, axisUp: true);
	}

	/// <summary>The rotated panel centre ends on the other side of the door plane than the chef.</summary>
	private static bool SwingsAwayAxis(double pusherX, double pusherZ, double armX, double armZ, float sign, float angle, bool axisUp)
	{
		// Hinge at -arm (centre at origin), door normal +Z.
		CollisionMath.RotateY(armX, armZ, sign * angle, axisUp, out double rx, out double rz);
		double panelZ = -armZ + rz;
		return Math.Sign(panelZ) == -Math.Sign(pusherZ);
	}
}
