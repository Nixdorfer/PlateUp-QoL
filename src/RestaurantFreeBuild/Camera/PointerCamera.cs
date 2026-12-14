using System;
using System.Collections.Generic;
using Cinemachine;
using HarmonyLib;
using Kitchen;
using Kitchen.Layouts;
using RestaurantFreeBuild.Options;
using RestaurantFreeBuild.Pointer;
using UnityEngine;
using UnityEngine.InputSystem;

namespace RestaurantFreeBuild.CameraControl;

/// <summary>
/// Local camera control: mouse-wheel zoom (camera distance) and player-centred framing (X).
/// Centring is kept per camera mode (<see cref="CameraMode"/>: normal play, build mode, the F8
/// editor), each saved on its own (<see cref="PointerOptions.GetCentre"/>): X changes the setting of
/// the mode that is active, entering a mode applies that mode's setting and leaving it applies the
/// setting of the mode you return to. The setting is read every frame, so nothing (view swaps between
/// chef and crane, day start, building size checks) can reset it.
/// Also reads the C key (pointer facing on / off, <see cref="FacingHotkey"/>) with the same guards as X.
/// Uses an own Cinemachine virtual camera with a higher priority than the game's (game + 50). Each frame it reads the game camera's pose, finds the
/// point it looks at on the floor, and places itself along the same view direction at
/// (vanilla distance x zoom) from either that point (building-centred) or the local player
/// (player-centred). Lens and orientation are the game's, so movement directions stay correct.
/// When zoom is 1 and building-centred, the own camera is switched off and the game camera is
/// fully vanilla again.
/// While FreeBuild's in-map editor is open (<see cref="EditMode.IsActive"/>) the camera turns smoothly
/// into a straight top-down view from directly above the lot (<see cref="EditFraming"/> fits the whole
/// lot between the editor's side columns, status bar and layer bar at any resolution). In that view
/// the wheel changes the height and WASD / arrow keys move the camera; neither is an undo step, and
/// the framing only grows with the lot (undoing a resize never moves the camera). X there switches the
/// editor's own centring: on the player (top-down view moved over the chef / crane) or on the whole
/// lot. The player's zoom and gameplay centring are kept and the gameplay camera comes back exactly on exit.
/// Far clip: whenever the own camera is live its far plane covers every visible floor point and the
/// whole lot. When only the vanilla framing of a large lot would clip, the game's own virtual camera
/// just gets a longer far plane in its lens (no takeover, no priority change: the gameplay camera,
/// cut-scenes and other camera mods stay in charge); its original far plane comes back when no
/// longer needed (no black cut-off at any lot size or zoom).
/// </summary>
public sealed class PointerCamera : MonoBehaviour
{
	/// <summary>
	/// Building size in tiles (X, Y) used for the automatic player-centred camera: the indoor
	/// bounding box from <see cref="BuildingInfo"/> (FreeBuild's building-size accessor). The lot
	/// (size panel X / Y) is not used because vanilla lots include an outdoor margin around the
	/// building. Outside a restaurant (HQ) it falls back to measuring the LayoutView.
	/// </summary>
	public static Func<Vector2Int> BuildingSizeProvider = FreeBuildSize;

	/// <summary>True while the edit mode overrides the player's zoom and centring (diagnostics / self-test).</summary>
	public bool EditOverride { get; private set; }

	/// <summary>True while the editor framing (whole lot between the editor panels) is in use.</summary>
	public bool EditFramed { get; private set; }

	/// <summary>Camera distance the editor framing asks for (0 when not framed).</summary>
	public float EditFitDistance { get; private set; }

	/// <summary>Upper distance limit while the editor frames a large lot.</summary>
	public const float MaxEditDistance = 400f;

	/// <summary>Editor height range relative to the fitted height (wheel).</summary>
	public const float MinEditHeight = 0.25f;

	public const float MaxEditHeight = 2f;

	/// <summary>0 = gameplay pose, 1 = editor top-down pose (eased).</summary>
	public float EditBlend { get; private set; }

	/// <summary>Editor height factor chosen with the wheel (1 = whole lot fits).</summary>
	public float EditHeight = 1f;

	private float EditHeightNow = 1f;

	/// <summary>Editor pan (world x/z offset of the looked-at point) chosen with WASD.</summary>
	public Vector3 EditPan;

	/// <summary>
	/// True while an own keyboard player is in build mode (vanilla crane) and the editor is closed:
	/// WASD pans the gameplay camera (<see cref="CranePan"/>), the wheel still zooms. With build mode
	/// player-centred the view also follows the crane once it leaves the middle of the screen.
	/// </summary>
	public bool CranePanning { get; private set; }

	/// <summary>Build-mode pan: world x/z offset of the looked-at point from the vanilla focus, clamped to the lot.</summary>
	public Vector3 CranePan;

	/// <summary>Point the build-mode camera looks at (vanilla focus + pan), before easing (self-test).</summary>
	public Vector3 CraneFocus { get; private set; }

	private bool WasCrane;

	/// <summary>The build-mode pan is kept while the F8 editor is open over build mode.</summary>
	private bool CraneCarry;

	/// <summary>Fitted top-down focus / distance of this editor session (grow-only).</summary>
	public Vector3 EditBaseFocus { get; private set; }

	public float EditBaseDistance { get; private set; }

	private Lot EditBaseLot = new Lot(0, 0, -1, -1);

	private Vector2Int EditBaseScreen;

	private bool EditBaseValid;

	private bool EditRefit;

