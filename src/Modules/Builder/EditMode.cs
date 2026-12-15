using System;
using System.Collections.Generic;
using System.Linq;
using HarmonyLib;
using Kitchen;
using Kitchen.Layouts;
using UnityEngine;
using PlateUpQoL.Core.L10n;

namespace PlateUpQoL.Builder;

/// <summary>
/// In-map edit mode (F8). Owns the edit session, the map layers and the HUD, handles picking,
/// painting and shortcuts, and talks to the host through <see cref="FreeBuildService"/>.
/// Everything here is local until Apply / Undo all.
/// </summary>
public static class EditMode
{
	private static int Frame = -1;

	private static bool Stroking;

	private static int LayersVersion = -1;

	private static DraftMode LayersDraft = (DraftMode)(-1);

	private static bool LayersRooms;

	private static LayoutBuilder LayersBuilder;

	private static QolLang? LayersLanguage;

	private static LayoutBlueprint SeenBlueprint;

	private static float LastBaselineCheck;

	private static bool HoverDirty;

	private static string TooltipText = "";

	private static MapOverlay Overlay;

	private static readonly FurnitureLayer FurnitureLayer = new FurnitureLayer();

	private static readonly DraftLayer DraftLayer = new DraftLayer();

	private static bool Logged;

	private static readonly HashSet<LayoutPosition> OccupiedTiles = new HashSet<LayoutPosition>();

	private static float LastOccupancyScan = -100f;

	private static List<LayoutPosition> HoverArea = new List<LayoutPosition>();

	/// <summary>True while the in-map editor is open. Other features (camera zoom etc.) should ignore input then.</summary>
	public static bool IsActive { get; private set; }

	/// <summary>True when the editor (or its HUD) owns the mouse, including the scroll wheel.</summary>
	public static bool CapturesMouse => IsActive || EditHud.PointerOverUi(EditInput.MousePosition);

	/// <summary>The open non-layout document (WP14: the sushi belt), or null while the layout is edited / the editor is closed.</summary>
	public static IEditDocument Document { get; private set; }

	/// <summary>The document the next <see cref="Enter"/> opens (set by <see cref="RequestEnter(IEditDocument)"/>).</summary>
	private static IEditDocument _pendingDocument;

	public static EditSession Session { get; private set; }

	public static LayoutView View { get; private set; }

	public static EditTool Tool { get; private set; } = EditTools.All[0];

	/// <summary>Editor layers: F1 → Builder → Layout editor (were PlayerPrefs FreeBuild.Layer.*), read live.</summary>
	public static FurnitureMode Furniture => (FurnitureMode)(global::PlateUpQoL.Core.Settings.Registry.BuilderSettings.LayerFurniture?.Index ?? 1);

	public static bool ShowRooms => global::PlateUpQoL.Core.Settings.Registry.BuilderSettings.LayerRooms?.Value ?? true;

	public static DraftMode DraftView => (DraftMode)(global::PlateUpQoL.Core.Settings.Registry.BuilderSettings.LayerDraft?.Index ?? 1);

	public static EditTarget Hover { get; private set; }

	public static CheckResult HoverResult { get; private set; }

	public static string HoverReason { get; private set; }

	public static bool AwaitingReply { get; private set; }

	public static int RoomCount => Overlay?.RoomCount ?? 0;

	public static MapOverlay MapOverlay => Overlay;

	public static FurnitureLayer FurnitureLayerState => FurnitureLayer;

	public static DraftLayer DraftLayerState => DraftLayer;

	/// <summary>Result of the last Apply / Undo all reply (null while none).</summary>
	public static NetMessage LastReply { get; private set; }

	private static int ProblemVersion = -1;

	private static string Problem;

	/// <summary>Localised reason why the draft cannot be applied (e.g. a room cut off from the entrance), or null.</summary>
	public static string DraftProblem
	{
		get
		{
			if (Session == null)
			{
				return null;
			}
			if (ProblemVersion != Session.Version)
			{
				ProblemVersion = Session.Version;
				try
				{
					Editing.Validate(Session.Draft);
					string shape = Shape.ValidateChange(Session.Baseline, Session.Draft);
					Problem = (shape != null) ? Shape.Explain(shape) : null;
				}
				catch (Exception ex)
				{
					Problem = UiText.Message(ex.Message);
				}
			}
			return Problem;
		}
	}

	public static bool CanApply
	{
		get
		{
			if (!IsActive || Session == null || AwaitingReply || !FreeBuildService.HostReady || FreeBuildService.State.Busy)
			{
				return false;
			}
			if (Session.Changes() == 0 || DraftProblem != null)
			{
				return false;
			}
			HostState h = FreeBuildService.State;
			int quote = Session.Quote();
			return !h.Costs || quote == 0 || h.Balance < 0 || h.Balance >= quote;
		}
	}

