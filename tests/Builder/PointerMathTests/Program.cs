using System;
using System.Collections.Generic;
using System.Linq;
using PlateUpQoL.Builder.CameraControl;
using PlateUpQoL.Builder.Pointer;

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
		string uiText = System.IO.Path.Combine(System.IO.Path.GetDirectoryName(SourceFile()), "..", "..", "..", "src", "Core", "L10n", "QolText.Builder.Ui.cs");
		Dictionary<string, string[]> rows = new Dictionary<string, string[]>();
		string q = "\"((?:[^\"\\\\]|\\\\.)*)\"";
		foreach (System.Text.RegularExpressions.Match m in System.Text.RegularExpressions.Regex.Matches(System.IO.File.ReadAllText(uiText), "Fb\\(\"ptr\\.(\\w+)\", " + q + ", " + q + ", " + q + "\\);"))
		{
			// Fb(key, en, zh, de) → { en, de, zh }
			rows[m.Groups[1].Value] = new[] { m.Groups[2].Value, m.Groups[4].Value, m.Groups[3].Value };
		}
		Check("options: ptr texts parsed from QolText.Builder.Ui.cs", rows.Count > 20 && rows.ContainsKey("menuName"));
		List<string> structure = PlateUpQoL.Builder.Options.OptionLayout.StructureProblems(PlateUpQoL.Builder.Options.OptionLayout.AllKeys());
		Check("options: every old option key on exactly one page, no option on the top page [" + string.Join("; ", structure) + "]", structure.Count == 0);
		Check("options: build mode has no centring option (always building-centred), its key stays reserved", !PlateUpQoL.Builder.Options.OptionLayout.OptionKeys().Contains(PlateUpQoL.Builder.Options.OptionLayout.KeyCentreBuild) && Array.IndexOf(PlateUpQoL.Builder.Options.OptionLayout.AllKeys(), PlateUpQoL.Builder.Options.OptionLayout.KeyCentreBuild) < 0 && PlateUpQoL.Builder.Options.OptionLayout.Page("camera").Items.Any(i => i.Key == "centreBuildInfo"));
		Check("options: 15 options (11 old + 2 camera centring + day end + item swap), 5 pages + note on top", PlateUpQoL.Builder.Options.OptionLayout.OptionKeys().Count == 15 && PlateUpQoL.Builder.Options.OptionLayout.Top.Length == 7 && PlateUpQoL.Builder.Options.OptionLayout.Pages.Length == 5);
		Check("options: day end on its own page, default on", PlateUpQoL.Builder.Options.OptionLayout.Page("dayflow")?.Items[0].Key == PlateUpQoL.Builder.DayEnd.DayEndRules.Key && PlateUpQoL.Builder.DayEnd.DayEndRules.Default && PlateUpQoL.Builder.Options.OptionLayout.ToggleLabelKey(PlateUpQoL.Builder.DayEnd.DayEndRules.Key) == "dayEnd");
		Check("options: an option = name label + value box, original lines only when shown", PlateUpQoL.Builder.Options.OptionLayout.Elements(PlateUpQoL.Builder.Options.OptionLayout.Page("pointer").Items, false) == 13 && PlateUpQoL.Builder.Options.OptionLayout.Elements(PlateUpQoL.Builder.Options.OptionLayout.Page("collision").Items, false) == 9 && PlateUpQoL.Builder.Options.OptionLayout.Elements(PlateUpQoL.Builder.Options.OptionLayout.Page("collision").Items, true) == 10);
		bool texts = true;
		foreach (PlateUpQoL.Builder.Options.OptionPage page in PlateUpQoL.Builder.Options.OptionLayout.Pages)
		{
			texts &= rows.ContainsKey(page.ButtonKey);
			foreach (PlateUpQoL.Builder.Options.OptionItem item in page.Items)
			{
				texts &= item.IsOption ? rows.ContainsKey(PlateUpQoL.Builder.Options.OptionLayout.NameKey(item)) : rows.ContainsKey(item.Key);
			}
		}
		Check("options: every page / label / description has a text", texts);
		string[] langs = { "en", "de", "zh" };
		for (int col = 0; col < 3; col++)
		{
			int c = col;
			bool zh = c == 2;
			Func<string, string> t = key => !rows.TryGetValue(key, out string[] r) ? key : r[c].Replace("\\n", "\n");
			// Worst original-mod line: all three groups (players, customers, doors).
			string originals = string.Join(zh ? "\u3001" : ", ", new[] { t("collPlayers"), t("collCustomers"), t("collDoors") });
			Func<string, string> shown = key => key == "collOriginal" ? PlateUpQoL.Builder.Options.OptionLayout.OriginalsText(t(key), originals) : t(key);
			Func<PlateUpQoL.Builder.Options.OptionItem, IEnumerable<string>> values = item => item.Kind == PlateUpQoL.Builder.Options.OptionKind.Arm ? new[] { "1 " + t("tile"), "10 " + t("tiles") } : item.Kind == PlateUpQoL.Builder.Options.OptionKind.Centre ? PlateUpQoL.Builder.Options.OptionLayout.CentreValueKeys.Select(t) : new[] { t("on"), t("off") };
			List<string> problems = PlateUpQoL.Builder.Options.OptionLayout.Problems(shown, values, originalsShown: true);
			Check("options: pages fit, labels / values / info lines short [" + langs[c] + "] " + string.Join("; ", problems), problems.Count == 0);
		}
		// Calibration against the menu in game: "Players: On" (5.3 em) kept the value box's size, "Customers: On" (6.3 em) shrank.
		Check("options: em estimate calibrated", PlateUpQoL.Builder.Options.OptionLayout.Em("Players: On") <= PlateUpQoL.Builder.Options.OptionLayout.MaxValueEm && PlateUpQoL.Builder.Options.OptionLayout.Em("Customers: On") > PlateUpQoL.Builder.Options.OptionLayout.MaxValueEm);
	}

	private static string SourceFile([System.Runtime.CompilerServices.CallerFilePath] string path = "") => path;

	// F8 editor: right press while the left button draws cancels; both buttons swallowed until released.
	private static void DragButtonTests()
	{
		PlateUpQoL.Builder.DragButtons b = new PlateUpQoL.Builder.DragButtons();
		PlateUpQoL.Builder.DragStep S(bool open, bool ld, bool lh, bool rd, bool rh, bool canStart = true, bool canRight = true) => b.Step(open, ld, lh, rd, rh, canStart, canRight);
		const PlateUpQoL.Builder.DragStep None = PlateUpQoL.Builder.DragStep.None;
		// Plain draw: press, hold, release.
		Check("drag: left press starts", S(false, true, true, false, false) == PlateUpQoL.Builder.DragStep.Start);
		Check("drag: held = nothing", S(true, false, true, false, false) == None);
		Check("drag: release finishes", S(true, false, false, false, false) == PlateUpQoL.Builder.DragStep.Finish);
		Check("drag: click within one frame = start + finish", S(false, true, false, false, false) == (PlateUpQoL.Builder.DragStep.Start | PlateUpQoL.Builder.DragStep.Finish));
		Check("drag: plain right click reverts", S(false, false, false, true, true) == PlateUpQoL.Builder.DragStep.RightClick && S(false, false, false, false, false) == None);
		Check("drag: right click refused when not allowed", S(false, false, false, true, true, canRight: false) == None && S(false, false, false, false, false) == None);
		Check("drag: left press refused over the HUD", S(false, true, true, false, false, canStart: false) == None && S(false, false, false, false, false) == None);
		// Cancel: right press while drawing, then release left first.
		Check("drag: left press (cancel case)", S(false, true, true, false, false) == PlateUpQoL.Builder.DragStep.Start);
		Check("drag: right press while drawing cancels", S(true, false, true, true, true) == PlateUpQoL.Builder.DragStep.Cancel && b.Swallowing);
		Check("drag: left release after cancel places nothing", S(false, false, false, false, true) == None && b.Swallowing);
		Check("drag: right release after cancel does nothing", S(false, false, false, false, false) == None && !b.Swallowing);
		Check("drag: next right click reverts again", S(false, false, false, true, true) == PlateUpQoL.Builder.DragStep.RightClick && S(false, false, false, false, false) == None);
		// Cancel, then release right first while left still held: a second right press is swallowed too.
		S(false, true, true, false, false);
		Check("drag: cancel (right released first)", S(true, false, true, true, true) == PlateUpQoL.Builder.DragStep.Cancel);
		Check("drag: right released, left held = nothing", S(false, false, true, false, false) == None && b.Swallowing);
		Check("drag: another right press while the cancelled left is held = nothing", S(false, false, true, true, true) == None && S(false, false, true, false, false) == None);
		Check("drag: left release after cancel places nothing (2)", S(false, false, false, false, false) == None && !b.Swallowing);
		Check("drag: next left press draws again", S(false, true, true, false, false) == PlateUpQoL.Builder.DragStep.Start && S(true, false, false, false, false) == PlateUpQoL.Builder.DragStep.Finish);
		// Both pressed in the same frame: nothing at all until both are up.
		Check("drag: left + right in one frame = nothing", S(false, true, true, true, true) == None && b.Swallowing && S(false, false, false, false, false) == None && !b.Swallowing);
		// Right held before the left press: the draw works, releasing right does not cancel it.
		Check("drag: right already held, left press draws", S(false, true, true, false, true) == PlateUpQoL.Builder.DragStep.Start && S(true, false, true, false, false) == None && S(true, false, false, false, false) == PlateUpQoL.Builder.DragStep.Finish);
		// Editor closed while swallowing.
		S(false, true, true, false, false);
		S(true, false, true, true, true);
		b.Reset();
		Check("drag: reset forgets the swallow", !b.Swallowing && S(false, true, true, false, false) == PlateUpQoL.Builder.DragStep.Start);
	}

	// WP09 (design §I1): with a wall tool the right button draws a remove line; a left press while it draws cancels (symmetric).
	private static void RightDragTests()
	{
		PlateUpQoL.Builder.DragButtons b = new PlateUpQoL.Builder.DragButtons();
		PlateUpQoL.Builder.DragStep W(bool open, bool ld, bool lh, bool rd, bool rh, bool canStart = true, bool canRight = true) => b.Step(open, ld, lh, rd, rh, canStart, canRight, rightDraws: true);
		PlateUpQoL.Builder.DragStep T(bool open, bool ld, bool lh, bool rd, bool rh) => b.Step(open, ld, lh, rd, rh, true, true, rightDraws: false);
		const PlateUpQoL.Builder.DragStep None = PlateUpQoL.Builder.DragStep.None;
		const PlateUpQoL.Builder.DragStep RStart = PlateUpQoL.Builder.DragStep.RightStart;
		const PlateUpQoL.Builder.DragStep RFinish = PlateUpQoL.Builder.DragStep.RightFinish;
		// Plain remove drag: press, hold, release = one gesture.
		Check("rdrag: right press starts a remove gesture", W(false, false, false, true, true) == RStart && b.RightGesture);
		Check("rdrag: held = nothing", W(true, false, false, false, true) == None);
		Check("rdrag: release finishes", W(true, false, false, false, false) == RFinish && !b.RightGesture);
		Check("rdrag: right click within one frame = start + finish", W(false, false, false, true, false) == (RStart | RFinish) && !b.RightGesture);
		Check("rdrag: never a revert with a wall tool", W(false, false, false, true, true) != PlateUpQoL.Builder.DragStep.RightClick && W(true, false, false, false, false) == RFinish);
		// Left press while the right button removes: cancel, both swallowed until released.
		Check("rdrag: start (cancel case)", W(false, false, false, true, true) == RStart);
		Check("rdrag: left press while removing cancels", W(true, true, true, false, true) == PlateUpQoL.Builder.DragStep.Cancel && b.Swallowing && !b.RightGesture);
		Check("rdrag: right release after cancel does nothing", W(false, false, true, false, false) == None && b.Swallowing);
		Check("rdrag: left release after cancel does nothing", W(false, false, false, false, false) == None && !b.Swallowing);
		Check("rdrag: next right press removes again", W(false, false, false, true, true) == RStart && W(true, false, false, false, false) == RFinish);
		// Left gesture open: a right press still cancels it (does not start a removal).
		Check("rdrag: left draw (wall tool)", W(false, true, true, false, false) == PlateUpQoL.Builder.DragStep.Start);
		Check("rdrag: right press while the left draws cancels", W(true, false, true, true, true) == PlateUpQoL.Builder.DragStep.Cancel && b.Swallowing && !b.RightGesture);
		W(false, false, false, false, false);
		Check("rdrag: swallow cleared", !b.Swallowing);
		// Refused over the HUD / while a reply is pending, and while the left button is held.
		Check("rdrag: right press over the HUD = nothing", W(false, false, false, true, true, canStart: false) == None && W(false, false, false, false, false) == None);
		Check("rdrag: left already held = no removal", W(false, false, true, true, true) == None && W(false, false, false, false, false) == None);
		// Both pressed in one frame: nothing until both are up.
		Check("rdrag: left + right in one frame = nothing", W(false, true, true, true, true) == None && b.Swallowing && W(false, false, false, false, false) == None && !b.Swallowing);
		// Tile tools keep the plain right click = revert.
		Check("rdrag: tile tool right click reverts", T(false, false, false, true, true) == PlateUpQoL.Builder.DragStep.RightClick && T(false, false, false, false, false) == None);
		// Gesture closed outside (Esc): the right flag does not leak into the next left gesture.
		Check("rdrag: start before Esc", W(false, false, false, true, true) == RStart && b.RightGesture);
		Check("rdrag: Esc closed it (open=false) -> right held = nothing", W(false, false, false, false, true) == None && !b.RightGesture);
		W(false, false, false, false, false);
		Check("rdrag: left gesture after Esc finishes on left release", W(false, true, true, false, false) == PlateUpQoL.Builder.DragStep.Start && W(true, false, false, false, false) == PlateUpQoL.Builder.DragStep.Finish);
		b.Reset();
		Check("rdrag: reset clears the right flag", !b.RightGesture && !b.Swallowing);
	}

	// WP09 (design §I2): rooms opened into one take the floor of the largest old room (tie: smaller id).
	private static void RoomMergeTests()
	{
		const int Dining = 1, Kitchen = 2;
		Check("merge: one room = no merge", PlateUpQoL.Builder.RoomMerge.Dominant(new[] { 5, 5, 5 }) == null);
		Check("merge: empty = no merge", PlateUpQoL.Builder.RoomMerge.Dominant(new int[0]) == null);
		Check("merge: largest wins", PlateUpQoL.Builder.RoomMerge.Dominant(new[] { 7, 7, 7, 3, 3 }) == 7);
		Check("merge: tie = smaller id", PlateUpQoL.Builder.RoomMerge.Dominant(new[] { 9, 9, 4, 4 }) == 4);
		Check("merge: negative ids (random room ids)", PlateUpQoL.Builder.RoomMerge.Dominant(new[] { -50, -50, 12 }) == -50 && PlateUpQoL.Builder.RoomMerge.Dominant(new[] { -50, 12 }) == -50);
		Check("merge: three rooms", PlateUpQoL.Builder.RoomMerge.Dominant(new[] { 1, 2, 2, 3, 3, 3 }) == 3);
		Check("majority: most common", PlateUpQoL.Builder.RoomMerge.Majority(new[] { Kitchen, Kitchen, Dining }, Dining) == Kitchen);
		Check("majority: tie prefers preferred", PlateUpQoL.Builder.RoomMerge.Majority(new[] { Kitchen, Dining }, Kitchen) == Kitchen && PlateUpQoL.Builder.RoomMerge.Majority(new[] { Kitchen, Dining }, Dining) == Dining);
		Check("majority: tie without preferred = smaller", PlateUpQoL.Builder.RoomMerge.Majority(new[] { 5, 3 }, 9) == 3);
		Check("majority: empty = preferred", PlateUpQoL.Builder.RoomMerge.Majority(new int[0], 4) == 4);
		// Big kitchen (6 tiles, id 2) opened to a small dining room (3 tiles, id 1): everything kitchen floor.
		List<(int, int)> area = new List<(int, int)>();
		for (int i = 0; i < 6; i++) area.Add((2, Kitchen));
		for (int i = 0; i < 3; i++) area.Add((1, Dining));
		Check("plan: kitchen dominates", PlateUpQoL.Builder.RoomMerge.Plan(area, id => id == 2 ? Kitchen : Dining, out int dom, out int floor) && dom == 2 && floor == Kitchen);
		// Dominant room with a painted floor: its own majority floor counts, not its natural one.
		List<(int, int)> painted = new List<(int, int)> { (4, Dining), (4, Dining), (4, Kitchen), (8, Kitchen) };
		Check("plan: dominant's painted majority", PlateUpQoL.Builder.RoomMerge.Plan(painted, id => Kitchen, out dom, out floor) && dom == 4 && floor == Dining);
		// Dominant half painted: tie -> its natural floor.
		List<(int, int)> half = new List<(int, int)> { (4, Dining), (4, Kitchen), (8, Dining) };
		Check("plan: tie -> natural floor of the dominant", PlateUpQoL.Builder.RoomMerge.Plan(half, id => id == 4 ? Kitchen : Dining, out dom, out floor) && dom == 4 && floor == Kitchen);
		// Equal sizes: smaller id decides.
		List<(int, int)> equal = new List<(int, int)> { (20, Kitchen), (20, Kitchen), (10, Dining), (10, Dining) };
		Check("plan: equal sizes -> smaller id", PlateUpQoL.Builder.RoomMerge.Plan(equal, id => id == 20 ? Kitchen : Dining, out dom, out floor) && dom == 10 && floor == Dining);
		Check("plan: single room -> no plan", !PlateUpQoL.Builder.RoomMerge.Plan(new List<(int, int)> { (3, Dining), (3, Kitchen) }, id => Dining, out _, out _));
		Dictionary<int, int> decor = new Dictionary<int, int> { [2] = 1111, [1] = 2222 };
		Check("decor: dominant's decor", PlateUpQoL.Builder.RoomMerge.MergedDecor(2, decor) == 1111);
		Check("decor: dominant without decor = none", PlateUpQoL.Builder.RoomMerge.MergedDecor(5, decor) == 0 && PlateUpQoL.Builder.RoomMerge.MergedDecor(5, null) == 0);
	}

	// WP09 (design §I3, user U2): lot limit 30 / 32 (48 / 64 experimental), new restaurants +4 on the sides and back.
	private static void MapRulesTests()
	{
		Check("map: default 32", PlateUpQoL.Builder.MapRules.MaxSizeOf(null) == 32 && PlateUpQoL.Builder.MapRules.MaxSizeOf("junk") == 32 && PlateUpQoL.Builder.MapRules.MaxSizeOf("31") == 32);
		Check("map: choices", PlateUpQoL.Builder.MapRules.MaxSizeOf("30") == 30 && PlateUpQoL.Builder.MapRules.MaxSizeOf("32") == 32 && PlateUpQoL.Builder.MapRules.MaxSizeOf("48") == 48 && PlateUpQoL.Builder.MapRules.MaxSizeOf("64") == 64);
		Check("map: experimental above 32", !PlateUpQoL.Builder.MapRules.Experimental(30) && !PlateUpQoL.Builder.MapRules.Experimental(32) && PlateUpQoL.Builder.MapRules.Experimental(48));
		Check("map: beyond texture", !PlateUpQoL.Builder.MapRules.BeyondTexture(32, 32) && PlateUpQoL.Builder.MapRules.BeyondTexture(33, 10) && PlateUpQoL.Builder.MapRules.BeyondTexture(10, 40));
		Check("map: rooms over 15 warn", !PlateUpQoL.Builder.MapRules.TooManyRooms(15) && PlateUpQoL.Builder.MapRules.TooManyRooms(16));
		// Vanilla 16x12 lot at -8,-6..7,5: +4 left/right/back, street row (min y) fixed.
		Check("pad: +4 each side and back", PlateUpQoL.Builder.MapRules.Pad(-8, -6, 7, 5, 4, 32, out int a, out int b2, out int c, out int d) && a == -12 && b2 == -6 && c == 11 && d == 9);
		Check("pad: 0 = vanilla", !PlateUpQoL.Builder.MapRules.Pad(-8, -6, 7, 5, 0, 32, out a, out b2, out c, out d) && a == -8 && c == 7 && d == 5);
		// Wide lot near the limit: width capped at 32 (split evenly, the odd tile right), back still +4.
		Check("pad: width capped", PlateUpQoL.Builder.MapRules.Pad(0, 0, 26, 9, 4, 32, out a, out b2, out c, out d) && a == -2 && c == 29 && c - a + 1 == 32 && d == 13);
		Check("pad: odd remainder to the right", PlateUpQoL.Builder.MapRules.Pad(0, 0, 28, 9, 4, 32, out a, out b2, out c, out d) && a == -1 && c == 30 && c - a + 1 == 32);
		Check("pad: height capped", PlateUpQoL.Builder.MapRules.Pad(0, 0, 9, 29, 4, 32, out a, out b2, out c, out d) && d == 31 && d - b2 + 1 == 32 && a == -4 && c == 13);
		Check("pad: already at the limit = nothing", !PlateUpQoL.Builder.MapRules.Pad(0, 0, 31, 31, 4, 32, out a, out b2, out c, out d) && a == 0 && c == 31 && d == 31);
		Check("pad: limit 30", PlateUpQoL.Builder.MapRules.Pad(0, 0, 23, 9, 6, 30, out a, out b2, out c, out d) && c - a + 1 == 30 && d == 15);
		Check("pad: empty lot = nothing", !PlateUpQoL.Builder.MapRules.Pad(0, 0, -1, -1, 4, 32, out _, out _, out _, out _));
		Check("pad: lot over the limit (experimental lot, limit lowered) never shrinks", !PlateUpQoL.Builder.MapRules.Pad(0, 0, 39, 39, 4, 32, out a, out b2, out c, out d) && a == 0 && c == 39 && d == 39);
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
		foreach (string f in PlateUpQoL.Builder.CameraControl.CentreMath.SelfCheck())
		{
			Check("camera centring: " + f, false);
		}
		Check("camera centring: pure checks (all)", PlateUpQoL.Builder.CameraControl.CentreMath.SelfCheck().Count == 0);
		foreach (string f in QuickTween.SelfCheck())
		{
			Check("quick centring change: " + f, false);
		}
		Check("quick centring change: 100 ms ease-out (all)", QuickTween.SelfCheck().Count == 0 && QuickTween.Seconds == 0.1f);
		Check("camera centring: option keys = CentreMath keys", PlateUpQoL.Builder.CameraControl.CentreMath.Key(PlateUpQoL.Builder.CameraControl.CameraMode.Normal) == PlateUpQoL.Builder.Options.OptionLayout.KeyCentrePlay && PlateUpQoL.Builder.CameraControl.CentreMath.Key(PlateUpQoL.Builder.CameraControl.CameraMode.Build) == PlateUpQoL.Builder.Options.OptionLayout.KeyCentreBuild && PlateUpQoL.Builder.CameraControl.CentreMath.Key(PlateUpQoL.Builder.CameraControl.CameraMode.Editor) == PlateUpQoL.Builder.Options.OptionLayout.KeyCentreEditor);
		Check("camera centring: labels = menu labels", PlateUpQoL.Builder.CameraControl.CentreMath.LabelKey(PlateUpQoL.Builder.CameraControl.CameraMode.Build) == PlateUpQoL.Builder.Options.OptionLayout.ToggleLabelKey(PlateUpQoL.Builder.Options.OptionLayout.KeyCentreBuild));
		List<string> fails = PlateUpQoL.Builder.Crane.CraneMath.SelfCheck();
		foreach (string f in fails)
		{
			Check("crane: " + f, false);
		}
		Check("crane math (all)", fails.Count == 0);
	}

	// WP10: L key (ping) at the pointer: when the press / release frames are rewritten, the per-player flag on the wire.
	private static void PingTests(PointerState s)
	{
		Check("ping: press frame -> target + location", PointerMath.ChoosePing(true, true, true, false, true) == PingOverride.TargetAndLocation);
		Check("ping: release frame -> location only", PointerMath.ChoosePing(true, true, false, true, true) == PingOverride.LocationOnly);
		Check("ping: press wins over a same-frame release", PointerMath.ChoosePing(true, true, true, true, true) == PingOverride.TargetAndLocation);
		Check("ping: other frames untouched", PointerMath.ChoosePing(true, true, false, false, true) == PingOverride.None);
		Check("ping: option off = vanilla", PointerMath.ChoosePing(true, false, true, false, true) == PingOverride.None && PointerMath.ChoosePing(true, false, false, true, true) == PingOverride.None);
		Check("ping: release frame with a Grab / Act attempt keeps its location", PointerMath.ChoosePing(true, true, false, true, false) == PingOverride.None);
		Check("ping: press frame does not depend on the look flag", PointerMath.ChoosePing(true, true, true, false, false) == PingOverride.TargetAndLocation);
		Check("ping: no active pointer (gamepad / pointer off) = vanilla", PointerMath.ChoosePing(false, true, true, false, true) == PingOverride.None && PointerMath.ChoosePing(false, true, false, true, true) == PingOverride.None);
		Check("ping: choice enum keeps the old values", (int)InteractionChoice.Vanilla == 0 && (int)InteractionChoice.PointerTarget == 1 && (int)InteractionChoice.PointerLocation == 2 && (int)InteractionChoice.PointerPing == 3);
		PointerState on = s;
		on.PingAtPointer = true;
		string w1 = PointerWire.Format(on);
		Check("ping: wire carries the flag " + w1, w1.EndsWith("|1", StringComparison.Ordinal) && w1.Split('|').Length == 11 && PointerWire.TryParse(w1, out var p1) && p1.PingAtPointer && p1.PlayerId == 12);
		PointerState off = s;
		off.PingAtPointer = false;
		string w0 = PointerWire.Format(off);
		Check("ping: wire flag off", w0.EndsWith("|0", StringComparison.Ordinal) && PointerWire.TryParse(w0, out var p0) && !p0.PingAtPointer);
		Check("ping: 10-field message (older build) = ping at pointer off", PointerWire.TryParse("FBP1|1|1|3|1|0|0|0|0|0", out var old) && !old.PingAtPointer && old.Arm == 3);
		Check("ping: 12 fields rejected", !PointerWire.TryParse("FBP1|1|1|3|1|0|0|0|0|0|1|1", out _));
		Check("ping: flag change is a state change (sent at once)", !on.SameTargetAs(off) && on.SameTargetAs(on));
	}

	private static int Main()
	{
		CraneTests();
		Func<int, int, int, int, bool> open = Walls();
		PlateUpQoL.Builder.Collision.CollisionTests.Run(Check);
		PlateUpQoL.Builder.ItemSwap.ItemSwapTests.Run(Check);
		Check("options: item swap toggle + description on the pointer page", Array.Exists(PlateUpQoL.Builder.Options.OptionLayout.Page("pointer").Items, i => i.Kind == PlateUpQoL.Builder.Options.OptionKind.Toggle && i.Key == PlateUpQoL.Builder.ItemSwap.ItemSwapRules.OptionKey) && Array.Exists(PlateUpQoL.Builder.Options.OptionLayout.Page("pointer").Items, i => i.Key == "swapInfo"));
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
		PingTests(s);
		System.Globalization.CultureInfo.CurrentCulture = new System.Globalization.CultureInfo("de-DE");
		Check("wire culture invariant", PointerWire.Format(s) == wire && PointerWire.TryParse(wire, out _));
		PointerRegistry.Set(s, 10f);
		Check("registry fresh", PointerRegistry.TryGetFresh(12, 11f, out _));
		Check("registry stale", !PointerRegistry.TryGetFresh(12, 13f, out _));
		Check("registry unknown", !PointerRegistry.TryGetFresh(99, 10f, out _));
		FramingTests();
		OptionPageTests();
		DragButtonTests();
		RightDragTests();
		RoomMergeTests();
		MapRulesTests();
		FarAndFallbackTests();
		Console.WriteLine($"passed={Passed} failed={Failed}");
		return Failed == 0 ? 0 : 1;
	}
}
