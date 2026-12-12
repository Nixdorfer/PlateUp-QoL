using System;
using System.Collections;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using Controllers;
using HarmonyLib;
using Kitchen;
using Kitchen.Layouts;
using Kitchen.Layouts.Features;
using UnityEngine;

namespace RestaurantFreeBuild;

/// <summary>
/// In-game self-test, enabled only by the command-line argument <c>--freebuild-selftest</c>
/// (add <c>--freebuild-selftest-quit</c> to quit the game when done). Without the argument
/// nothing here runs. Results: D:/Proj/PlateUp/_test/RestaurantBuilder/result.txt (one PASS/FAIL
/// line per check, then "SELFTEST DONE") plus PNG screenshots in the same folder.
/// Needs: host or single player, inside the restaurant at night (between days). If it first sees
/// the restaurant during the day it also checks that F8 is refused with a message. After the
/// editor phases it runs the integration phase and the pointer phase (facing, reach, walls, camera).
/// <c>--freebuild-pointer-selftest</c> is the pointer-only sub-mode: offline checks, then the
/// pointer phase as soon as HQ or a restaurant is loaded (day or night), same result file.
/// WARNING: it applies "Clear layout" and then "Undo all" on the loaded save; use a test save.
/// </summary>
public static class SelfTest
{
	public const string Argument = "--freebuild-selftest";

	public const string QuitArgument = "--freebuild-selftest-quit";

	/// <summary>Pointer-only sub-mode (kept from the former separate pointer self-test).</summary>
	public const string PointerArgument = Pointer.PointerSelfTest.Argument;

	public const string Folder = "D:/Proj/PlateUp/_test/RestaurantBuilder";

	private static StreamWriter Writer;

	private static int Passed;

	private static int Failed;

	public static bool Enabled { get; private set; }

	/// <summary>Only <c>--freebuild-pointer-selftest</c> was given: offline checks + pointer phase.</summary>
	public static bool PointerOnly { get; private set; }

	public static void Init()
	{
		string[] args = Environment.GetCommandLineArgs();
		bool full = args.Contains(Argument);
		bool pointer = args.Contains(PointerArgument);
		if (!full && !pointer)
		{
			return;
		}
		Enabled = true;
		PointerOnly = pointer && !full;
		Directory.CreateDirectory(Folder);
		Writer = new StreamWriter(Path.Combine(Folder, "result.txt"), append: false);
		Writer.AutoFlush = true;
		Line("SELFTEST START " + DateTime.Now.ToString("yyyy-MM-dd HH:mm:ss") + " FreeBuild " + Main.Version + (PointerOnly ? " (pointer sub-mode)" : ""));
		GameObject go = new GameObject("FreeBuild SelfTest");
		UnityEngine.Object.DontDestroyOnLoad(go);
		go.AddComponent<SelfTestRunner>();
	}

	public static void Line(string text)
	{
		Debug.Log("[FreeBuild] SELFTEST " + text);
		Writer?.WriteLine(text);
	}

	public static bool Check(string name, bool ok, string detail = "")
	{
		if (ok)
		{
			Passed++;
		}
		else
		{
			Failed++;
		}
		Line((ok ? "PASS " : "FAIL ") + name + (string.IsNullOrEmpty(detail) ? "" : (" — " + detail)));
		return ok;
	}

	public static void Try(string name, Action action)
	{
		try
		{
			action();
			Check(name, ok: true);
		}
		catch (Exception ex)
		{
			Check(name, ok: false, ex.GetType().Name + ": " + ex.Message);
			Debug.LogException(ex);
		}
	}

	internal static void Finish()
	{
		Line("SELFTEST DONE pass=" + Passed + " fail=" + Failed);
		Writer?.Flush();
		if (Environment.GetCommandLineArgs().Contains(QuitArgument))
		{
			Application.Quit();
		}
	}

	public static void PickerTests()
	{
		if (EditPicker.Classify(2.1f, 3.2f, TargetKind.Tile) != EditTarget.Tile(new LayoutPosition(2, 3)))
		{
			throw new Exception("Tile pick");
		}
		if (EditPicker.Classify(2.45f, 3.1f, TargetKind.Edge) != EditTarget.Edge(new LayoutPosition(2, 3), new LayoutPosition(3, 3)))
		{
			throw new Exception("East edge pick");
		}
		if (EditPicker.Classify(-0.9f, -0.2f, TargetKind.Edge) != EditTarget.Edge(new LayoutPosition(-1, 0), new LayoutPosition(-1, -1)))
		{
			throw new Exception("Negative south edge pick");
		}
		if (GeometryIndex.EdgeFromKey((3, 4)) != EditTarget.Edge(new LayoutPosition(1, 2), new LayoutPosition(2, 2)) || GeometryIndex.EdgeFromKey((-2, -1)) != EditTarget.Edge(new LayoutPosition(-1, -1), new LayoutPosition(-1, 0)) || !GeometryIndex.EdgeFromKey((2, 4)).IsNone)
		{
			throw new Exception("Geometry key to edge");
		}
	}

