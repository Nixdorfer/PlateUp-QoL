using System;
using System.Collections;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using Kitchen;
using Kitchen.Layouts;
using Kitchen.Layouts.Features;
using KitchenData;
using PlateUpQoL.Builder.CameraControl;
using PlateUpQoL.Core.L10n;
using PlateUpQoL.Core.Settings;
using PlateUpQoL.Core.Settings.Registry;
using Unity.Collections;
using Unity.Entities;
using UnityEngine;
using UnityEngine.UI;

namespace PlateUpQoL.Builder;

/// <summary>
/// In-game self-test of WP09 (design §I, user U2 / U8), sub-mode <c>--qol-f8map-selftest</c> of the FreeBuild self-test
/// (with <c>--freebuild-selftest-quit</c>; result.txt + PNGs in _test/RestaurantBuilder). Starts its own run (title → HQ → random
/// restaurant, night 0): the new restaurant's extra ground, the F8 wall group (wall / half wall / door, no remove button), right-drag
/// removal through real mouse events, merged rooms with one floor (preview, apply, decor, undo all, setting off), the lot limit
/// 30 / 32 and the experimental 48 (applied 40 × 40 lot, screenshot for review), and the over-15-rooms warning. Every setting it
/// touches is restored; "Undo all" restores the night's layout.
/// </summary>
internal sealed class F8MapSelfTest
{
	public const string Argument = "--qol-f8map-selftest";

	private const string P = "f8map.";

	private static void Check(string name, bool ok, string detail = "") => SelfTest.Check(P + name, ok, detail);

	private static IEnumerator Wait(float seconds)
	{
		float end = Time.realtimeSinceStartup + seconds;
		while (Time.realtimeSinceStartup < end)
		{
			yield return null;
		}
	}

	private static IEnumerator WaitReply()
	{
		float end = Time.realtimeSinceStartup + 30f;
		while (EditMode.AwaitingReply && Time.realtimeSinceStartup < end)
		{
			yield return null;
		}
	}

	private static string BackupDir => Path.Combine(Application.persistentDataPath, "FreeBuildBackups");

	private static int BackupCount()
	{
		try
		{
			return Directory.Exists(BackupDir) ? Directory.GetFiles(BackupDir, "*.layout").Length : 0;
		}
		catch (Exception)
		{
			return -1;
		}
	}

	private static int RoomCount(LayoutBlueprint bp) => bp.Tiles.Values.Where(Editing.Interior).Select(r => r.ID).Distinct().Count();

	/// <summary>The machine's own values of the three WP09 settings, put back when the suite ends (also on quit).</summary>
	private static bool? savedUnify;

	private static string savedMax;

	private static int savedPad;

	/// <summary>Records the user's values and switches the three settings to their defaults for the run (the checks expect them).</summary>
	private static void UseDefaults()
	{
		savedUnify = BuilderMapSettings.UnifyFloorOn;
		savedMax = BuilderMapSettings.MaxSizeChoice;
		savedPad = BuilderMapSettings.StartPaddingTiles;
		Application.quitting += RestoreUserSettings;
		if (savedUnify != true || savedMax != "32" || savedPad != 4)
		{
			SelfTest.Line("INFO f8map: settings were " + savedUnify + " / " + savedMax + " / " + savedPad + "; defaults used for the suite, restored at the end");
		}
		BuilderMapSettings.UnifyFloor?.Set(true);
		BuilderMapSettings.MaxSize?.Set("32");
		BuilderMapSettings.StartPadding?.Set(4);
	}

	/// <summary>Puts the user's values back (idempotent).</summary>
	private static void RestoreUserSettings()
	{
		if (!savedUnify.HasValue)
		{
			return;
		}
		BuilderMapSettings.UnifyFloor?.Set(savedUnify.Value);
		BuilderMapSettings.MaxSize?.Set(savedMax);
		BuilderMapSettings.StartPadding?.Set(savedPad);
		savedUnify = null;
		Application.quitting -= RestoreUserSettings;
	}

	public IEnumerator Run(SelfTestRunner runner)
	{
		SelfTest.Line("PHASE f8map (WP09: F8 wall group, right-drag removal, unified floors, lot size, new-restaurant padding)");
		UseDefaults();
		bool unify0 = savedUnify ?? true;
		string max0 = savedMax;
		int pad0 = savedPad;
		try
		{
			IEnumerator body = Body(runner);
			while (body.MoveNext())
			{
				yield return body.Current;
			}
		}
		finally
		{
			RestoreUserSettings();
			SelfTest.Line("INFO f8map: user settings restored " + BuilderMapSettings.UnifyFloorOn + " / " + BuilderMapSettings.MaxSizeChoice + " / " + BuilderMapSettings.StartPaddingTiles);
		}
		Check("cleanup.user-settings-restored", BuilderMapSettings.UnifyFloorOn == unify0 && BuilderMapSettings.MaxSizeChoice == max0 && BuilderMapSettings.StartPaddingTiles == pad0, BuilderMapSettings.UnifyFloorOn + " / " + BuilderMapSettings.MaxSizeChoice + " / " + BuilderMapSettings.StartPaddingTiles);
	}