	/// <summary>Called every frame (Harmony postfixes on player/menu view updates).</summary>
	public static void Tick()
	{
		if (Frame == Time.frameCount)
		{
			return;
		}
		Frame = Time.frameCount;
		try
		{
			if (!Logged)
			{
				Logged = true;
				Debug.Log("[FreeBuild] Edit mode tick alive");
			}
			NetChannel.Tick();
			BuildingInfo.Poll();
			EditHud.Ensure();
			InputBlocker.Ensure();
			try
			{
				Crane.CraneClient.Tick();
			}
			catch (Exception ex)
			{
				Debug.LogError("[FreeBuild] Build mode tick error: " + ex);
			}
			// F8 itself is read by Core (QolExclusiveWindows -> HotkeyEnter / Exit): one window at a time, F8 again leaves.
			if (!IsActive)
			{
				return;
			}
			if (View == null || !View.gameObject.activeInHierarchy || View.Builder == null)
			{
				View = LayoutViews.FindRestaurant();
				if (View == null)
				{
					Exit("msg.ended");
					return;
				}
			}
			if (!FreeBuildService.HostReady)
			{
				Exit("msg.ended");
				return;
			}
			SyncBaseline(force: false);
			ScanOccupancy(force: false);
			if (Document != null)
			{
				// WP14 document mode: the document owns keys, mouse and its panel; the map layers still follow the layout.
				try
				{
					Document.Tick();
				}
				catch (Exception ex)
				{
					Debug.LogError("[FreeBuild] Edit document " + Document?.Id + " error: " + ex);
				}
				if (!IsActive)
				{
					return;
				}
				UpdateLayers();
				return;
			}
			HandleKeys();
			if (!IsActive)
			{
				return;
			}
			HandleMouse();
			UpdateLayers();
			EditHud.Refresh();
		}
		catch (Exception ex)
		{
			Debug.LogError("[FreeBuild] Edit mode error: " + ex);
		}
	}

	/// <summary>The editor ticks (the player / menu views update: HQ or restaurant), so F8 may act.</summary>
	public static bool Ticking => Frame >= 0 && Time.frameCount - Frame <= 5;

	/// <summary>F8 (QolExclusiveWindows, after the other F-key windows closed): enter unless another UI still owns the keyboard / mouse.</summary>
	public static void HotkeyEnter()
	{
		if (IsActive)
		{
			return;
		}
		if (CameraControl.UiBlockers.OtherUiOpen())
		{
			// A text field, the pause menu or another mod's window owns the keyboard/mouse.
			EditHud.Toast(UiText.Get("msg.closeMenus"), error: true);
			return;
		}
		RequestEnter();
	}

	private const float EnterPendingTimeout = 10f;

	private static int _enterSeq;

	private static int _enterPending;

	private static float _enterPendingUntil;

	/// <summary>
	/// An F8 enter waits for the host's state (client with stale state). It counts as the open window of the exclusive set,
	/// so F8 again or another F-key window cancels it instead of the late reply taking over.
	/// </summary>
	public static bool EnterPending => _enterPending != 0 && Time.unscaledTime < _enterPendingUntil;

	/// <summary>Drops a pending enter: its state reply no longer opens the editor.</summary>
	public static void CancelEnter()
	{
		_enterPending = 0;
	}

	/// <summary>F8 window close (QolExclusiveWindows): leaves the editor, or cancels an enter still waiting for the host.</summary>
	public static void HotkeyClose()
	{
		if (IsActive)
		{
			Exit(null);
		}
		_enterPending = 0;
	}

	/// <summary>Tries to enter edit mode. Shows a message when building is not possible.</summary>
	public static void RequestEnter()
	{
		RequestEnter(null);
	}

	/// <summary>
	/// Tries to enter edit mode on <paramref name="document"/> (null = the restaurant layout, as F8). Same rules and messages as F8
	/// (night only, host state needed); the document's <see cref="IEditDocument.Enter"/> runs once the editor is open.
	/// </summary>
	public static void RequestEnter(IEditDocument document)
	{
		if (IsActive)
		{
			return;
		}
		_pendingDocument = document;
		if (!NetChannel.Connected)
		{
			bool client = Session_IsClient();
			EditHud.Toast(UiText.Get(client ? "msg.noChannel" : "msg.dayOnly"), error: true);
			return;
		}
		if (FreeBuildService.HostReady && LayoutViews.FindRestaurant() != null)
		{
			Enter();
			return;
		}
		int token = ++_enterSeq;
		_enterPending = token;
		_enterPendingUntil = Time.unscaledTime + EnterPendingTimeout;
		FreeBuildService.RequestState(delegate
		{
			if (_enterPending != token)
			{
				// Cancelled (F8 again, or another F-key window opened while the host's state was on its way).
				return;
			}
			_enterPending = 0;
			if (FreeBuildService.HostReady && LayoutViews.FindRestaurant() != null)
			{
				Enter();
			}
			else
			{
				EditHud.Toast(UiText.Get("msg.dayOnly"), error: true);
			}
		});
	}

