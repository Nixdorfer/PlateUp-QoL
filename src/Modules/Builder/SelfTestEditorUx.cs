using System;
using System.Collections;
using System.Collections.Generic;
using System.Linq;
using Kitchen;
using Kitchen.Layouts;
using Kitchen.Layouts.Features;
using PlateUpQoL.Builder.CameraControl;
using PlateUpQoL.Builder.Pointer;
using UnityEngine;
using UnityEngine.InputSystem;
using UnityEngine.InputSystem.LowLevel;

namespace PlateUpQoL.Builder;

/// <summary>
/// Self-test of the editor's input and camera behaviour, driven through the real input path
/// (Input System device events: mouse position / buttons / wheel, keyboard): straight wall line
/// drag with live preview and commit on release, right-click revert of one piece, box selection for
/// the indoor / outdoor tools, wheel height + WASD pan in the top-down view (never undo steps; undo
/// never moves the camera), far clip / no black cut-off at the largest lot, and after leaving the
/// editor: nothing of the editor left in the scene, gameplay camera back, far clip at max zoom.
/// </summary>
internal static class EditorUxSelfTest
{
	private static Mouse MouseDevice => Mouse.current;

	private static Keyboard KeyboardDevice => Keyboard.current;

	internal static IEnumerator MouseAt(Vector2 position, bool left = false, bool right = false, float scroll = 0f)
	{
		MouseState state = new MouseState
		{
			position = position,
			scroll = new Vector2(0f, scroll)
		}.WithButton(MouseButton.Left, left).WithButton(MouseButton.Right, right);
		InputSystem.QueueStateEvent(MouseDevice, state);
		yield return null;
		yield return null;
	}

	internal static IEnumerator Keys(float hold, params Key[] keys)
	{
		InputSystem.QueueStateEvent(KeyboardDevice, new KeyboardState(keys));
		yield return null;
		yield return null;
		if (hold > 0f)
		{
			float end = Time.realtimeSinceStartup + hold;
			while (Time.realtimeSinceStartup < end)
			{
				yield return null;
			}
		}
		InputSystem.QueueStateEvent(KeyboardDevice, new KeyboardState());
		yield return null;
		yield return null;
	}

	internal static IEnumerator CtrlZ() => Keys(0f, Key.LeftCtrl, Key.Z);

	private static IEnumerator Wait(float seconds)
	{
		float end = Time.realtimeSinceStartup + seconds;
		while (Time.realtimeSinceStartup < end)
		{
			yield return null;
		}
	}

	internal static Vector2 ScreenOf(LayoutView view, float lx, float lz)
	{
		Vector3 sp = Camera.main.WorldToScreenPoint(view.transform.TransformPoint(new Vector3(lx, 0f, lz)));
		return new Vector2(sp.x, sp.y);
	}

	internal static bool Usable(Vector2 sp)
	{
		return sp.x > 4f && sp.y > 4f && sp.x < Screen.width - 4 && sp.y < Screen.height - 4 && !EditHud.PointerOverUi(sp);
	}

	internal static IEnumerator WaitTopDown(PointerCamera cam)
	{
		float end = Time.realtimeSinceStartup + 6f;
		while (Time.realtimeSinceStartup < end && !(cam.EditFramed && cam.EditBlend >= 1f))
		{
			yield return null;
		}
		yield return Wait(0.6f);
	}

	/// <summary>Editor part (edit mode open, host / single player, restaurant at night).</summary>
	public static IEnumerator Run()
	{
		SelfTest.Line("PHASE editor input + camera (real input events)");
		PointerCamera cam = PointerCamera.Instance;
		LayoutView view = EditMode.View;
		EditSession s = EditMode.Session;
		if (MouseDevice == null || KeyboardDevice == null || cam == null || view == null || s == null || !EditMode.IsActive)
		{
			SelfTest.Check("ux.ready", ok: false, "mouse=" + (MouseDevice != null) + " keyboard=" + (KeyboardDevice != null) + " camera=" + (cam != null) + " edit=" + EditMode.IsActive);
			yield break;
		}
		EditMode.SetDraftView(DraftMode.Compare);
		Options.PointerOptions.TestZoom = true;
		cam.EditHeight = 1f;
		cam.EditPan = Vector3.zero;
		yield return WaitTopDown(cam);
		// 9: top-down view from directly above the lot.
		float down = Vector3.Angle(Camera.main.transform.forward, Vector3.down);
		SelfTest.Check("ux.top-down-view", down < 1f && cam.EditFramed, "angle to straight down=" + down.ToString("0.00") + " framed=" + cam.EditFramed);
		SelfTest.Check("ux.top-down-lot-clear-of-panels", FramingSelfTest.CheckLive(out string frame), frame);
		yield return SelfTest.Shot("20-top-down");
		// Tool hotkeys through the keyboard device.
		// WP09: the wall group is wall / half wall (hatch) / door, so 2 = half wall and 3 = door.
		yield return Keys(0f, Key.Digit2);
		string two = EditMode.Tool.Id;
		yield return Keys(0f, Key.Digit3);
		bool door = EditMode.Tool.Id == "door";
		yield return Keys(0f, Key.Digit1);
		SelfTest.Check("ux.real-digit-keys-select-tools", two == "hatch" && door && EditMode.Tool.Id == "wall", "after 2: " + two + ", after 3: door=" + door + ", after 1: " + EditMode.Tool.Id);
		yield return WallLine(view, s);
		yield return BoxSelect(view, s);
		yield return CameraInput(view, s, cam);
		yield return MaxLot(view, s, cam);
		yield return ForeignWindowKeys(s);
		cam.EditHeight = 1f;
		cam.EditPan = Vector3.zero;
		Options.PointerOptions.TestZoom = null;
		EditMode.SelectTool(EditTools.Find("wall"));
	}

	/// <summary>A row of 4 editable non-wall edges (x0..x0+3, y)-(…, y+1) near the lot centre, on screen.</summary>
	internal static bool FindRow(LayoutView view, LayoutBlueprint bp, out int x0, out int y)
	{
		x0 = y = 0;
		List<LayoutPosition> tiles = EditOps.InteriorTiles(bp).ToList();
		if (tiles.Count == 0)
		{
			return false;
		}
		float cx = (float)tiles.Average(t => t.x);
		float cy = (float)tiles.Average(t => t.y);
		float best = float.MaxValue;
		bool found = false;
		foreach (LayoutPosition t in tiles)
		{
			bool ok = true;
			for (int k = 0; k < 4 && ok; k++)
			{
				LayoutPosition a = new LayoutPosition(t.x + k, t.y);
				LayoutPosition b = new LayoutPosition(t.x + k, t.y + 1);
				ok = Editing.EditableEdge(bp, a, b) && Editing.EdgeType(bp, a, b) != Editing.Solid && Usable(ScreenOf(view, a.x, a.y)) && Usable(ScreenOf(view, a.x, a.y + 0.4f));
			}
			if (!ok)
			{
				continue;
			}
			float d = Mathf.Abs(t.x + 1.5f - cx) + Mathf.Abs(t.y - cy);
			if (d < best)
			{
				best = d;
				x0 = t.x;
				y = t.y;
				found = true;
			}
		}
		return found;
	}