	private IEnumerator Body(SelfTestRunner runner)
	{
		Settings();
		int backups = BackupCount();
		int padsBefore = StartPadding.Applied;
		if (Environment.GetCommandLineArgs().Contains(SelfTest.StartRunArgument))
		{
			yield return runner.StartRun();
		}
		float start = Time.realtimeSinceStartup;
		while (!(FreeBuildService.HostReady && LayoutViews.FindRestaurant() != null && ConstructionSystem.Current != null && ConstructionSystem.Current.Snapshot != null && !ConstructionSystem.Current.Busy))
		{
			if (Time.realtimeSinceStartup - start > 600f)
			{
				Check("restaurant-at-night", false, "timed out after 10 min (scene " + GameInfo.CurrentScene + ")");
				yield break;
			}
			yield return Wait(1f);
		}
		yield return Wait(3f);
		for (int round = 0; round < 8; round++)
		{
			int dismissed = SelfTestRunner.DismissPopups();
			if (dismissed == 0 && round > 0)
			{
				break;
			}
			yield return Wait(1.5f);
		}
		yield return Crane.CraneSelfTest.EnsureCharacter();
		yield return Padding(backups, padsBefore);
		EditMode.RequestEnter();
		yield return Wait(1.5f);
		if (!EditMode.IsActive)
		{
			Check("editor.enter", false, "F8 did not open: " + EditHud.LastToast);
			yield break;
		}
		LayoutView view = LayoutViews.FindRestaurant();
		string originalDigest = LayoutDigest.Of(view.Builder.Blueprint);
		yield return Menu();
		yield return RightDrag();
		yield return Unify(originalDigest);
		yield return LotSize(originalDigest);
		yield return RoomsWarning();
		EditMode.ResetDraft();
		EditMode.SelectTool(EditTools.Find("wall"));
		EditMode.Exit(null);
		yield return Wait(1f);
		view = LayoutViews.FindRestaurant();
		Check("cleanup.layout-is-the-nights", view != null && LayoutDigest.Of(view.Builder.Blueprint) == originalDigest);
		// The suite runs on the defaults (UseDefaults); its own changes (30 / 48, unify off) must be undone before the user's values return.
		Check("cleanup.settings-default",BuilderMapSettings.MaxSizeChoice == "32" && BuilderMapSettings.UnifyFloorOn && BuilderMapSettings.StartPaddingTiles == 4, BuilderMapSettings.MaxSizeChoice + " / " + BuilderMapSettings.UnifyFloorOn + " / " + BuilderMapSettings.StartPaddingTiles);
	}

	/// <summary>Settings registered with their defaults / sections, the choices mirror, texts in every language.</summary>
	private static void Settings()
	{
		SettingDescriptor unify = QolSettings.Find(BuilderMapSettings.UnifyFloorKey);
		SettingDescriptor max = QolSettings.Find(BuilderMapSettings.MaxSizeKey);
		SettingDescriptor pad = QolSettings.Find(BuilderMapSettings.StartPaddingKey);
		Check("settings.registered", unify != null && max != null && pad != null && unify.Scope == SettingScope.Host && max.Scope == SettingScope.Host && pad.Scope == SettingScope.Host);
		bool registeredDefaults = unify != null && max != null && pad != null && unify.Default is bool ud && ud && (max.Default as string) == "32" && Convert.ToInt64(pad.Default) == 4 && unify.Requires == "builder.editor.enabled";
		Check("settings.defaults", registeredDefaults && BuilderMapSettings.UnifyFloorOn &&BuilderMapSettings.MaxSizeChoice == "32" && BuilderMapSettings.StartPaddingTiles == 4 && Shape.MaxSize == 32, BuilderMapSettings.UnifyFloorOn + " / " + BuilderMapSettings.MaxSizeChoice + " / " + BuilderMapSettings.StartPaddingTiles + " / " + Shape.MaxSize);
		Check("settings.sections", unify != null && max != null && SettingsLayout.SectionOf(unify) == "build/editor" && SettingsLayout.SectionOf(max) == "gameplay/loadout" && SettingsLayout.SectionOf(pad) == "gameplay/loadout", unify == null || max == null ? "-" : SettingsLayout.SectionOf(unify) + " / " + SettingsLayout.SectionOf(max));
		Check("settings.choices-mirror-maprules", BuilderMapSettings.MaxSizeChoices.SequenceEqual(MapRules.MaxSizeChoices) && max != null && max.Choices.SequenceEqual(MapRules.MaxSizeChoices));
		List<string> missing = new List<string>();
		foreach (string key in new[] { "set." + BuilderMapSettings.UnifyFloorKey, "set." + BuilderMapSettings.MaxSizeKey, "set." + BuilderMapSettings.StartPaddingKey, "set." + BuilderMapSettings.MaxSizeKey + ".48", "page.builder/map", "fb:top.roomsOver", "fb:err.sizeLimitN", "fb:msg.removeCancelled" })
		{
			foreach (QolLang lang in new[] { QolLang.En, QolLang.ZhHans, QolLang.ZhHant, QolLang.De })
			{
				if (QolText.Cell(key, lang) == null)
				{
					missing.Add(key + "/" + lang);
				}
			}
		}
		Check("l10n.rows-in-four-languages", missing.Count == 0, string.Join(",", missing));
		Check("l10n.half-wall-zh", UiText.GetIn("tool.hatch", QolLang.ZhHans) == "半墙" && UiText.GetIn("edge.hatch", QolLang.ZhHans) == "半墙" && UiText.GetIn("tool.hatch", QolLang.ZhHant) == "半牆", UiText.GetIn("tool.hatch", QolLang.ZhHans) + " / " + UiText.GetIn("tool.hatch", QolLang.ZhHant));
		Check("l10n.size-limit-names-the-limit", Shape.Explain("err.sizeLimit").Contains("32") && Shape.Explain("why.same") == UiText.Get("why.same"), Shape.Explain("err.sizeLimit"));
	}