	private static bool Session_IsClient()
	{
		return Kitchen.Session.NetworkedPlayState == Platforms.NetworkedPlayState.Client;
	}

	private static void Enter()
	{
		if (IsActive)
		{
			return;
		}
		View = LayoutViews.FindRestaurant();
		if (View == null)
		{
			return;
		}
		// The state reply can arrive after another F-key window opened: the editor is the one window now.
		global::PlateUpQoL.Core.UI.QolExclusiveWindows.Activating("editor");
		LayoutBlueprint bp = View.Builder.Blueprint;
		if (Session == null)
		{
			Session = new EditSession(bp);
		}
		else if (Session.BaselineDigest != LayoutDigest.Of(bp))
		{
			Session.Rebase(bp);
		}
		SeenBlueprint = bp;
		Document = _pendingDocument;
		_pendingDocument = null;
		IsActive = true;
		EditContext.Occupied = IsOccupiedForTools;
		Buttons.Reset();
		ScanOccupancy(force: true);
		Stroking = false;
		Hover = EditTarget.None;
		var index = GeometryIndex.Build(View);
		Overlay = new MapOverlay(View, GeometryIndex.FloorTop(View, index));
		LayersVersion = -1;
		FurnitureLayer.Set(Furniture);
		EditHud.Ensure();
		// A document (WP14) draws its own panel: the layout tools / actions stay hidden.
		EditHud.SetEditVisible(visible: Document == null);
		FreeBuildService.RequestState();
		UpdateLayers();
		EditHud.Refresh(force: true);
		if (Document != null)
		{
			try
			{
				Document.Enter();
			}
			catch (Exception ex)
			{
				Debug.LogError("[FreeBuild] Edit document " + Document.Id + " enter failed: " + ex);
				Exit("msg.ended");
				return;
			}
		}
		Debug.Log("[FreeBuild] Edit mode entered; role=" + (NetChannel.IsAuthority ? "host" : "client") + (Document != null ? "; document=" + Document.Id : ""));
	}

	/// <summary>Leaves edit mode and restores every renderer/overlay. The draft is kept for next time.</summary>
	public static void Exit(string toastKey)
	{
		if (!IsActive)
		{
			return;
		}
		IsActive = false;
		IEditDocument document = Document;
		Document = null;
		_pendingDocument = null;
		if (document != null)
		{
			try
			{
				document.Exit();
			}
			catch (Exception ex)
			{
				Debug.LogError("[FreeBuild] Edit document " + document.Id + " exit failed: " + ex);
			}
		}
		Stroking = false;
		Gesture = null;
		GestureArea = null;
		Buttons.Reset();
		PinnedHover = null;
		Session?.EndStroke();
		EditContext.Occupied = null;
		Overlay?.Destroy();
		Overlay = null;
		FurnitureLayer.Clear();
		DraftLayer.Clear();
		EditHud.SetRoomLabels(null, visible: false);
		EditHud.SetEditVisible(visible: false);
		InputBlocker.NotifyClosed();
		LayersVersion = -1;
		LayersBuilder = null;
		if (toastKey != null)
		{
			EditHud.Toast(UiText.Get(toastKey), error: true);
		}
		Debug.Log("[FreeBuild] Edit mode left");
	}

	/// <summary>Follows the applied layout: rebases the draft whenever it changes.</summary>
	public static void SyncBaseline(bool force)
	{
		if (Session == null || View == null || View.Builder == null)
		{
			return;
		}
		LayoutBlueprint bp = View.Builder.Blueprint;
		if (!force && bp == SeenBlueprint && Time.unscaledTime - LastBaselineCheck < 1f)
		{
			return;
		}
		SeenBlueprint = bp;
		LastBaselineCheck = Time.unscaledTime;
		if (LayoutDigest.Of(bp) == Session.BaselineDigest)
		{
			return;
		}
		int kept = Session.Rebase(bp);
		if (kept > 0)
		{
			EditHud.Toast(UiText.Get("msg.rebased"));
		}
		Debug.Log("[FreeBuild] Applied layout changed; draft rebased, edits kept=" + kept);
	}

	private static bool Ctrl => EditInput.Ctrl;