	private static readonly List<Vector3> PanCorners = new List<Vector3>(4);

	private bool WasEditing;

	private bool EditNowValid;

	private Vector3 EditFocusNow;

	private float EditDistanceNow;

	/// <summary>Pose and far plane the own camera got last frame (self-test).</summary>
	public Quaternion LastRotation;

	public Vector3 LastPosition;

	public float LastFar;

	/// <summary>Far plane the vanilla lens has (self-test).</summary>
	public float VanillaFar;

	/// <summary>Orientation of the game's own camera (self-test: the gameplay view comes back exactly).</summary>
	public Quaternion GameRotation;

	public const int PriorityBoost = 50;

	public const float MinDistance = 6f;

	public const float MaxDistance = 150f;

	public static PointerCamera Instance;

	public float ZoomTarget = 1f;

	public float Zoom = 1f;

	/// <summary>Camera mode of the local player this frame (editor over build mode over normal play).</summary>
	public CameraMode ActiveMode { get; private set; }

	/// <summary>Accepted X presses (self-test).</summary>
	public int XToggles { get; private set; }

	/// <summary>Frames the build-mode view moved to follow a player-centred crane (self-test).</summary>
	public int CraneFollowFrames { get; private set; }

	private bool EditCentrePending;

	private Vector3 LastPlayer;

	/// <summary>Where the local player (chef or crane) is, as the camera saw it last frame (self-test).</summary>
	public Vector3 CentreTarget => LastPlayer;

	/// <summary>
	/// Normal-play centring as shown (feature option, Auto by building size). Setting it stores an
	/// explicit Map / Player choice for normal play (like X in normal play).
	/// </summary>
	public bool PlayerCentred
	{
		get
		{
			return Centred(CameraMode.Normal);
		}
		set
		{
			PointerOptions.SetCentre(CameraMode.Normal, value ? CentreSetting.Player : CentreSetting.Map);
		}
	}

	/// <summary>True when the building is large enough for Auto to mean player-centred.</summary>
	public bool AutoPlayer => PointerMath.ShouldAutoCentre(LastBuildingSize.x, LastBuildingSize.y);

	/// <summary>Resolved centring of one mode (its saved setting, the X feature option, Auto by size).</summary>
	public bool Centred(CameraMode mode)
	{
		return CentreMath.Resolve(PointerOptions.GetCentre(mode), PointerOptions.CentredCameraFeature, AutoPlayer);
	}

	/// <summary>Resolved centring of the active mode.</summary>
	public bool ActiveCentred => Centred(ActiveMode);

	/// <summary>Diagnostics for the self-test.</summary>
	public Vector3 LastFocus;

	public float LastDistance;

	public float LastBaseDistance;

	public Vector2Int LastBuildingSize;

	public bool OwnCameraLive => Own != null && Own.enabled;

	private CinemachineVirtualCamera Game;

	private CinemachineVirtualCamera Own;

	private CinemachineVirtualCameraBase.StandbyUpdateMode GameStandby;

	private Vector3 Focus;

	private bool FocusValid;

	private bool SizeKnown;

	private float NextSizeCheck;

	private static readonly AccessTools.FieldRef<GameCreator, CinemachineVirtualCamera> GameCamRef = TryFieldRef();

	private static float CachedSizeTime = -10f;

	/// <summary>Game virtual camera whose lens far plane is extended in place, its own far plane and what was written.</summary>
	private CinemachineVirtualCamera FarCam;

	private float FarBase;

	private float FarWritten = -1f;

	/// <summary>True while the game camera's own lens carries a longer far plane (self-test).</summary>
	public bool GameFarExtended => FarCam != null && FarWritten > FarBase + 0.001f;

	private static Vector2Int CachedSize;

	/// <summary>
	/// True while the vanilla framing cuts part of the building off (a lot far larger than vanilla's,
	/// e.g. 30 x 30: the game camera centres on the lot but cannot back off far enough, and the front of
	/// the building drops below the screen). The gameplay base pose is then the closest pose with the
	/// game's own orientation and lens that shows the whole building (indoor box, one tile around it and
	/// the street row) clear of the HUD; zoom and player-centring work relative to it.
	/// </summary>
	public bool LotFitActive { get; private set; }

	private Vector3 LotFitFocus;

	private float LotFitDistance;

	private Bounds LotFitBounds;

	private Quaternion LotFitRotation;

	private float LotFitFov;

	private Vector2Int LotFitScreen;

	private bool LotFitCached;

	private static readonly List<Vector3> LotFitPoints = new List<Vector3>(8);

	private static readonly List<Vector3> LotFitFramePoints = new List<Vector3>(8);

	/// <summary>Screen margins (fractions) kept free when the fitted framing is used: sides, bottom (player panels), top (day bar).</summary>
	public const float LotFitSide = 0.05f;

	public const float LotFitBottom = 0.11f;

	public const float LotFitTop = 0.13f;

	private void Awake()
	{
		Instance = this;
		BuildingInfo.Changed += OnBuildingChanged;
	}

	/// <summary>Building size changed (apply, undo all, another player's change, load): re-evaluate now.</summary>
	private void OnBuildingChanged()
	{
		NextSizeCheck = 0f;
		SizeKnown = false;
	}

	/// <summary>
	/// Re-reads the building size (Auto centring follows it). Only the size: the saved centring of
	/// each mode is never rewritten here (it used to be, which reset an X choice to the automatic value
	/// whenever the chef's view was replaced: entering / leaving build mode, day start).
	/// </summary>
	public void ReevaluateSize()
	{
		LastBuildingSize = SafeSize();
		SizeKnown = true;
	}