	/// <summary>The new restaurant got +4 on the left, right and back, street side and building unchanged, no backup file.</summary>
	private static IEnumerator Padding(int backups, int padsBefore)
	{
		SelfTest.Line("PHASE f8map padding: marked=" + StartPadding.Marked + " applied=" + StartPadding.Applied + " last=" + StartPadding.LastChange);
		float end = Time.realtimeSinceStartup + 10f;
		while (StartPadding.Applied == padsBefore && Time.realtimeSinceStartup < end)
		{
			yield return null;
		}
		yield return Wait(1.5f);
		Lot before = StartPadding.LastBefore;
		Lot after = StartPadding.LastAfter;
		LayoutBlueprint now = ConstructionSystem.Current.Read();
		Lot lot = Shape.LotOf(now);
		bool expected = MapRules.Pad(before.MinX, before.MinY, before.MaxX, before.MaxY, 4, 32, out int minX, out int minY, out int maxX, out int maxY);
		Check("pad.applied-once", StartPadding.Applied == padsBefore + 1, "applied " + padsBefore + " -> " + StartPadding.Applied + " marked=" + StartPadding.Marked);
		Check("pad.lot", expected && lot == after && after == new Lot(minX, minY, maxX, maxY), "before " + before + " after " + after + " now " + lot);
		Check("pad.street-side-fixed", after.MinY == before.MinY && after.MaxY >= before.MaxY, before + " -> " + after);
		Check("pad.building-unchanged", Shape.IndoorLot(now) == StartPadding.LastIndoor && Shape.Entrances(now).Count == 1 && Shape.StreetAccess(now), "indoor " + StartPadding.LastIndoor + " -> " + Shape.IndoorLot(now));
		Check("pad.building-info", BuildingInfo.Valid && BuildingInfo.Width == lot.Width && BuildingInfo.Height == lot.Height, BuildingInfo.Width + "x" + BuildingInfo.Height + " vs " + lot);
		Check("pad.no-backup-file", backups < 0 || BackupCount() == backups, backups + " -> " + BackupCount());
		Check("pad.not-an-undo-all-step", !FreeBuildService.State.CanUndoAll, "undo all offered=" + FreeBuildService.State.CanUndoAll);
		yield return SelfTest.Shot("f8map-01-padded-start");
	}

	/// <summary>Wall group = wall / half wall / door; no remove button; "passage" hidden but findable; zh label "半墙".</summary>
	private static IEnumerator Menu()
	{
		SelfTest.Line("PHASE f8map menu");
		string ids = string.Join(",", EditTools.All.Select(t => t.Id));
		Check("menu.wall-group-order", ids.StartsWith("wall,hatch,door,floor.dining,floor.kitchen,shape.indoor,shape.outdoor,shape.entrance", StringComparison.Ordinal) && !EditTools.All.Any(t => t.Id == "passage"), ids);
		Check("menu.remove-hidden-but-findable", EditTools.Find("passage") is EdgeTool rm && rm.Type == Editing.Passage && EditTools.Hidden.Contains(rm) && EditTools.RemoveTool == rm);
		Check("menu.buttons", EditHud.ToolCount == EditTools.All.Count && EditHud.FindButton("Tool passage") == null && EditHud.FindButton("Tool hatch") != null && EditHud.FindButton("Tool wall") != null && EditHud.FindButton("Tool door") != null, "buttons=" + EditHud.ToolCount);
		Check("menu.right-drag-tools", new[] { "wall", "hatch", "door" }.All(id => EditTools.RightDragRemoves(EditTools.Find(id))) && !new[] { "floor.dining", "floor.kitchen", "shape.indoor", "shape.outdoor", "shape.entrance" }.Any(id => EditTools.RightDragRemoves(EditTools.Find(id))));
		Locale previous = Localisation.CurrentLocale;
		Localisation.CurrentLocale = Locale.ChineseSimplified;
		yield return Wait(0.8f);
		EditHud.Refresh(force: true);
		yield return Wait(0.3f);
		Button hatch = EditHud.FindButton("Tool hatch");
		string label = hatch == null ? "-" : string.Join("|", hatch.GetComponentsInChildren<Text>(includeInactive: true).Select(t => t.text));
		Check("menu.zh-half-wall-button", label.Split('|').Contains("半墙"), label);
		EditMode.SelectTool(EditTools.Find("wall"));
		yield return Wait(0.3f);
		yield return SelfTest.Shot("f8map-02-menu-zh");
		Localisation.CurrentLocale = previous;
		yield return Wait(0.8f);
		EditHud.Refresh(force: true);
	}

