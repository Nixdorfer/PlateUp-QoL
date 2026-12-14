using System;
using System.Collections.Generic;

namespace RestaurantFreeBuild.CameraControl;

/// <summary>Axis-aligned screen rectangle in pixels (origin bottom-left, like Unity screen space).</summary>
public readonly struct Box
{
	public readonly float X0;

	public readonly float Y0;

	public readonly float X1;

	public readonly float Y1;

	public Box(float x0, float y0, float x1, float y1)
	{
		X0 = x0;
		Y0 = y0;
		X1 = x1;
		Y1 = y1;
	}

	public float Width => X1 - X0;

	public float Height => Y1 - Y0;

	public bool IsValid => X1 > X0 && Y1 > Y0;

	/// <summary>Strictly inside (a point on the border does not count as covered).</summary>
	public bool Contains(float x, float y) => x > X0 && x < X1 && y > Y0 && y < Y1;

	public override string ToString() => $"[{X0:0},{Y0:0}..{X1:0},{Y1:0}]";
}

/// <summary>
/// Pure layout maths of the editor HUD (no Unity types, unit-tested offline). The HUD is laid out in
/// canvas units for a 1280x720 reference and scaled uniformly by <see cref="Scale"/>, so it never gets
/// wider or taller than the screen (ultrawide keeps the height scale, 4:3 / 5:4 the width scale).
/// </summary>
public static class HudLayout
{
	public const float RefWidth = 1280f;

	public const float RefHeight = 720f;

	/// <summary>Gap between a panel and the screen edge (canvas units).</summary>
	public const float EdgeGap = 10f;

	/// <summary>Free space kept between the editor panels and the framed lot (canvas units).</summary>
	public const float LotPadding = 14f;

	public const float ToolButtonWidth = 78f;

	public const float ToolButtonHeight = 50f;

	public const float ToolGap = 6f;

	public const float ToolsWidth = ToolButtonWidth * 2f + ToolGap + 20f;

	public const float ActionsInnerWidth = 176f;

	public const float ActionsWidth = ActionsInnerWidth + 20f;

	public const float TopBarHeight = 58f;

	public const float LayersHeight = 50f;

	public static float Scale(float screenWidth, float screenHeight)
	{
		if (!(screenWidth > 0f) || !(screenHeight > 0f))
		{
			return 1f;
		}
		return Math.Max(0.5f, Math.Min(screenWidth / RefWidth, screenHeight / RefHeight));
	}

	/// <summary>
	/// Pixel rectangle of a panel anchored at one point of a full-screen canvas (anchorMin = anchorMax),
	/// as uGUI places it: anchor point + anchored position - pivot * size, then times the scale factor.
	/// </summary>
	public static Box Place(float screenWidth, float screenHeight, float scale, float anchorX, float anchorY, float pivotX, float pivotY, float posX, float posY, float sizeX, float sizeY)
	{
		float cw = screenWidth / scale;
		float ch = screenHeight / scale;
		float x0 = anchorX * cw + posX - pivotX * sizeX;
		float y0 = anchorY * ch + posY - pivotY * sizeY;
		return new Box(x0 * scale, y0 * scale, (x0 + sizeX) * scale, (y0 + sizeY) * scale);
	}

	/// <summary>Area between the tool column, the action column, the status bar and the layer bar.</summary>
	public static Box Free(Box tools, Box actions, Box top, Box layers, float paddingPx)
	{
		return new Box(tools.X1 + paddingPx, layers.Y1 + paddingPx, actions.X0 - paddingPx, top.Y0 - paddingPx);
	}
}

/// <summary>
/// Camera framing for the in-map editor: finds the closest camera position (fixed orientation and
/// lens) at which every given point projects inside a screen rectangle. Points are given in the
/// camera basis (x = right, y = up, z = forward), so the constraints are linear in the camera position:
/// for a point p and camera c, NDC x = (p.x - c.x) / (kx * (p.z - c.z)) with kx = tan(fov/2) * aspect.
/// For a fixed depth c.z the valid c.x form an interval; it only grows when the camera backs off, so
/// the closest valid depth is found by bisection and x / y are centred in their intervals.
/// </summary>
public static class FramingMath
{
	/// <summary>Pixel box to normalised device coordinates (-1..1).</summary>
	public static Box ToNdc(Box px, float screenWidth, float screenHeight)
	{
		return new Box(px.X0 / screenWidth * 2f - 1f, px.Y0 / screenHeight * 2f - 1f, px.X1 / screenWidth * 2f - 1f, px.Y1 / screenHeight * 2f - 1f);
	}