	private void Update()
	{
		try
		{
			Tick(Time.unscaledDeltaTime);
		}
		catch (Exception ex)
		{
			Debug.LogError("[FreeBuild] Pointer camera error: " + ex);
			Deactivate();
			enabled = false;
		}
	}

	private void OnDestroy()
	{
		BuildingInfo.Changed -= OnBuildingChanged;
		Deactivate();
		RestoreGameFar();
		if (Own != null)
		{
			UnityEngine.Object.Destroy(Own.gameObject);
		}
	}

	/// <summary>X in the active mode.</summary>
	public void ToggleCentred()
	{
		ToggleCentred(ActiveMode);
	}

	/// <summary>
	/// Switches the centring of one mode between map and player (stored, so it survives mode changes,
	/// day changes and restarts) and shows a short toast. No-op while the X option is off.
	/// </summary>
	public bool ToggleCentred(CameraMode mode)
	{
		if (!PointerOptions.CentredCameraFeature)
		{
			return false;
		}
		CentreSetting next = CentreMath.Toggle(PointerOptions.GetCentre(mode), AutoPlayer);
		PointerOptions.SetCentre(mode, next);
		XToggles++;
		if (mode == CameraMode.Editor && EditBaseValid)
		{
			ApplyEditCentre();
		}
		try
		{
			PointerL10n.Lang lang = PointerL10n.Current;
			EditHud.Toast(PointerL10n.T(CentreMath.LabelKey(mode), lang) + (lang == PointerL10n.Lang.Chinese ? "：" : ": ") + PointerL10n.T(CentreMath.ValueKey(next == CentreSetting.Player), lang), error: false, seconds: 1.5f);
		}
		catch (Exception ex)
		{
			Debug.LogWarning("[FreeBuild] Camera toast failed: " + ex.Message);
		}
		return true;
	}

	/// <summary>Editor: top-down view over the player (player-centred) or over the whole lot (pan 0).</summary>
	private void ApplyEditCentre()
	{
		EditPan = Centred(CameraMode.Editor) ? new Vector3(LastPlayer.x - EditBaseFocus.x, 0f, LastPlayer.z - EditBaseFocus.z) : Vector3.zero;
		ClampPan();
	}

	public void SetZoomTarget(float zoom)
	{
		ZoomTarget = Mathf.Clamp(zoom, PointerMath.MinZoom, PointerMath.MaxZoom);
	}