	/// <summary>Right press-drag-release with a wall tool removes a straight line (one undo step); a left press cancels it.</summary>
	private static IEnumerator RightDrag()
	{
		SelfTest.Line("PHASE f8map right-drag removal (real mouse events)");
		PointerCamera cam = PointerCamera.Instance;
		LayoutView view = EditMode.View;
		EditSession s = EditMode.Session;
		if (UnityEngine.InputSystem.Mouse.current == null || cam == null || view == null || s == null)
		{
			Check("rdrag.ready", false, "mouse=" + (UnityEngine.InputSystem.Mouse.current != null) + " camera=" + (cam != null));
			yield break;
		}
		EditMode.SetDraftView(DraftMode.Compare);
		Options.PointerOptions.TestZoom = true;
		cam.EditHeight = 1f;
		cam.EditPan = Vector3.zero;
		yield return EditorUxSelfTest.WaitTopDown(cam);
		EditMode.SelectTool(EditTools.Find("wall"));
		if (!EditorUxSelfTest.FindRow(view, s.Draft, out int x0, out int y))
		{
			Check("rdrag.row-found", false, "no row of 4 editable open edges on screen");
			Options.PointerOptions.TestZoom = null;
			yield break;
		}
		LayoutBlueprint before = new LayoutBlueprint(s.Draft);
		Func<int, FeatureType> type = k => Editing.EdgeType(s.Draft, new LayoutPosition(x0 + k, y), new LayoutPosition(x0 + k, y + 1));
		Func<Vector2> at0 = () => EditorUxSelfTest.ScreenOf(view, x0, y + 0.4f);
		// A committed 4-wall line (left drag) to remove from.
		yield return EditorUxSelfTest.MouseAt(at0());
		yield return EditorUxSelfTest.MouseAt(at0(), left: true);
		yield return EditorUxSelfTest.MouseAt(EditorUxSelfTest.ScreenOf(view, x0 + 3, y), left: true);
		yield return EditorUxSelfTest.MouseAt(EditorUxSelfTest.ScreenOf(view, x0 + 3, y));
		LayoutBlueprint walls = new LayoutBlueprint(s.Draft);
		int depth = s.UndoDepth;
		bool built = Enumerable.Range(0, 4).All(k => type(k) == Editing.Solid);
		Check("rdrag.fixture-wall-line", built, string.Join("/", Enumerable.Range(0, 4).Select(k => type(k))));
		// a) right drag over the first three walls: preview while held, one step on release.
		int gestures = EditMode.RemoveGestures;
		yield return EditorUxSelfTest.MouseAt(at0(), right: true);
		yield return EditorUxSelfTest.MouseAt(EditorUxSelfTest.ScreenOf(view, x0 + 2, y), right: true);
		bool held = EditMode.RemovingGesture && EditMode.GestureTargets.Count == 3 && type(0) == Editing.Passage && type(2) == Editing.Passage && type(3) == Editing.Solid && s.UndoDepth == depth && s.InStroke;
		Check("rdrag.preview-while-held", held, "removing=" + EditMode.RemovingGesture + " targets=" + EditMode.GestureTargets.Count + " types " + string.Join("/", Enumerable.Range(0, 4).Select(k => type(k))) + " depth " + depth + " -> " + s.UndoDepth);
		yield return SelfTest.Shot("f8map-03-right-drag-held");
		yield return EditorUxSelfTest.MouseAt(EditorUxSelfTest.ScreenOf(view, x0 + 2, y));
		Check("rdrag.commit-on-release-one-step", !EditMode.Dragging && EditMode.RemoveGestures == gestures + 1 && s.UndoDepth == depth + 1 && Enumerable.Range(0, 3).All(k => type(k) == Editing.Passage) && type(3) == Editing.Solid, "depth " + depth + " -> " + s.UndoDepth + " types " + string.Join("/", Enumerable.Range(0, 4).Select(k => type(k))));
		yield return EditorUxSelfTest.CtrlZ();
		Check("rdrag.undo-restores-walls", EditOps.Diff(walls, s.Draft).Count == 0 && s.UndoDepth == depth, "ops=" + EditOps.Diff(walls, s.Draft).Count);
		// b) left press while the right button removes: cancelled, nothing placed, both buttons swallowed until released.
		int cancels = EditMode.RightCancels;
		yield return EditorUxSelfTest.MouseAt(at0(), right: true);
		yield return EditorUxSelfTest.MouseAt(EditorUxSelfTest.ScreenOf(view, x0 + 3, y), right: true);
		bool removing = EditMode.RemovingGesture && EditOps.Diff(walls, s.Draft).Count > 0;
		yield return EditorUxSelfTest.MouseAt(EditorUxSelfTest.ScreenOf(view, x0 + 3, y), left: true, right: true);
		bool dropped = !EditMode.Dragging && EditOps.Diff(walls, s.Draft).Count == 0 && s.UndoDepth == depth && EditMode.RightCancels == cancels + 1 && EditMode.SwallowingButtons;
		yield return SelfTest.Shot("f8map-04-right-drag-cancelled");
		yield return EditorUxSelfTest.MouseAt(EditorUxSelfTest.ScreenOf(view, x0 + 3, y), left: true);
		yield return EditorUxSelfTest.MouseAt(EditorUxSelfTest.ScreenOf(view, x0 + 3, y));
		Check("rdrag.left-press-cancels", removing && dropped && EditOps.Diff(walls, s.Draft).Count == 0 && s.UndoDepth == depth && !EditMode.SwallowingButtons, "removing=" + removing + " dropped=" + dropped + " ops=" + EditOps.Diff(walls, s.Draft).Count + " toast=" + EditHud.LastToast);
		Check("rdrag.cancel-toast", EditHud.LastToast == UiText.Get("msg.removeCancelled"), EditHud.LastToast);
		// c) half wall and door tools remove too (one right click = one piece).
		foreach (string id in new[] { "hatch", "door" })
		{
			EditMode.SelectTool(EditTools.Find(id));
			int d = s.UndoDepth;
			int g = EditMode.RemoveGestures;
			yield return EditorUxSelfTest.MouseAt(EditorUxSelfTest.ScreenOf(view, x0 + 1, y + 0.4f));
			yield return EditorUxSelfTest.MouseAt(EditorUxSelfTest.ScreenOf(view, x0 + 1, y + 0.4f), right: true);
			yield return EditorUxSelfTest.MouseAt(EditorUxSelfTest.ScreenOf(view, x0 + 1, y + 0.4f));
			Check("rdrag." + id + "-tool-removes", type(1) == Editing.Passage && type(0) == Editing.Solid && s.UndoDepth == d + 1 && EditMode.RemoveGestures == g + 1, "remove gestures +" + (EditMode.RemoveGestures - g) + " types " + type(0) + "/" + type(1) + " depth " + d + " -> " + s.UndoDepth);
			yield return EditorUxSelfTest.CtrlZ();
		}
		// d) tile tools keep the right click = revert the draft change under the pointer.
		EditTool kitchen = EditTools.Find("floor.kitchen");
		EditTool dining = EditTools.Find("floor.dining");
		LayoutPosition tile = EditOps.InteriorTiles(s.Draft).Where(p => EditorUxSelfTest.Usable(EditorUxSelfTest.ScreenOf(view, p.x, p.y))).OrderBy(p => Mathf.Abs(p.x - x0) + Mathf.Abs(p.y - y)).FirstOrDefault();
		EditTool paint = Floors.Get(s.Draft, tile) == RoomType.Kitchen ? dining : kitchen;
		EditMode.SelectTool(paint);
		RoomType floor0 = Floors.Get(s.Draft, tile);
		bool painted = EditMode.ApplyAt(EditTarget.Tile(tile)) && Floors.Get(s.Draft, tile) != floor0;
		int pd = s.UndoDepth;
		yield return EditorUxSelfTest.MouseAt(EditorUxSelfTest.ScreenOf(view, tile.x, tile.y));
		yield return EditorUxSelfTest.MouseAt(EditorUxSelfTest.ScreenOf(view, tile.x, tile.y), right: true);
		yield return EditorUxSelfTest.MouseAt(EditorUxSelfTest.ScreenOf(view, tile.x, tile.y));
		Check("rdrag.floor-tool-right-click-reverts", painted && Floors.Get(s.Draft, tile) == floor0 && s.UndoDepth == pd + 1 && !EditMode.Dragging, "painted=" + painted + " floor " + floor0 + " -> " + Floors.Get(s.Draft, tile) + " depth " + pd + " -> " + s.UndoDepth);
		EditMode.SelectTool(EditTools.Find("wall"));
		EditMode.ResetDraft();
		Check("rdrag.cleaned-up", EditOps.Diff(before, s.Draft).Count == 0, EditOps.Diff(before, s.Draft).Count.ToString());
		yield return AppliedWalls(view, s);
		cam.EditHeight = 1f;
		cam.EditPan = Vector3.zero;
		Options.PointerOptions.TestZoom = null;
	}