	private static void HandleKeys()
	{
		// Another mod's window (F7 cards manager, F6 picker) or a text field is open over the editor:
		// its own Ctrl+Z / Ctrl+Y / Esc / digits must not also undo, close or switch tools here.
		if (CameraControl.UiBlockers.ForeignUiOpen())
		{
			return;
		}
		if (EditInput.KeyDown(KeyCode.Escape))
		{
			if (Stroking)
			{
				CancelStroke();
			}
			else
			{
				Exit(null);
			}
			return;
		}
		if (Ctrl && EditInput.KeyDown(KeyCode.Z))
		{
			Undo();
		}
		if (Ctrl && EditInput.KeyDown(KeyCode.Y))
		{
			Redo();
		}
		for (int i = 0; i < EditTools.All.Count && i < 9; i++)
		{
			if (EditInput.KeyDown(KeyCode.Alpha1 + i) || EditInput.KeyDown(KeyCode.Keypad1 + i))
			{
				SelectTool(EditTools.All[i]);
			}
		}
	}

	/// <summary>
	/// Esc during a drag: reverts only what this stroke painted. A stroke that changed nothing
	/// (invalid target, no change, bucket on a room of the same floor) leaves the history alone.
	/// </summary>
	public static bool CancelStroke()
	{
		bool hadGesture = Gesture != null;
		Stroking = false;
		Gesture = null;
		GestureArea = null;
		if (Session == null)
		{
			return false;
		}
		bool reverted = Session.CancelStroke();
		if (reverted || hadGesture)
		{
			HoverDirty = true;
			RefreshHover();
		}
		return reverted;
	}

	/// <summary>Mouse buttons of the gestures (right press while drawing = cancel).</summary>
	private static readonly DragButtons Buttons = new DragButtons();

	/// <summary>Number of gestures cancelled with the right button (self-test).</summary>
	public static int RightCancels { get; private set; }

	/// <summary>True while the buttons of a cancelled gesture are still held (both ignored until released).</summary>
	public static bool SwallowingButtons => Buttons.Swallowing;

	/// <summary>
	/// Right press while the left button draws: drops the open preview (wall line, rectangle or
	/// click target). Nothing is placed and nothing becomes an undo step; the draft is local until
	/// Apply, so nothing is sent to the host either.
	/// </summary>
	private static void CancelGesture()
	{
		bool removing = Gesture != null && Gesture.Removing;
		CancelStroke();
		RightCancels++;
		EditHud.Toast(UiText.Get(removing ? "msg.removeCancelled" : "msg.drawCancelled"));
	}

	/// <summary>Self-test: the mouse-down part of a stroke (starts the stroke and applies once).</summary>
	public static bool BeginStrokeAt(EditTarget target)
	{
		if (!IsActive || Session == null)
		{
			return false;
		}
		Stroking = true;
		Session.BeginStroke();
		return ApplyAt(target);
	}

	/// <summary>An open press-drag-release gesture (line / box / click), in layout space.</summary>
	private sealed class DragGesture
	{
		public DragKind Kind;

		public EditTarget Start;

		/// <summary>Tool the gesture previews: the selected tool, or the hidden remove tool for a right-button drag (WP09).</summary>
		public EditTool Tool;

		/// <summary>Opened by the right button of a wall tool (removes walls / doors / half walls).</summary>
		public bool Removing;

		public Vector2 Press;

		public Vector2 Current;

		public List<EditTarget> Last;
	}

	private static DragGesture Gesture;

	/// <summary>Targets the open drag would change (self-test / HUD), empty when none.</summary>
	public static IReadOnlyList<EditTarget> GestureTargets => (Gesture != null && Session?.StrokeTargets != null) ? Session.StrokeTargets : (IReadOnlyList<EditTarget>)Array.Empty<EditTarget>();

	public static bool Dragging => Stroking;

	/// <summary>Layout-space floor point (x, z) under a screen point (documents read the mouse with it too).</summary>
	public static bool GroundPoint(Vector2 screen, out Vector2 point)
	{
		point = default;
		Camera cam = Camera.main;
		if (cam == null || View == null || !EditPicker.Ground(cam, screen, View, out Vector3 local))
		{
			return false;
		}
		point = new Vector2(local.x, local.z);
		return true;
	}