	private void Tick(float dt)
	{
		EditFramed = false;
		EditFitDistance = 0f;
		bool zoomFeature = PointerOptions.CameraZoom;
		bool centreFeature = PointerOptions.CentredCameraFeature;
		if (!FindGameCamera() || !LocalPlayers.TryAverageLocalPosition(out var player))
		{
			Deactivate();
			SizeKnown = false;
			EditBlend = 0f;
			WasEditing = false;
			return;
		}
		if (Time.unscaledTime >= NextSizeCheck)
		{
			NextSizeCheck = Time.unscaledTime + 1f;
			Vector2Int size = SafeSize();
			if (!SizeKnown || size != LastBuildingSize)
			{
				ReevaluateSize();
			}
		}
		LastPlayer = player;
		bool editing = EditModeActive();
		if (editing && !WasEditing)
		{
			// New editor session: fitted height, no pan. The previous fit stays usable until the new one
			// is ready (re-entering while the camera is still easing back must not snap to gameplay).
			EditRefit = true;
			if (EditBlend <= 0f)
			{
				EditNowValid = false;
			}
			EditHeight = 1f;
			EditHeightNow = 1f;
			EditPan = Vector3.zero;
			EditCentrePending = true;
		}
		WasEditing = editing;
		EditOverride = editing;
		bool buildMode = OwnCraneActive();
		CameraMode mode = CentreMath.Active(editing, buildMode);
		ActiveMode = mode;
		bool crane = !editing && CraneActive();
		CranePanning = crane;
		bool uiBlocked = UiBlockers.Any();
		bool blocked = editing || uiBlocked;
		if (XPressed() && CentreMath.XAccepted(mode, centreFeature, uiBlocked, mode == CameraMode.Editor && UiBlockers.ForeignUiOpen()))
		{
			ToggleCentred(mode);
		}
		try
		{
			// C: pointer facing on / off (same guards as X; independent of the camera).
			FacingHotkey.Tick(editing, blocked, crane);
		}
		catch (Exception ex)
		{
			Debug.LogWarning("[FreeBuild] Facing hotkey: " + ex.Message);
		}
		if (!zoomFeature)
		{
			ZoomTarget = 1f;
		}
		else if (!blocked)
		{
			float notches = ReadWheelNotches();
			if (notches != 0f)
			{
				ZoomTarget = PointerMath.ZoomStep(ZoomTarget, notches);
			}
		}
		CameraState state = Game.State;
		Quaternion rotation = state.FinalOrientation;
		Vector3 from = state.FinalPosition;
		GameRotation = rotation;
		Vector3 forward = rotation * Vector3.forward;
		if (forward.y > -0.05f)
		{
			Deactivate();
			return;
		}
		// Gameplay pose (also computed while editing, so leaving the editor returns to it exactly).
		float t = (0f - from.y) / forward.y;
		Vector3 vanillaFocus = from + forward * t;
		if (UpdateLotFit(from, rotation, state.Lens))
		{
			vanillaFocus = LotFitFocus;
			t = LotFitDistance;
		}
		LastBaseDistance = t;
		float zoomGoal = ZoomTarget;
		Zoom = PointerMath.Damp(Zoom, zoomGoal, 12f, dt);
		if (Mathf.Abs(Zoom - zoomGoal) < 0.0005f)
		{
			Zoom = zoomGoal;
		}
		if (!FocusValid)
		{
			Focus = vanillaFocus;
			FocusValid = true;
		}
		switch (Crane.CraneMath.PanCarry(crane, WasCrane, editing, editing && CraneUnderEditor(), ref CraneCarry))
		{
		case Crane.CraneMath.PanStep.Start:
			// Entering build mode: keep the current view (e.g. player-centred) as the pan start.
			CranePan = new Vector3(Focus.x - vanillaFocus.x, 0f, Focus.z - vanillaFocus.z);
			break;
		case Crane.CraneMath.PanStep.Reset:
			CranePan = Vector3.zero;
			break;
		}
		WasCrane = crane;
		if (crane)
		{
			CraneInputTick(dt, rotation, vanillaFocus, t * Zoom);
			if (Centred(CameraMode.Build))
			{
				CraneFollow(dt, rotation, vanillaFocus, t * Zoom, player, state.Lens.FieldOfView);
			}
		}
		CraneFocus = vanillaFocus + CranePan;
		// Gameplay pose under the editor too: the one of the mode the editor returns to.
		bool panView = crane || (editing && CraneCarry);
		bool centred = !panView && Centred(buildMode ? CameraMode.Build : CameraMode.Normal);
		Vector3 wanted = panView ? (vanillaFocus + CranePan) : (centred ? new Vector3(player.x, 0f, player.z) : vanillaFocus);
		Focus = Vector3.Lerp(Focus, wanted, PointerMath.Damp(0f, 1f, 8f, dt));
		float gameDistance = Mathf.Clamp(t * Zoom, MinDistance, (Zoom > PointerMath.MaxZoom + 0.01f) ? MaxEditDistance : MaxDistance);
		Vector3 gamePos = Focus - forward * gameDistance;
		bool gameNeeded = LotFitActive || centred || (panView && CranePan.sqrMagnitude > 0.0025f) || Mathf.Abs(Zoom - 1f) > 0.002f || Mathf.Abs(zoomGoal - 1f) > 0.002f || (Focus - vanillaFocus).sqrMagnitude > 0.0025f;
		// Editor pose: straight down from above the lot, screen-up = the gameplay view direction.
		EditBlend = PointerMath.Damp(EditBlend, editing ? 1f : 0f, 7f, dt);
		if (Mathf.Abs(EditBlend - (editing ? 1f : 0f)) < 0.002f)
		{
			EditBlend = editing ? 1f : 0f;
		}
		Vector3 flat = new Vector3(forward.x, 0f, forward.z);
		flat = (flat.sqrMagnitude > 1e-6f) ? flat.normalized : Vector3.forward;
		Quaternion topDown = Quaternion.LookRotation(Vector3.down, flat);
		Vector3 pos = gamePos;
		Quaternion rot = rotation;
		float distance = gameDistance;
		if (editing && !state.Lens.Orthographic)
		{
			UpdateEditBase(topDown, state.Lens.FieldOfView);
			if (EditBaseValid)
			{
				if (EditCentrePending)
				{
					// New editor session: the editor's own centring (player or whole lot).
					EditCentrePending = false;
					ApplyEditCentre();
				}
				EditInputTick(dt, topDown);
			}
		}
		if (EditBlend > 0f && EditBaseValid)
		{
			EditHeightNow = PointerMath.Damp(EditHeightNow, EditHeight, 12f, dt);
			float editGoal = Mathf.Clamp(EditBaseDistance * EditHeightNow, MinDistance, MaxEditDistance);
			Vector3 focusGoal = EditBaseFocus + EditPan;
			if (!EditNowValid)
			{
				EditFocusNow = focusGoal;
				EditDistanceNow = editGoal;
				EditNowValid = true;
			}
			// Eased, so a growing lot or a pan never jumps.
			float k = PointerMath.Damp(0f, 1f, 12f, dt);
			EditFocusNow = Vector3.Lerp(EditFocusNow, focusGoal, k);
			EditDistanceNow = Mathf.Lerp(EditDistanceNow, editGoal, k);
			float editDistance = EditDistanceNow;
			Vector3 editPos = EditFocusNow + Vector3.up * editDistance;
			float b = Mathf.SmoothStep(0f, 1f, EditBlend);
			pos = Vector3.Lerp(gamePos, editPos, b);
			rot = Quaternion.Slerp(rotation, topDown, b);
			distance = Mathf.Lerp(gameDistance, editDistance, b);
			EditFramed = editing && EditBlend >= 1f;
			EditFitDistance = EditBaseDistance;
		}
		else
		{
			// No fit available (HUD or lot missing): stay on the gameplay pose.
			EditBlend = 0f;
		}
		LensSettings lens = state.Lens;
		float baseFar = GameBaseFar();
		lens.FarClipPlane = baseFar;
		VanillaFar = baseFar;
		// Vanilla framing of a big lot reaches past the vanilla far plane: lengthen the game camera's
		// own far plane (in its lens; the game camera stays the live one).
		float depth = RequiredDepth(from, rotation, lens.FieldOfView);
		SetGameFar(depth > baseFar ? RequiredFar(depth, baseFar) : baseFar);
		bool needed = gameNeeded || EditBlend > 0f;
		if (!needed)
		{
			Focus = vanillaFocus;
			Deactivate();
			LastFar = FarWritten > 0f ? FarWritten : baseFar;
			return;
		}
		float far = RequiredFar(pos, rot, lens.FieldOfView, baseFar);
		lens.FarClipPlane = far;
		EnsureOwn();
		Own.transform.SetPositionAndRotation(pos, rot);
		Own.m_Lens = lens;
		Own.Priority = Game.Priority + PriorityBoost;
		if (!Own.enabled)
		{
			GameStandby = Game.m_StandbyUpdate;
			Game.m_StandbyUpdate = CinemachineVirtualCameraBase.StandbyUpdateMode.Always;
			Own.enabled = true;
		}
		LastFocus = pos + (rot * Vector3.forward) * distance;
		LastDistance = distance;
		LastPosition = pos;
		LastRotation = rot;
		LastFar = far;
	}

