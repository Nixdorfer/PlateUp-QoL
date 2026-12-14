using System.Collections;
using System.Collections.Generic;
using RestaurantFreeBuild.CameraControl;
using UnityEngine;

namespace RestaurantFreeBuild;

/// <summary>
/// Self-test part for the editor framing: the lot must never be covered by the editor HUD.
/// Projects the lot corners (floor and wall tops) to the screen and asserts they are on screen
/// and outside every panel rectangle, with the real camera on the current screen and, using the
/// same layout maths and the real camera orientation / lens, at simulated common resolutions.
/// </summary>
internal static class FramingSelfTest
{
	public static readonly (int w, int h)[] Resolutions = { (1280, 720), (1920, 1080), (2560, 1440), (3440, 1440), (2560, 1080) };

	/// <summary>Waits (up to 6 s) for the camera to settle on the editor framing, then checks.</summary>
	public static IEnumerator Run(string prefix, bool simulate)
	{
		PointerCamera cam = PointerCamera.Instance;
		string detail = "";
		bool ok = false;
		float end = Time.realtimeSinceStartup + 6f;
		float settledSince = -1f;
		while (Time.realtimeSinceStartup < end)
		{
			yield return null;
			ok = CheckLive(out detail);
			if (ok && cam != null && cam.EditFramed)
			{
				if (settledSince < 0f)
				{
					settledSince = Time.realtimeSinceStartup;
				}
				if (Time.realtimeSinceStartup - settledSince > 0.75f)
				{
					break;
				}
			}
			else
			{
				settledSince = -1f;
			}
		}
		SelfTest.Check(prefix + ".camera-framed", cam != null && cam.EditFramed && cam.OwnCameraLive, "framed=" + (cam != null && cam.EditFramed) + " ownCamera=" + (cam != null && cam.OwnCameraLive) + " fit distance=" + (cam != null ? cam.EditFitDistance.ToString("0.0") : "-") + " vanilla=" + (cam != null ? cam.LastBaseDistance.ToString("0.0") : "-"));
		SelfTest.Check(prefix + ".lot-clear-of-panels", ok, "screen=" + Screen.width + "x" + Screen.height + " scale=" + EditHud.Scale.ToString("0.00") + " lot=" + EditFraming.FramedLot() + " " + detail);
		if (simulate)
		{
			foreach ((int w, int h) in Resolutions)
			{
				bool sim = CheckSimulated(w, h, out string d);
				SelfTest.Check(prefix + ".lot-clear-of-panels-" + w + "x" + h, sim, d);
			}
		}
	}

	/// <summary>Real camera, real screen: every lot corner on screen and outside every panel.</summary>
	public static bool CheckLive(out string detail)
	{
		detail = "";
		Camera main = Camera.main;
		List<Box> panels = new List<Box>();
		if (main == null || !EditHud.FreeArea(Screen.width, Screen.height, out Box free, panels))
		{
			detail = "no camera / HUD";
			return false;
		}
		List<Vector3> pts = EditFraming.FramePoints();
		if (pts.Count == 0)
		{
			detail = "no lot";
			return false;
		}
		int i = 0;
		foreach (Vector3 p in pts)
		{
			Vector3 sp = main.WorldToScreenPoint(p);
			string label = ((i < 4) ? "floor" : "top") + (i % 4);
			i++;
			if (sp.z <= 0f || sp.x < 0f || sp.y < 0f || sp.x > Screen.width || sp.y > Screen.height)
			{
				detail = label + " off screen at " + sp.x.ToString("0") + "," + sp.y.ToString("0");
				return false;
			}
			foreach (Box b in panels)
			{
				if (b.Contains(sp.x, sp.y))
				{
					detail = label + " at " + sp.x.ToString("0") + "," + sp.y.ToString("0") + " under panel " + b;
					return false;
				}
			}
		}
		detail = "free=" + free + " corners ok";
		return true;
	}

	/// <summary>Simulated resolution: the framing the camera would take there must clear the panels.</summary>
	public static bool CheckSimulated(int w, int h, out string detail)
	{
		detail = "";
		Camera main = Camera.main;
		List<Box> panels = new List<Box>();
		if (main == null || main.orthographic || !EditHud.FreeArea(w, h, out Box free, panels))
		{
			detail = "no camera / HUD / free area";
			return false;
		}
		foreach (Box b in panels)
		{
			if (b.X0 < -0.5f || b.Y0 < -0.5f || b.X1 > w + 0.5f || b.Y1 > h + 0.5f)
			{
				detail = "panel " + b + " outside the screen";
				return false;
			}
		}
		List<Vector3> pts = EditFraming.FramePoints();
		if (!EditFraming.Fit(pts, main.transform.rotation, main.fieldOfView, w, h, free, out _, out List<(double x, double y, double z)> basis, out double cx, out double cy, out double cz))
		{
			detail = "no fit";
			return false;
		}
		EditFraming.Factors(main.fieldOfView, w, h, out double kx, out double ky);
		bool ok = FramingMath.Clear(basis, cx, cy, cz, kx, ky, w, h, panels, out string why);
		detail = "free=" + free + (ok ? " corners ok" : (" " + why));
		return ok;
	}
}