	private static void HandleMouse()
	{
		Vector2 mouse = EditInput.MousePosition;
		// Clicks into another mod's window over the editor do not paint / revert under it.
		bool overUi = EditHud.PointerOverUi(mouse) || CameraControl.UiBlockers.ForeignUiOpen();
		EditTarget target = overUi ? EditTarget.None : EditPicker.Pick(Camera.main, mouse, View, Tool.Target, DraftView != DraftMode.Draft);
		bool open = Gesture != null;
		if (open)
		{
			// Holding the button: the preview follows the mouse (also over the HUD: last ground point).
			if (GroundPoint(mouse, out Vector2 now))
			{
				Gesture.Current = now;
			}
			UpdateGesture();
		}
		else
		{
			SetHover(PinnedHover ?? target);
		}
		// Right press while the left button draws cancels the gesture; both buttons are then ignored
		// until released (no placement on the left release, no revert from that right click).
		// WP09: with a wall tool the right button draws a remove line (hidden "passage" tool), symmetric to the left gesture.
		bool rightDraws = EditTools.RightDragRemoves(Tool);
		DragStep step = Buttons.Step(open, EditInput.MouseDown(0), EditInput.MouseHeld(0), EditInput.MouseDown(1), EditInput.MouseHeld(1), !overUi && !AwaitingReply, !overUi && !AwaitingReply && !Stroking, rightDraws);
		if ((step & DragStep.Cancel) != 0)
		{
			CancelGesture();
		}
		if ((step & DragStep.Start) != 0)
		{
			StartGesture(Hover, GroundPoint(mouse, out Vector2 press) ? press : Hover.Centre);
		}
		if ((step & DragStep.RightStart) != 0)
		{
			StartRemoveGesture(Hover, GroundPoint(mouse, out Vector2 rightPress) ? rightPress : Hover.Centre);
		}
		if ((step & DragStep.Finish) != 0)
		{
			FinishGesture();
		}
		if ((step & DragStep.RightFinish) != 0)
		{
			FinishGesture();
		}
		if ((step & DragStep.RightClick) != 0)
		{
			RevertUnder(mouse);
		}
		if (Stroking && Gesture == null && !EditInput.MouseHeld(0))
		{
			Stroking = false;
			Session.EndStroke();
		}
		Vector2 tip = mouse;
		if (PinnedHover.HasValue && !Hover.IsNone && Camera.main != null && View != null)
		{
			// Pinned (scripted) hover: put the tooltip next to the target, not the real cursor.
			Vector2 c = Hover.Centre;
			tip = Camera.main.WorldToScreenPoint(View.transform.TransformPoint(new Vector3(c.x, 0f, c.y)));
		}
		EditHud.SetTooltip((Hover.IsNone || string.IsNullOrEmpty(TooltipText)) ? null : TooltipText, tip);
	}

	/// <summary>Mouse down: opens the stroke and shows the first preview (the pressed edge / tile).</summary>
	public static void StartGesture(EditTarget pressed, Vector2 pressPoint)
	{
		OpenGesture(Tool, removing: false, pressed, pressPoint);
	}

	/// <summary>
	/// Right press with a wall tool (WP09, design §I1): opens a line gesture of the hidden remove tool ("passage"): walls, doors and
	/// half walls along the dragged line are removed on release, one undo step. A left press while it draws cancels it.
	/// </summary>
	public static bool StartRemoveGesture(EditTarget pressed, Vector2 pressPoint)
	{
		EditTool remove = EditTools.RemoveTool;
		if (remove == null || !EditTools.RightDragRemoves(Tool))
		{
			return false;
		}
		OpenGesture(remove, removing: true, pressed, pressPoint);
		RemoveGestures++;
		return Gesture != null;
	}

	/// <summary>Remove gestures opened with the right button (self-test).</summary>
	public static int RemoveGestures { get; private set; }

	/// <summary>The open gesture removes (right-button drag of a wall tool).</summary>
	public static bool RemovingGesture => Gesture != null && Gesture.Removing;

	private static void OpenGesture(EditTool tool, bool removing, EditTarget pressed, Vector2 pressPoint)
	{
		if (!IsActive || Session == null || tool == null)
		{
			return;
		}
		Stroking = true;
		Session.BeginStroke();
		Gesture = new DragGesture
		{
			Kind = tool.Gesture,
			Tool = tool,
			Removing = removing,
			Start = pressed,
			Press = pressPoint,
			Current = pressPoint
		};
		UpdateGesture();
	}

	/// <summary>Moves the open gesture to a layout point (self-test path; the mouse path sets it from the ground point).</summary>
	public static void MoveGesture(Vector2 point)
	{
		if (Gesture == null)
		{
			return;
		}
		Gesture.Current = point;
		UpdateGesture();
	}

	private static void UpdateGesture()
	{
		if (Gesture == null || Session == null)
		{
			return;
		}
		List<EditTarget> targets = EditGestures.Targets(Gesture.Kind, Gesture.Start, Gesture.Press, Gesture.Current);
		if (Gesture.Last != null && Gesture.Last.SequenceEqual(targets))
		{
			return;
		}
		Gesture.Last = targets;
		if (Session.PreviewStroke(Gesture.Tool ?? Tool, targets) && DraftView == DraftMode.Original)
		{
			SetDraftView(DraftMode.Compare);
		}
		// Hover shows the whole gesture: the line's last edge / the rectangle's tiles.
		EditTarget last = (targets.Count > 0) ? targets[targets.Count - 1] : EditTarget.None;
		if (Gesture.Kind == DragKind.Box)
		{
			GestureArea = targets.Select(t => t.A).ToList();
		}
		else
		{
			GestureArea = null;
		}
		Hover = last;
		HoverDirty = true;
		RefreshHover();
	}

