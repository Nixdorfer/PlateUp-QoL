using System;
using System.Collections.Generic;
using System.Linq;
using RestaurantFreeBuild.CameraControl;
using RestaurantFreeBuild.Pointer;

internal static class Program
{
	private static int Failed;

	private static int Passed;

	// Editor framing: the lot must fit between the HUD panels at common resolutions.
	private static void FramingTests()
	{
		(int w, int h)[] screens = { (1280, 720), (1920, 1080), (2560, 1440), (3440, 1440), (2560, 1080), (1024, 768), (1280, 1024) };
		(int x, int y)[] lots = { (3, 3), (12, 9), (16, 12), (30, 30), (30, 8) };
		// 90 = the editor's straight top-down view.
		foreach (double pitch in new[] { 40.0, 55.0, 70.0, 90.0 })
		{
			foreach (float fov in new[] { 15f, 30f, 45f })
			{
				foreach ((int lw, int lh) in lots)
				{
					foreach ((int sw, int sh) in screens)
					{
						string name = $"framing pitch={pitch} fov={fov} lot={lw}x{lh} screen={sw}x{sh}";
						FramingCase(name, pitch, fov, lw, lh, sw, sh, verbose: pitch == 55.0 && fov == 30f && lw == 12);
					}
				}
			}
		}
		Check("framing rejects empty", !FramingMath.FitPerspective(new List<(double, double, double)>(), 1, 1, new Box(-0.5f, -0.5f, 0.5f, 0.5f), 1, out _, out _, out _));
		Check("framing rejects inverted box", !FramingMath.FitPerspective(new List<(double, double, double)> { (0, 0, 10) }, 1, 1, new Box(0.5f, -0.5f, -0.5f, 0.5f), 1, out _, out _, out _));
		Check("hud scale", HudLayout.Scale(1280, 720) == 1f && HudLayout.Scale(1920, 1080) == 1.5f && HudLayout.Scale(3440, 1440) == 2f && Math.Abs(HudLayout.Scale(1280, 1024) - 1f) < 1e-5f && Math.Abs(HudLayout.Scale(1024, 768) - 0.8f) < 1e-5f);
		Box tools = HudLayout.Place(1920, 1080, 1.5f, 0f, 0.5f, 0f, 0.5f, HudLayout.EdgeGap, 0f, HudLayout.ToolsWidth, 546f);
		Check("hud place", Math.Abs(tools.X0 - 15f) < 1e-3f && Math.Abs(tools.X1 - (15f + HudLayout.ToolsWidth * 1.5f)) < 1e-3f && Math.Abs((tools.Y0 + tools.Y1) * 0.5f - 540f) < 1e-3f);
	}