	/// <summary>5 + 2: one straight wall from a drag through tile centres, preview until release; right click reverts one piece.</summary>
	private static IEnumerator WallLine(LayoutView view, EditSession s)
	{
		EditMode.SelectTool(EditTools.Find("wall"));
		if (!FindRow(view, s.Draft, out int x0, out int y))
		{
			SelfTest.Check("ux.wall-row-found", ok: false, "no row of 4 editable open edges on screen");
			yield break;
		}
		LayoutBlueprint before = new LayoutBlueprint(s.Draft);
		int depth = s.UndoDepth;
		SelfTest.Line("INFO wall drag row: x " + x0 + ".." + (x0 + 3) + " between y " + y + " and " + (y + 1));
		yield return MouseAt(ScreenOf(view, x0, y + 0.4f));
		yield return MouseAt(ScreenOf(view, x0, y + 0.4f), left: true);
		bool started = EditMode.Dragging;
		// The path through tile centres used to add a perpendicular wall at every tile.
		for (int k = 1; k <= 3; k++)
		{
			yield return MouseAt(ScreenOf(view, x0 + k, y), left: true);
		}
		IReadOnlyList<EditTarget> held = EditMode.GestureTargets.ToList();
		bool straight = held.Count == 4 && held.All(e => e.A.x == e.B.x && e.A.y == y && e.B.y == y + 1);
		List<EditOp> preview = EditOps.Diff(before, s.Draft);
		SelfTest.Check("ux.wall-drag-one-straight-line", started && straight && preview.Count == 4 && preview.All(o => o.Kind == 'E' && o.A.x == o.B.x && o.A.y == y), "started=" + started + " targets=" + string.Join(" ", held) + " preview ops=" + preview.Count);
		SelfTest.Check("ux.wall-drag-not-committed-while-held", s.UndoDepth == depth && s.InStroke, "depth " + depth + " -> " + s.UndoDepth);
		yield return SelfTest.Shot("21-wall-drag-held");
		yield return MouseAt(ScreenOf(view, x0 + 1, y), left: true);
		int shrunk = EditOps.Diff(before, s.Draft).Count;
		SelfTest.Check("ux.wall-drag-shrinks-back", EditMode.GestureTargets.Count == 2 && shrunk == 2, "targets=" + EditMode.GestureTargets.Count + " preview ops=" + shrunk);
		yield return MouseAt(ScreenOf(view, x0 + 1, y));
		List<EditOp> done = EditOps.Diff(before, s.Draft);
		SelfTest.Check("ux.wall-drag-commit-on-release-one-step", !EditMode.Dragging && s.UndoDepth == depth + 1 && done.Count == 2 && done.All(o => o.Kind == 'E' && o.A.x == o.B.x && (FeatureType)o.Value == Editing.Solid), "depth=" + s.UndoDepth + " ops=" + string.Join(";", done));
		yield return CtrlZ();
		SelfTest.Check("ux.real-ctrl-z-undoes-line", EditOps.Diff(before, s.Draft).Count == 0 && s.UndoDepth == depth, "left ops=" + EditOps.Diff(before, s.Draft).Count);
		// Right click on one wall of a 3-wall line removes just that wall (WP09: with a wall tool the right button removes; it was a revert).
		yield return MouseAt(ScreenOf(view, x0, y + 0.4f));
		yield return MouseAt(ScreenOf(view, x0, y + 0.4f), left: true);
		yield return MouseAt(ScreenOf(view, x0 + 2, y), left: true);
		yield return MouseAt(ScreenOf(view, x0 + 2, y));
		int lineDepth = s.UndoDepth;
		int gestures = EditMode.RemoveGestures;
		yield return MouseAt(ScreenOf(view, x0 + 1, y + 0.4f));
		yield return MouseAt(ScreenOf(view, x0 + 1, y + 0.4f), right: true);
		yield return MouseAt(ScreenOf(view, x0 + 1, y + 0.4f));
		Func<int, FeatureType> type = k => Editing.EdgeType(s.Draft, new LayoutPosition(x0 + k, y), new LayoutPosition(x0 + k, y + 1));
		Func<int, FeatureType> orig = k => Editing.EdgeType(before, new LayoutPosition(x0 + k, y), new LayoutPosition(x0 + k, y + 1));
		SelfTest.Check("ux.right-click-removes-one-piece", type(1) == Editing.Passage && type(0) == Editing.Solid && type(2) == Editing.Solid && s.UndoDepth == lineDepth + 1 && EditMode.RemoveGestures == gestures + 1, "remove gestures +" + (EditMode.RemoveGestures - gestures) + " types " + type(0) + "/" + type(1) + "/" + type(2) + " (before " + orig(1) + ") depth " + lineDepth + " -> " + s.UndoDepth);
		yield return CtrlZ();
		SelfTest.Check("ux.remove-is-undoable", type(1) == Editing.Solid, type(1).ToString());
		yield return CtrlZ();
		SelfTest.Check("ux.wall-tests-cleaned-up", EditOps.Diff(before, s.Draft).Count == 0, EditOps.Diff(before, s.Draft).Count.ToString());
		yield return RightCancelLine(view, s, x0, y, before);
	}