	/// <summary>
	/// The new behaviour proper: a right drag / click with the wall, half wall and door tools on an APPLIED interior wall (baseline
	/// Solid / Door / Hatch, no draft change under it) removes it (Passage, one undo step); Ctrl+Z gives the applied type back. The
	/// old right click (revert the draft change under the pointer) does nothing there, so these checks tell the two apart.
	/// </summary>
	private static IEnumerator AppliedWalls(LayoutView view, EditSession s)
	{
		EditMode.ResetDraft();
		LayoutBlueprint bp = new LayoutBlueprint(s.Draft);
		Vector2 Point(EditTarget e, float along) => EditorUxSelfTest.ScreenOf(view, e.A.x + 0.4f * (e.B.x - e.A.x) - along * (e.B.y - e.A.y), e.A.y + 0.4f * (e.B.y - e.A.y) + along * (e.B.x - e.A.x));
		List<LayoutPosition> tiles = EditOps.InteriorTiles(bp).ToList();
		float cx = tiles.Count == 0 ? 0f : (float)tiles.Average(t => t.x);
		float cy = tiles.Count == 0 ? 0f : (float)tiles.Average(t => t.y);
		EditTarget edge = EditOps.InteriorEdges(bp)
			.Where(e => Editing.Blocking(Editing.EdgeType(bp, e.A, e.B)) && Editing.EditableEdge(bp, e.A, e.B) && EditorUxSelfTest.Usable(Point(e, -0.2f)) && EditorUxSelfTest.Usable(Point(e, 0.2f)))
			.OrderBy(e => Mathf.Abs(e.Centre.x - cx) + Mathf.Abs(e.Centre.y - cy))
			.FirstOrDefault();
		if (edge.IsNone)
		{
			Check("rdrag.applied-fixture", false, "no applied interior wall / door / half wall on screen");
			yield break;
		}
		FeatureType applied = Editing.EdgeType(bp, edge.A, edge.B);
		Func<FeatureType> now = () => Editing.EdgeType(s.Draft, edge.A, edge.B);
		SelfTest.Line("INFO applied edge " + edge + " type " + applied);
		bool undone = true;
		foreach (string id in new[] { "wall", "hatch", "door" })
		{
			EditMode.SelectTool(EditTools.Find(id));
			yield return Wait(0.1f);
			int d = s.UndoDepth;
			int g = EditMode.RemoveGestures;
			// Right press, a short drag along the wall, release (the wall tool's line gesture over one piece).
			yield return EditorUxSelfTest.MouseAt(Point(edge, -0.2f));
			yield return EditorUxSelfTest.MouseAt(Point(edge, -0.2f), right: true);
			yield return EditorUxSelfTest.MouseAt(Point(edge, 0.2f), right: true);
			yield return EditorUxSelfTest.MouseAt(Point(edge, 0.2f));
			Check("rdrag.applied-" + id + "-tool-removes", now() == Editing.Passage && s.UndoDepth == d + 1 && EditMode.RemoveGestures == g + 1, "applied " + applied + " -> " + now() + " depth " + d + " -> " + s.UndoDepth + " remove gestures +" + (EditMode.RemoveGestures - g));
			if (id == "wall")
			{
				yield return SelfTest.Shot("f8map-04b-applied-wall-removed");
			}
			yield return EditorUxSelfTest.CtrlZ();
			undone &= now() == applied && s.UndoDepth == d && EditOps.Diff(bp, s.Draft).Count == 0;
		}
		Check("rdrag.applied-undo-restores", undone, "type " + now() + " (applied " + applied + ") ops=" + EditOps.Diff(bp, s.Draft).Count);
		EditMode.SelectTool(EditTools.Find("wall"));
		EditMode.ResetDraft();
	}