	// Far clip (no black cut-off) and pointer-first / vanilla-fallback interaction choice.
	private static void FarAndFallbackTests()
	{
		// Straight down from 20 m, 30 deg FOV, 16:9: farthest floor point in view is 20 m deep.
		Check("frustum floor depth top-down", Math.Abs(PointerMath.FrustumFloorDepth(20f, -1f, 0f, 0f, 30f, 16f / 9f, 0f, 300f) - 20f) < 1e-3f);
		// Pitched 55 deg: the upper frustum edge reaches deeper than the centre ray.
		double p = 55.0 * Math.PI / 180.0;
		float fy = (float)-Math.Sin(p);
		float uy = (float)Math.Cos(p);
		float centre = 30f / (float)Math.Sin(p);
		float deep = PointerMath.FrustumFloorDepth(30f, fy, 0f, uy, 30f, 16f / 9f, 0f, 300f);
		Check("frustum floor depth pitched > centre", deep > centre && deep < 300f);
		Check("frustum above horizon = cap", PointerMath.FrustumFloorDepth(10f, -0.1f, 0f, 0.99f, 60f, 1.5f, 0f, 300f) == 300f);
		Check("far clip never below vanilla", PointerMath.FarClipFor(0, 10, 0, -1, 0, -1, 1, 1, 1, 5, 1000f) == 1000f && PointerMath.FarClipFor(0, 100, 0, -50, 0, -50, 50, 1, 50, 5, 10f) > 100f);
		Check("choice: pointer target first", PointerMath.ChooseInteraction(true, false, false, false) == InteractionChoice.PointerTarget);
		Check("choice: nothing under pointer = vanilla", PointerMath.ChooseInteraction(false, false, false, false) == InteractionChoice.Vanilla);
		Check("choice: held appliance to pointed tile", PointerMath.ChooseInteraction(false, true, true, false) == InteractionChoice.PointerLocation);
		Check("choice: held item (not appliance) on empty floor = vanilla", PointerMath.ChooseInteraction(false, false, true, false) == InteractionChoice.Vanilla);
		Check("choice: rejected = vanilla", PointerMath.ChooseInteraction(true, true, true, true) == InteractionChoice.Vanilla);
		PointerFallback fb = new PointerFallback();
		fb.Wrote(1, 11L, 22L);
		fb.Observe(1, false);
		Check("fallback: impossible pointer choice is rejected", fb.IsRejected(1, 11L) && !fb.IsRejected(2, 11L));
		fb.Forget(1, 11L);
		Check("fallback: kept while pointing at it", fb.IsRejected(1, 11L));
		fb.Forget(1, 0L);
		Check("fallback: forgotten when the pointer moves", !fb.IsRejected(1, 11L));
		fb.Wrote(1, 11L, 11L);
		fb.Observe(1, false);
		Check("fallback: same as vanilla is never rejected", !fb.IsRejected(1, 11L));
		fb.Wrote(1, 44L, 22L);
		fb.Observe(1, true);
		Check("fallback: possible choice kept", !fb.IsRejected(1, 44L));
		fb.Wrote(1, 55L, 22L);
		fb.KeptVanilla(1);
		fb.Observe(1, false);
		Check("fallback: vanilla frame not judged", !fb.IsRejected(1, 55L));
		// Rejections expire: the world changes under a still pointer (order placed, hob freed, food cooked).
		PointerFallback ex = new PointerFallback();
		ex.Wrote(1, 11L, 22L);
		ex.Observe(1, false, 100);
		Check("fallback: rejection holds within retry window", ex.IsRejected(1, 11L, 100 + PointerFallback.RetryFrames - 1, true));
		Check("fallback: no retry on a press frame", ex.IsRejected(1, 11L, 100 + PointerFallback.RetryFrames + 50, false));
		Check("fallback: retried on a look frame after the window", !ex.IsRejected(1, 11L, 100 + PointerFallback.RetryFrames, true) && !ex.IsRejected(1, 11L));
		ex.Wrote(1, 11L, 22L);
		ex.Observe(1, false, 200);
		Check("fallback: still impossible -> rejected again", ex.IsRejected(1, 11L, 201, true));
		ex.Wrote(1, 66L, 22L);
		ex.Observe(1, true, 300);
		Check("fallback: became possible -> pointer kept", !ex.IsRejected(1, 66L, 301, true));
		Check("choice key differs by held item", PointerMath.ChoiceKey(1, 5, 1, 7) != PointerMath.ChoiceKey(1, 5, 1, 8));
	}