	/// <summary>Mouse up: the previewed change becomes one undo step.</summary>
	public static void FinishGesture()
	{
		Gesture = null;
		GestureArea = null;
		Stroking = false;
		Session?.EndStroke();
		HoverDirty = true;
		RefreshHover();
	}

	private static List<LayoutPosition> GestureArea;

	/// <summary>
	/// Right click: reverts the draft change under the mouse, of the kind the current tool edits only
	/// (wall tools: the clicked edge; shape tools: the clicked tile's indoor / outdoor change; floor
	/// tools: the clicked room's floor). Nothing else is reverted when the click misses a change.
	/// </summary>
	private static bool RevertUnder(Vector2 mouse)
	{
		EditTarget target = EditPicker.Pick(Camera.main, mouse, View, Tool.Target, DraftView != DraftMode.Draft);
		return RevertAt(target, RevertScope(Tool, out bool floor), floor);
	}

	/// <summary>Which tile changes a right click of <paramref name="tool"/> may revert (shape, floor).</summary>
	public static bool RevertScope(EditTool tool, out bool floor)
	{
		floor = !(tool is ShapeTool);
		return !(tool is FloorTool);
	}

	/// <summary>Reverts the draft change at a target to the applied layout (one undo step).</summary>
	public static bool RevertAt(EditTarget target, bool shape = true, bool floor = true)
	{
		if (!IsActive || Session == null || Stroking || !Session.RevertAt(target, shape, floor))
		{
			return false;
		}
		EditHud.Toast(UiText.Get("msg.reverted"));
		HoverDirty = true;
		RefreshHover();
		return true;
	}

	private static void SetHover(EditTarget target)
	{
		if (target == Hover && !HoverDirty)
		{
			return;
		}
		Hover = target;
		HoverDirty = true;
		RefreshHover();
	}

	/// <summary>
	/// Occupancy as the shape tools see it. Tiles the draft added to the lot (by enlarging) were
	/// outside the applied lot, so anything standing there is exterior decoration that moves outward
	/// with the lot edge on apply (<see cref="ShapeEffects"/>): they count as free.
	/// </summary>
	private static bool IsOccupiedForTools(LayoutPosition p)
	{
		if (!OccupiedTiles.Contains(p))
		{
			return false;
		}
		EditSession s = Session;
		return s == null || !Shape.AddedByDraft(s.Baseline, s.Draft, p);
	}

	private static AccessTools.FieldRef<ApplianceView, ApplianceView.ViewData> ViewDataRef;

	private static bool ViewDataResolved;

	/// <summary>
	/// Mirrors the host's TileManager occupancy (<c>GetPrimaryOccupant</c>): scenery appliances
	/// (<c>Appliance.IsNonInteractive</c> → <c>CDoesNotOccupy</c>: hedges, cobblestones, trees,
	/// the ground piece, movement blockers) and held appliances do not occupy a tile.
	/// </summary>
	private static bool Occupies(ApplianceView av)
	{
		if (av.GetComponentInParent<PlayerView>() != null)
		{
			return false;
		}
		if (!ViewDataResolved)
		{
			ViewDataResolved = true;
			try
			{
				ViewDataRef = AccessTools.FieldRefAccess<ApplianceView, ApplianceView.ViewData>("Data");
			}
			catch (Exception ex)
			{
				Debug.LogWarning("[FreeBuild] ApplianceView data not readable; scenery counts as occupied: " + ex.Message);
			}
		}
		if (ViewDataRef == null)
		{
			return true;
		}
		try
		{
			int id = ViewDataRef(av).ApplianceID;
			return !(id != 0 && KitchenData.GameData.Main != null && KitchenData.GameData.Main.TryGet<KitchenData.Appliance>(id, out var appliance) && appliance != null && appliance.IsNonInteractive);
		}
		catch (Exception)
		{
			return true;
		}
	}

	/// <summary>
	/// Tiles that hold an appliance (from the local appliance views, so it works on clients too).
	/// Tools refuse to turn them outdoor or to cut them off the lot; the host re-checks with its TileManager.
	/// </summary>
	private static void ScanOccupancy(bool force)
	{
		if (View == null || (!force && Time.unscaledTime - LastOccupancyScan < 0.5f))
		{
			return;
		}
		LastOccupancyScan = Time.unscaledTime;
		OccupiedTiles.Clear();
		foreach (ApplianceView av in UnityEngine.Object.FindObjectsOfType<ApplianceView>())
		{
			if (av == null || !av.gameObject.activeInHierarchy || av.IsBeingDestroyed || !Occupies(av))
			{
				continue;
			}
			Vector3 local = View.transform.InverseTransformPoint(av.transform.position);
			OccupiedTiles.Add(new LayoutPosition(Mathf.RoundToInt(local.x), Mathf.RoundToInt(local.z)));
		}
	}