	/// <summary>Two rooms of different floors opened into one: one floor (the larger room's), preview, decor, undo all, setting off.</summary>
	private static IEnumerator Unify(string originalDigest)
	{
		SelfTest.Line("PHASE f8map unified floors");
		EditMode.SyncBaseline(force: true);
		EditSession s = EditMode.Session;
		LayoutBlueprint bp = new LayoutBlueprint(s.Baseline);
		EditTarget edge = EditTarget.None;
		List<LayoutPosition> ra = null, rb = null;
		foreach (EditTarget e in EditOps.InteriorEdges(bp))
		{
			if (!Editing.Blocking(Editing.EdgeType(bp, e.A, e.B)) || !Editing.EditableEdge(bp, e.A, e.B) || Floors.Get(bp, e.A) == Floors.Get(bp, e.B) || bp[e.A].ID == bp[e.B].ID)
			{
				continue;
			}
			ra = RoomPartition.RegionOf(bp, e.A);
			rb = RoomPartition.RegionOf(bp, e.B);
			if (ra.Contains(e.B) || ra.Select(p => Floors.Get(bp, p)).Distinct().Count() != 1 || rb.Select(p => Floors.Get(bp, p)).Distinct().Count() != 1)
			{
				continue;
			}
			edge = e;
			break;
		}
		if (edge.IsNone)
		{
			Check("unify.fixture", false, "no wall / door between two rooms of different floors");
			yield break;
		}
		List<LayoutPosition> big = (ra.Count > rb.Count || (ra.Count == rb.Count && bp[ra[0]].ID < bp[rb[0]].ID)) ? ra : rb;
		List<LayoutPosition> small = big == ra ? rb : ra;
		int bigId = bp[big[0]].ID;
		int smallId = bp[small[0]].ID;
		RoomType bigFloor = Floors.Get(bp, big[0]);
		SelfTest.Line("INFO unify edge " + edge + ": big room " + bigId + " (" + big.Count + " tiles, " + bigFloor + ") + small room " + smallId + " (" + small.Count + " tiles, " + Floors.Get(bp, small[0]) + ")");
		// Test decor: a wallpaper on the SMALL room only and a floor decor on the BIG room only. After the merge the room must carry
		// the big room's decor only: no wallpaper (the dominant room had none; the old inheritance would copy the small room's) and
		// the big room's floor decor (RoomMerge.MergedDecor through RoomPartition.SyncDecor).
		EntityManager em = ConstructionSystem.Current.EntityManager;
		HashSet<int> used = new HashSet<int>(Events(em).Select(e => e.DecorID));
		int smallDecor = GameData.Main.Get<Decor>().Where(d => d.Type == LayoutMaterialType.Wallpaper && d.IsAvailable && !used.Contains(d.ID)).Select(d => d.ID).FirstOrDefault();
		int bigDecor = GameData.Main.Get<Decor>().Where(d => d.Type == LayoutMaterialType.Floor && d.IsAvailable && !used.Contains(d.ID)).Select(d => d.ID).FirstOrDefault();
		bool decorFixture = smallDecor != 0 && bigDecor != 0;
		// The rooms' own decor (a new restaurant may have initial decor), put back at the end.
		Dictionary<(int, LayoutMaterialType), int> originalDecor = new Dictionary<(int, LayoutMaterialType), int>();
		foreach (int id in new[] { bigId, smallId })
		{
			foreach (LayoutMaterialType mat in new[] { LayoutMaterialType.Wallpaper, LayoutMaterialType.Floor })
			{
				originalDecor[(id, mat)] = Events(em).Where(e => e.RoomID == id && e.Type == mat).Select(e => e.DecorID).LastOrDefault();
			}
		}
		if (decorFixture)
		{
			SetDecor(em, bigId, 0, LayoutMaterialType.Wallpaper);
			SetDecor(em, bigId, bigDecor, LayoutMaterialType.Floor);
			SetDecor(em, smallId, smallDecor, LayoutMaterialType.Wallpaper);
			SetDecor(em, smallId, 0, LayoutMaterialType.Floor);
		}
		yield return Wait(0.5f);
		// Draft: remove the edge (right-drag tool = hidden passage).
		EditMode.SetDraftView(DraftMode.Compare);
		bool removed = s.ApplyTool(EditTools.RemoveTool, edge);
		LayoutBlueprint preview = RoomPartition.Preview(s.Draft);
		List<LayoutPosition> merged = big.Concat(small).ToList();
		bool oneRoom = merged.Select(p => preview[p].ID).Distinct().Count() == 1;
		bool oneFloor = merged.All(p => Floors.Get(preview, p) == bigFloor);
		Check("unify.preview-one-room-one-floor", removed && oneRoom && oneFloor, "removed=" + removed + " rooms=" + merged.Select(p => preview[p].ID).Distinct().Count() + " floors=" + string.Join(",", merged.Select(p => Floors.Get(preview, p)).Distinct()));
		List<LayoutPosition> unified = RoomPartition.UnifiedTiles(s.Draft);
		Check("unify.unified-tiles-are-the-small-room", unified.Count == small.Count && small.All(unified.Contains), unified.Count + " vs " + small.Count);
		Check("unify.draft-floor-preview", RoomPartition.FloorPreview(s.Draft) is LayoutBlueprint fp && merged.All(p => Floors.Get(fp, p) == bigFloor) && LayoutDigest.Of(s.Draft) != LayoutDigest.Of(fp));
		EditMode.FlushLayers();
		yield return Wait(0.4f);
		Check("unify.compare-marks", EditMode.MapOverlay.UnifyMarks == small.Count, "marks=" + EditMode.MapOverlay.UnifyMarks);
		yield return SelfTest.Shot("f8map-05-unify-compare");
		EditMode.SetDraftView(DraftMode.Draft);
		EditMode.FlushLayers();
		yield return Wait(0.6f);
		Check("unify.draft-view-built", EditMode.DraftLayerState.PreviewRenderers > 0, "renderers=" + EditMode.DraftLayerState.PreviewRenderers);
		yield return SelfTest.Shot("f8map-06-unify-draft-view");
		EditMode.SetDraftView(DraftMode.Compare);
		// Setting off: the same draft keeps both floors (old behaviour).
		BuilderMapSettings.UnifyFloor.Set(false);
		LayoutBlueprint offPreview = RoomPartition.Preview(s.Draft);
		bool offKeeps = big.All(p => Floors.Get(offPreview, p) == bigFloor) && small.All(p => Floors.Get(offPreview, p) == Floors.Get(bp, p)) && RoomPartition.UnifiedTiles(s.Draft).Count == 0;
		BuilderMapSettings.UnifyFloor.Set(true);
		Check("unify.setting-off-keeps-floors", offKeeps && BuilderMapSettings.UnifyFloorOn);
		// Apply on the host.
		EditMode.Apply();
		yield return WaitReply();
		Check("unify.apply-ok", EditMode.LastReply != null && EditMode.LastReply.Ok, EditMode.LastReply?.Error);
		yield return Wait(1.5f);
		EditMode.SyncBaseline(force: true);
		LayoutBlueprint applied = ConstructionSystem.Current.Read();
		int mergedId = applied[big[0]].ID;
		Check("unify.applied-one-room-one-floor", merged.All(p => applied[p].ID == mergedId) && merged.All(p => Floors.Get(applied, p) == bigFloor), "ids=" + string.Join(",", merged.Select(p => applied[p].ID).Distinct()) + " floors=" + string.Join(",", merged.Select(p => Floors.Get(applied, p)).Distinct()));
		bool sameType = bp[big[0]].Type == applied[big[0]].Type;
		Check("unify.big-room-id-kept", !sameType || mergedId == bigId, "id " + bigId + " -> " + mergedId + " type " + bp[big[0]].Type + " -> " + applied[big[0]].Type);
		Check("unify.view-matches", LayoutDigest.Of(LayoutViews.FindRestaurant().Builder.Blueprint) == LayoutDigest.Of(applied));
		if (decorFixture)
		{
			List<CChangeDecorEvent> evs = Events(em);
			List<int> roomPapers = evs.Where(e => e.RoomID == mergedId && e.Type == LayoutMaterialType.Wallpaper).Select(e => e.DecorID).ToList();
			List<int> roomFloors = evs.Where(e => e.RoomID == mergedId && e.Type == LayoutMaterialType.Floor).Select(e => e.DecorID).ToList();
			Check("unify.decor-from-big-room", roomPapers.Count == 0 && roomFloors.Count == 1 && roomFloors[0] == bigDecor && !evs.Any(e => e.DecorID == smallDecor), "room papers=" + string.Join(",", roomPapers) + " (want none) floors=" + string.Join(",", roomFloors) + " (want " + bigDecor + ") small left=" + evs.Count(e => e.DecorID == smallDecor) + " unified=" + RoomPartition.LastDecorUnified);
		}
		else
		{
			SelfTest.Line("INFO SKIP f8map.unify.decor-from-big-room: no unused wallpaper / floor decor");
		}
		yield return SelfTest.Shot("f8map-07-unify-applied");
		EditMode.UndoAll();
		yield return WaitReply();
		yield return Wait(1.5f);
		EditMode.SyncBaseline(force: true);
		LayoutView view = LayoutViews.FindRestaurant();
		Check("unify.undo-all-restored", view != null && LayoutDigest.Of(view.Builder.Blueprint) == originalDigest, EditMode.LastReply?.Error);
		if (decorFixture)
		{
			int gone = RemoveDecor(em, bigDecor, smallDecor);
			foreach (KeyValuePair<(int, LayoutMaterialType), int> o in originalDecor)
			{
				SetDecor(em, o.Key.Item1, o.Value, o.Key.Item2);
			}
			if (view != null)
			{
				RoomPartition.RefreshDecor(view);
			}
			SelfTest.Line("INFO removed " + gone + " test decor events; original decor back: " + string.Join(",", originalDecor.Select(o => o.Key.Item1 + "/" + o.Key.Item2 + "=" + o.Value)));
		}
	}