	private static void Interval(IReadOnlyList<(double x, double y, double z)> pts, bool horizontal, double k, double lo, double hi, double cz, out double min, out double max)
	{
		min = double.NegativeInfinity;
		max = double.PositiveInfinity;
		foreach ((double x, double y, double z) p in pts)
		{
			double d = p.z - cz;
			double v = horizontal ? p.x : p.y;
			min = Math.Max(min, v - hi * k * d);
			max = Math.Min(max, v - lo * k * d);
		}
	}

	private static bool Feasible(IReadOnlyList<(double x, double y, double z)> pts, double kx, double ky, Box ndc, double cz)
	{
		Interval(pts, horizontal: true, kx, ndc.X0, ndc.X1, cz, out double x0, out double x1);
		Interval(pts, horizontal: false, ky, ndc.Y0, ndc.Y1, cz, out double y0, out double y1);
		return x0 <= x1 && y0 <= y1;
	}

	/// <summary>
	/// Closest camera position (camera basis) that shows every point inside <paramref name="ndc"/>.
	/// <paramref name="near"/> keeps every point at least that far in front of the camera.
	/// </summary>
	public static bool FitPerspective(IReadOnlyList<(double x, double y, double z)> pts, double kx, double ky, Box ndc, double near, out double cx, out double cy, out double cz)
	{
		cx = 0.0;
		cy = 0.0;
		cz = 0.0;
		if (pts == null || pts.Count == 0 || !(kx > 0.0) || !(ky > 0.0) || !ndc.IsValid || ndc.X0 < -1f || ndc.Y0 < -1f || ndc.X1 > 1f || ndc.Y1 > 1f)
		{
			return false;
		}
		double zMin = double.PositiveInfinity;
		double spread = 1.0;
		foreach ((double x, double y, double z) p in pts)
		{
			if (double.IsNaN(p.x) || double.IsNaN(p.y) || double.IsNaN(p.z))
			{
				return false;
			}
			zMin = Math.Min(zMin, p.z);
			spread = Math.Max(spread, Math.Max(Math.Abs(p.x), Math.Abs(p.y)));
		}
		double close = zMin - near;
		if (Feasible(pts, kx, ky, ndc, close))
		{
			cz = close;
		}
		else
		{
			double step = spread;
			double far = close - step;
			int guard = 0;
			while (!Feasible(pts, kx, ky, ndc, far))
			{
				if (++guard > 60)
				{
					return false;
				}
				step *= 2.0;
				far = close - step;
			}
			for (int i = 0; i < 60; i++)
			{
				double mid = (far + close) * 0.5;
				if (Feasible(pts, kx, ky, ndc, mid))
				{
					far = mid;
				}
				else
				{
					close = mid;
				}
			}
			cz = far;
		}
		Interval(pts, horizontal: true, kx, ndc.X0, ndc.X1, cz, out double ax, out double bx);
		Interval(pts, horizontal: false, ky, ndc.Y0, ndc.Y1, cz, out double ay, out double by);
		cx = (ax + bx) * 0.5;
		cy = (ay + by) * 0.5;
		return true;
	}

	/// <summary>Projects a camera-basis point for a camera at (cx, cy, cz) to pixels; false behind the camera.</summary>
	public static bool Project((double x, double y, double z) p, double cx, double cy, double cz, double kx, double ky, float screenWidth, float screenHeight, out float sx, out float sy)
	{
		double d = p.z - cz;
		sx = 0f;
		sy = 0f;
		if (!(d > 1e-6))
		{
			return false;
		}
		sx = (float)(screenWidth * 0.5 * (1.0 + (p.x - cx) / (kx * d)));
		sy = (float)(screenHeight * 0.5 * (1.0 + (p.y - cy) / (ky * d)));
		return true;
	}

	/// <summary>True when every point lands inside the screen and outside every panel.</summary>
	public static bool Clear(IReadOnlyList<(double x, double y, double z)> pts, double cx, double cy, double cz, double kx, double ky, float screenWidth, float screenHeight, IReadOnlyList<Box> panels, out string detail)
	{
		detail = "";
		foreach ((double x, double y, double z) p in pts)
		{
			if (!Project(p, cx, cy, cz, kx, ky, screenWidth, screenHeight, out float sx, out float sy))
			{
				detail = "behind camera";
				return false;
			}
			if (sx < -0.5f || sy < -0.5f || sx > screenWidth + 0.5f || sy > screenHeight + 0.5f)
			{
				detail = $"off screen at {sx:0},{sy:0}";
				return false;
			}
			foreach (Box b in panels)
			{
				if (b.Contains(sx, sy))
				{
					detail = $"{sx:0},{sy:0} under panel {b}";
					return false;
				}
			}
		}
		return true;
	}
}