	/// <summary>Builds the layout in isolation with vanilla prefabs and checks geometry replacement (from the old UI test).</summary>
	public static void TestGeometry(LayoutBlueprint bp)
	{
		LayoutPrefabSet prefabs = (from v in Resources.FindObjectsOfTypeAll<LayoutView>()
			select AccessTools.Field(typeof(LayoutView), "Prefabs").GetValue(v) as LayoutPrefabSet).FirstOrDefault((LayoutPrefabSet p) => (UnityEngine.Object)(object)p != null);
		if ((UnityEngine.Object)(object)prefabs == null)
		{
			throw new Exception("Test requires loaded vanilla layout prefabs");
		}
		GameObject root = new GameObject("FreeBuild isolated geometry test");
		root.transform.position = new Vector3(500f, 0f, 500f);
		LayoutView view = root.AddComponent<LayoutView>();
		GameObject geometry = null;
		try
		{
			view.Builder = new LayoutBuilder(new LayoutBlueprint(bp), prefabs, root.transform);
			view.Builder.Build();
			view.IsInitialised = true;
			LayoutBlueprint changed = new LayoutBlueprint(bp);
			EditTarget edge = EditOps.InteriorEdges(changed).First();
			Editing.Set(changed, edge.A, edge.B, (Editing.EdgeType(changed, edge.A, edge.B) == Editing.Solid) ? Editing.Passage : Editing.Solid);
			GameObject furniture = new GameObject("Counter entity");
			furniture.AddComponent<GenericObjectView>();
			furniture.transform.SetParent(view.transform, worldPositionStays: false);
			LayoutMaterialSet materials = view.Builder.Materials;
			MultiplayerTests.Run(bp, prefabs);
			LayoutGeometry.Rebuild(changed, view, ref geometry);
			if (view.Builder.Materials != materials || geometry == null || geometry.transform.childCount == 0)
			{
				throw new Exception("Geometry replacement failed");
			}
			if (!furniture.activeInHierarchy || furniture.transform.parent != view.transform)
			{
				throw new Exception("Geometry replacement detached runtime furniture");
			}
			GameObject first = geometry;
			LayoutGeometry.Rebuild(new LayoutBlueprint(bp), view, ref geometry);
			if (first.activeSelf || geometry == first || view.Builder.Materials != materials)
			{
				throw new Exception("Second geometry replacement failed");
			}
		}
		finally
		{
			root.SetActive(value: false);
			UnityEngine.Object.Destroy(root);
		}
	}

	/// <summary>Renders the main camera (with the HUD) into a texture and saves it, independent of the window.</summary>
	public static bool RenderOffscreen(string path)
	{
		Camera cam = Camera.main;
		if (cam == null)
		{
			return false;
		}
		int w = Mathf.Max(640, Screen.width);
		int h = Mathf.Max(360, Screen.height);
		RenderTexture rt = RenderTexture.GetTemporary(w, h, 24, RenderTextureFormat.ARGB32);
		Canvas canvas = EditHud.Canvas;
		RenderMode mode = (canvas != null) ? canvas.renderMode : RenderMode.ScreenSpaceOverlay;
		RenderTexture previous = cam.targetTexture;
		Texture2D tex = null;
		try
		{
			if (canvas != null)
			{
				canvas.renderMode = RenderMode.ScreenSpaceCamera;
				canvas.worldCamera = cam;
				canvas.planeDistance = cam.nearClipPlane + 0.5f;
				Canvas.ForceUpdateCanvases();
			}
			cam.targetTexture = rt;
			cam.Render();
			cam.targetTexture = previous;
			RenderTexture.active = rt;
			tex = new Texture2D(w, h, TextureFormat.RGB24, mipChain: false);
			tex.ReadPixels(new Rect(0f, 0f, w, h), 0, 0);
			tex.Apply();
			RenderTexture.active = null;
			File.WriteAllBytes(path, tex.EncodeToPNG());
			return true;
		}
		catch (Exception ex)
		{
			Line("WARN offscreen render failed: " + ex.Message);
			return false;
		}
		finally
		{
			cam.targetTexture = previous;
			RenderTexture.active = null;
			if (canvas != null)
			{
				canvas.renderMode = mode;
				canvas.worldCamera = null;
			}
			RenderTexture.ReleaseTemporary(rt);
			if (tex != null)
			{
				UnityEngine.Object.Destroy(tex);
			}
		}
	}

	internal static IEnumerator Shot(string name)
	{
		yield return null;
		bool offscreen = RenderOffscreen(Path.Combine(Folder, name + ".png"));
		yield return new WaitForEndOfFrame();
		bool screen = false;
		try
		{
			Texture2D tex = ScreenCapture.CaptureScreenshotAsTexture();
			if (tex != null)
			{
				File.WriteAllBytes(Path.Combine(Folder, name + "-screen.png"), tex.EncodeToPNG());
				UnityEngine.Object.Destroy(tex);
				screen = true;
			}
		}
		catch (Exception ex)
		{
			Line("WARN screen capture failed: " + ex.Message);
		}
		Line("SHOT " + name + " offscreen=" + offscreen + " screen=" + screen);
	}
}

/// <summary>Drives the self-test as a coroutine and keeps edit mode ticking.</summary>
public class SelfTestRunner : MonoBehaviour
{
	private void Start()
	{
		StartCoroutine(Run());
	}