	/// <summary>
	/// Right press while the left button draws cancels the draw: nothing placed, preview gone, the
	/// left release afterwards does nothing and the cancelling right click does not revert (the
	/// pointer is over a drafted wall a plain right click would revert). Nothing is sent to the host.
	/// </summary>
	private static IEnumerator RightCancelLine(LayoutView view, EditSession s, int x0, int y, LayoutBlueprint before)
	{
		EditMode.SelectTool(EditTools.Find("wall"));
		// A committed wall line x0..x0+2 (one undo step) under the later right clicks.
		yield return MouseAt(ScreenOf(view, x0, y + 0.4f));
		yield return MouseAt(ScreenOf(view, x0, y + 0.4f), left: true);
		yield return MouseAt(ScreenOf(view, x0 + 2, y), left: true);
		yield return MouseAt(ScreenOf(view, x0 + 2, y));
		LayoutBlueprint committed = new LayoutBlueprint(s.Draft);
		int depth = s.UndoDepth;
		int cancels = EditMode.RightCancels;
		int applies = FreeBuildService.ApplyRequests;
		Func<bool> untouched = () => EditOps.Diff(committed, s.Draft).Count == 0 && s.UndoDepth == depth && !s.CanRedo;
		// a) door line over the walls, right press while held, left released first.
		EditMode.SelectTool(EditTools.Find("door"));
		yield return MouseAt(ScreenOf(view, x0, y + 0.4f));
		yield return MouseAt(ScreenOf(view, x0, y + 0.4f), left: true);
		yield return MouseAt(ScreenOf(view, x0 + 3, y), left: true);
		bool drawing = EditMode.Dragging && EditMode.GestureTargets.Count == 4 && EditOps.Diff(committed, s.Draft).Count > 0;
		yield return MouseAt(ScreenOf(view, x0 + 1, y + 0.4f), left: true, right: true);
		bool dropped = !EditMode.Dragging && EditMode.GestureTargets.Count == 0 && !s.InStroke && untouched() && EditMode.RightCancels == cancels + 1 && EditMode.SwallowingButtons;
		SelfTest.Check("editor.draw.rmb-cancel.preview-dropped", drawing && dropped, "drawing=" + drawing + " dragging=" + EditMode.Dragging + " targets=" + EditMode.GestureTargets.Count + " ops=" + EditOps.Diff(committed, s.Draft).Count + " depth " + depth + " -> " + s.UndoDepth + " cancels=" + (EditMode.RightCancels - cancels) + " swallowing=" + EditMode.SwallowingButtons);
		yield return SelfTest.Shot("24-rmb-cancelled-line");
		yield return MouseAt(ScreenOf(view, x0 + 1, y + 0.4f), right: true);
		bool leftUp = untouched() && !EditMode.Dragging;
		yield return MouseAt(ScreenOf(view, x0 + 1, y + 0.4f));
		SelfTest.Check("editor.draw.rmb-cancel.left-release-places-nothing", leftUp && untouched(), "ops=" + EditOps.Diff(committed, s.Draft).Count + " depth " + depth + " -> " + s.UndoDepth);
		SelfTest.Check("editor.draw.rmb-cancel.no-revert", Editing.EdgeType(s.Draft, new LayoutPosition(x0 + 1, y), new LayoutPosition(x0 + 1, y + 1)) == Editing.Solid && untouched() && !EditMode.SwallowingButtons, "edge=" + Editing.EdgeType(s.Draft, new LayoutPosition(x0 + 1, y), new LayoutPosition(x0 + 1, y + 1)) + " swallowing=" + EditMode.SwallowingButtons);
		// b) right released first while left is still held; a second right press is swallowed too.
		yield return MouseAt(ScreenOf(view, x0, y + 0.4f));
		yield return MouseAt(ScreenOf(view, x0, y + 0.4f), left: true);
		yield return MouseAt(ScreenOf(view, x0 + 2, y), left: true);
		yield return MouseAt(ScreenOf(view, x0 + 1, y + 0.4f), left: true, right: true);
		yield return MouseAt(ScreenOf(view, x0 + 1, y + 0.4f), left: true);
		yield return MouseAt(ScreenOf(view, x0 + 1, y + 0.4f), left: true, right: true);
		yield return MouseAt(ScreenOf(view, x0 + 1, y + 0.4f), left: true);
		yield return MouseAt(ScreenOf(view, x0 + 1, y + 0.4f));
		SelfTest.Check("editor.draw.rmb-cancel.right-released-first", untouched() && !EditMode.Dragging && EditMode.RightCancels == cancels + 2, "ops=" + EditOps.Diff(committed, s.Draft).Count + " depth " + depth + " -> " + s.UndoDepth + " cancels=" + (EditMode.RightCancels - cancels));
		// c) a plain right click afterwards works again (the swallow ended with the release): with the door tool (a wall tool) it
		// removes the wall under the pointer (WP09; it was a revert: the remove-gesture counter tells the two apart).
		int removeGestures = EditMode.RemoveGestures;
		yield return MouseAt(ScreenOf(view, x0 + 1, y + 0.4f), right: true);
		yield return MouseAt(ScreenOf(view, x0 + 1, y + 0.4f));
		bool reverted = s.UndoDepth == depth + 1 && EditMode.RemoveGestures == removeGestures + 1 && Editing.EdgeType(s.Draft, new LayoutPosition(x0 + 1, y), new LayoutPosition(x0 + 1, y + 1)) == Editing.Passage;
		SelfTest.Check("editor.draw.rmb-cancel.right-click-works-after", reverted, "depth " + depth + " -> " + s.UndoDepth);
		SelfTest.Check("editor.draw.rmb-cancel.nothing-sent", FreeBuildService.ApplyRequests == applies && !EditMode.AwaitingReply, "apply requests +" + (FreeBuildService.ApplyRequests - applies) + " awaiting=" + EditMode.AwaitingReply + " role=" + (NetChannel.IsAuthority ? "host" : "client"));
		EditMode.SelectTool(EditTools.Find("wall"));
		yield return CtrlZ();
		yield return CtrlZ();
		SelfTest.Check("editor.draw.rmb-cancel.cleaned-up", EditOps.Diff(before, s.Draft).Count == 0, EditOps.Diff(before, s.Draft).Count.ToString());
	}

