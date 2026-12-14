using System;
using System.Collections.Generic;
using Cinemachine;
using HarmonyLib;
using Kitchen;
using Kitchen.Layouts;
using PlateUpQoL.Builder.Options;
using PlateUpQoL.Builder.Pointer;
using UnityEngine;
using UnityEngine.InputSystem;

namespace PlateUpQoL.Builder.CameraControl;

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
	/// True while an own player is in build mode (vanilla crane) and the editor is closed: WASD (own
	/// keyboard + mouse crane) and the gamepad right stick pan the gameplay camera (<see cref="CranePan"/>),
	/// the wheel still zooms. Build mode is always building-centred: the view never follows the crane or
	/// the chef (no edge scrolling).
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

	/// <summary>
	/// The own build-mode view is not swapped for the chef yet, or the camera's change to the chef is
	/// still running (the host's day start waits for it, bounded: <see cref="Crane.CraneMath.DayStartCameraHold"/>).
	/// </summary>
	public static bool SettlingFromBuildMode
	{
		get
		{
			PointerCamera cam = Instance;
			if (cam == null || !cam.isActiveAndEnabled)
			{
				return false;
			}
			return OwnCraneActive() || (cam.FocusQuick.Active && cam.FocusTrack);
		}
	}

	public float ZoomTarget = 1f;

	public float Zoom = 1f;

	/// <summary>Camera mode of the local player this frame (editor over build mode over normal play).</summary>
	public CameraMode ActiveMode { get; private set; }

	/// <summary>Accepted X presses (self-test).</summary>
	public int XToggles { get; private set; }

	private bool EditCentrePending;

	private Vector3 LastPlayer;

	/// <summary>Where the local player (chef or crane) is, as the camera saw it last frame (self-test).</summary>
	public Vector3 CentreTarget => LastPlayer;

	/// <summary>Time the local player was last seen (a view swap leaves a frame or two without one).</summary>
	private float LastPlayerTime = -10f;

	/// <summary>How long the last player position is kept when no local player view exists (chef / crane view swap).</summary>
	public const float PlayerGrace = 0.5f;

	/// <summary>
	/// A player position that moves farther than <see cref="JumpDistance"/> + <see cref="JumpSpeed"/> x frame time
	/// in one frame is a jump (chef / crane view swap, teleport): a quick change, not a glide.
	/// </summary>
	public const float JumpDistance = 0.2f;

	public const float JumpSpeed = 8f;

	/// <summary>The own camera hands back to the game camera at the game camera's pose (cut, no brain blend).</summary>
	private bool HandBack;

	/// <summary>The own camera went live where the rendered camera was (cut, no brain blend); see <see cref="QuickTween.SeamlessCut"/>.</summary>
	private bool CutIn;

	/// <summary>Frame of the last quick change start.</summary>
	private int QuickFrame = -1;

	/// <summary>Own camera starts that kept the game's blend because they did not start at the rendered pose (self-test).</summary>
	public static int BlendKept { get; private set; }

	/// <summary>Position / angle jump of the last own camera start against the rendered camera (self-test).</summary>
	public string LastStartJump { get; private set; } = "";

	/// <summary>
	/// Gameplay focus: <see cref="Follow"/> is the steady follow (exponential smoothing towards the
	/// target, unchanged feel); when the target changes kind (map / player / build-mode pan) or jumps,
	/// <see cref="FocusQuick"/> carries the view from where it was to the follow point in
	/// <see cref="QuickTween.Seconds"/> (the old code glided there with the follow smoothing, ~0.6 s).
	/// </summary>
	private Vector3 Follow;

	/// <summary>Shown focus minus follow point when the running change started (scaled down by the ease).</summary>
	private Vector3 FocusOffset;

	/// <summary>
	/// The running quick change goes to the chef after a view swap / leaving build mode: its end point is
	/// the live chef, not the smoothed follow point (the new chef view can still be nudged ~0.3 m by the
	/// physics in its first frames; following that with the slow smoothing made the change end late).
	/// </summary>
	private bool FocusTrack;

	private readonly QuickTween FocusQuick = new QuickTween();

	/// <summary>Kind of the gameplay target: -1 none yet, 0 map, 1 player, 2 build-mode pan.</summary>
	private int FocusSource = -1;

	/// <summary>Player position the gameplay target used last frame (jump detection).</summary>
	private Vector3 FocusPlayer;

	/// <summary>Displayed editor blend (0 gameplay pose, 1 top-down); a quick open / close tweens it.</summary>
	private float EditWeight;

	private float EditWeightFrom;

	private readonly QuickTween EditQuick = new QuickTween();

	/// <summary>Editor opened with player centring: the quick open waits for the editor's fit.</summary>
	private bool EditQuickPending;

	private float EditToggleTime;

	/// <summary>Editor focus: a centring change (X, session start) tweens it.</summary>
	private Vector3 EditFocusFrom;

	private readonly QuickTween EditFocusQuick = new QuickTween();

	/// <summary>Quick centring changes started (self-test).</summary>
	public int QuickStarts { get; private set; }

	/// <summary>Why the last quick change started: x, mode, jump, editor-open, editor-close, editor-x (self-test).</summary>
	public string QuickReason { get; private set; } = "";

	/// <summary>Time of the frame before the last quick change started (input frame; self-test).</summary>
	public float QuickStartTime { get; private set; }

	/// <summary>Gameplay focus state in one line (self-test trace).</summary>
	public string QuickDebug => "src=" + FocusSource + " w=" + FocusQuick.Weight.ToString("0.00") + " player=" + FocusPlayer.x.ToString("0.00") + "," + FocusPlayer.z.ToString("0.00") + " follow=" + Follow.x.ToString("0.00") + "," + Follow.z.ToString("0.00") + " focus=" + Focus.x.ToString("0.00") + "," + Focus.z.ToString("0.00") + " edit=" + EditWeight.ToString("0.00") + " base=" + LastBaseDistance.ToString("0.00") + " fit=" + LotFitActive + " zoom=" + Zoom.ToString("0.000") + " live=" + OwnCameraLive + " game=" + (Game != null ? Game.State.FinalPosition.ToString("F2") : "-");

	/// <summary>Time from the editor opening (F8) to the start of its quick change: the editor's own set-up (self-test).</summary>
	public float EditOpenDelay { get; private set; }

	/// <summary>Map-centred gameplay focus this frame (self-test).</summary>
	public Vector3 VanillaFocus { get; private set; }

	private int LastXFrame = -1;

	private void NoteQuick(string reason, float startTime)
	{
		QuickStarts++;
		QuickFrame = Time.frameCount;
		QuickReason = reason;
		QuickStartTime = startTime;
	}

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
		InstallBlendOverride();
	}

	private static CinemachineCore.GetBlendOverrideDelegate PreviousBlendOverride;

	private static bool BlendOverrideInstalled;

	/// <summary>Switches between the game camera and the own camera that were cut instead of blended (self-test).</summary>
	public static int BlendCuts { get; private set; }

	/// <summary>
	/// The Cinemachine brain blends every switch of the live virtual camera (default: 2 s ease-in-out).
	/// When the own camera takes over where the rendered camera was (or a quick change starts there) and
	/// when it hands back at the game camera's pose, the switch is a cut: a blend would turn the 100 ms
	/// centring change into a 2 s glide. A take-over from anywhere else (the lot fit switching on, a zoom
	/// kept from before a scene change) and every other switch keep the game's blend (chained to any
	/// earlier override): a cut there would be a one-frame pop.
	/// </summary>
	private static void InstallBlendOverride()
	{
		if (BlendOverrideInstalled)
		{
			return;
		}
		PreviousBlendOverride = CinemachineCore.GetBlendOverride;
		CinemachineCore.GetBlendOverride = BlendOverride;
		BlendOverrideInstalled = true;
	}

	private static void RemoveBlendOverride()
	{
		if (!BlendOverrideInstalled)
		{
			return;
		}
		if (CinemachineCore.GetBlendOverride == BlendOverride)
		{
			CinemachineCore.GetBlendOverride = PreviousBlendOverride;
		}
		PreviousBlendOverride = null;
		BlendOverrideInstalled = false;
	}

	private static CinemachineBlendDefinition BlendOverride(ICinemachineCamera fromVcam, ICinemachineCamera toVcam, CinemachineBlendDefinition defaultBlend, MonoBehaviour owner)
	{
		CinemachineBlendDefinition blend = defaultBlend;
		try
		{
			if (PreviousBlendOverride != null)
			{
				blend = PreviousBlendOverride(fromVcam, toVcam, defaultBlend, owner);
			}
			PointerCamera me = Instance;
			if (me != null && me.Own != null && me.Game != null && me.SeamlessSwitch(fromVcam, toVcam))
			{
				BlendCuts++;
				return new CinemachineBlendDefinition(CinemachineBlendDefinition.Style.Cut, 0f);
			}
		}
		catch (Exception ex)
		{
			Debug.LogWarning("[FreeBuild] Camera blend override: " + ex.Message);
		}
		return blend;
	}

	/// <summary>Game camera -> own camera when the own camera starts at the rendered pose, or own -> game when both show the same pose.</summary>
	private bool SeamlessSwitch(ICinemachineCamera fromVcam, ICinemachineCamera toVcam)
	{
		if (ReferenceEquals(fromVcam, Game) && ReferenceEquals(toVcam, Own))
		{
			bool cut = CutIn;
			CutIn = false;
			if (!cut)
			{
				BlendKept++;
			}
			return cut;
		}
		if (ReferenceEquals(fromVcam, Own) && ReferenceEquals(toVcam, Game) && HandBack)
		{
			HandBack = false;
			return true;
		}
		return false;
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
		if (Instance == this)
		{
			RemoveBlendOverride();
		}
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
	/// day changes and restarts) and shows a short toast. No-op while the X option is off, and in build
	/// mode (always building-centred: nothing to switch, no toast).
	/// </summary>
	public bool ToggleCentred(CameraMode mode)
	{
		if (!PointerOptions.CentredCameraFeature || !CentreMath.HasChoice(mode))
		{
			return false;
		}
		CentreSetting next = CentreMath.Toggle(PointerOptions.GetCentre(mode), AutoPlayer);
		PointerOptions.SetCentre(mode, next);
		XToggles++;
		LastXFrame = Time.frameCount;
		if (mode == CameraMode.Editor && EditBaseValid)
		{
			ApplyEditCentre(quick: true, "editor-x");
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
	private void ApplyEditCentre(bool quick, string reason)
	{
		EditPan = Centred(CameraMode.Editor) ? new Vector3(LastPlayer.x - EditBaseFocus.x, 0f, LastPlayer.z - EditBaseFocus.z) : Vector3.zero;
		ClampPan();
		// Shown editor focus moves to the new centre in 100 ms (not with the slow pan smoothing).
		if (quick && EditNowValid && EditWeight > 0f && FlatDistance(EditFocusNow, EditBaseFocus + EditPan) > 0.05f)
		{
			EditFocusFrom = EditFocusNow;
			EditFocusQuick.Start();
			NoteQuick(reason, Time.unscaledTime - Mathf.Min(Time.unscaledDeltaTime, QuickTween.MaxFirstStep));
		}
	}

	private static float FlatDistance(Vector3 a, Vector3 b)
	{
		a.y = 0f;
		b.y = 0f;
		return Vector3.Distance(a, b);
	}

	/// <summary>Self-test: the shown zoom jumps to <paramref name="zoom"/> (as if kept from before a scene change) while the target stays.</summary>
	internal void TestSetShownZoom(float zoom)
	{
		Zoom = zoom;
	}

	public void SetZoomTarget(float zoom)
	{
		ZoomTarget = Mathf.Clamp(zoom, PointerMath.WheelMinZoom, PointerMath.WheelMaxZoom);
	}

	private void Tick(float dt)
	{
		EditFramed = false;
		EditFitDistance = 0f;
		bool zoomFeature = PointerOptions.CameraZoom;
		bool centreFeature = PointerOptions.CentredCameraFeature;
		bool gameCamera = FindGameCamera();
		bool seen = LocalPlayers.TryAverageLocalPosition(out var player);
		if (seen)
		{
			LastPlayerTime = Time.unscaledTime;
		}
		else if (gameCamera && Time.unscaledTime - LastPlayerTime < PlayerGrace)
		{
			// Chef <-> crane view swap (Tab, K, day start): no own player view for a frame or two. Keep the
			// last position instead of dropping the own camera (that cut back to the vanilla pose and glided
			// to the player again).
			player = LastPlayer;
			seen = true;
		}
		if (!gameCamera || !seen)
		{
			Deactivate();
			SizeKnown = false;
			EditBlend = 0f;
			EditWeight = 0f;
			EditQuick.Stop();
			EditQuickPending = false;
			WasEditing = false;
			FocusSource = -1;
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
		bool editToggled = editing != WasEditing;
		if (editToggled)
		{
			EditToggleTime = Time.unscaledTime - dt;
		}
		WasEditing = editing;
		EditOverride = editing;
		// A local Tab out of build mode moves the camera at once, not after the host's toggle + view swap.
		bool buildMode = OwnCraneActive() && !LeavingPredicted();
		CameraMode mode = CentreMath.Active(editing, buildMode);
		ActiveMode = mode;
		// Any own crane (keyboard + mouse: WASD pans; gamepad / speedrun mode: the right stick pans).
		bool crane = !editing && buildMode;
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
				ZoomTarget = PointerMath.ZoomStep(ZoomTarget, notches, PointerMath.WheelMinZoom, PointerMath.WheelMaxZoom);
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
		VanillaFocus = vanillaFocus;
		if (!FocusValid)
		{
			Focus = vanillaFocus;
			Follow = vanillaFocus;
			FocusQuick.Stop();
			FocusValid = true;
		}
		switch (Crane.CraneMath.PanCarry(crane, WasCrane, editing, editing && CraneUnderEditor(), ref CraneCarry))
		{
		case Crane.CraneMath.PanStep.Start:
			// Entering build mode: building-centred (no pan), also from a player-centred view.
			CranePan = Vector3.zero;
			break;
		case Crane.CraneMath.PanStep.Reset:
			CranePan = Vector3.zero;
			break;
		}
		WasCrane = crane;
		if (crane)
		{
			CraneInputTick(dt, rotation, vanillaFocus, t * Zoom);
		}
		CraneFocus = vanillaFocus + CranePan;
		// Gameplay pose under the editor too: the one of the mode the editor returns to.
		bool panView = crane || (editing && CraneCarry);
		bool centred = !panView && Centred(buildMode ? CameraMode.Build : CameraMode.Normal);
		Vector3 wanted = panView ? (vanillaFocus + CranePan) : (centred ? new Vector3(player.x, 0f, player.z) : vanillaFocus);
		UpdateFocus(dt, wanted, player, panView ? 2 : (centred ? 1 : 0));
		float gameDistance = Mathf.Clamp(t * Zoom, MinDistance, (Zoom > PointerMath.MaxZoom + 0.01f) ? MaxEditDistance : MaxDistance);
		Vector3 gamePos = Focus - forward * gameDistance;
		bool gameNeeded = LotFitActive || centred || (panView && CranePan.sqrMagnitude > 0.0025f) || Mathf.Abs(Zoom - 1f) > 0.002f || Mathf.Abs(zoomGoal - 1f) > 0.002f || (Focus - vanillaFocus).sqrMagnitude > 0.0025f;
		// Editor pose: straight down from above the lot, screen-up = the gameplay view direction.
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
					ApplyEditCentre(quick: true, null);
				}
				EditInputTick(dt, topDown);
			}
		}
		UpdateEditBlend(dt, editing, editToggled, centred);
		if (EditWeight > 0f && EditBaseValid)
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
			// Eased, so a growing lot or a pan never jumps; a centring change (X, session start) takes 100 ms.
			float k = PointerMath.Damp(0f, 1f, 12f, dt);
			if (EditFocusQuick.Active)
			{
				EditFocusNow = Vector3.Lerp(EditFocusFrom, focusGoal, EditFocusQuick.Step(dt));
			}
			else
			{
				EditFocusNow = Vector3.Lerp(EditFocusNow, focusGoal, k);
			}
			EditDistanceNow = Mathf.Lerp(EditDistanceNow, editGoal, k);
			float editDistance = EditDistanceNow;
			Vector3 editPos = EditFocusNow + Vector3.up * editDistance;
			float b = EditWeight;
			pos = Vector3.Lerp(gamePos, editPos, b);
			rot = Quaternion.Slerp(rotation, topDown, b);
			distance = Mathf.Lerp(gameDistance, editDistance, b);
			EditFramed = editing && EditWeight >= 1f;
			EditFitDistance = EditBaseDistance;
		}
		else
		{
			// No fit available (HUD or lot missing): stay on the gameplay pose.
			EditBlend = 0f;
			EditWeight = 0f;
			EditQuick.Stop();
			EditFocusQuick.Stop();
		}
		LensSettings lens = state.Lens;
		float baseFar = GameBaseFar();
		lens.FarClipPlane = baseFar;
		VanillaFar = baseFar;
		// Vanilla framing of a big lot reaches past the vanilla far plane: lengthen the game camera's
		// own far plane (in its lens; the game camera stays the live one).
		float depth = RequiredDepth(from, rotation, lens.FieldOfView);
		SetGameFar(depth > baseFar ? RequiredFar(depth, baseFar) : baseFar);
		bool needed = gameNeeded || EditWeight > 0f;
		if (!needed)
		{
			Focus = vanillaFocus;
			Follow = vanillaFocus;
			FocusQuick.Stop();
			// Same pose as the game camera (map-centred, zoom 1): the brain may cut.
			HandBack = OwnCameraLive;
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
			// Cut only when the own camera starts where the rendered camera was (a quick change: where it
			// starts). Otherwise (lot fit switching on, a zoom kept from before) keep the game's blend.
			Vector3 startPos = pos;
			Quaternion startRot = rot;
			if (QuickFrame == Time.frameCount)
			{
				Vector3 shownFocus = FocusQuick.Active ? (Follow + FocusOffset) : Focus;
				startPos = shownFocus - forward * gameDistance;
				startRot = rotation;
			}
			Camera main = Camera.main;
			Vector3 renderedPos = main != null ? main.transform.position : from;
			Quaternion renderedRot = main != null ? main.transform.rotation : rotation;
			float jump = Vector3.Distance(startPos, renderedPos);
			float turn = Quaternion.Angle(startRot, renderedRot);
			CutIn = QuickTween.SeamlessCut(jump, turn, gameDistance);
			LastStartJump = jump.ToString("0.00") + "m/" + turn.ToString("0.0") + "deg cut=" + CutIn;
			Own.enabled = true;
			HandBack = false;
		}
		LastFocus = pos + (rot * Vector3.forward) * distance;
		LastDistance = distance;
		LastPosition = pos;
		LastRotation = rot;
		LastFar = far;
	}

	/// <summary>
	/// Gameplay focus. Steady state: <see cref="Follow"/> smooths towards the target exactly as before.
	/// When the target changes kind (X, entering / leaving build mode, the day start leaving build mode)
	/// or the player position jumps (chef / crane view swap), the view goes from where it is to the
	/// follow point in <see cref="QuickTween.Seconds"/>, eased out; the follow point keeps following the
	/// live player meanwhile (after a mode change into the chef: exactly, <see cref="FocusTrack"/>), so the
	/// hand-over at the end is seamless.
	/// </summary>
	private void UpdateFocus(float dt, Vector3 wanted, Vector3 player, int source)
	{
		// Faster than any chef can walk in one frame: the position jumped (crane view -> chef view).
		bool jump = source == 1 && FocusSource == 1 && FlatDistance(player, FocusPlayer) > JumpDistance + JumpSpeed * dt;
		if (source != FocusSource || jump)
		{
			Vector3 shown = Focus;
			Follow = wanted;
			float w = FocusQuick.Weight;
			if (jump && FocusQuick.Active && w < 0.9f)
			{
				// A change is running (e.g. the view swap right after the day start left build mode):
				// aim it at the new position without restarting, so it still ends on time.
				FocusOffset = (shown - Follow) / (1f - w);
			}
			else if (FlatDistance(shown, Follow) > 0.05f)
			{
				FocusOffset = shown - Follow;
				FocusQuick.Start();
				FocusTrack = source == 1 && LastXFrame != Time.frameCount;
				NoteQuick(LastXFrame == Time.frameCount ? "x" : (jump ? "jump" : "mode"), Time.unscaledTime - Mathf.Min(dt, QuickTween.MaxFirstStep));
			}
			else
			{
				FocusQuick.Stop();
				FocusTrack = false;
			}
		}
		FocusSource = source;
		FocusPlayer = player;
		if (FocusTrack && FocusQuick.Active && source == 1)
		{
			// Into the chef after a mode change: end exactly on the live chef (see FocusTrack).
			Follow = wanted;
		}
		else
		{
			FocusTrack = false;
			Follow = Vector3.Lerp(Follow, wanted, PointerMath.Damp(0f, 1f, 8f, dt));
		}
		// Shown = follow point + what is left of the offset it started with (eased out to zero).
		Focus = Follow + FocusOffset * (1f - FocusQuick.Step(dt));
	}

	/// <summary>
	/// Editor blend (0 gameplay pose, 1 top-down). Opening the editor with its centring on the player and
	/// closing it back into a player-centred view take <see cref="QuickTween.Seconds"/> (the opening waits
	/// for the editor's fit, normally a frame or two). Opening on the whole lot and closing into a
	/// map-centred view keep the slow tilt.
	/// </summary>
	private void UpdateEditBlend(float dt, bool editing, bool toggled, bool returnCentred)
	{
		float goal = editing ? 1f : 0f;
		if (toggled)
		{
			EditQuickPending = false;
			if (editing ? Centred(CameraMode.Editor) : returnCentred)
			{
				if (editing)
				{
					EditQuickPending = true;
				}
				else
				{
					StartEditQuick("editor-close", dt);
				}
			}
			else if (EditQuick.Active)
			{
				// A slow change takes over from where the quick one is.
				EditQuick.Stop();
				EditBlend = QuickTween.InverseSmoothStep(EditWeight);
			}
		}
		if (EditQuickPending)
		{
			bool ready = EditBaseValid && !EditRefit && !EditCentrePending;
			if (!editing)
			{
				EditQuickPending = false;
			}
			else if (ready || Time.unscaledTime - EditToggleTime > 0.5f)
			{
				EditQuickPending = false;
				StartEditQuick("editor-open", dt);
			}
			else
			{
				// Hold the gameplay pose until the fit exists.
				return;
			}
		}
		if (EditQuick.Active)
		{
			EditWeight = Mathf.Lerp(EditWeightFrom, goal, EditQuick.Step(dt));
			EditBlend = EditQuick.Active ? QuickTween.InverseSmoothStep(EditWeight) : goal;
			if (!EditQuick.Active)
			{
				EditWeight = goal;
			}
			return;
		}
		EditBlend = PointerMath.Damp(EditBlend, goal, 7f, dt);
		if (Mathf.Abs(EditBlend - goal) < 0.002f)
		{
			EditBlend = goal;
		}
		EditWeight = Mathf.SmoothStep(0f, 1f, EditBlend);
	}

	private void StartEditQuick(string reason, float dt)
	{
		if (Mathf.Abs(EditWeight - (reason == "editor-open" ? 1f : 0f)) < 0.01f)
		{
			return;
		}
		EditWeightFrom = EditWeight;
		EditQuick.Start();
		float start = Time.unscaledTime - Mathf.Min(dt, QuickTween.MaxFirstStep);
		// Opening: the change starts once the editor's fit exists (the editor builds its panels first).
		EditOpenDelay = Mathf.Max(0f, start - EditToggleTime);
		NoteQuick(reason, start);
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
		Vector2 axis = UiBlockers.CardChoiceKeys() ? Vector2.zero : EditInput.PanAxis();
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
	/// Build mode: WASD / arrows (own keyboard + mouse crane; the crane itself stays on the mouse, see
	/// CraneFeature.CraneMovementPrefix) and the gamepad right stick (any crane: a gamepad crane has no
	/// other way to see a lot larger than the screen) move the looked-at point along the screen axes on
	/// the floor, speed proportional to the camera distance (so it feels the same at any zoom), clamped
	/// to the lot.
	/// </summary>
	private void CraneInputTick(float dt, Quaternion rotation, Vector3 vanillaFocus, float distance)
	{
		Vector2 axis = Vector2.zero;
		if (!UiBlockers.OtherUiOpen())
		{
			bool keys = CraneActive();
			Vector2 k = (keys && !UiBlockers.CardChoiceKeys()) ? EditInput.PanAxis() : Vector2.zero;
			Vector2 stick = EditInput.StickPanAxis();
			(float ax, float ay) = Crane.CraneMath.PanInput(k.x, k.y, keys, stick.x, stick.y);
			axis = new Vector2(ax, ay);
		}
		Vector3 right = rotation * Vector3.right;
		Vector3 up = rotation * Vector3.forward;
		Bounds lot = BuildingInfo.Valid ? BuildingInfo.LotWorldBounds : GameInfo.GetCurrentPlayableBounds();
		bool bounded = lot.size.x > 0.01f && lot.size.z > 0.01f;
		(float x, float z) = Crane.CraneMath.Pan(vanillaFocus.x, vanillaFocus.z, CranePan.x, CranePan.z, axis.x, axis.y, right.x, right.z, up.x, up.z, Crane.CraneMath.PanSpeed(distance), dt, bounded ? lot.min.x : 1f, bounded ? lot.max.x : 0f, bounded ? lot.min.z : 1f, bounded ? lot.max.z : 0f);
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

	private static bool LeavingPredicted()
	{
		try
		{
			return Crane.CraneClient.LeavingPredicted;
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
		CutIn = false;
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

	/// <summary>The centring hotkey (F1 → General → Hotkeys, default X), old + new input.</summary>
	private static bool XPressed()
	{
		return global::PlateUpQoL.Core.Input.QolKeys.KeyDown(global::PlateUpQoL.Core.Input.QolKeys.CodeOf(global::PlateUpQoL.Core.Input.QolAction.CentreCamera));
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