	private static EditTarget? PinnedHover;

	/// <summary>Self-test: pins the hover to a target (null = follow the mouse again).</summary>
	public static void PinHover(EditTarget? target)
	{
		PinnedHover = target;
		if (target.HasValue)
		{
			Hover = target.Value;
		}
		HoverDirty = true;
		RefreshHover();
		UpdateLayers();
	}

	/// <summary>Tiles the hovered tool would change (whole room for the paint bucket).</summary>
	public static IReadOnlyList<LayoutPosition> HoverTiles => HoverArea;

	private static int HoverVersion = -1;

	private static bool HoverCosts;

	private static void RefreshHover()
	{
		HoverVersion = Session?.Version ?? -1;
		HoverCosts = FreeBuildService.State.Costs;
		HoverArea = new List<LayoutPosition>();
		if (Hover.IsNone || Session == null)
		{
			HoverResult = CheckResult.Invalid;
			HoverReason = null;
			TooltipText = "";
			return;
		}
		HoverArea = GestureArea ?? Tool.Affected(Session.Draft, Hover).ToList();
		if (Gesture != null && Session.InStroke)
		{
			// Dragging: the draft already holds the preview, so judge the preview itself - green when it
			// changes something, red when every target is refused; refused targets are named.
			int skipped = Session.PreviewSkipped;
			HoverResult = Session.StrokeChanged ? CheckResult.Valid : ((skipped > 0) ? CheckResult.Invalid : CheckResult.NoChange);
			HoverReason = Session.PreviewSkipReason;
			TooltipText = (skipped > 0) ? (UiText.Format("tip.skipped", skipped) + " · " + UiText.Get(HoverReason)) : "";
			return;
		}
		HoverResult = Tool.Check(Session.Draft, Hover, out string reason);
		HoverReason = reason;
		string text = Tool.Describe(Session.Draft, Hover);
		if (HoverResult != CheckResult.Valid)
		{
			text = (HoverResult == CheckResult.Invalid) ? UiText.Get(reason) : (text + " · " + UiText.Get(reason));
		}
		else if (FreeBuildService.State.Costs)
		{
			int delta = Session.QuoteDelta(Tool, Hover);
			text += " · " + ((delta > 0) ? UiText.Format("tip.price", delta) : ((delta < 0) ? delta.ToString() : UiText.Get("tip.free")));
		}
		TooltipText = text;
	}

	/// <summary>Applies the current tool to a target (mouse and self-test path).</summary>
	public static bool ApplyAt(EditTarget target)
	{
		if (!IsActive || Session == null || target.IsNone)
		{
			return false;
		}
		bool changed = Session.ApplyTool(Tool, target);
		if (changed)
		{
			if (DraftView == DraftMode.Original)
			{
				SetDraftView(DraftMode.Compare);
			}
			HoverDirty = true;
			RefreshHover();
		}
		return changed;
	}

	private static void UpdateLayers()
	{
		if (Overlay == null)
		{
			return;
		}
		if (Session.Version != HoverVersion || FreeBuildService.State.Costs != HoverCosts)
		{
			// Draft changed under the mouse (undo/redo, rebase after another player's apply, costs
			// toggled): recompute the hover result, bucket area and price, not just repaint them.
			RefreshHover();
			HoverDirty = true;
		}
		if (Session.Version != LayersVersion || DraftView != LayersDraft || ShowRooms != LayersRooms || View.Builder != LayersBuilder || L10n.Language != LayersLanguage)
		{
			LayersLanguage = L10n.Language;
			LayersVersion = Session.Version;
			LayersDraft = DraftView;
			LayersRooms = ShowRooms;
			LayersBuilder = View.Builder;
			Overlay.Rebuild(Session, DraftView, ShowRooms);
			HoverDirty = true;
		}
		if (HoverDirty)
		{
			HoverDirty = false;
			Overlay.SetHover(Hover, HoverResult, HoverArea);
		}
		DraftLayer.Update(Session, View, DraftView, immediate: !Stroking);
		FurnitureLayer.Set(Furniture);
		FurnitureLayer.Tick();
		EditHud.SetRoomLabels(Overlay.Labels, ShowRooms);
	}

	/// <summary>Forces all layers to rebuild now (self-test).</summary>
	public static void FlushLayers()
	{
		if (!IsActive)
		{
			return;
		}
		LayersVersion = -1;
		UpdateLayers();
		DraftLayer.Update(Session, View, DraftView, immediate: true);
		EditHud.Refresh(force: true);
	}

	public static void SelectTool(EditTool tool)
	{
		if (tool == null)
		{
			return;
		}
		if (Stroking)
		{
			FinishGesture();
		}
		Tool = tool;
		HoverDirty = true;
		RefreshHover();
		EditHud.Refresh(force: true);
	}