	private static void FramingCase(string name, double pitchDeg, float fov, int lotW, int lotH, int sw, int sh, bool verbose)
	{
		float s = HudLayout.Scale(sw, sh);
		List<Box> panels = new List<Box>
		{
			HudLayout.Place(sw, sh, s, 0f, 0.5f, 0f, 0.5f, HudLayout.EdgeGap, 0f, HudLayout.ToolsWidth, 546f),
			HudLayout.Place(sw, sh, s, 1f, 0.5f, 1f, 0.5f, -HudLayout.EdgeGap, 0f, HudLayout.ActionsWidth, 334f),
			HudLayout.Place(sw, sh, s, 0.5f, 1f, 0.5f, 1f, 0f, -HudLayout.EdgeGap, 720f, HudLayout.TopBarHeight),
			HudLayout.Place(sw, sh, s, 0.5f, 0f, 0.5f, 0f, 0f, HudLayout.EdgeGap, 940f, HudLayout.LayersHeight)
		};
		bool inside = true;
		foreach (Box b in panels)
		{
			inside &= b.X0 >= -0.01f && b.Y0 >= -0.01f && b.X1 <= sw + 0.01f && b.Y1 <= sh + 0.01f;
		}
		Box free = HudLayout.Free(panels[0], panels[1], panels[2], panels[3], HudLayout.LotPadding * s);
		double p = pitchDeg * Math.PI / 180.0;
		// camera basis: right = (1,0,0), up = (0,cos,sin), forward = (0,-sin,cos)
		List<(double x, double y, double z)> pts = new List<(double x, double y, double z)>();
		foreach (double wy in new[] { 0.0, 1.2 })
		{
			foreach (double wx in new[] { -0.5, lotW - 0.5 })
			{
				foreach (double wz in new[] { -0.5, lotH - 0.5 })
				{
					pts.Add((wx, wy * Math.Cos(p) + wz * Math.Sin(p), -wy * Math.Sin(p) + wz * Math.Cos(p)));
				}
			}
		}
		double ky = Math.Tan(fov * 0.5 * Math.PI / 180.0);
		double kx = ky * sw / sh;
		Box ndc = new Box(free.X0 / sw * 2f - 1f, free.Y0 / sh * 2f - 1f, free.X1 / sw * 2f - 1f, free.Y1 / sh * 2f - 1f);
		bool fit = FramingMath.FitPerspective(pts, kx, ky, ndc, 2.0, out double cx, out double cy, out double cz);
		bool clear = fit && FramingMath.Clear(pts, cx, cy, cz, kx, ky, sw, sh, panels, out string detail);
		// tight: some point touches the free area's border (closest framing, not just "far away")
		double gap = double.MaxValue;
		if (fit)
		{
			foreach (var q in pts)
			{
				FramingMath.Project(q, cx, cy, cz, kx, ky, sw, sh, out float x, out float y);
				gap = Math.Min(gap, Math.Min(Math.Min(x - free.X0, free.X1 - x), Math.Min(y - free.Y0, free.Y1 - y)));
			}
		}
		bool ok = inside && free.IsValid && fit && clear && gap > -0.5 && gap < 1.0;
		if (verbose || !ok)
		{
			Check(name, ok);
			if (!ok)
			{
				Console.WriteLine($"  inside={inside} free={free} fit={fit} clear={clear} gap={gap:0.00}");
			}
		}
		else
		{
			Passed++;
		}
	}