	/// <summary>6: the outdoor tool fills the dragged rectangle on release (one step).</summary>
	private static IEnumerator BoxSelect(LayoutView view, EditSession s)
	{
		EditTool outdoor = EditTools.Find("shape.outdoor");
		int index = EditTools.All.IndexOf(outdoor);
		if (index >= 0 && index < 9)
		{
			yield return Keys(0f, (Key)((int)Key.Digit1 + index));
		}
		SelfTest.Check("ux.real-key-selects-outdoor", EditMode.Tool == outdoor, EditMode.Tool.Id);
		EditMode.SelectTool(outdoor);
		LayoutBlueprint bp = s.Draft;
		LayoutPosition corner = default;
		bool found = false;
		foreach (LayoutPosition t in EditOps.InteriorTiles(bp).OrderBy(t => t.x).ThenBy(t => t.y))
		{
			LayoutPosition[] block = { t, new LayoutPosition(t.x + 1, t.y), new LayoutPosition(t.x, t.y + 1), new LayoutPosition(t.x + 1, t.y + 1) };
			if (block.All(p => outdoor.Check(bp, EditTarget.Tile(p), out _) == CheckResult.Valid && Usable(ScreenOf(view, p.x, p.y))))
			{
				corner = t;
				found = true;
				break;
			}
		}
		if (!found)
		{
			SelfTest.Check("ux.box-block-found", ok: false, "no 2x2 block of free indoor tiles on screen");
			yield break;
		}
		LayoutBlueprint before = new LayoutBlueprint(s.Draft);
		int depth = s.UndoDepth;
		yield return MouseAt(ScreenOf(view, corner.x - 0.2f, corner.y - 0.2f));
		yield return MouseAt(ScreenOf(view, corner.x - 0.2f, corner.y - 0.2f), left: true);
		yield return MouseAt(ScreenOf(view, corner.x + 1.2f, corner.y + 1.2f), left: true);
		bool held = EditMode.GestureTargets.Count == 4 && EditMode.HoverTiles.Count == 4 && s.UndoDepth == depth;
		SelfTest.Check("ux.box-preview-while-held", held, "targets=" + EditMode.GestureTargets.Count + " hover tiles=" + EditMode.HoverTiles.Count + " depth=" + s.UndoDepth);
		yield return SelfTest.Shot("22-box-outdoor-held");
		yield return MouseAt(ScreenOf(view, corner.x + 1.2f, corner.y + 1.2f));
		bool all = new[] { corner, new LayoutPosition(corner.x + 1, corner.y), new LayoutPosition(corner.x, corner.y + 1), new LayoutPosition(corner.x + 1, corner.y + 1) }.All(p => !Shape.Indoor(s.Draft, p));
		SelfTest.Check("ux.box-applies-rectangle-one-step", all && s.UndoDepth == depth + 1, "all outdoor=" + all + " depth=" + s.UndoDepth);
		yield return CtrlZ();
		SelfTest.Check("ux.box-undo", EditOps.Diff(before, s.Draft).Count == 0, EditOps.Diff(before, s.Draft).Count.ToString());
		// Right press while the rectangle is held: nothing turns outdoor, release does nothing.
		int cancels = EditMode.RightCancels;
		int boxDepth = s.UndoDepth;
		yield return MouseAt(ScreenOf(view, corner.x - 0.2f, corner.y - 0.2f));
		yield return MouseAt(ScreenOf(view, corner.x - 0.2f, corner.y - 0.2f), left: true);
		yield return MouseAt(ScreenOf(view, corner.x + 1.2f, corner.y + 1.2f), left: true);
		bool boxHeld = EditMode.GestureTargets.Count == 4;
		yield return MouseAt(ScreenOf(view, corner.x + 1.2f, corner.y + 1.2f), left: true, right: true);
		bool boxDropped = !EditMode.Dragging && EditMode.GestureTargets.Count == 0 && EditOps.Diff(before, s.Draft).Count == 0;
		yield return MouseAt(ScreenOf(view, corner.x + 1.2f, corner.y + 1.2f), right: true);
		yield return MouseAt(ScreenOf(view, corner.x + 1.2f, corner.y + 1.2f));
		SelfTest.Check("editor.draw.rmb-cancel.box", boxHeld && boxDropped && EditOps.Diff(before, s.Draft).Count == 0 && s.UndoDepth == boxDepth && EditMode.RightCancels == cancels + 1, "held=" + boxHeld + " dropped=" + boxDropped + " ops=" + EditOps.Diff(before, s.Draft).Count + " depth " + boxDepth + " -> " + s.UndoDepth);
		EditMode.SelectTool(EditTools.Find("wall"));
	}

	/// <summary>4 + 3: wheel = height, WASD = pan, player does not move, neither is an undo step; undo never moves the camera.</summary>
	private static IEnumerator CameraInput(LayoutView view, EditSession s, PointerCamera cam)
	{
		Vector2 centre = ScreenOf(view, (float)EditOps.InteriorTiles(s.Draft).Average(t => t.x), (float)EditOps.InteriorTiles(s.Draft).Average(t => t.y));
		if (!Usable(centre))
		{
			centre = new Vector2(Screen.width * 0.5f, Screen.height * 0.5f);
		}
		int depth = s.UndoDepth;
		int version = s.Version;
		bool redo = s.CanRedo;
		float h0 = cam.EditHeight;
		yield return MouseAt(centre);
		yield return MouseAt(centre, scroll: 120f);
		yield return MouseAt(centre);
		float h1 = cam.EditHeight;
		SelfTest.Check("ux.wheel-changes-height", h1 < h0 - 0.01f, "height " + h0.ToString("0.00") + " -> " + h1.ToString("0.00") + " zoom option=" + Options.PointerOptions.CameraZoom);
		yield return Wait(0.6f);
		float before = cam.LastDistance;
		yield return MouseAt(centre, scroll: -120f);
		yield return MouseAt(centre);
		yield return MouseAt(centre, scroll: -120f);
		yield return MouseAt(centre);
		yield return Wait(0.6f);
		SelfTest.Check("ux.wheel-back-raises-camera", cam.EditHeight > h1 + 0.05f && cam.LastDistance > before, "height=" + cam.EditHeight.ToString("0.00") + " distance " + before.ToString("0.0") + " -> " + cam.LastDistance.ToString("0.0"));
		Vector3 player = LocalPlayers.TryAverageLocalPosition(out Vector3 p) ? p : Vector3.zero;
		Vector3 pan = cam.EditPan;
		yield return Keys(0.4f, Key.D);
		Vector3 right = Camera.main.transform.right;
		right.y = 0f;
		float moved = Vector3.Dot(cam.EditPan - pan, right.normalized);
		Vector3 playerAfter = LocalPlayers.TryAverageLocalPosition(out Vector3 q) ? q : Vector3.zero;
		SelfTest.Check("ux.wasd-pans-camera", moved > 0.3f, "pan along screen-right=" + moved.ToString("0.00"));
		SelfTest.Check("ux.wasd-does-not-move-player", (playerAfter - player).magnitude < 0.05f, "player moved " + (playerAfter - player).magnitude.ToString("0.000"));
		yield return Keys(0.4f, Key.W);
		Vector3 up = Camera.main.transform.up;
		up.y = 0f;
		SelfTest.Check("ux.wasd-w-pans-screen-up", Vector3.Dot(cam.EditPan - pan, up.normalized) > 0.3f, "pan=" + cam.EditPan);
		SelfTest.Check("ux.camera-is-not-an-undo-step", s.UndoDepth == depth && s.Version == version && s.CanRedo == redo, "depth " + depth + " -> " + s.UndoDepth + " version " + version + " -> " + s.Version);
		// An edit, then camera moves, then Ctrl+Z: the edit goes, the camera stays.
		EditTarget edge = EditOps.InteriorEdges(s.Draft).FirstOrDefault(e => Editing.EdgeType(s.Draft, e.A, e.B) == Editing.Passage);
		if (!edge.IsNone && EditMode.ApplyAt(edge))
		{
			yield return MouseAt(centre, scroll: 120f);
			yield return MouseAt(centre);
			yield return Wait(0.8f);
			Vector3 pose = cam.LastPosition;
			float height = cam.EditHeight;
			yield return CtrlZ();
			yield return Wait(0.8f);
			SelfTest.Check("ux.undo-reverts-edit-not-camera", Editing.EdgeType(s.Draft, edge.A, edge.B) == Editing.Passage && (cam.LastPosition - pose).magnitude < 0.02f && cam.EditHeight == height, "camera moved " + (cam.LastPosition - pose).magnitude.ToString("0.000") + " height " + height.ToString("0.00") + " -> " + cam.EditHeight.ToString("0.00"));
		}
		else
		{
			SelfTest.Check("ux.undo-reverts-edit-not-camera", ok: false, "no open interior edge to edit");
		}
		cam.EditHeight = 1f;
		cam.EditPan = Vector3.zero;
		yield return Wait(0.8f);
	}