	/// <summary>Lot limit 32 (30 when chosen), 48 experimental: a 40 × 40 lot applies (screenshot for the shading review), undo all.</summary>
	private static IEnumerator LotSize(string originalDigest)
	{
		SelfTest.Line("PHASE f8map lot size");
		EditMode.SyncBaseline(force: true);
		EditSession s = EditMode.Session;
		Lot lot0 = EditMode.DraftLot;
		string ok32 = EditMode.Resize(32, Math.Max(lot0.Height, 3));
		string over32 = EditMode.Resize(33, Math.Max(lot0.Height, 3));
		Check("size.limit-32", ok32 == null && EditMode.DraftLot.Width == 32 && over32 == "err.sizeLimit" && EditHud.LastToast.Contains("32"), "32: " + ok32 + " 33: " + over32 + " toast=" + EditHud.LastToast);
		EditMode.ResetDraft();
		BuilderMapSettings.MaxSize.Set("30");
		string ok30 = EditMode.Resize(30, Math.Max(lot0.Height, 3));
		EditMode.ResetDraft();
		string over30 = EditMode.Resize(31, Math.Max(lot0.Height, 3));
		Check("size.limit-30", Shape.MaxSize == 30 && ok30 == null && over30 == "err.sizeLimit" && EditHud.LastToast.Contains("30"), "30: " + ok30 + " 31: " + over30 + " toast=" + EditHud.LastToast);
		EditMode.ResetDraft();
		BuilderMapSettings.MaxSize.Set("48");
		string ok40 = EditMode.Resize(40, 40);
		EditHud.Refresh(force: true);
		yield return Wait(0.3f);
		EditHud.Refresh(force: true);
		Check("size.experimental-48-allows-40", Shape.MaxSize == 48 && ok40 == null && EditMode.DraftLot.Width == 40 && EditMode.DraftLot.Height == 40, ok40 + " lot=" + EditMode.DraftLot);
		Check("size.experimental-warning", (EditHud.LastWarnings & 2) != 0 && EditHud.SummaryText.Contains(UiText.Get("top.experimentalLot")), EditHud.SummaryText);
		bool canApply = ok40 == null && EditMode.DraftProblem == null && EditMode.CanApply;
		if (canApply)
		{
			float t0 = Time.realtimeSinceStartup;
			EditMode.Apply();
			yield return WaitReply();
			Check("size.experimental-apply", EditMode.LastReply != null && EditMode.LastReply.Ok, EditMode.LastReply?.Error);
			SelfTest.Line("INFO 40x40 apply (navmesh bake included) took " + (Time.realtimeSinceStartup - t0).ToString("0.00") + " s");
			yield return Wait(2f);
			EditMode.Exit(null);
			yield return Wait(2.5f);
			// For the batch review: indoor / outdoor floor shading and the rain mask only cover the middle 32 × 32 tiles (vanilla texture).
			yield return SelfTest.Shot("f8map-08-lot-40-experimental-play");
			EditMode.RequestEnter();
			yield return Wait(1.5f);
			yield return SelfTest.Shot("f8map-09-lot-40-experimental-editor");
			EditMode.UndoAll();
			yield return WaitReply();
			yield return Wait(1.5f);
			EditMode.SyncBaseline(force: true);
			LayoutView view = LayoutViews.FindRestaurant();
			Check("size.experimental-undo-all", view != null && LayoutDigest.Of(view.Builder.Blueprint) == originalDigest, EditMode.LastReply?.Error);
		}
		else
		{
			Check("size.experimental-apply", false, "cannot apply: " + ok40 + " / " + EditMode.DraftProblem);
			EditMode.ResetDraft();
		}
		BuilderMapSettings.MaxSize.Set("32");
		Check("size.restored-32", Shape.MaxSize == 32);
	}