	/// <summary>
	/// Normal-play framing of an enlarged lot. Vanilla keeps its camera bound markers (lot corners) in
	/// view only up to its own distance limit; past that the front of the building drops off the bottom
	/// of the screen. While any corner of the building (indoor box, floor or wall top) is off screen in
	/// the vanilla pose, the base pose is the closest one with the same orientation and lens that shows
	/// the building with a tile around it and the street row, clear of the HUD (the empty back of a huge
	/// lot is not worth shrinking the restaurant for; the wheel zooms out to it). Hysteresis: it starts
	/// when a corner is clearly off screen and ends only when every corner is back inside. Normal lots
	/// always fit, so the game camera stays the live one there.
	/// </summary>
	private bool UpdateLotFit(Vector3 from, Quaternion rotation, LensSettings lens)
	{
		if (!BuildingInfo.Valid || lens.Orthographic || !(lens.FieldOfView > 1f) || Screen.width <= 0 || Screen.height <= 0)
		{
			LotFitActive = false;
			return false;
		}
		Bounds lot = BuildingInfo.IndoorWorldBounds;
		if (lot.size.x <= 0f || lot.size.z <= 0f)
		{
			LotFitActive = false;
			return false;
		}
		List<Vector3> pts = LotFitPoints;
		Box3(pts, lot.min.x, lot.max.x, lot.min.z, lot.max.z);
		float w = Screen.width;
		float hgt = Screen.height;
		EditFraming.Factors(lens.FieldOfView, w, hgt, out double kx, out double ky);
		float worst = WorstNdc(pts, from, rotation, kx, ky);
		LotFitActive = LotFitActive ? (worst > 1f) : (worst > 1.03f);
		if (!LotFitActive)
		{
			return false;
		}
		Vector2Int screen = new Vector2Int(Screen.width, Screen.height);
		if (!LotFitCached || LotFitBounds != lot || LotFitScreen != screen || Mathf.Abs(LotFitFov - lens.FieldOfView) > 0.01f || Quaternion.Angle(LotFitRotation, rotation) > 0.05f)
		{
			Box free = new Box(w * LotFitSide, hgt * LotFitBottom, w * (1f - LotFitSide), hgt * (1f - LotFitTop));
			Vector3 forward = rotation * Vector3.forward;
			List<Vector3> frame = LotFitFramePoints;
			Box3(frame, lot.min.x - 1f, lot.max.x + 1f, lot.min.z - 1.5f, lot.max.z + 1f);
			if (!EditFraming.Fit(frame, rotation, lens.FieldOfView, w, hgt, free, out Vector3 position, out _, out _, out _, out _) || forward.y > -0.05f)
			{
				LotFitActive = false;
				LotFitCached = false;
				return false;
			}
			float d = (0f - position.y) / forward.y;
			if (!(d > 0f))
			{
				LotFitActive = false;
				LotFitCached = false;
				return false;
			}
			LotFitFocus = position + forward * d;
			LotFitDistance = d;
			LotFitBounds = lot;
			LotFitScreen = screen;
			LotFitFov = lens.FieldOfView;
			LotFitRotation = rotation;
			LotFitCached = true;
		}
		return true;
	}

	/// <summary>Floor and wall-top corners of an x/z box.</summary>
	private static void Box3(List<Vector3> into, float x0, float x1, float z0, float z1)
	{
		into.Clear();
		for (int i = 0; i < 2; i++)
		{
			float h = (i == 0) ? 0f : 2.5f;
			into.Add(new Vector3(x0, h, z0));
			into.Add(new Vector3(x1, h, z0));
			into.Add(new Vector3(x1, h, z1));
			into.Add(new Vector3(x0, h, z1));
		}
	}

	/// <summary>Largest |NDC| coordinate of the points for a camera at <paramref name="from"/> (above 1 = off screen; behind = infinite).</summary>
	public static float WorstNdc(List<Vector3> pts, Vector3 from, Quaternion rotation, double kx, double ky)
	{
		Vector3 r = rotation * Vector3.right;
		Vector3 u = rotation * Vector3.up;
		Vector3 f = rotation * Vector3.forward;
		float worst = 0f;
		foreach (Vector3 p in pts)
		{
			Vector3 v = p - from;
			float d = Vector3.Dot(v, f);
			if (d <= 0.01f)
			{
				return float.PositiveInfinity;
			}
			worst = Mathf.Max(worst, Mathf.Abs((float)(Vector3.Dot(v, r) / (kx * d))), Mathf.Abs((float)(Vector3.Dot(v, u) / (ky * d))));
		}
		return worst;
	}