	/// <summary>
	/// Cards Manager (F7) open over the editor: a real Ctrl+Z belongs to that window and must not also
	/// undo an editor step. After the window closed (and its 2-frame input latch ran out) Ctrl+Z works again.
	/// Skipped when the Cards Manager mod is not installed.
	/// </summary>
	private static IEnumerator ForeignWindowKeys(EditSession s)
	{
		Type modal = AppDomain.CurrentDomain.GetAssemblies().Select(a =>
		{
			try
			{
				return a.GetType("PlateUpQoL.Cards.CardsModal", throwOnError: false);
			}
			catch
			{
				return null;
			}
		}).FirstOrDefault(t => t != null);
		const System.Reflection.BindingFlags flags = System.Reflection.BindingFlags.Static | System.Reflection.BindingFlags.Public | System.Reflection.BindingFlags.NonPublic;
		System.Reflection.MethodInfo open = modal?.GetMethod("Open", flags, null, new Type[1] { typeof(string) }, null);
		System.Reflection.MethodInfo close = modal?.GetMethod("Close", flags, null, Type.EmptyTypes, null);
		System.Reflection.PropertyInfo isOpen = modal?.GetProperty("IsOpen", flags);
		if (open == null || close == null || isOpen == null)
		{
			SelfTest.Line("SKIP ux.ctrl-z-ignored-while-cards-window-open — Cards Manager not installed (modal=" + (modal != null) + ")");
			yield break;
		}
		EditTarget edge = EditOps.InteriorEdges(s.Draft).FirstOrDefault(e => Editing.EdgeType(s.Draft, e.A, e.B) == Editing.Passage);
		EditMode.SelectTool(EditTools.Find("wall"));
		if (edge.IsNone || !EditMode.ApplyAt(edge))
		{
			SelfTest.Check("ux.ctrl-z-ignored-while-cards-window-open", ok: false, "no open interior edge to edit");
			yield break;
		}
		int depth = s.UndoDepth;
		bool opened = false;
		try
		{
			open.Invoke(null, new object[1]);
			opened = true;
		}
		catch (Exception ex)
		{
			SelfTest.Line("INFO opening the cards window failed: " + (ex.InnerException ?? ex).Message);
		}
		yield return Wait(0.5f);
		bool windowOpen = opened && (bool)isOpen.GetValue(null, null);
		bool blocked = UiBlockers.ForeignUiOpen();
		yield return SelfTest.Shot("23a-editor-cards-window-open");
		yield return CtrlZ();
		yield return Wait(0.3f);
		bool kept = Editing.EdgeType(s.Draft, edge.A, edge.B) == Editing.Solid && s.UndoDepth == depth && EditMode.IsActive;
		SelfTest.Check("ux.ctrl-z-ignored-while-cards-window-open", windowOpen && blocked && kept, "open=" + windowOpen + " foreignUi=" + blocked + " depth " + depth + " -> " + s.UndoDepth + " edge=" + Editing.EdgeType(s.Draft, edge.A, edge.B) + " editor=" + EditMode.IsActive);
		try
		{
			close.Invoke(null, null);
		}
		catch (Exception ex)
		{
			SelfTest.Line("INFO closing the cards window failed: " + (ex.InnerException ?? ex).Message);
		}
		yield return Wait(0.5f);
		SelfTest.Check("ux.cards-window-closed-editor-still-open", !(bool)isOpen.GetValue(null, null) && !UiBlockers.ForeignUiOpen() && EditMode.IsActive, "open=" + isOpen.GetValue(null, null) + " foreignUi=" + UiBlockers.ForeignUiOpen() + " editor=" + EditMode.IsActive);
		yield return CtrlZ();
		yield return Wait(0.3f);
		SelfTest.Check("ux.ctrl-z-works-after-cards-window-closed", Editing.EdgeType(s.Draft, edge.A, edge.B) == Editing.Passage && s.UndoDepth == depth - 1, "depth " + depth + " -> " + s.UndoDepth + " edge=" + Editing.EdgeType(s.Draft, edge.A, edge.B));
		if (Editing.EdgeType(s.Draft, edge.A, edge.B) != Editing.Passage)
		{
			EditMode.Undo();
		}
	}

	/// <summary>1 + 9: the largest lot fits the top-down view without the black cut-off; undoing the resize keeps the camera.</summary>
	private static IEnumerator MaxLot(LayoutView view, EditSession s, PointerCamera cam)
	{
		Lot lot = EditMode.DraftLot;
		string why = EditMode.Resize(Shape.MaxSize, Shape.MaxSize);
		if (why != null)
		{
			SelfTest.Line("INFO max size refused (" + why + "), trying +8");
			why = EditMode.Resize(Math.Min(Shape.MaxSize, lot.Width + 8), Math.Min(Shape.MaxSize, lot.Height + 8));
		}
		SelfTest.Check("ux.max-lot-resized", why == null, "lot " + lot + " -> " + EditMode.DraftLot + " " + why);
		if (why != null)
		{
			yield break;
		}
		yield return Wait(2.5f);
		SelfTest.Check("fog.editor-max-lot-clear-of-panels", FramingSelfTest.CheckLive(out string frame), "lot=" + EditFraming.FramedLot() + " " + frame);
		SelfTest.Check("fog.editor-far-plane-covers-lot", FarCovers(Camera.main, EditFraming.FramePoints(), out string far), far);
		List<Vector3> back = BackPoints(view, EditFraming.FramedLot());
		SelfTest.Check("fog.editor-max-lot-back-rendered", SampleVisible(back, out string pixels), pixels);
		yield return SelfTest.Shot("23-max-lot-top-down");
		Vector3 pose = cam.LastPosition;
		yield return CtrlZ();
		yield return Wait(1.2f);
		SelfTest.Check("ux.undo-resize-keeps-camera", EditMode.DraftLot == lot && (cam.LastPosition - pose).magnitude < 0.02f, "lot=" + EditMode.DraftLot + " camera moved " + (cam.LastPosition - pose).magnitude.ToString("0.000"));
	}