	// Options menu pages: every saved key once, every page fits, labels short enough for the normal font.
	private static void OptionPageTests()
	{
		string uiText = System.IO.Path.Combine(System.IO.Path.GetDirectoryName(SourceFile()), "..", "..", "src", "RestaurantFreeBuild", "UiText.cs");
		Dictionary<string, string[]> rows = new Dictionary<string, string[]>();
		string q = "\"((?:[^\"\\\\]|\\\\.)*)\"";
		foreach (System.Text.RegularExpressions.Match m in System.Text.RegularExpressions.Regex.Matches(System.IO.File.ReadAllText(uiText), "\\{ \"ptr\\.(\\w+)\", new\\[\\] \\{ " + q + ", " + q + ", " + q + ", " + q + " \\} \\}"))
		{
			rows[m.Groups[1].Value] = new[] { m.Groups[2].Value, m.Groups[3].Value, m.Groups[4].Value, m.Groups[5].Value };
		}
		Check("options: ptr texts parsed from UiText.cs", rows.Count > 20 && rows.ContainsKey("menuName"));
		List<string> structure = RestaurantFreeBuild.Options.OptionLayout.StructureProblems(RestaurantFreeBuild.Options.OptionLayout.AllKeys());
		Check("options: every old option key on exactly one page, no option on the top page [" + string.Join("; ", structure) + "]", structure.Count == 0);
		Check("options: build mode has no centring option (always building-centred), its key stays reserved", !RestaurantFreeBuild.Options.OptionLayout.OptionKeys().Contains(RestaurantFreeBuild.Options.OptionLayout.KeyCentreBuild) && Array.IndexOf(RestaurantFreeBuild.Options.OptionLayout.AllKeys(), RestaurantFreeBuild.Options.OptionLayout.KeyCentreBuild) < 0 && RestaurantFreeBuild.Options.OptionLayout.Page("camera").Items.Any(i => i.Key == "centreBuildInfo"));
		Check("options: 15 options (11 old + 2 camera centring + day end + item swap), 5 pages + note on top", RestaurantFreeBuild.Options.OptionLayout.OptionKeys().Count == 15 && RestaurantFreeBuild.Options.OptionLayout.Top.Length == 7 && RestaurantFreeBuild.Options.OptionLayout.Pages.Length == 5);
		Check("options: day end on its own page, default on", RestaurantFreeBuild.Options.OptionLayout.Page("dayflow")?.Items[0].Key == RestaurantFreeBuild.DayEnd.DayEndRules.Key && RestaurantFreeBuild.DayEnd.DayEndRules.Default && RestaurantFreeBuild.Options.OptionLayout.ToggleLabelKey(RestaurantFreeBuild.DayEnd.DayEndRules.Key) == "dayEnd");
		Check("options: an option = name label + value box, original lines only when shown", RestaurantFreeBuild.Options.OptionLayout.Elements(RestaurantFreeBuild.Options.OptionLayout.Page("pointer").Items, false) == 13 && RestaurantFreeBuild.Options.OptionLayout.Elements(RestaurantFreeBuild.Options.OptionLayout.Page("collision").Items, false) == 9 && RestaurantFreeBuild.Options.OptionLayout.Elements(RestaurantFreeBuild.Options.OptionLayout.Page("collision").Items, true) == 10);
		bool texts = true;
		foreach (RestaurantFreeBuild.Options.OptionPage page in RestaurantFreeBuild.Options.OptionLayout.Pages)
		{
			texts &= rows.ContainsKey(page.ButtonKey);
			foreach (RestaurantFreeBuild.Options.OptionItem item in page.Items)
			{
				texts &= item.IsOption ? rows.ContainsKey(RestaurantFreeBuild.Options.OptionLayout.NameKey(item)) : rows.ContainsKey(item.Key);
			}
		}
		Check("options: every page / label / description has a text", texts);
		string[] langs = { "en", "ru", "de", "zh" };
		for (int col = 0; col < 4; col++)
		{
			int c = col;
			bool zh = c == 3;
			Func<string, string> t = key => !rows.TryGetValue(key, out string[] r) ? key : r[c].Replace("\\n", "\n");
			// Worst original-mod line: all three groups (players, customers, doors).
			string originals = string.Join(zh ? "\u3001" : ", ", new[] { t("collPlayers"), t("collCustomers"), t("collDoors") });
			Func<string, string> shown = key => key == "collOriginal" ? RestaurantFreeBuild.Options.OptionLayout.OriginalsText(t(key), originals) : t(key);
			Func<RestaurantFreeBuild.Options.OptionItem, IEnumerable<string>> values = item => item.Kind == RestaurantFreeBuild.Options.OptionKind.Arm ? new[] { "1 " + t("tile"), "10 " + t("tiles") } : item.Kind == RestaurantFreeBuild.Options.OptionKind.Centre ? RestaurantFreeBuild.Options.OptionLayout.CentreValueKeys.Select(t) : new[] { t("on"), t("off") };
			List<string> problems = RestaurantFreeBuild.Options.OptionLayout.Problems(shown, values, originalsShown: true);
			Check("options: pages fit, labels / values / info lines short [" + langs[c] + "] " + string.Join("; ", problems), problems.Count == 0);
		}
		// Calibration against the menu in game: "Players: On" (5.3 em) kept the value box's size, "Customers: On" (6.3 em) shrank.
		Check("options: em estimate calibrated", RestaurantFreeBuild.Options.OptionLayout.Em("Players: On") <= RestaurantFreeBuild.Options.OptionLayout.MaxValueEm && RestaurantFreeBuild.Options.OptionLayout.Em("Customers: On") > RestaurantFreeBuild.Options.OptionLayout.MaxValueEm);
	}

	private static string SourceFile([System.Runtime.CompilerServices.CallerFilePath] string path = "") => path;

