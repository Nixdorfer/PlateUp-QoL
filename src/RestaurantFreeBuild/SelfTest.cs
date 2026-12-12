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
/// the restaurant during the day it also checks that F8 is refused with a message.
/// WARNING: it applies "Clear layout" and then "Undo all" on the loaded save; use a test save.
/// </summary>
public static class SelfTest
{
	public const string Argument = "--freebuild-selftest";

	public const string QuitArgument = "--freebuild-selftest-quit";

	public const string Folder = "D:/Proj/PlateUp/_test/RestaurantBuilder";

	private static StreamWriter Writer;

	private static int Passed;

	private static int Failed;

	public static bool Enabled { get; private set; }

	public static void Init()
	{
		if (!Environment.GetCommandLineArgs().Contains(Argument))
		{
			return;
		}
		Enabled = true;
		Directory.CreateDirectory(Folder);
		Writer = new StreamWriter(Path.Combine(Folder, "result.txt"), append: false);
		Writer.AutoFlush = true;
		Line("SELFTEST START " + DateTime.Now.ToString("yyyy-MM-dd HH:mm:ss") + " FreeBuild " + Main.Version);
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

	private IEnumerator Run()
	{
		SelfTest.Line("PHASE offline");
		SelfTest.Try("offline.smoke+economy+rooms", SmokeTests.Run);
		SelfTest.Try("offline.session+ops+clear+digest", EditSession.RunTests);
		SelfTest.Try("offline.picker", SelfTest.PickerTests);
		SelfTest.Try("offline.channel-serialization", NetChannel.RunTests);
		List<string> missing = UiText.MissingTranslations();
		SelfTest.Check("offline.l10n.en-ru-de-zh", missing.Count == 0, string.Join(",", missing));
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
		EditMode.SelectTool(EditTools.Find("floor.kitchen"));
		SelfTest.Check("tool.floor.kitchen", EditMode.ApplyAt(EditTarget.Tile(dining)) && Floors.Get(s.Draft, dining) == RoomType.Kitchen);
		EditMode.SelectTool(EditTools.Find("floor.dining"));
		SelfTest.Check("tool.floor.dining", EditMode.ApplyAt(EditTarget.Tile(kitchen)) && Floors.Get(s.Draft, kitchen) == RoomType.Dining);
		EditMode.SelectTool(EditTools.Find("wall"));
		EditMode.ApplyAt(open);
		yield return Wait(0.3f);
		EditMode.FlushLayers();
		yield return SelfTest.Shot("02-tools");
		int depth = s.UndoDepth;
		int before = s.Changes();
		EditMode.SelectTool(EditTools.Find("floor.kitchen"));
		s.BeginStroke();
		int painted = 0;
		foreach (LayoutPosition p in tiles.Where(p => Floors.Get(s.Draft, p) == RoomType.Dining).Take(3))
		{
			painted += EditMode.ApplyAt(EditTarget.Tile(p)) ? 1 : 0;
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
		SelfTest.Finish();
	}
}