	/// <summary>7 + 1: after leaving the editor nothing of it is left and the gameplay camera never cuts the lot off.</summary>
	public static IEnumerator NormalMode()
	{
		SelfTest.Line("PHASE normal play after the editor");
		PointerCamera cam = PointerCamera.Instance;
		yield return Wait(2.5f);
		List<string> leftovers = new List<string>();
		foreach (Renderer r in UnityEngine.Object.FindObjectsOfType<Renderer>())
		{
			if (r == null || !r.enabled || !r.gameObject.activeInHierarchy)
			{
				continue;
			}
			Transform t = r.transform;
			while (t.parent != null)
			{
				t = t.parent;
			}
			bool overlayMaterial = r.sharedMaterials.Any(m => m != null && m.name.StartsWith("FreeBuild overlay", StringComparison.Ordinal));
			if (t.name.StartsWith("FreeBuild", StringComparison.Ordinal) || overlayMaterial)
			{
				leftovers.Add(t.name + "/" + r.name);
			}
		}
		SelfTest.Check("normal.no-editor-objects-left", leftovers.Count == 0 && RendererHider.HiddenCount == 0, "renderers=" + string.Join(", ", leftovers.Take(6)) + " hidden=" + RendererHider.HiddenCount);
		// p3: no translucent object that was not in the scene before the editor was first opened
		// (the layout is back to the night's original here, so walls / doors are the same objects).
		List<string> added = TransparentSignature().Where(e => !SeenBefore(e)).ToList();
		SelfTest.Check("normal.no-new-translucent-objects", SceneBefore != null && added.Count == 0, "snapshot=" + (SceneBefore?.Count.ToString() ?? "none") + " new=" + string.Join(", ", added.Take(6)));
		SelfTest.Line("INFO translucent renderers near the entrance (vanilla, present before the editor): " + string.Join(", ", NearEntrance(SceneBefore).Take(6)));
		if (cam != null)
		{
			float angle = Quaternion.Angle(Camera.main.transform.rotation, cam.GameRotation);
			SelfTest.Check("normal.gameplay-camera-orientation", cam.EditBlend == 0f && angle < 0.5f, "blend=" + cam.EditBlend.ToString("0.000") + " angle=" + angle.ToString("0.00"));
			yield return NormalFog("fog.normal", cam, "24");
		}
	}

	/// <summary>Translucent scene renderers before the editor was first opened (path @ position).</summary>
	private static HashSet<string> SceneBefore;

	/// <summary>
	/// Same renderer path at (almost) the same place before the editor: a vanilla door that settled a
	/// few centimetres on its hinge (-6.6 -> -6.5 after rounding) is not a new object.
	/// </summary>
	private static bool SeenBefore(string entry)
	{
		if (SceneBefore == null || SceneBefore.Contains(entry))
		{
			return SceneBefore != null;
		}
		int at = entry.LastIndexOf('@');
		Vector3? p = ParsePosition(entry.Substring(at + 1));
		string path = entry.Substring(0, at);
		foreach (string b in SceneBefore)
		{
			int bat = b.LastIndexOf('@');
			if (bat != at || !b.StartsWith(path, StringComparison.Ordinal))
			{
				continue;
			}
			Vector3? q = ParsePosition(b.Substring(bat + 1));
			if (p.HasValue && q.HasValue && (p.Value - q.Value).magnitude <= 0.25f)
			{
				return true;
			}
		}
		return false;
	}

	private static Vector3? ParsePosition(string text)
	{
		string[] parts = text.Split(',');
		if (parts.Length != 3 || !float.TryParse(parts[0], System.Globalization.NumberStyles.Float, System.Globalization.CultureInfo.InvariantCulture, out float x) || !float.TryParse(parts[1], System.Globalization.NumberStyles.Float, System.Globalization.CultureInfo.InvariantCulture, out float y) || !float.TryParse(parts[2], System.Globalization.NumberStyles.Float, System.Globalization.CultureInfo.InvariantCulture, out float z))
		{
			return null;
		}
		return new Vector3(x, y, z);
	}

	/// <summary>Records the translucent renderers of the scene (call before the editor opens the first time).</summary>
	public static void SnapshotScene()
	{
		SceneBefore = TransparentSignature();
		SelfTest.Line("INFO translucent renderers before the editor: " + SceneBefore.Count);
	}

	/// <summary>Enabled mesh renderers with a transparent material (render queue >= 3000), players excluded.</summary>
	private static HashSet<string> TransparentSignature()
	{
		HashSet<string> set = new HashSet<string>();
		foreach (Renderer r in UnityEngine.Object.FindObjectsOfType<Renderer>())
		{
			if (r == null || !r.enabled || !r.gameObject.activeInHierarchy || !(r is MeshRenderer || r is SkinnedMeshRenderer) || r.GetComponentInParent<PlayerView>() != null)
			{
				continue;
			}
			if (!r.sharedMaterials.Any(m => m != null && m.renderQueue >= 3000) || IsWorldUi(r.transform))
			{
				continue;
			}
			Vector3 p = r.bounds.center;
			// Other mods' offscreen render rigs (e.g. the Cards Manager's picture card at y = -4000) are not in the play area.
			if (p.y < -100f)
			{
				continue;
			}
			set.Add(Path(r.transform) + "@" + p.x.ToString("0.0", System.Globalization.CultureInfo.InvariantCulture) + "," + p.y.ToString("0.0", System.Globalization.CultureInfo.InvariantCulture) + "," + p.z.ToString("0.0", System.Globalization.CultureInfo.InvariantCulture));
		}
		return set;
	}

	private static IEnumerable<string> NearEntrance(HashSet<string> set)
	{
		if (set == null || ConstructionSystem.Current == null)
		{
			return Enumerable.Empty<string>();
		}
		Vector3? door = ConstructionSystem.Current.FrontDoorMarker();
		if (!door.HasValue)
		{
			return Enumerable.Empty<string>();
		}
		return set.Where(s =>
		{
			string[] xyz = s.Substring(s.LastIndexOf('@') + 1).Split(',');
			return xyz.Length == 3 && float.TryParse(xyz[0], System.Globalization.NumberStyles.Float, System.Globalization.CultureInfo.InvariantCulture, out float x) && float.TryParse(xyz[2], System.Globalization.NumberStyles.Float, System.Globalization.CultureInfo.InvariantCulture, out float z) && Mathf.Abs(x - door.Value.x) < 2.5f && Mathf.Abs(z - door.Value.z) < 2.5f;
		});
	}