	/// <summary>
	/// Fits the top-down view to the lot once per editor session and again only when the lot grows
	/// past what is framed (or the screen size changes): shrinking / undo never moves the camera.
	/// </summary>
	private void UpdateEditBase(Quaternion topDown, float fov)
	{
		Lot lot = EditFraming.FramedLot();
		Vector2Int screen = new Vector2Int(Screen.width, Screen.height);
		bool fresh = EditRefit || !EditBaseValid;
		bool inside = !fresh && !lot.IsEmpty && lot.MinX >= EditBaseLot.MinX && lot.MinY >= EditBaseLot.MinY && lot.MaxX <= EditBaseLot.MaxX && lot.MaxY <= EditBaseLot.MaxY;
		if (inside && screen == EditBaseScreen)
		{
			return;
		}
		Lot union = (!fresh && !EditBaseLot.IsEmpty && !lot.IsEmpty) ? new Lot(Math.Min(lot.MinX, EditBaseLot.MinX), Math.Min(lot.MinY, EditBaseLot.MinY), Math.Max(lot.MaxX, EditBaseLot.MaxX), Math.Max(lot.MaxY, EditBaseLot.MaxY)) : lot;
		if (!TryEditFrame(topDown, fov, union, out Vector3 focus, out float distance))
		{
			return;
		}
		EditBaseLot = union;
		EditBaseScreen = screen;
		EditBaseFocus = focus;
		EditBaseDistance = distance;
		EditBaseValid = true;
		EditRefit = false;
	}

	/// <summary>Wheel = height, WASD / arrows = pan, in the editor's top-down view (outside the editor HUD).</summary>
	private void EditInputTick(float dt, Quaternion topDown)
	{
		Vector2 mouse = EditInput.MousePosition;
		// A text field or another mod's window (F6 / F7) over the editor keeps WASD and the wheel.
		bool typing = UiBlockers.ForeignUiOpen();
		if (PointerOptions.CameraZoom && !typing && !EditHud.PointerOverUi(mouse))
		{
			float notches = EditInput.WheelNotches();
			if (notches != 0f)
			{
				EditHeight = PointerMath.ZoomStep(EditHeight, notches, MinEditHeight, MaxEditHeight);
			}
		}
		if (typing)
		{
			return;
		}
		Vector2 axis = EditInput.PanAxis();
		if (axis.sqrMagnitude > 0f)
		{
			Vector3 right = topDown * Vector3.right;
			Vector3 up = topDown * Vector3.up;
			right.y = 0f;
			up.y = 0f;
			// About two seconds across the framed lot at the fitted height.
			float speed = Mathf.Max(3f, EditBaseDistance * EditHeightNow * 0.5f);
			EditPan += (right.normalized * axis.x + up.normalized * axis.y) * (speed * dt);
		}
		ClampPan();
	}

	/// <summary>
	/// Build mode: WASD / arrows move the looked-at point along the screen axes on the floor, speed
	/// proportional to the camera distance (so it feels the same at any zoom), clamped to the lot.
	/// The crane itself stays on the mouse (see CraneFeature.CraneMovementPrefix).
	/// </summary>
	private void CraneInputTick(float dt, Quaternion rotation, Vector3 vanillaFocus, float distance)
	{
		Vector2 axis = UiBlockers.OtherUiOpen() ? Vector2.zero : EditInput.PanAxis();
		Vector3 right = rotation * Vector3.right;
		Vector3 up = rotation * Vector3.forward;
		Bounds lot = BuildingInfo.Valid ? BuildingInfo.LotWorldBounds : GameInfo.GetCurrentPlayableBounds();
		bool bounded = lot.size.x > 0.01f && lot.size.z > 0.01f;
		(float x, float z) = Crane.CraneMath.Pan(vanillaFocus.x, vanillaFocus.z, CranePan.x, CranePan.z, axis.x, axis.y, right.x, right.z, up.x, up.z, Crane.CraneMath.PanSpeed(distance), dt, bounded ? lot.min.x : 1f, bounded ? lot.max.x : 0f, bounded ? lot.min.z : 1f, bounded ? lot.max.z : 0f);
		CranePan = new Vector3(x, 0f, z);
	}

	/// <summary>
	/// Build mode, player-centred: once the crane leaves the middle of the screen the view follows it
	/// (at most at the WASD pan speed, clamped to the lot), so pointing at the edge scrolls the map.
	/// </summary>
	private void CraneFollow(float dt, Quaternion rotation, Vector3 vanillaFocus, float distance, Vector3 crane, float fov)
	{
		Vector3 forward = rotation * Vector3.forward;
		float pitch = Mathf.Max(0.2f, 0f - forward.y);
		Vector3 right = rotation * Vector3.right;
		right.y = 0f;
		forward.y = 0f;
		if (right.sqrMagnitude < 1e-6f || forward.sqrMagnitude < 1e-6f)
		{
			return;
		}
		right.Normalize();
		forward.Normalize();
		Vector3 offset = crane - (vanillaFocus + CranePan);
		offset.y = 0f;
		Camera main = Camera.main;
		float aspect = (main != null && main.aspect > 0.1f) ? main.aspect : ((Screen.height > 0) ? ((float)Screen.width / Screen.height) : 1.7778f);
		float halfV = distance * Mathf.Tan(Mathf.Clamp(fov, 1f, 170f) * 0.5f * Mathf.Deg2Rad);
		(float sx, float sz) = CentreMath.FollowShift(Vector3.Dot(offset, right), Vector3.Dot(offset, forward), halfV * aspect, halfV / pitch, Crane.CraneMath.PanSpeed(distance) * dt);
		if (sx == 0f && sz == 0f)
		{
			return;
		}
		CraneFollowFrames++;
		Vector3 pan = CranePan + right * sx + forward * sz;
		Bounds lot = BuildingInfo.Valid ? BuildingInfo.LotWorldBounds : GameInfo.GetCurrentPlayableBounds();
		bool bounded = lot.size.x > 0.01f && lot.size.z > 0.01f;
		(float x, float z) = Crane.CraneMath.Pan(vanillaFocus.x, vanillaFocus.z, pan.x, pan.z, 0f, 0f, 1f, 0f, 0f, 1f, 0f, 0f, bounded ? lot.min.x : 1f, bounded ? lot.max.x : 0f, bounded ? lot.min.z : 1f, bounded ? lot.max.z : 0f);
		CranePan = new Vector3(x, 0f, z);
	}

