using System;
using System.Collections.Generic;
using RestaurantFreeBuild.Pointer;

internal static class Program
{
	private static int Failed;

	private static int Passed;

	private static void Check(string name, bool ok)
	{
		if (ok)
		{
			Passed++;
		}
		else
		{
			Failed++;
		}
		Console.WriteLine((ok ? "PASS " : "FAIL ") + name);
	}

	// Walls are edges between two tiles; step() is the adjacent reach test like TileManager.CanReach.
	private static Func<int, int, int, int, bool> Walls(params (int ax, int ay, int bx, int by)[] walls)
	{
		HashSet<(int, int, int, int)> set = new HashSet<(int, int, int, int)>();
		foreach (var w in walls)
		{
			set.Add((w.ax, w.ay, w.bx, w.by));
			set.Add((w.bx, w.by, w.ax, w.ay));
		}
		return (ax, ay, bx, by) =>
		{
			if (Math.Max(Math.Abs(bx - ax), Math.Abs(by - ay)) != 1)
			{
				throw new Exception("step called with a non-adjacent pair");
			}
			if (set.Contains((ax, ay, bx, by)))
			{
				return false;
			}
			// diagonal: blocked if both orthogonal detours are blocked (like the game's reachability matrix)
			if (ax != bx && ay != by)
			{
				bool viaX = !set.Contains((ax, ay, bx, ay)) && !set.Contains((bx, ay, bx, by));
				bool viaY = !set.Contains((ax, ay, ax, by)) && !set.Contains((ax, by, bx, by));
				return viaX || viaY;
			}
			return true;
		};
	}