	public static void Undo()
	{
		if (Session != null && !Stroking && Session.Undo())
		{
			HoverDirty = true;
		}
	}

	public static void Redo()
	{
		if (Session != null && !Stroking && Session.Redo())
		{
			HoverDirty = true;
		}
	}

	/// <summary>Size of the draft's lot in tiles.</summary>
	public static Lot DraftLot => (Session != null) ? Shape.LotOf(Session.Draft) : new Lot(0, 0, -1, -1);

	/// <summary>Sets the draft's lot size (size panel). Returns the refusal key (also shown as a toast) or null.</summary>
	public static string Resize(int width, int height)
	{
		if (Session == null || Stroking)
		{
			return "err.nothing";
		}
		ScanOccupancy(force: true);
		string why = Session.Resize(width, height);
		if (why != null)
		{
			EditHud.Toast(Shape.Explain(why), error: true);
			return why;
		}
		if (DraftView == DraftMode.Original)
		{
			SetDraftView(DraftMode.Compare);
		}
		HoverDirty = true;
		EditHud.Refresh(force: true);
		return null;
	}

	public static void ResetDraft()
	{
		if (Session != null && Session.ResetDraft())
		{
			EditHud.Toast(UiText.Get("msg.reset"));
		}
	}

	public static void ClearLayout()
	{
		if (Session != null && Session.ClearLayout())
		{
			if (DraftView == DraftMode.Original)
			{
				SetDraftView(DraftMode.Compare);
			}
			EditHud.Toast(UiText.Get("msg.cleared"));
		}
	}

	public static void SetFurniture(FurnitureMode mode)
	{
		global::PlateUpQoL.Core.Settings.Registry.BuilderSettings.LayerFurniture?.SetIndex((int)mode);
		if (IsActive)
		{
			FurnitureLayer.Set(mode);
		}
		EditHud.Refresh(force: true);
	}

	public static void SetRooms(bool show)
	{
		global::PlateUpQoL.Core.Settings.Registry.BuilderSettings.LayerRooms?.Set(show);
		EditHud.Refresh(force: true);
	}

	public static void SetDraftView(DraftMode mode)
	{
		global::PlateUpQoL.Core.Settings.Registry.BuilderSettings.LayerDraft?.SetIndex((int)mode);
		EditHud.Refresh(force: true);
	}

	public static void Apply()
	{
		// An open press-drag gesture is only a preview: never sent (it may still be cancelled).
		if (!CanApply || Gesture != null)
		{
			return;
		}
		AwaitingReply = true;
		LastReply = null;
		string id = FreeBuildService.RequestApply(Session, delegate(NetMessage m)
		{
			AwaitingReply = false;
			LastReply = m;
			if (m.Ok)
			{
				ApplyResult r = SafeResult(m.Payload);
				EditHud.Toast((r.Cost > 0) ? UiText.Format("msg.appliedCost", r.Cost) : UiText.Get("msg.applied"));
			}
			else
			{
				EditHud.Toast(UiText.Format("msg.failed", UiText.Message(m.Error)), error: true);
				if (m.Error == "err.conflict")
				{
					SyncBaseline(force: true);
				}
			}
		});
		if (id == null)
		{
			AwaitingReply = false;
			EditHud.Toast(UiText.Get("msg.noChannel"), error: true);
		}
	}

	public static void UndoAll()
	{
		if (!IsActive || AwaitingReply || !FreeBuildService.HostReady)
		{
			return;
		}
		AwaitingReply = true;
		LastReply = null;
		string id = FreeBuildService.RequestUndoAll(delegate(NetMessage m)
		{
			AwaitingReply = false;
			LastReply = m;
			if (m.Ok)
			{
				ApplyResult r = SafeResult(m.Payload);
				EditHud.Toast((r.Refund > 0) ? UiText.Format("msg.undoneAllRefund", r.Refund) : UiText.Get("msg.undoneAll"));
			}
			else
			{
				EditHud.Toast(UiText.Format("msg.failed", UiText.Message(m.Error)), error: true);
			}
		});
		if (id == null)
		{
			AwaitingReply = false;
		}
	}

	public static void ToggleCosts()
	{
		bool on = !FreeBuildService.State.Costs;
		FreeBuildService.RequestCosts(on, delegate(NetMessage m)
		{
			if (m.Ok)
			{
				EditHud.Toast(UiText.Get((m.Payload == "on") ? "msg.costsOn" : "msg.costsOff"));
				FreeBuildService.RequestState();
			}
			else
			{
				EditHud.Toast(UiText.Message(m.Error), error: true);
			}
		});
	}

	private static ApplyResult SafeResult(string json)
	{
		try
		{
			return JsonUtility.FromJson<ApplyResult>(json) ?? new ApplyResult();
		}
		catch (Exception)
		{
			return new ApplyResult();
		}
	}
}