	/// <summary>An own player is in build mode (crane view; keyboard or gamepad, editor open or not).</summary>
	private static bool OwnCraneActive()
	{
		try
		{
			return Crane.CraneClient.OwnCrane;
		}
		catch
		{
			return false;
		}
	}

	private static bool CraneActive()
	{
		try
		{
			return Crane.CraneClient.CameraPanActive;
		}
		catch
		{
			return false;
		}
	}

	private static bool CraneUnderEditor()
	{
		try
		{
			return Crane.CraneClient.OwnMouseCrane;
		}
		catch
		{
			return false;
		}
	}

	/// <summary>Keeps the looked-at point over the framed lot.</summary>
	private void ClampPan()
	{
		List<Vector3> corners = PanCorners;
		corners.Clear();
		if (!EditFraming.Corners(EditBaseLot, 0f, corners))
		{
			return;
		}
		float minX = float.MaxValue, maxX = float.MinValue, minZ = float.MaxValue, maxZ = float.MinValue;
		foreach (Vector3 c in corners)
		{
			minX = Mathf.Min(minX, c.x);
			maxX = Mathf.Max(maxX, c.x);
			minZ = Mathf.Min(minZ, c.z);
			maxZ = Mathf.Max(maxZ, c.z);
		}
		Vector3 f = EditBaseFocus + EditPan;
		f.x = Mathf.Clamp(f.x, minX, maxX);
		f.z = Mathf.Clamp(f.z, minZ, maxZ);
		EditPan = new Vector3(f.x - EditBaseFocus.x, 0f, f.z - EditBaseFocus.z);
	}

	/// <summary>
	/// Far plane that keeps every visible floor point (frustum corners on the ground) and the whole
	/// lot (with its walls and some scenery around it) in view; never below the vanilla far plane.
	/// </summary>
	public static float RequiredFar(Vector3 pos, Quaternion rot, float fov, float vanillaFar)
	{
		return RequiredFar(RequiredDepth(pos, rot, fov), vanillaFar);
	}

	public static float RequiredFar(float depth, float vanillaFar)
	{
		return Mathf.Max(vanillaFar, Mathf.Min(depth * 1.1f + 5f, 2000f));
	}

	/// <summary>The game camera's own far plane (what its lens had before this class lengthened it).</summary>
	private float GameBaseFar()
	{
		float current = Game.m_Lens.FarClipPlane;
		if (FarCam != Game)
		{
			RestoreGameFar();
			FarCam = Game;
			FarBase = current;
			FarWritten = -1f;
		}
		else if (FarWritten >= 0f && Mathf.Abs(current - FarWritten) > 0.001f)
		{
			// The game wrote its lens again: that is the new vanilla far plane.
			FarBase = current;
			FarWritten = -1f;
		}
		return FarBase;
	}

	private void SetGameFar(float far)
	{
		if (FarCam == null)
		{
			return;
		}
		if (Mathf.Abs(FarCam.m_Lens.FarClipPlane - far) > 0.001f)
		{
			FarCam.m_Lens.FarClipPlane = far;
		}
		FarWritten = far;
	}

	private void RestoreGameFar()
	{
		if (FarCam != null && FarWritten >= 0f && Mathf.Abs(FarCam.m_Lens.FarClipPlane - FarWritten) < 0.001f)
		{
			FarCam.m_Lens.FarClipPlane = FarBase;
		}
		FarCam = null;
		FarWritten = -1f;
	}

	/// <summary>Depth of the farthest point that must be drawn: floor in view, lot box (walls, 2 tiles of scenery around).</summary>
	public static float RequiredDepth(Vector3 pos, Quaternion rot, float fov)
	{
		Camera main = Camera.main;
		float aspect = (main != null && main.aspect > 0.1f) ? main.aspect : ((Screen.height > 0) ? ((float)Screen.width / Screen.height) : 1.7778f);
		Vector3 f = rot * Vector3.forward;
		Vector3 r = rot * Vector3.right;
		Vector3 u = rot * Vector3.up;
		float needed = PointerMath.FrustumFloorDepth(pos.y, f.y, r.y, u.y, fov, aspect, 0f, 300f);
		if (BuildingInfo.Valid)
		{
			Bounds lot = BuildingInfo.LotWorldBounds;
			Vector3 min = lot.min - new Vector3(2f, 0f, 2f);
			Vector3 max = lot.max + new Vector3(2f, 0f, 2f);
			for (int i = 0; i < 8; i++)
			{
				Vector3 corner = new Vector3(((i & 1) == 0) ? min.x : max.x, ((i & 2) == 0) ? 0f : 2.5f, ((i & 4) == 0) ? min.z : max.z);
				needed = Mathf.Max(needed, Vector3.Dot(corner - pos, f));
			}
		}
		return needed;
	}