	// F8 editor: right press while the left button draws cancels; both buttons swallowed until released.
	private static void DragButtonTests()
	{
		RestaurantFreeBuild.DragButtons b = new RestaurantFreeBuild.DragButtons();
		RestaurantFreeBuild.DragStep S(bool open, bool ld, bool lh, bool rd, bool rh, bool canStart = true, bool canRight = true) => b.Step(open, ld, lh, rd, rh, canStart, canRight);
		const RestaurantFreeBuild.DragStep None = RestaurantFreeBuild.DragStep.None;
		// Plain draw: press, hold, release.
		Check("drag: left press starts", S(false, true, true, false, false) == RestaurantFreeBuild.DragStep.Start);
		Check("drag: held = nothing", S(true, false, true, false, false) == None);
		Check("drag: release finishes", S(true, false, false, false, false) == RestaurantFreeBuild.DragStep.Finish);
		Check("drag: click within one frame = start + finish", S(false, true, false, false, false) == (RestaurantFreeBuild.DragStep.Start | RestaurantFreeBuild.DragStep.Finish));
		Check("drag: plain right click reverts", S(false, false, false, true, true) == RestaurantFreeBuild.DragStep.RightClick && S(false, false, false, false, false) == None);
		Check("drag: right click refused when not allowed", S(false, false, false, true, true, canRight: false) == None && S(false, false, false, false, false) == None);
		Check("drag: left press refused over the HUD", S(false, true, true, false, false, canStart: false) == None && S(false, false, false, false, false) == None);
		// Cancel: right press while drawing, then release left first.
		Check("drag: left press (cancel case)", S(false, true, true, false, false) == RestaurantFreeBuild.DragStep.Start);
		Check("drag: right press while drawing cancels", S(true, false, true, true, true) == RestaurantFreeBuild.DragStep.Cancel && b.Swallowing);
		Check("drag: left release after cancel places nothing", S(false, false, false, false, true) == None && b.Swallowing);
		Check("drag: right release after cancel does nothing", S(false, false, false, false, false) == None && !b.Swallowing);
		Check("drag: next right click reverts again", S(false, false, false, true, true) == RestaurantFreeBuild.DragStep.RightClick && S(false, false, false, false, false) == None);
		// Cancel, then release right first while left still held: a second right press is swallowed too.
		S(false, true, true, false, false);
		Check("drag: cancel (right released first)", S(true, false, true, true, true) == RestaurantFreeBuild.DragStep.Cancel);
		Check("drag: right released, left held = nothing", S(false, false, true, false, false) == None && b.Swallowing);
		Check("drag: another right press while the cancelled left is held = nothing", S(false, false, true, true, true) == None && S(false, false, true, false, false) == None);
		Check("drag: left release after cancel places nothing (2)", S(false, false, false, false, false) == None && !b.Swallowing);
		Check("drag: next left press draws again", S(false, true, true, false, false) == RestaurantFreeBuild.DragStep.Start && S(true, false, false, false, false) == RestaurantFreeBuild.DragStep.Finish);
		// Both pressed in the same frame: nothing at all until both are up.
		Check("drag: left + right in one frame = nothing", S(false, true, true, true, true) == None && b.Swallowing && S(false, false, false, false, false) == None && !b.Swallowing);
		// Right held before the left press: the draw works, releasing right does not cancel it.
		Check("drag: right already held, left press draws", S(false, true, true, false, true) == RestaurantFreeBuild.DragStep.Start && S(true, false, true, false, false) == None && S(true, false, false, false, false) == RestaurantFreeBuild.DragStep.Finish);
		// Editor closed while swallowing.
		S(false, true, true, false, false);
		S(true, false, true, true, true);
		b.Reset();
		Check("drag: reset forgets the swallow", !b.Swallowing && S(false, true, true, false, false) == RestaurantFreeBuild.DragStep.Start);
	}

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