	private static int Main()
	{
		Func<int, int, int, int, bool> open = Walls();
		Check("chebyshev neighbours", PointerMath.Chebyshev(0, 0, 1, 1) == 1 && PointerMath.Chebyshev(0, 0, -1, 0) == 1);
		Check("chebyshev distance", PointerMath.Chebyshev(2, 3, 5, 1) == 3);
		Check("arm clamp", PointerMath.ClampArm(0) == 1 && PointerMath.ClampArm(5) == 5 && PointerMath.ClampArm(99) == 10);
		Check("round tile", PointerMath.RoundTile(0.49f) == 0 && PointerMath.RoundTile(0.5f) == 1 && PointerMath.RoundTile(-0.5f) == 0 && PointerMath.RoundTile(-0.51f) == -1);
		Check("arm 1 = 8 neighbours", PointerMath.InArmReach(0, 0, 1, 1, 1) && PointerMath.InArmReach(0, 0, -1, 1, 1) && !PointerMath.InArmReach(0, 0, 2, 0, 1));
		Check("arm 5 reaches 5", PointerMath.InArmReach(0, 0, 5, -3, 5) && !PointerMath.InArmReach(0, 0, 6, 0, 5));
		bool connected = true;
		foreach (bool bias in new[] { true, false })
		{
			int cx = 0;
			int cy = 0;
			foreach (var t in PointerMath.LineTiles(0, 0, 5, 2, bias))
			{
				connected &= PointerMath.Chebyshev(cx, cy, t.x, t.y) == 1;
				cx = t.x;
				cy = t.y;
			}
			connected &= cx == 5 && cy == 2;
		}
		Check("line tiles 8-connected and end at target", connected);
		Check("line reach open floor", PointerMath.LineReach(0, 0, 4, 3, open));
		Func<int, int, int, int, bool> wall = Walls((1, -5, 2, -5), (1, -4, 2, -4), (1, -3, 2, -3), (1, -2, 2, -2), (1, -1, 2, -1), (1, 0, 2, 0), (1, 1, 2, 1), (1, 2, 2, 2), (1, 3, 2, 3));
		Check("wall blocks straight reach", !PointerMath.LineReach(0, 0, 3, 0, wall));
		Check("wall blocks diagonal reach", !PointerMath.LineReach(0, 0, 3, 2, wall));
		Check("same side not blocked", PointerMath.LineReach(0, -2, 1, 2, wall));
		Check("obstacles off ignores wall", PointerMath.CanReachTile(0, 0, 3, 0, 5, obstacles: false, wall));
		Check("obstacles on respects wall", !PointerMath.CanReachTile(0, 0, 3, 0, 5, obstacles: true, wall));
		Check("arm limits even without obstacles", !PointerMath.CanReachTile(0, 0, 3, 0, 2, obstacles: false, open));
		Func<int, int, int, int, bool> door = Walls((1, -1, 2, -1), (1, 1, 2, 1));
		Check("reach through a doorway on the line", PointerMath.LineReach(0, 0, 3, 0, door));
		Check("farthest reachable stops at wall", PointerMath.FarthestReachable(0, 0, 4, 0, 5, true, wall, out var fx, out var fy) && fx == 1 && fy == 0);
		Check("farthest reachable stops at arm", PointerMath.FarthestReachable(0, 0, 6, 0, 2, true, open, out fx, out fy) && fx == 2 && fy == 0);
		Check("farthest reachable none when adjacent blocked", !PointerMath.FarthestReachable(1, 0, 4, 0, 5, true, wall, out _, out _));
		Check("zoom step in", Math.Abs(PointerMath.ZoomStep(1f, 1f) - 0.9f) < 1e-4f);
		Check("zoom step out", Math.Abs(PointerMath.ZoomStep(1f, -1f) - 1.111111f) < 1e-3f);
		Check("zoom clamps", PointerMath.ZoomStep(1f, 50f) == PointerMath.MinZoom && PointerMath.ZoomStep(1f, -50f) == PointerMath.MaxZoom);
		Check("zoom NaN safe", PointerMath.ZoomStep(float.NaN, 0f) == 1f);
		Check("damp converges", Math.Abs(PointerMath.Damp(0f, 1f, 12f, 1f) - 1f) < 1e-3f && PointerMath.Damp(0f, 1f, 12f, 0f) == 0f);
		Check("scroll normalise", PointerMath.NormaliseScroll(120f) == 1f && PointerMath.NormaliseScroll(-240f) == -2f && PointerMath.NormaliseScroll(1f) == 1f);
		Check("auto centre", !PointerMath.ShouldAutoCentre(16, 12) && PointerMath.ShouldAutoCentre(17, 5) && PointerMath.ShouldAutoCentre(10, 13));
		Check("ray plane", PointerMath.RayPlaneY(0f, 10f, -10f, 0f, -1f, 1f, 0f, out var px, out var pz) && Math.Abs(px) < 1e-5f && Math.Abs(pz) < 1e-4f);
		Check("ray plane away", !PointerMath.RayPlaneY(0f, 10f, 0f, 0f, 1f, 0f, 0f, out _, out _));
		PointerState s = new PointerState { PlayerId = 12, Active = true, Arm = 7, Obstacles = true, WalkThrough = false, GroundX = -3.5f, GroundZ = 4.25f, TopX = -3.2f, TopZ = 4f };
		string wire = PointerWire.Format(s);
		Check("wire roundtrip " + wire, PointerWire.TryParse(wire, out var r) && r.PlayerId == 12 && r.Active && r.Arm == 7 && r.Obstacles && !r.WalkThrough && Math.Abs(r.GroundX + 3.5f) < 1e-3f && Math.Abs(r.TopZ - 4f) < 1e-3f);
		Check("wire rejects junk", !PointerWire.TryParse("hello", out _) && !PointerWire.TryParse("FBP1|x|1|1|1|0|0|0|0|0", out _) && !PointerWire.TryParse(null, out _) && !PointerWire.TryParse("FBP1|1|1|1|1|0|NaN|0|0|0", out _));
		Check("wire clamps arm", PointerWire.TryParse("FBP1|1|1|99|1|0|0|0|0|0", out var c) && c.Arm == 10);
		System.Globalization.CultureInfo.CurrentCulture = new System.Globalization.CultureInfo("de-DE");
		Check("wire culture invariant", PointerWire.Format(s) == wire && PointerWire.TryParse(wire, out _));
		PointerRegistry.Set(s, 10f);
		Check("registry fresh", PointerRegistry.TryGetFresh(12, 11f, out _));
		Check("registry stale", !PointerRegistry.TryGetFresh(12, 13f, out _));
		Check("registry unknown", !PointerRegistry.TryGetFresh(99, 10f, out _));
		Console.WriteLine($"passed={Passed} failed={Failed}");
		return Failed == 0 ? 0 : 1;
	}
}