	/// <summary>
	/// Vanilla world-space info panels (appliance / table-set indicators, name and price texts) that
	/// appear and disappear with the chef's position; they are not part of the building.
	/// </summary>
	private static bool IsWorldUi(Transform t)
	{
		for (; t != null; t = t.parent)
		{
			if (t.name.IndexOf("Indicator", StringComparison.Ordinal) >= 0 || t.name == "UI Container")
			{
				return true;
			}
		}
		return false;
	}

	private static string Path(Transform t)
	{
		string s = t.name;
		for (int i = 0; i < 3 && t.parent != null; i++)
		{
			t = t.parent;
			s = t.name + "/" + s;
		}
		return s;
	}

	/// <summary>
	/// Normal play (editor closed), current applied lot: at zoom 1 / building-centred the game's own
	/// camera stays live (no takeover) and its far plane covers the lot and the floor in view; at max
	/// zoom the far plane still covers it and the back of the lot is drawn (no black cut-off).
	/// </summary>
	public static IEnumerator NormalFog(string prefix, PointerCamera cam, string shot)
	{
		CentreSetting centred = Options.PointerOptions.GetCentre(CameraMode.Normal);
		float zoom = cam.ZoomTarget;
		Options.PointerOptions.TestZoom = true;
		LayoutView view = LayoutViews.FindRestaurant();
		Lot lot = BuildingInfo.Lot;
		List<Vector3> corners = new List<Vector3>();
		if (view != null && !lot.IsEmpty)
		{
			Transform tr = view.transform;
			foreach (float h in new[] { 0f, 2.5f })
			{
				corners.Add(tr.TransformPoint(new Vector3(lot.MinX - 0.5f, h, lot.MaxY + 0.5f)));
				corners.Add(tr.TransformPoint(new Vector3(lot.MaxX + 0.5f, h, lot.MaxY + 0.5f)));
				corners.Add(tr.TransformPoint(new Vector3(lot.MinX - 0.5f, h, lot.MinY - 0.5f)));
				corners.Add(tr.TransformPoint(new Vector3(lot.MaxX + 0.5f, h, lot.MinY - 0.5f)));
			}
		}
		Lot indoor = BuildingInfo.Indoor;
		List<Vector3> building = new List<Vector3>();
		if (view != null && !indoor.IsEmpty)
		{
			Transform tr = view.transform;
			foreach (float h in new[] { 0f, 2.5f })
			{
				building.Add(tr.TransformPoint(new Vector3(indoor.MinX - 0.5f, h, indoor.MaxY + 0.5f)));
				building.Add(tr.TransformPoint(new Vector3(indoor.MaxX + 0.5f, h, indoor.MaxY + 0.5f)));
				building.Add(tr.TransformPoint(new Vector3(indoor.MinX - 0.5f, h, indoor.MinY - 0.5f)));
				building.Add(tr.TransformPoint(new Vector3(indoor.MaxX + 0.5f, h, indoor.MinY - 0.5f)));
			}
		}
		bool bigLot = prefix.Contains("max-lot");
		SelfTest.Line("INFO " + prefix + " lot=" + lot + " indoor=" + indoor);
		cam.PlayerCentred = false;
		cam.SetZoomTarget(1f);
		yield return Wait(2.5f);
		string live = "own camera live=" + cam.OwnCameraLive + " lot fit=" + cam.LotFitActive + " game far extended=" + cam.GameFarExtended + " vanilla far=" + cam.VanillaFar.ToString("0.0");
		if (bigLot)
		{
			// The vanilla framing cannot back off far enough for a 30 x 30 lot (the front of the building
			// dropped off the bottom of the screen): same orientation and lens, framed on the building.
			SelfTest.Check(prefix + "-zoom1-fitted-because-vanilla-cuts-building", cam.LotFitActive && cam.OwnCameraLive, live);
			SelfTest.Check(prefix + "-zoom1-building-in-view-clear-of-hud", OnScreen(Camera.main, building, out string seenB, 0.04f, 0.96f, 0.10f, 0.88f), seenB);
		}
		else
		{
			SelfTest.Check(prefix + "-zoom1-game-camera-not-taken-over", !cam.OwnCameraLive && !cam.LotFitActive, live);
			SelfTest.Check(prefix + "-zoom1-whole-lot-in-view", OnScreen(Camera.main, corners, out string seen1), seen1);
		}
		SelfTest.Check(prefix + "-zoom1-far-plane", FarCovers(Camera.main, corners, out string far1), far1 + " vanilla far=" + cam.VanillaFar.ToString("0.0"));
		string pixels1 = "no view";
		bool rendered1 = view != null && SampleVisible(BackPoints(view, lot), out pixels1, skipOffScreen: true);
		SelfTest.Check(prefix + "-zoom1-back-rendered", rendered1, pixels1);
		yield return SelfTest.Shot(shot + "-" + prefix.Replace('.', '-') + "-zoom1");
		cam.SetZoomTarget(PointerMath.MaxZoom);
		yield return Wait(2.5f);
		SelfTest.Check(prefix + "-max-zoom-far-plane", FarCovers(Camera.main, corners, out string far), far + " vanilla far=" + cam.VanillaFar.ToString("0.0"));
		SelfTest.Check(prefix + (bigLot ? "-max-zoom-building-in-view" : "-max-zoom-whole-lot-in-view"), OnScreen(Camera.main, bigLot ? building : corners, out string seen), seen);
		string pixels = "no view";
		bool rendered = view != null && SampleVisible(BackPoints(view, lot), out pixels, skipOffScreen: true);
		SelfTest.Check(prefix + "-max-zoom-back-rendered", rendered, pixels);
		yield return SelfTest.Shot(shot + "-" + prefix.Replace('.', '-') + "-max-zoom");
		cam.SetZoomTarget(zoom);
		Options.PointerOptions.SetCentre(CameraMode.Normal, centred);
		Options.PointerOptions.TestZoom = null;
		yield return Wait(2f);
	}

	/// <summary>Floor points one tile inside the two back corners of a lot (farthest from the street).</summary>
	private static List<Vector3> BackPoints(LayoutView view, Lot lot)
	{
		List<Vector3> pts = new List<Vector3>();
		if (view == null || lot.IsEmpty)
		{
			return pts;
		}
		Transform t = view.transform;
		pts.Add(t.TransformPoint(new Vector3(lot.MinX + 1f, 0f, lot.MaxY - 1f)));
		pts.Add(t.TransformPoint(new Vector3(lot.MaxX - 1f, 0f, lot.MaxY - 1f)));
		pts.Add(t.TransformPoint(new Vector3((lot.MinX + lot.MaxX) * 0.5f, 0f, lot.MaxY - 0.5f)));
		return pts;
	}