	private void EnsureOwn()
	{
		if (Own != null)
		{
			return;
		}
		GameObject go = new GameObject("FreeBuild PointerCam");
		UnityEngine.Object.DontDestroyOnLoad(go);
		go.SetActive(false);
		Own = go.AddComponent<CinemachineVirtualCamera>();
		Own.enabled = false;
		go.SetActive(true);
	}

	private void Deactivate()
	{
		if (Own != null && Own.enabled)
		{
			Own.enabled = false;
			if (Game != null)
			{
				Game.m_StandbyUpdate = GameStandby;
			}
		}
		FocusValid = false;
		LastDistance = 0f;
	}

	private bool FindGameCamera()
	{
		if (Game != null && Game.isActiveAndEnabled)
		{
			return true;
		}
		Game = null;
		try
		{
			GameCreator creator = Session.GameCreator;
			if (creator != null && GameCamRef != null)
			{
				Game = GameCamRef(creator);
			}
		}
		catch
		{
			Game = null;
		}
		if (Game == null)
		{
			foreach (CinemachineVirtualCamera cam in UnityEngine.Object.FindObjectsOfType<CinemachineVirtualCamera>())
			{
				if (cam != Own && cam.gameObject.name.IndexOf("FreeBuild", StringComparison.Ordinal) < 0)
				{
					Game = cam;
					break;
				}
			}
		}
		return Game != null && Game.isActiveAndEnabled;
	}

	private static AccessTools.FieldRef<GameCreator, CinemachineVirtualCamera> TryFieldRef()
	{
		try
		{
			return AccessTools.FieldRefAccess<GameCreator, CinemachineVirtualCamera>("CinemachineCamera");
		}
		catch
		{
			return null;
		}
	}

	private static bool XPressed()
	{
		try
		{
			Keyboard keyboard = Keyboard.current;
			if (keyboard != null)
			{
				return keyboard.xKey.wasPressedThisFrame;
			}
		}
		catch
		{
		}
		return Input.GetKeyDown(KeyCode.X);
	}

	private static float ReadWheelNotches()
	{
		float raw = 0f;
		try
		{
			Mouse mouse = Mouse.current;
			if (mouse != null)
			{
				raw = mouse.scroll.ReadValue().y;
			}
			else
			{
				raw = Input.mouseScrollDelta.y;
			}
		}
		catch
		{
			raw = Input.mouseScrollDelta.y;
		}
		return PointerMath.NormaliseScroll(raw);
	}

	private static bool TryEditFrame(Quaternion rotation, float fov, Lot lot, out Vector3 focus, out float distance)
	{
		try
		{
			return EditFraming.TryFrame(rotation, fov, lot, out focus, out distance);
		}
		catch (Exception ex)
		{
			Debug.LogWarning("[FreeBuild] Editor framing failed: " + ex.Message);
			focus = Vector3.zero;
			distance = 0f;
			return false;
		}
	}

	private static bool EditModeActive()
	{
		try
		{
			return EditMode.IsActive;
		}
		catch
		{
			return false;
		}
	}

	/// <summary>Indoor size from <see cref="BuildingInfo"/>; outside a restaurant, the measured LayoutView.</summary>
	public static Vector2Int FreeBuildSize()
	{
		if (BuildingInfo.Valid)
		{
			return new Vector2Int(BuildingInfo.IndoorWidth, BuildingInfo.IndoorHeight);
		}
		return DefaultBuildingSize();
	}

	private static Vector2Int SafeSize()
	{
		try
		{
			return BuildingSizeProvider?.Invoke() ?? Vector2Int.zero;
		}
		catch
		{
			return Vector2Int.zero;
		}
	}

	/// <summary>Inside tiles of the active LayoutView blueprint, as (width X, depth Y). Cached for one second.</summary>
	public static Vector2Int DefaultBuildingSize()
	{
		if (Time.unscaledTime - CachedSizeTime < 1f)
		{
			return CachedSize;
		}
		CachedSizeTime = Time.unscaledTime;
		Vector2Int best = Vector2Int.zero;
		foreach (LayoutView view in UnityEngine.Object.FindObjectsOfType<LayoutView>())
		{
			LayoutBlueprint blueprint = (view != null && view.IsInitialised && view.Builder != null) ? view.Builder.Blueprint : null;
			if (blueprint?.Tiles == null)
			{
				continue;
			}
			int minX = int.MaxValue;
			int minY = int.MaxValue;
			int maxX = int.MinValue;
			int maxY = int.MinValue;
			foreach (var tile in blueprint.Tiles)
			{
				if (!LayoutHelpers.IsInside(tile.Value))
				{
					continue;
				}
				minX = Math.Min(minX, tile.Key.x);
				minY = Math.Min(minY, tile.Key.y);
				maxX = Math.Max(maxX, tile.Key.x);
				maxY = Math.Max(maxY, tile.Key.y);
			}
			if (minX <= maxX)
			{
				Vector2Int size = new Vector2Int(maxX - minX + 1, maxY - minY + 1);
				if (size.x * size.y > best.x * best.y)
				{
					best = size;
				}
			}
		}
		CachedSize = best;
		return best;
	}
}
