using System;
using System.Collections.Generic;
using Kitchen;
using Kitchen.Layouts;
using UnityEngine;

namespace RestaurantFreeBuild.CameraControl;

/// <summary>
/// Editor camera framing: while the in-map editor is open the camera looks straight down (game lens)
/// from the height at which the whole lot (draft and applied lot, floor and wall tops) lies inside the free
/// area between the tool column, the action column, the status bar and the layer bar
/// (<see cref="EditHud.FreeArea"/>). <see cref="PointerCamera"/> eases towards the result.
/// </summary>
public static class EditFraming
{
	/// <summary>Height of the wall tops that must stay visible (world units above the floor).</summary>
	public const float WallTop = 1.2f;

	/// <summary>Closest distance of any lot point to the camera (world units).</summary>
	public const double Near = 2.0;

	/// <summary>Union of the draft lot and the applied lot (shrinking keeps the old edge visible).</summary>
	public static Lot FramedLot()
	{
		Lot draft = EditMode.DraftLot;
		EditSession s = EditMode.Session;
		Lot applied = (s?.Baseline != null) ? Shape.LotOf(s.Baseline) : draft;
		if (draft.IsEmpty)
		{
			return applied;
		}
		if (applied.IsEmpty)
		{
			return draft;
		}
		return new Lot(Math.Min(draft.MinX, applied.MinX), Math.Min(draft.MinY, applied.MinY), Math.Max(draft.MaxX, applied.MaxX), Math.Max(draft.MaxY, applied.MaxY));
	}

	/// <summary>World corners of the lot's outer tile edges at the given height (4 points).</summary>
	public static bool Corners(Lot lot, float height, List<Vector3> into)
	{
		LayoutView view = EditMode.View;
		if (view == null || lot.IsEmpty)
		{
			return false;
		}
		Transform t = view.transform;
		into.Add(t.TransformPoint(new Vector3(lot.MinX - 0.5f, height, lot.MinY - 0.5f)));
		into.Add(t.TransformPoint(new Vector3(lot.MaxX + 0.5f, height, lot.MinY - 0.5f)));
		into.Add(t.TransformPoint(new Vector3(lot.MaxX + 0.5f, height, lot.MaxY + 0.5f)));
		into.Add(t.TransformPoint(new Vector3(lot.MinX - 0.5f, height, lot.MaxY + 0.5f)));
		return true;
	}

	/// <summary>Points that must be visible: lot corners on the floor and at wall-top height.</summary>
	public static List<Vector3> FramePoints() => FramePoints(FramedLot());

	public static List<Vector3> FramePoints(Lot lot)
	{
		List<Vector3> pts = new List<Vector3>(8);
		if (Corners(lot, 0f, pts))
		{
			Corners(lot, WallTop, pts);
		}
		return pts;
	}

	private static List<(double x, double y, double z)> ToBasis(List<Vector3> world, Quaternion rotation)
	{
		Vector3 r = rotation * Vector3.right;
		Vector3 u = rotation * Vector3.up;
		Vector3 f = rotation * Vector3.forward;
		List<(double x, double y, double z)> list = new List<(double x, double y, double z)>(world.Count);
		foreach (Vector3 p in world)
		{
			list.Add((Vector3.Dot(p, r), Vector3.Dot(p, u), Vector3.Dot(p, f)));
		}
		return list;
	}

	/// <summary>Projection factors of a perspective lens for a screen size (vertical FOV in degrees).</summary>
	public static void Factors(float fov, float screenWidth, float screenHeight, out double kx, out double ky)
	{
		ky = Math.Tan(fov * 0.5 * Math.PI / 180.0);
		kx = ky * screenWidth / screenHeight;
	}

	/// <summary>
	/// Camera position that frames <paramref name="world"/> inside <paramref name="free"/> (pixels) for a
	/// screen of the given size. <paramref name="basis"/> and the camera-basis position are returned for checks.
	/// </summary>
	public static bool Fit(List<Vector3> world, Quaternion rotation, float fov, float screenWidth, float screenHeight, Box free, out Vector3 position, out List<(double x, double y, double z)> basis, out double cx, out double cy, out double cz)
	{
		position = Vector3.zero;
		basis = null;
		cx = cy = cz = 0.0;
		if (world == null || world.Count == 0 || !(fov > 1f) || !(fov < 179f) || !(screenWidth > 0f) || !(screenHeight > 0f) || !free.IsValid)
		{
			return false;
		}
		Factors(fov, screenWidth, screenHeight, out double kx, out double ky);
		basis = ToBasis(world, rotation);
		if (!FramingMath.FitPerspective(basis, kx, ky, FramingMath.ToNdc(free, screenWidth, screenHeight), Near, out cx, out cy, out cz))
		{
			return false;
		}
		position = rotation * Vector3.right * (float)cx + rotation * Vector3.up * (float)cy + rotation * Vector3.forward * (float)cz;
		return true;
	}

	/// <summary>
	/// Framing for the current screen: the floor point the camera looks at and the distance to it,
	/// for a camera with the given orientation and vertical FOV. False when the editor HUD or the lot
	/// is not available (the camera then keeps the vanilla framing).
	/// </summary>
	public static bool TryFrame(Quaternion rotation, float fov, out Vector3 focus, out float distance) => TryFrame(rotation, fov, FramedLot(), out focus, out distance);

	public static bool TryFrame(Quaternion rotation, float fov, Lot lot, out Vector3 focus, out float distance)
	{
		focus = Vector3.zero;
		distance = 0f;
		float w = Screen.width;
		float h = Screen.height;
		if (!EditHud.FreeArea(w, h, out Box free, null))
		{
			return false;
		}
		List<Vector3> pts = FramePoints(lot);
		if (!Fit(pts, rotation, fov, w, h, free, out Vector3 camera, out _, out _, out _, out _))
		{
			return false;
		}
		Vector3 forward = rotation * Vector3.forward;
		if (forward.y > -0.05f)
		{
			return false;
		}
		distance = (0f - camera.y) / forward.y;
		if (!(distance > 0f))
		{
			return false;
		}
		focus = camera + forward * distance;
		return true;
	}
}