	/// <summary>Every lot corner (floor and wall top) projects inside the screen.</summary>
	private static bool OnScreen(Camera c, List<Vector3> pts, out string detail, float x0 = -0.005f, float x1 = 1.005f, float y0 = -0.005f, float y1 = 1.005f)
	{
		if (c == null || pts.Count == 0)
		{
			detail = "no camera / points";
			return false;
		}
		bool ok = true;
		List<string> parts = new List<string>();
		foreach (Vector3 p in pts)
		{
			Vector3 v = c.WorldToViewportPoint(p);
			bool inside = v.z > 0f && v.x >= x0 && v.x <= x1 && v.y >= y0 && v.y <= y1;
			ok &= inside;
			if (!inside || parts.Count < 4)
			{
				parts.Add((inside ? "" : "OUT ") + "(" + v.x.ToString("0.00") + "," + v.y.ToString("0.00") + ")");
			}
		}
		detail = "viewport " + string.Join(" ", parts);
		return ok;
	}

	/// <summary>Every point (and every floor point in view) lies in front of the camera's far plane.</summary>
	private static bool FarCovers(Camera c, List<Vector3> pts, out string detail)
	{
		if (c == null || pts.Count == 0)
		{
			detail = "no camera / points";
			return false;
		}
		Vector3 f = c.transform.forward;
		float depth = pts.Max(p => Vector3.Dot(p - c.transform.position, f));
		float floor = PointerMath.FrustumFloorDepth(c.transform.position.y, f.y, c.transform.right.y, c.transform.up.y, c.fieldOfView, c.aspect, 0f, 300f);
		detail = "far=" + c.farClipPlane.ToString("0.0") + " farthest lot point=" + depth.ToString("0.0") + " farthest floor in view=" + floor.ToString("0.0");
		return depth < c.farClipPlane && floor < c.farClipPlane;
	}

	/// <summary>
	/// Renders the main camera offscreen and checks the pixels at the points are scene, not the clear
	/// colour. A point that shows the clear colour is rendered again with a huge far plane: if it is
	/// still empty, the setting simply has no ground there (some settings end before the back of a
	/// 30×30 lot) - that is not a far-plane cut and counts as fine ("no scenery").
	/// </summary>
	private static bool SampleVisible(List<Vector3> pts, out string detail, bool skipOffScreen = false)
	{
		Camera cam = Camera.main;
		detail = "";
		if (cam == null || pts.Count == 0)
		{
			detail = "no camera / points";
			return false;
		}
		int w = Mathf.Max(640, Screen.width);
		int h = Mathf.Max(360, Screen.height);
		Texture2D tex = null;
		Texture2D far = null;
		try
		{
			tex = RenderMain(cam, w, h, null);
			Color bg = cam.backgroundColor;
			bool ok = true;
			int sampled = 0;
			List<string> parts = new List<string>();
			foreach (Vector3 p in pts)
			{
				Vector3 sp = cam.WorldToScreenPoint(p);
				int x = Mathf.RoundToInt(sp.x * w / Mathf.Max(1, cam.pixelWidth));
				int y = Mathf.RoundToInt(sp.y * h / Mathf.Max(1, cam.pixelHeight));
				if (sp.z <= 0f || x < 2 || y < 2 || x >= w - 2 || y >= h - 2)
				{
					parts.Add("off-screen");
					ok &= skipOffScreen;
					continue;
				}
				sampled++;
				Color c = Average(tex, x, y);
				bool visible = Visible(c, bg);
				string note = "";
				if (!visible)
				{
					far = far ?? RenderMain(cam, w, h, 5000f);
					Color cf = Average(far, x, y);
					if (!Visible(cf, bg))
					{
						visible = true;
						note = " no-scenery";
					}
					else
					{
						note = " CUT (far=5000 rgb=" + cf.r.ToString("0.00") + "/" + cf.g.ToString("0.00") + "/" + cf.b.ToString("0.00") + ")";
					}
				}
				ok &= visible;
				parts.Add("(" + x + "," + y + ") rgb=" + c.r.ToString("0.00") + "/" + c.g.ToString("0.00") + "/" + c.b.ToString("0.00") + note);
			}
			if (sampled == 0 && skipOffScreen)
			{
				parts.Add("(all off-screen: far plane check covers them)");
			}
			detail = "clear=" + bg.r.ToString("0.00") + "/" + bg.g.ToString("0.00") + "/" + bg.b.ToString("0.00") + " " + string.Join(" ", parts);
			return ok;
		}
		catch (Exception ex)
		{
			detail = "render failed: " + ex.Message;
			return false;
		}
		finally
		{
			if (tex != null)
			{
				UnityEngine.Object.Destroy(tex);
			}
			if (far != null)
			{
				UnityEngine.Object.Destroy(far);
			}
		}
	}

	private static bool Visible(Color c, Color bg)
	{
		float diff = Mathf.Max(Mathf.Abs(c.r - bg.r), Mathf.Max(Mathf.Abs(c.g - bg.g), Mathf.Abs(c.b - bg.b)));
		return diff > 0.1f && Mathf.Max(c.r, Mathf.Max(c.g, c.b)) > 0.15f;
	}

	private static Color Average(Texture2D tex, int x, int y)
	{
		Color sum = Color.clear;
		for (int dx = -2; dx <= 2; dx++)
		{
			for (int dy = -2; dy <= 2; dy++)
			{
				sum += tex.GetPixel(x + dx, y + dy);
			}
		}
		return sum / 25f;
	}

	/// <summary>One offscreen frame of <paramref name="cam"/> (optionally with another far plane, restored after).</summary>
	private static Texture2D RenderMain(Camera cam, int w, int h, float? farClip)
	{
		RenderTexture rt = RenderTexture.GetTemporary(w, h, 24, RenderTextureFormat.ARGB32);
		RenderTexture previous = cam.targetTexture;
		float far = cam.farClipPlane;
		try
		{
			if (farClip.HasValue)
			{
				cam.farClipPlane = farClip.Value;
			}
			cam.targetTexture = rt;
			cam.Render();
			RenderTexture.active = rt;
			Texture2D tex = new Texture2D(w, h, TextureFormat.RGB24, mipChain: false);
			tex.ReadPixels(new Rect(0f, 0f, w, h), 0, 0);
			tex.Apply();
			return tex;
		}
		finally
		{
			cam.farClipPlane = far;
			cam.targetTexture = previous;
			RenderTexture.active = null;
			RenderTexture.ReleaseTemporary(rt);
		}
	}
}