	private void Update()
	{
		EditMode.Tick();
	}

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
		float end = Time.realtimeSinceStartup + 20f;
		while (EditMode.AwaitingReply && Time.realtimeSinceStartup < end)
		{
			yield return null;
		}
	}

	private static int RoomCount(LayoutBlueprint bp)
	{
		return (from r in bp.Tiles.Values.Where(Editing.Interior)
			select r.ID).Distinct().Count();
	}

	private static bool InRestaurantDuringDay()
	{
		return Time.realtimeSinceStartup - FreeBuildService.StateReceived < 3f && !FreeBuildService.State.Ready && LayoutViews.FindRestaurant() != null;
	}

	private static int InfoChanged;

	private static Lot NavLot(LayoutView view)
	{
		foreach (BoxCollider box in view.GetComponents<BoxCollider>())
		{
			if (box.size.y <= 0.05f)
			{
				Bounds b = new Bounds(box.center, box.size);
				return new Lot(Mathf.CeilToInt(b.min.x), Mathf.CeilToInt(b.min.z), Mathf.FloorToInt(b.max.x), Mathf.FloorToInt(b.max.z));
			}
		}
		return new Lot(0, 0, -1, -1);
	}

	private static bool Covers(Lot outer, Lot inner) => !outer.IsEmpty && outer.MinX <= inner.MinX && outer.MinY <= inner.MinY && outer.MaxX >= inner.MaxX && outer.MaxY >= inner.MaxY;

	private static string Entrance(LayoutBlueprint bp)
	{
		return Shape.TryEntrance(bp, out LayoutPosition i, out LayoutPosition o) ? (i.x + "," + i.y + "->" + o.x + "," + o.y + " (count " + Shape.Entrances(bp).Count + ")") : "none";
	}

	/// <summary>
	/// PART 2: indoor/outdoor tiles, entrance, building size. Applies one combined change, checks
	/// view + ECS (rooms, exactly one entrance, front door marker, bounds, navigation floor, public
	/// size info), shrinks back, then "Undo all" restores the night's layout.
	/// </summary>
	private IEnumerator ShapePhase()
	{
		SelfTest.Line("PHASE shape (indoor/outdoor, entrance, building size)");
		EditMode.SyncBaseline(force: true);
		LayoutView view = LayoutViews.FindRestaurant();
		EditSession s = EditMode.Session;
		ConstructionSystem cs = ConstructionSystem.Current;
		LayoutBlueprint bp0 = new LayoutBlueprint(view.Builder.Blueprint);
		string digest0 = LayoutDigest.Of(bp0);
		Lot lot0 = Shape.LotOf(bp0);
		Lot indoor0 = Shape.IndoorLot(bp0);
		Vector3? marker0 = cs.FrontDoorMarker();
		SelfTest.Line("INFO lot=" + lot0 + " indoor=" + indoor0 + " entrance=" + Entrance(bp0) + " marker=" + marker0 + " bounds=" + cs.LayoutBounds() + " navFloor=" + NavLot(view) + " cameraMarkers=" + cs.BoundMarkersAt(bp0.GetWorldBounds()));
		SelfTest.Line("INFO tile types: " + string.Join(", ", bp0.Tiles.Values.GroupBy(r => r.Type).Select(g => g.Key + "=" + g.Count())));
		SelfTest.Check("shape.vanilla-entrance-faces-street", Shape.StreetAccess(bp0), Entrance(bp0));
		SelfTest.Check("shape.marker-matches-entrance", marker0.HasValue && (marker0.Value - bp0.GetFrontDoor()).sqrMagnitude < 0.01f, marker0 + " vs " + bp0.GetFrontDoor());
		SelfTest.Check("shape.public-size-info", BuildingInfo.Valid && BuildingInfo.Width == lot0.Width && BuildingInfo.Height == lot0.Height && BuildingInfo.IndoorWidth == indoor0.Width, BuildingInfo.Width + "x" + BuildingInfo.Height);
		InfoChanged = 0;
		Action onChanged = delegate
		{
			InfoChanged++;
		};
		BuildingInfo.Changed += onChanged;
		EditMode.SetDraftView(DraftMode.Compare);
		Shape.TryEntrance(bp0, out LayoutPosition door0, out LayoutPosition doorOut0);
		// a) outdoor → indoor (prefer the back of the building, away from the street path)
		EditTool indoorTool = EditTools.Find("shape.indoor");
		EditTool outdoorTool = EditTools.Find("shape.outdoor");
		EditTool entranceTool = EditTools.Find("shape.entrance");
		LayoutPosition grow = bp0.Tiles.Keys.Where(p => indoorTool.Check(s.Draft, EditTarget.Tile(p), out _) == CheckResult.Valid).OrderByDescending(p => p.y).ThenBy(p => Mathf.Abs(p.x - door0.x)).FirstOrDefault();
		EditMode.SelectTool(indoorTool);
		bool madeIndoor = EditMode.ApplyAt(EditTarget.Tile(grow));
		SelfTest.Check("shape.tile-to-indoor", madeIndoor && Shape.Indoor(s.Draft, grow), grow.x + "," + grow.y);
		SelfTest.Check("shape.indoor-price", !madeIndoor || s.Quote() >= ConstructionCosts.IndoorTilePrice, s.Quote().ToString());
		EditMode.FlushLayers();
		yield return SelfTest.Shot("10-shape-indoor");
		// b) indoor → outdoor on the building's edge, keeping every room reachable
		LayoutPosition cut = default;
		bool cutFound = false;
		foreach (LayoutPosition p in s.Draft.Tiles.Keys.Where(p => Shape.Indoor(s.Draft, p) && p != grow && Shape.Dirs.Any(d => !Shape.Indoor(s.Draft, p + d))).OrderByDescending(p => p.y).ThenByDescending(p => Mathf.Abs(p.x - door0.x)))
		{
			if (outdoorTool.Check(s.Draft, EditTarget.Tile(p), out _) != CheckResult.Valid)
			{
				continue;
			}
			LayoutBlueprint trial = new LayoutBlueprint(s.Draft);
			Shape.SetOutdoor(trial, p);
			try
			{
				Editing.Validate(trial);
			}
			catch (Exception)
			{
				continue;
			}
			if (Shape.ValidateChange(s.Baseline, trial) == null)
			{
				cut = p;
				cutFound = true;
				break;
			}
		}
		EditMode.SelectTool(outdoorTool);
		SelfTest.Check("shape.tile-to-outdoor", cutFound && EditMode.ApplyAt(EditTarget.Tile(cut)) && !Shape.Indoor(s.Draft, cut), cut.x + "," + cut.y);
		EditMode.FlushLayers();
		yield return SelfTest.Shot("11-shape-outdoor");
		// c) move the entrance to another street-facing outer wall
		List<EditTarget> doors = (from p in s.Draft.Tiles.Keys
			where Shape.Indoor(s.Draft, p) && p.x != door0.x
			let e = EditTarget.Edge(p, p + new LayoutPosition(0, -1))
			where entranceTool.Check(s.Draft, e, out _) == CheckResult.Valid
			orderby Mathf.Abs(p.x - door0.x)
			select e).ToList();
		EditTarget newDoor = doors.FirstOrDefault();
		EditMode.SelectTool(entranceTool);
		SelfTest.Check("shape.entrance-candidates", doors.Count > 0, doors.Count.ToString());
		SelfTest.Check("shape.entrance-side-wall-refused", entranceTool.Check(s.Draft, EditTarget.Edge(new LayoutPosition(indoor0.MinX - 1, indoor0.MinY + 1), new LayoutPosition(indoor0.MinX, indoor0.MinY + 1)), out string sideWhy) == CheckResult.Invalid, sideWhy);
		bool moved = !newDoor.IsNone && EditMode.ApplyAt(newDoor);
		SelfTest.Check("shape.entrance-moved-exactly-one", moved && Shape.Entrances(s.Draft).Count == 1 && Shape.StreetAccess(s.Draft), Entrance(s.Draft));
		EditMode.FlushLayers();
		yield return SelfTest.Shot("12-shape-entrance");
		// d) building size: grow both ways, refused shrink
		UnityEngine.UI.Button xPlus = EditHud.FindButton("Size X +");
		UnityEngine.UI.Button yPlus = EditHud.FindButton("Size Y +");
		SelfTest.Check("size.panel-buttons", xPlus != null && yPlus != null && EditHud.FindButton("Size X -") != null && EditHud.FindButton("Size Y -") != null);
		xPlus?.onClick.Invoke();
		xPlus?.onClick.Invoke();
		yPlus?.onClick.Invoke();
		Lot lot1 = EditMode.DraftLot;
		SelfTest.Check("size.grow", lot1.Width == lot0.Width + 2 && lot1.Height == lot0.Height + 1 && lot1.MinY == lot0.MinY, lot1.ToString());
		EditMode.FlushLayers();
		yield return SelfTest.Shot("13-size-grow");
		Lot indoorNow = Shape.IndoorLot(s.Draft);
		string refused = EditMode.Resize(indoorNow.Width - 1, lot1.Height);
		SelfTest.Check("size.shrink-through-walls-refused", refused != null && EditMode.DraftLot == lot1 && EditHud.LastToast == UiText.Get(refused), refused + " / " + EditHud.LastToast);
		string refusedY = EditMode.Resize(lot1.Width, indoorNow.MaxY - lot1.MinY);
		SelfTest.Check("size.shrink-height-through-walls-refused", refusedY != null && EditMode.DraftLot == lot1, refusedY);
		EditMode.FlushLayers();
		yield return SelfTest.Shot("14-size-refused");
		// e) apply the combined change
		LayoutBlueprint draft = new LayoutBlueprint(s.Draft);
		string draftDigest = LayoutDigest.Of(draft);
		int draftRooms = RoomCount(RoomPartition.Preview(draft));
		SelfTest.Check("shape.draft-valid", EditMode.DraftProblem == null && EditMode.CanApply, EditMode.DraftProblem);
		EditMode.Apply();
		yield return WaitReply();
		SelfTest.Check("shape.apply-reply-ok", EditMode.LastReply != null && EditMode.LastReply.Ok, EditMode.LastReply?.Error);
		yield return Wait(1.5f);
		EditMode.SyncBaseline(force: true);
		view = LayoutViews.FindRestaurant();
		LayoutBlueprint after = view.Builder.Blueprint;
		LayoutBlueprint ecs = cs.Read();
		SelfTest.Check("shape.applied-view-matches-draft", LayoutDigest.Of(after) == draftDigest);
		SelfTest.Check("shape.applied-ecs-matches-draft", LayoutDigest.Of(ecs) == draftDigest);
		SelfTest.Check("shape.applied-lot", Shape.LotOf(after) == lot1 && Shape.LotOf(ecs) == lot1, Shape.LotOf(after).ToString());
		SelfTest.Check("shape.applied-tiles", Shape.Indoor(ecs, grow) && (!cutFound || !Shape.Indoor(ecs, cut)));
		SelfTest.Check("shape.applied-exactly-one-entrance", Shape.Entrances(after).Count == 1 && Shape.Entrances(ecs).Count == 1 && (!moved || (Shape.TryEntrance(ecs, out LayoutPosition ein, out _) && EditTarget.Edge(ein, ein + new LayoutPosition(0, -1)) == newDoor)), Entrance(ecs));
		Vector3? marker1 = cs.FrontDoorMarker();
		SelfTest.Check("shape.applied-front-door-marker", marker1.HasValue && (marker1.Value - ecs.GetFrontDoor()).sqrMagnitude < 0.01f, marker1 + " vs " + ecs.GetFrontDoor());
		Bounds? bounds1 = cs.LayoutBounds();
		SelfTest.Check("shape.applied-bounds", bounds1.HasValue && (bounds1.Value.center - ecs.GetWorldBounds().center).sqrMagnitude < 0.01f && (bounds1.Value.size - ecs.GetWorldBounds().size).sqrMagnitude < 0.01f, bounds1.ToString());
		SelfTest.Check("shape.applied-rooms", RoomCount(after) == draftRooms && RoomCount(ecs) == draftRooms, RoomCount(after) + " vs " + draftRooms);
		bool valid = true;
		try
		{
			Editing.Validate(ecs);
		}
		catch (Exception)
		{
			valid = false;
		}
		SelfTest.Check("shape.applied-valid-reachable", valid);
		SelfTest.Check("shape.applied-draft-clean", EditMode.Session.Changes() == 0, EditMode.Session.Changes().ToString());
		SelfTest.Check("shape.navigation-floor-covers-lot", Covers(NavLot(view), lot1), NavLot(view) + " vs " + lot1);
		yield return Wait(1.2f);
		SelfTest.Check("shape.public-size-info-updated", BuildingInfo.Width == lot1.Width && BuildingInfo.Height == lot1.Height && InfoChanged > 0, BuildingInfo.Width + "x" + BuildingInfo.Height + " events=" + InfoChanged);
		SelfTest.Line("INFO cameraMarkers on new bounds=" + cs.BoundMarkersAt(ecs.GetWorldBounds()));
		EditMode.SetDraftView(DraftMode.Original);
		EditMode.FlushLayers();
		yield return SelfTest.Shot("15-shape-applied");
		// f) shrink back to the original size (the added columns/rows are free outdoor ground)
		string shrunk = EditMode.Resize(lot0.Width, lot0.Height);
		SelfTest.Check("size.shrink-back", shrunk == null && EditMode.DraftLot.Width == lot0.Width && EditMode.DraftLot.Height == lot0.Height, shrunk);
		EditMode.Apply();
		yield return WaitReply();
		SelfTest.Check("size.shrink-applied", EditMode.LastReply != null && EditMode.LastReply.Ok && Shape.LotOf(cs.Read()).Width == lot0.Width && Shape.LotOf(cs.Read()).Height == lot0.Height, EditMode.LastReply?.Error);
		yield return Wait(1.5f);
		EditMode.FlushLayers();
		yield return SelfTest.Shot("16-size-shrunk");
		// g) undo all → the night's layout again
		EditMode.UndoAll();
		yield return WaitReply();
		SelfTest.Check("shape.undo-all-reply-ok", EditMode.LastReply != null && EditMode.LastReply.Ok, EditMode.LastReply?.Error);
		yield return Wait(1.5f);
		view = LayoutViews.FindRestaurant();
		SelfTest.Check("shape.undo-all-restored", LayoutDigest.Of(view.Builder.Blueprint) == digest0 && LayoutDigest.Of(cs.Read()) == digest0 && Shape.LotOf(cs.Read()) == lot0);
		SelfTest.Check("shape.undo-all-entrance-and-marker", Entrance(cs.Read()) == Entrance(bp0) && cs.FrontDoorMarker().HasValue && marker0.HasValue && (cs.FrontDoorMarker().Value - marker0.Value).sqrMagnitude < 0.01f, Entrance(cs.Read()));
		yield return Wait(1.2f);
		SelfTest.Check("shape.public-size-info-restored", BuildingInfo.Width == lot0.Width && BuildingInfo.Height == lot0.Height);
		BuildingInfo.Changed -= onChanged;
		EditMode.SetDraftView(DraftMode.Compare);
		EditMode.FlushLayers();
		yield return SelfTest.Shot("17-shape-undo-all");
		if (LayoutDigest.Of(cs.Read()) != digest0)
		{
			SelfTest.Line("INFO restoring the pre-shape layout via apply");
			EditMode.SyncBaseline(force: true);
			LayoutBlueprint target = new LayoutBlueprint(bp0);
			EditOps.Apply(EditMode.Session.Draft, EditOps.Diff(EditMode.Session.Draft, target), strict: false);
			EditMode.Apply();
			yield return WaitReply();
		}
	}

	private IEnumerator Run()
	{
		SelfTest.Line("PHASE offline");
		SelfTest.Try("offline.smoke+economy+rooms", SmokeTests.Run);
		SelfTest.Try("offline.session+ops+clear+digest", EditSession.RunTests);
		SelfTest.Try("offline.picker", SelfTest.PickerTests);
		SelfTest.Try("offline.shape+entrance+resize+bucket+effects", Shape.RunTests);
		SelfTest.Try("offline.channel-serialization", NetChannel.RunTests);
		SelfTest.Try("offline.channel-notify", NetChannel.RunNotifyTests);
		List<string> missing = UiText.MissingTranslations();
		SelfTest.Check("offline.l10n.en-ru-de-zh", missing.Count == 0, string.Join(",", missing));
		List<string> missingMessages = L10n.MissingTranslations();
		SelfTest.Check("offline.l10n.messages-en-de-zh", missingMessages.Count == 0, string.Join(",", missingMessages));
		Pointer.PointerSelfTest.PureChecks();
		Pointer.PointerSelfTest pointerTest = new Pointer.PointerSelfTest();
		if (SelfTest.PointerOnly)
		{
			yield return pointerTest.Run();
			SelfTest.Finish();
			yield break;
		}
		SelfTest.Line("INFO language=" + L10n.Language + " locale=" + KitchenData.Localisation.CurrentLocale);
		SelfTest.Line("PHASE waiting for restaurant at night (host / single player)");
		float start = Time.realtimeSinceStartup;
		float lastLog = start;
		bool dayChecked = false;
		while (!(FreeBuildService.HostReady && LayoutViews.FindRestaurant() != null && ConstructionSystem.Current != null && ConstructionSystem.Current.Snapshot != null))
		{
			if (!dayChecked && InRestaurantDuringDay())
			{
				dayChecked = true;
				EditMode.RequestEnter();
				yield return Wait(1f);
				SelfTest.Check("day.f8-refused-with-message", !EditMode.IsActive && EditHud.LastToast == UiText.Get("msg.dayOnly"), EditHud.LastToast);
				yield return SelfTest.Shot("00-day-message");
			}
			if (Time.realtimeSinceStartup - lastLog > 30f)
			{
				lastLog = Time.realtimeSinceStartup;
				SelfTest.Line("WAIT connected=" + NetChannel.Connected + " authority=" + NetChannel.IsAuthority + " hostReady=" + FreeBuildService.HostReady);
			}
			if (Time.realtimeSinceStartup - start > 3600f)
			{
				SelfTest.Check("restaurant-at-night-reached", ok: false, "timed out after 60 min");
				SelfTest.Finish();
				yield break;
			}
			yield return Wait(1f);
		}
		yield return Wait(2f);
		SelfTest.Line("PHASE restaurant at night");
		LayoutView view = LayoutViews.FindRestaurant();
		LayoutBlueprint original = new LayoutBlueprint(view.Builder.Blueprint);
		string originalDigest = LayoutDigest.Of(original);
		int originalRooms = RoomCount(RoomPartition.Preview(original));
		SelfTest.Line("INFO interior tiles=" + EditOps.InteriorTiles(original).Count() + " rooms=" + originalRooms + " authority=" + NetChannel.IsAuthority + " overlayShader=" + OverlayMaterials.ShaderName);
		SelfTest.Check("host.digest-matches-view", LayoutDigest.Of(ConstructionSystem.Current.Read()) == originalDigest);
		SelfTest.Try("geometry.isolated-build+network-broadcast", delegate
		{
			SelfTest.TestGeometry(original);
		});
		bool costsBefore = FreeBuildService.State.Costs;
		if (costsBefore)
		{
			EditMode.ToggleCosts();
			yield return Wait(1.5f);
		}
		bool stateReply = false;
		FreeBuildService.RequestState(delegate(NetMessage m)
		{
			stateReply = m.Ok;
		});
		yield return Wait(0.5f);
		SelfTest.Check("channel.state-request-reply", stateReply);
		EditMode.RequestEnter();
		yield return Wait(1f);
		SelfTest.Check("enter.active", EditMode.IsActive && EditHud.EditVisible);
		SelfTest.Check("enter.player-input-blocked", InputBlocker.Instance.TakeInput(0, default(InputState)) == InputConsumerState.Terminated);
		SelfTest.Check("enter.captures-mouse-flag", EditMode.CapturesMouse);
		SelfTest.Check("hud.tool-buttons", EditHud.ToolCount == EditTools.All.Count, EditHud.ToolCount.ToString());
		SelfTest.Check("hud.no-old-launcher", GameObject.Find("FreeBuild Canvas") == null);
		SelfTest.Check("overlay.rooms-counted", EditMode.RoomCount == originalRooms, EditMode.RoomCount + " vs " + originalRooms);
		yield return SelfTest.Shot("01-enter");
		EditSession s = EditMode.Session;
		Camera cam = Camera.main;
		List<LayoutPosition> tiles = EditOps.InteriorTiles(original).ToList();
		LayoutPosition mid = tiles.OrderBy(p => Mathf.Abs(p.x - (float)tiles.Average(t => t.x)) + Mathf.Abs(p.y - (float)tiles.Average(t => t.y))).First();
		Vector3 sp = cam.WorldToScreenPoint(view.transform.TransformPoint(new Vector3(mid.x + 0.1f, 0f, mid.y - 0.1f)));
		SelfTest.Check("picker.tile-from-screen", EditPicker.Pick(cam, sp, view, TargetKind.Tile, useColliders: false) == EditTarget.Tile(mid));
		sp = cam.WorldToScreenPoint(view.transform.TransformPoint(new Vector3(mid.x + 0.42f, 0f, mid.y + 0.05f)));
		SelfTest.Check("picker.edge-from-screen", EditPicker.Pick(cam, sp, view, TargetKind.Edge, useColliders: false) == EditTarget.Edge(mid, mid + new LayoutPosition(1, 0)));
		List<EditTarget> edges = EditOps.InteriorEdges(original).ToList();
		EditTarget open = edges.FirstOrDefault(e => Editing.EdgeType(original, e.A, e.B) == Editing.Passage);
		EditTarget wall = edges.FirstOrDefault(e => Editing.EdgeType(original, e.A, e.B) == Editing.Solid);
		EditTarget exterior = EditTarget.None;
		foreach (LayoutPosition p in tiles)
		{
			foreach (LayoutPosition d in new LayoutPosition[2]
			{
				new LayoutPosition(1, 0),
				new LayoutPosition(0, 1)
			})
			{
				if (exterior.IsNone && (!original.Tiles.TryGetValue(p + d, out Room r) || !Editing.Interior(r)))
				{
					exterior = EditTarget.Edge(p, p + d);
				}
			}
		}
		SelfTest.Check("fixture.has-open-edge", !open.IsNone);
		EditMode.SelectTool(EditTools.Find("wall"));
		SelfTest.Check("tool.exterior-edge-invalid", EditMode.Tool.Check(s.Draft, exterior, out _) == CheckResult.Invalid);
		foreach (string id in new string[4] { "wall", "door", "hatch", "passage" })
		{
			EditTool tool = EditTools.Find(id);
			EditMode.SelectTool(tool);
			bool applied = EditMode.ApplyAt(open);
			FeatureType now = Editing.EdgeType(s.Draft, open.A, open.B);
			SelfTest.Check("tool." + id, (id == "passage") ? (now == Editing.Passage) : (applied && now == ((EdgeTool)tool).Type), now.ToString());
		}
		SelfTest.Check("tool.passage-restores-no-change", s.Changes() == 0, s.Changes().ToString());
		LayoutPosition dining = tiles.FirstOrDefault(p => Floors.Get(s.Draft, p) == RoomType.Dining);
		LayoutPosition kitchen = tiles.FirstOrDefault(p => Floors.Get(s.Draft, p) == RoomType.Kitchen);
		EditTool kitchenTool = EditTools.Find("floor.kitchen");
		EditMode.SelectTool(kitchenTool);
		List<LayoutPosition> diningRoom = RoomPartition.RegionOf(s.Draft, dining);
		EditMode.PinHover(EditTarget.Tile(dining));
		SelfTest.Check("bucket.hover-highlights-room", EditMode.HoverTiles.Count == diningRoom.Count && EditMode.MapOverlay.HoverTiles == diningRoom.Count, EditMode.HoverTiles.Count + " vs " + diningRoom.Count);
		int bucketDelta = s.QuoteDelta(kitchenTool, EditTarget.Tile(dining));
		int bucketTiles = diningRoom.Count(p => Floors.Get(s.Draft, p) != RoomType.Kitchen);
		SelfTest.Check("bucket.price-all-tiles", bucketDelta == bucketTiles * ConstructionCosts.FloorPrice, bucketDelta + " for " + bucketTiles + " tiles");
		yield return SelfTest.Shot("02a-bucket-hover");
		EditMode.PinHover(null);
		int bucketDepth = s.UndoDepth;
		SelfTest.Check("tool.floor.kitchen", EditMode.ApplyAt(EditTarget.Tile(dining)) && Floors.Get(s.Draft, dining) == RoomType.Kitchen);
		SelfTest.Check("bucket.fills-whole-room-one-step", diningRoom.All(p => Floors.Get(s.Draft, p) == RoomType.Kitchen) && s.UndoDepth == bucketDepth + 1, "room=" + diningRoom.Count + " depth=" + s.UndoDepth);
		EditMode.SelectTool(EditTools.Find("floor.dining"));
		SelfTest.Check("tool.floor.dining", EditMode.ApplyAt(EditTarget.Tile(kitchen)) && RoomPartition.RegionOf(s.Draft, kitchen).All(p => Floors.Get(s.Draft, p) == RoomType.Dining));
		EditMode.SelectTool(EditTools.Find("wall"));
		EditMode.ApplyAt(open);
		yield return Wait(0.3f);
		EditMode.FlushLayers();
		yield return SelfTest.Shot("02-tools");
		int depth = s.UndoDepth;
		int before = s.Changes();
		EditMode.SelectTool(EditTools.Find("wall"));
		s.BeginStroke();
		int painted = 0;
		foreach (EditTarget e in edges.Where(e => e != open && Editing.EdgeType(s.Draft, e.A, e.B) == Editing.Passage).Take(3))
		{
			painted += EditMode.ApplyAt(e) ? 1 : 0;
		}
		s.EndStroke();
		SelfTest.Check("stroke.one-undo-step", painted > 1 && s.UndoDepth == depth + 1, "painted=" + painted + " depth=" + s.UndoDepth);
		EditMode.Undo();
		SelfTest.Check("undo.reverts-stroke", s.Changes() == before);
		EditMode.Redo();
		SelfTest.Check("redo.restores-stroke", s.Changes() == before + painted);
		if (!wall.IsNone)
		{
			EditMode.SelectTool(EditTools.Find("passage"));
			EditMode.ApplyAt(wall);
		}
		foreach (FurnitureMode m in new FurnitureMode[3]
		{
			FurnitureMode.Hidden,
			FurnitureMode.Ghost,
			FurnitureMode.Normal
		})
		{
			EditMode.SetFurniture(m);
			EditMode.FlushLayers();
			yield return Wait(0.7f);
			int appliances = UnityEngine.Object.FindObjectsOfType<ApplianceView>().Length;
			FurnitureLayer f = EditMode.FurnitureLayerState;
			bool ok = m switch
			{
				FurnitureMode.Hidden => appliances == 0 || (f.HiddenRenderers > 0 && f.GhostCount == 0),
				FurnitureMode.Ghost => appliances == 0 || (f.HiddenRenderers > 0 && f.GhostCount == appliances),
				_ => f.HiddenRenderers == 0 && f.GhostCount == 0,
			};
			SelfTest.Check("layer.furniture." + m, ok, "appliances=" + appliances + " hidden=" + f.HiddenRenderers + " ghosts=" + f.GhostCount);
			yield return SelfTest.Shot("03-furniture-" + m.ToString().ToLowerInvariant());
		}
		EditMode.SetFurniture(FurnitureMode.Ghost);
		foreach (bool show in new bool[2] { false, true })
		{
			EditMode.SetRooms(show);
			EditMode.FlushLayers();
			yield return Wait(0.3f);
			SelfTest.Check("layer.rooms." + (show ? "show" : "hide"), EditMode.MapOverlay.RoomsVisible == show && (EditHud.VisibleRoomLabels > 0) == show, "labels=" + EditHud.VisibleRoomLabels);
			yield return SelfTest.Shot("04-rooms-" + (show ? "show" : "hide"));
		}
		foreach (DraftMode m in new DraftMode[3]
		{
			DraftMode.Original,
			DraftMode.Compare,
			DraftMode.Draft
		})
		{
			EditMode.SetDraftView(m);
			EditMode.FlushLayers();
			yield return Wait(0.4f);
			DraftLayer d = EditMode.DraftLayerState;
			bool ok = m switch
			{
				DraftMode.Original => d.HiddenRenderers == 0 && d.AddedGhosts == 0 && d.PreviewRenderers == 0,
				DraftMode.Compare => d.AddedGhosts > 0 && (wall.IsNone || d.RemovedGhosts > 0) && EditMode.MapOverlay.DiffMarks > 0,
				_ => d.PreviewRenderers > 0 && d.HiddenRenderers > 0,
			};
			SelfTest.Check("layer.draft." + m, ok, "added=" + d.AddedGhosts + " removed=" + d.RemovedGhosts + " preview=" + d.PreviewRenderers + " hidden=" + d.HiddenRenderers + " marks=" + EditMode.MapOverlay.DiffMarks);
			yield return SelfTest.Shot("05-draft-" + m.ToString().ToLowerInvariant());
		}
		EditMode.SetDraftView(DraftMode.Compare);
		EditMode.ResetDraft();
		SelfTest.Check("reset-draft", s.Changes() == 0 && s.CanUndo);
		EditHud.ClickClear();
		SelfTest.Check("clear.needs-confirmation", s.Changes() == 0);
		EditHud.ClickClear();
		LayoutBlueprint preview = RoomPartition.Preview(s.Draft);
		SelfTest.Check("clear.draft-one-dining-room", s.Changes() > 0 && RoomCount(preview) == 1 && preview.Tiles.Values.Where(Editing.Interior).All(r => r.Type == RoomType.Dining), "rooms=" + RoomCount(preview));
		EditMode.FlushLayers();
		yield return Wait(0.3f);
		yield return SelfTest.Shot("06-clear-draft");
		SelfTest.Check("apply.enabled", EditMode.CanApply);
		EditMode.Apply();
		yield return WaitReply();
		SelfTest.Check("apply.reply-ok", EditMode.LastReply != null && EditMode.LastReply.Ok, EditMode.LastReply?.Error);
		yield return Wait(1.5f);
		EditMode.SyncBaseline(force: true);
		view = LayoutViews.FindRestaurant();
		LayoutBlueprint after = view.Builder.Blueprint;
		LayoutBlueprint ecs = ConstructionSystem.Current.Read();
		SelfTest.Check("apply.rooms-one-dining", RoomCount(after) == 1 && after.Tiles.Values.Where(Editing.Interior).All(r => r.Type == RoomType.Dining), "rooms=" + RoomCount(after));
		SelfTest.Check("apply.ecs-rooms-one", RoomCount(ecs) == 1, "rooms=" + RoomCount(ecs));
		SelfTest.Check("apply.no-interior-walls", EditOps.InteriorEdges(after).All(e => Editing.EdgeType(after, e.A, e.B) == Editing.Passage));
		SelfTest.Check("apply.draft-clean-after-rebase", EditMode.Session.Changes() == 0, EditMode.Session.Changes().ToString());
		SelfTest.Check("apply.undo-all-offered", FreeBuildService.State.CanUndoAll);
		EditMode.FlushLayers();
		yield return SelfTest.Shot("07-applied");
		EditMode.UndoAll();
		yield return WaitReply();
		SelfTest.Check("undo-all.reply-ok", EditMode.LastReply != null && EditMode.LastReply.Ok, EditMode.LastReply?.Error);
		yield return Wait(1.5f);
		view = LayoutViews.FindRestaurant();
		bool restored = LayoutDigest.Of(view.Builder.Blueprint) == originalDigest;
		SelfTest.Check("undo-all.layout-restored", restored);
		SelfTest.Check("undo-all.rooms-restored", RoomCount(view.Builder.Blueprint) == originalRooms, RoomCount(view.Builder.Blueprint) + " vs " + originalRooms);
		if (!restored)
		{
			SelfTest.Line("INFO restoring original layout via apply");
			EditMode.SyncBaseline(force: true);
			EditOps.Apply(EditMode.Session.Draft, EditOps.Diff(EditMode.Session.Draft, original), strict: false);
			EditMode.Apply();
			yield return WaitReply();
		}
		EditMode.FlushLayers();
		yield return SelfTest.Shot("08-undo-all");
		yield return ShapePhase();
		bool costs = FreeBuildService.State.Costs;
		EditMode.ToggleCosts();
		yield return Wait(1.5f);
		SelfTest.Check("costs.toggle-roundtrip", FreeBuildService.State.Costs != costs);
		EditMode.ToggleCosts();
		yield return Wait(1.5f);
		if (FreeBuildService.State.Costs != costsBefore)
		{
			EditMode.ToggleCosts();
			yield return Wait(1.5f);
		}
		SelfTest.Check("costs.restored", FreeBuildService.State.Costs == costsBefore);
		EditMode.Exit(null);
		yield return Wait(0.5f);
		SelfTest.Check("exit.inactive", !EditMode.IsActive && !EditHud.EditVisible);
		SelfTest.Check("exit.renderers-restored", RendererHider.HiddenCount == 0, RendererHider.HiddenCount.ToString());
		SelfTest.Check("exit.overlays-removed", GameObject.Find("FreeBuild EditOverlay") == null && GameObject.Find("FreeBuild DraftPreview") == null && GameObject.Find("FreeBuild FurnitureGhosts") == null);
		SelfTest.Check("exit.input-released", Input.GetMouseButton(0) || InputBlocker.Instance.TakeInput(0, default(InputState)) == InputConsumerState.NotConsumed);
		yield return SelfTest.Shot("09-exit");
		yield return pointerTest.EditModeIntegration();
		yield return pointerTest.Run();
		SelfTest.Finish();
	}
}