	/// <summary>Over 15 rooms (decor map limit): warning in the top bar (draft only, never applied).</summary>
	private static IEnumerator RoomsWarning()
	{
		SelfTest.Line("PHASE f8map rooms warning");
		if (!EditMode.IsActive)
		{
			EditMode.RequestEnter();
			yield return Wait(1.5f);
		}
		EditMode.SyncBaseline(force: true);
		EditSession s = EditMode.Session;
		EditHud.Refresh(force: true);
		Check("rooms.no-warning-on-the-night-layout", (EditHud.LastWarnings & 1) == 0, "rooms=" + EditMode.RoomCount);
		s.BeginStroke();
		EditTool wall = EditTools.Find("wall");
		foreach (EditTarget e in EditOps.InteriorEdges(s.Draft).ToList())
		{
			if (Editing.EdgeType(s.Draft, e.A, e.B) != Editing.Solid)
			{
				s.ApplyTool(wall, e);
			}
		}
		s.EndStroke();
		EditMode.FlushLayers();
		yield return Wait(0.5f);
		EditHud.Refresh(force: true);
		int rooms = RoomCount(RoomPartition.Preview(s.Draft));
		Check("rooms.over-15-warning", rooms > MapRules.DecorRoomLimit && EditMode.RoomCount == rooms && (EditHud.LastWarnings & 1) != 0 && EditHud.SummaryText.Contains(UiText.Format("top.roomsOver", MapRules.DecorRoomLimit)), "rooms=" + rooms + " overlay=" + EditMode.RoomCount + " summary=" + EditHud.SummaryText);
		yield return SelfTest.Shot("f8map-10-rooms-warning");
		EditMode.ResetDraft();
		EditMode.FlushLayers();
		yield return Wait(0.3f);
	}

	private static List<CChangeDecorEvent> Events(EntityManager em)
	{
		using EntityQuery q = em.CreateEntityQuery(typeof(CChangeDecorEvent));
		using NativeArray<CChangeDecorEvent> a = q.ToComponentDataArray<CChangeDecorEvent>(Allocator.Temp);
		return a.ToArray().ToList();
	}

	/// <summary>The room's decor events of <paramref name="type"/> become exactly one with <paramref name="decor"/> (0 = none).</summary>
	private static void SetDecor(EntityManager em, int room, int decor, LayoutMaterialType type)
	{
		using (EntityQuery q = em.CreateEntityQuery(typeof(CChangeDecorEvent)))
		{
			using NativeArray<Entity> es = q.ToEntityArray(Allocator.Temp);
			using NativeArray<CChangeDecorEvent> a = q.ToComponentDataArray<CChangeDecorEvent>(Allocator.Temp);
			for (int i = 0; i < a.Length; i++)
			{
				if (a[i].RoomID == room && a[i].Type == type)
				{
					em.DestroyEntity(es[i]);
				}
			}
		}
		if (decor == 0)
		{
			return;
		}
		Entity e = em.CreateEntity();
		em.AddComponentData(e, new CChangeDecorEvent
		{
			RoomID = room,
			DecorID = decor,
			Type = type
		});
	}

	private static int RemoveDecor(EntityManager em, params int[] decors)
	{
		using EntityQuery q = em.CreateEntityQuery(typeof(CChangeDecorEvent));
		using NativeArray<Entity> es = q.ToEntityArray(Allocator.Temp);
		using NativeArray<CChangeDecorEvent> a = q.ToComponentDataArray<CChangeDecorEvent>(Allocator.Temp);
		int n = 0;
		for (int i = 0; i < a.Length; i++)
		{
			if (decors.Contains(a[i].DecorID))
			{
				em.DestroyEntity(es[i]);
				n++;
			}
		}
		return n;
	}
}