	// Build mode (vanilla crane): ids on the channel, pan clamping, ready-after-build-mode queue, keyboard registry, nightly auto entry.
	private static void CraneTests()
	{
		foreach (string f in RestaurantFreeBuild.CameraControl.CentreMath.SelfCheck())
		{
			Check("camera centring: " + f, false);
		}
		Check("camera centring: pure checks (all)", RestaurantFreeBuild.CameraControl.CentreMath.SelfCheck().Count == 0);
		foreach (string f in QuickTween.SelfCheck())
		{
			Check("quick centring change: " + f, false);
		}
		Check("quick centring change: 100 ms ease-out (all)", QuickTween.SelfCheck().Count == 0 && QuickTween.Seconds == 0.1f);
		Check("camera centring: option keys = CentreMath keys", RestaurantFreeBuild.CameraControl.CentreMath.Key(RestaurantFreeBuild.CameraControl.CameraMode.Normal) == RestaurantFreeBuild.Options.OptionLayout.KeyCentrePlay && RestaurantFreeBuild.CameraControl.CentreMath.Key(RestaurantFreeBuild.CameraControl.CameraMode.Build) == RestaurantFreeBuild.Options.OptionLayout.KeyCentreBuild && RestaurantFreeBuild.CameraControl.CentreMath.Key(RestaurantFreeBuild.CameraControl.CameraMode.Editor) == RestaurantFreeBuild.Options.OptionLayout.KeyCentreEditor);
		Check("camera centring: labels = menu labels", RestaurantFreeBuild.CameraControl.CentreMath.LabelKey(RestaurantFreeBuild.CameraControl.CameraMode.Build) == RestaurantFreeBuild.Options.OptionLayout.ToggleLabelKey(RestaurantFreeBuild.Options.OptionLayout.KeyCentreBuild));
		List<string> fails = RestaurantFreeBuild.Crane.CraneMath.SelfCheck();
		foreach (string f in fails)
		{
			Check("crane: " + f, false);
		}
		Check("crane math (all)", fails.Count == 0);
	}

	private static int Main()
	{
		CraneTests();
		Func<int, int, int, int, bool> open = Walls();
		RestaurantFreeBuild.Collision.CollisionTests.Run(Check);
		RestaurantFreeBuild.ItemSwap.ItemSwapTests.Run(Check);
		Check("options: item swap toggle + description on the pointer page", Array.Exists(RestaurantFreeBuild.Options.OptionLayout.Page("pointer").Items, i => i.Kind == RestaurantFreeBuild.Options.OptionKind.Toggle && i.Key == RestaurantFreeBuild.ItemSwap.ItemSwapRules.OptionKey) && Array.Exists(RestaurantFreeBuild.Options.OptionLayout.Page("pointer").Items, i => i.Key == "swapInfo"));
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
		// C key (pointer facing on / off): same guards as X, plus a game action rebound to C.
		Check("C hotkey accepted in normal play", PointerMath.FacingHotkeyAccepted(editing: false, uiBlocked: false, buildMode: false, keyBoundInGame: false));
		Check("C hotkey ignored in the F8 editor", !PointerMath.FacingHotkeyAccepted(true, false, false, false));
		Check("C hotkey ignored while UI owns input (text field / F6 / F7 / pause)", !PointerMath.FacingHotkeyAccepted(false, true, false, false));
		Check("C hotkey ignored in build mode", !PointerMath.FacingHotkeyAccepted(false, false, true, false));
		Check("C hotkey ignored when the game binds C", !PointerMath.FacingHotkeyAccepted(false, false, false, true));
		Check("vanilla keyboard map has no C", !PointerMath.BindsKeyboardKey(new[] { "<Keyboard>/P", "<Keyboard>/O", "<Keyboard>/K", "<Keyboard>/L", "<Keyboard>/w", "<Keyboard>/a", "<Keyboard>/s", "<Keyboard>/d", "<Keyboard>/space", "<Keyboard>/escape", "<Keyboard>/enter", "<Mouse>/leftButton", "", null }, "c"));
		Check("rebound action on C detected (any case)", PointerMath.BindsKeyboardKey(new[] { "<Keyboard>/P", "<Keyboard>/C" }, "c") && PointerMath.BindsKeyboardKey(new[] { "<Keyboard>/c" }, "c"));
		Check("other keys / devices are not C", !PointerMath.BindsKeyboardKey(new[] { "<Keyboard>/ctrl", "<Keyboard>/leftCtrl", "<Gamepad>/c", "<Keyboard>/x" }, "c") && !PointerMath.BindsKeyboardKey(null, "c"));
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
		FramingTests();
		OptionPageTests();
		DragButtonTests();
		FarAndFallbackTests();
		Console.WriteLine($"passed={Passed} failed={Failed}");
		return Failed == 0 ? 0 : 1;
	}
}
