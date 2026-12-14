using System.Collections;
using Kitchen;
using RestaurantFreeBuild.CameraControl;
using RestaurantFreeBuild.Options;
using RestaurantFreeBuild.Pointer;
using Unity.Entities;
using UnityEngine;
using UnityEngine.InputSystem;
using UnityEngine.InputSystem.LowLevel;

namespace RestaurantFreeBuild.Crane;

/// <summary>
/// Last phase of <c>--freebuild-selftest</c> (host, night): camera centring per mode and the day start
/// from build mode, driven by real keys (Tab, X, K, WASD) and the mouse. Normal play and the F8 editor
/// each keep their own centring across every transition (the old code reset the gameplay choice to the
/// automatic value whenever the chef's view was replaced: entering / leaving build mode, day start);
/// build mode is always building-centred (a build-8 Player value included), X does nothing there,
/// the pointer at the screen edge does not scroll, WASD pans. Then K in build mode: the ready bar
/// fills while the player stays in build mode, build mode is left right before the day starts, and
/// the day starts with normal play's centring.
/// Runs the day start, so it is the last phase.
/// </summary>
internal static partial class CraneSelfTest
{
	private const float CentreTolerance = 0.75f;

	/// <summary>Flat distance between the floor point in the middle of the screen and <paramref name="target"/>.</summary>
	private static float ScreenCentreOffset(Vector3 target)
	{
		Camera main = Camera.main;
		if (main == null)
		{
			return float.PositiveInfinity;
		}
		Ray ray = main.ViewportPointToRay(new Vector3(0.5f, 0.5f, 0f));
		if (!new Plane(Vector3.up, Vector3.zero).Raycast(ray, out float enter) || enter <= 0f)
		{
			return float.PositiveInfinity;
		}
		return FlatDistance(ray.GetPoint(enter), target);
	}

	private static string Settings()
	{
		return "normal=" + PointerOptions.GetCentre(CameraMode.Normal) + " build=" + PointerOptions.GetCentre(CameraMode.Build) + " editor=" + PointerOptions.GetCentre(CameraMode.Editor);
	}

	private static bool SettingsAre(CentreSetting normal, CentreSetting build, CentreSetting editor)
	{
		return PointerOptions.GetCentre(CameraMode.Normal) == normal && PointerOptions.GetCentre(CameraMode.Build) == build && PointerOptions.GetCentre(CameraMode.Editor) == editor;
	}

	private static string CamState(PointerCamera cam)
	{
		return "mode=" + cam.ActiveMode + " centred=" + cam.ActiveCentred + " " + Settings() + " xToggles=" + cam.XToggles;
	}

	/// <summary>
	/// The saved option (PreferenceSystem) is written and read back (editor setting; the player's value
	/// is put back). A build-8 build-mode value (Player) is migrated to Map and read as Map.
	/// </summary>
	private static void PersistenceCheck()
	{
		if (!PointerOptions.PreferenceSystemAvailable)
		{
			SelfTest.Line("INFO centring persistence check skipped: PreferenceSystem missing (session-only values)");
			return;
		}
		var memory = PointerOptions.TestCentre;
		PointerOptions.TestCentre = null;
		try
		{
			int? stored = PointerOptions.StoredCentre(CameraMode.Editor);
			CentreSetting old = PointerOptions.GetCentre(CameraMode.Editor);
			CentreSetting other = old == CentreSetting.Player ? CentreSetting.Map : CentreSetting.Player;
			CentreSetting normalBefore = PointerOptions.GetCentre(CameraMode.Normal);
			PointerOptions.SetCentre(CameraMode.Editor, other);
			int? written = PointerOptions.StoredCentre(CameraMode.Editor);
			CentreSetting read = PointerOptions.GetCentre(CameraMode.Editor);
			bool normalSame = PointerOptions.GetCentre(CameraMode.Normal) == normalBefore;
			PointerOptions.SetCentre(CameraMode.Editor, old);
			SelfTest.Check("cam.modes.setting-saved-per-mode", written == (int)other && read == other && normalSame && PointerOptions.GetCentre(CameraMode.Editor) == old, "stored before=" + (stored?.ToString() ?? "-") + " written=" + (written?.ToString() ?? "-") + " read=" + read + " back=" + PointerOptions.GetCentre(CameraMode.Editor) + " normal unchanged=" + normalSame);
			// Build-8 file with build mode on Player: read as Map at once, rewritten as Map by the migration
			// (which runs at registration); writing Player now stores Map.
			int? buildBefore = PointerOptions.StoredCentre(CameraMode.Build);
			bool wrote = PointerOptions.WriteStoredCentre(CameraMode.Build, (int)CentreSetting.Player);
			int? raw = PointerOptions.StoredCentre(CameraMode.Build);
			CentreSetting readOld = PointerOptions.GetCentre(CameraMode.Build);
			int? migratedFrom = PointerOptions.MigrateBuildCentre();
			int? after = PointerOptions.StoredCentre(CameraMode.Build);
			PointerOptions.SetCentre(CameraMode.Build, CentreSetting.Player);
			int? afterSet = PointerOptions.StoredCentre(CameraMode.Build);
			SelfTest.Check("cam.modes.build-setting-migrated", wrote && raw == (int)CentreSetting.Player && readOld == CentreSetting.Map && migratedFrom == (int)CentreSetting.Player && after == (int)CentreSetting.Map && afterSet == (int)CentreSetting.Map && PointerOptions.GetCentre(CameraMode.Build) == CentreSetting.Map, "stored at start=" + (buildBefore?.ToString() ?? "-") + " (migrations at load=" + PointerOptions.BuildCentreMigrations + ") raw=" + (raw?.ToString() ?? "-") + " read=" + readOld + " migrated from=" + (migratedFrom?.ToString() ?? "-") + " after=" + (after?.ToString() ?? "-") + " after writing Player=" + (afterSet?.ToString() ?? "-"));
		}
		finally
		{
			PointerOptions.TestCentre = memory;
		}
	}

	public static IEnumerator CameraModes()
	{
		SelfTest.Line("PHASE camera modes (normal / build / editor centring, K in build mode, day start)");
		PointerCamera cam = PointerCamera.Instance;
		if (!NetChannel.IsAuthority || CraneModeSystem.Current == null || !CraneHost.Preparation || cam == null)
		{
			SelfTest.Line("INFO camera modes phase needs the host at night; skipped (prep=" + CraneHost.Preparation + " cam=" + (cam != null) + ")");
			yield break;
		}
		if (EditMode.IsActive)
		{
			EditMode.Exit(null);
			yield return Wait(0.5f);
		}
		PersistenceCheck();
		PointerOptions.TestCentred = true;
		cam.SetZoomTarget(1f);
		if (!LocalPlayer(out PlayerView view, out int id))
		{
			SelfTest.Check("cam.modes.local-player", ok: false, "no local player view");
			yield break;
		}
		yield return MouseAt(new Vector2(Screen.width * 0.5f, Screen.height * 0.5f));
		if (HostCrane(id) == true)
		{
			CraneHost.RequestToggle(id);
			yield return WaitCrane(id, crane: false, 3f);
		}
		// Normal play player-centred, build mode with a stale build-8 value (Player: must read as Map),
		// editor on the player.
		PointerOptions.SetCentre(CameraMode.Normal, CentreSetting.Player);
		if (PointerOptions.TestCentre != null)
		{
			PointerOptions.TestCentre[CameraMode.Build] = CentreSetting.Player;
		}
		PointerOptions.SetCentre(CameraMode.Editor, CentreSetting.Player);
		yield return Wait(2.5f);
		LocalPlayer(out view, out id);
		float off = ScreenCentreOffset(LocalPlayers.Position(view));
		SelfTest.Check("cam.modes.normal-player-centred", cam.ActiveMode == CameraMode.Normal && cam.ActiveCentred && off < CentreTolerance, CamState(cam) + " centre-to-chef=" + off.ToString("0.00"));
		// Tab: build mode is building-centred (pan starts at the building view, not at the chef); normal's setting stays.
		yield return Keys(0f, Key.Tab);
		yield return WaitCrane(id, crane: true, 3f);
		yield return Wait(1f);
		float buildOff = ScreenCentreOffset(cam.CraneFocus);
		SelfTest.Check("cam.modes.build-always-building-centred", cam.ActiveMode == CameraMode.Build && !cam.ActiveCentred && !cam.Centred(CameraMode.Build) && cam.CranePanning && cam.CranePan.sqrMagnitude < 0.01f && buildOff < CentreTolerance && SettingsAre(CentreSetting.Player, CentreSetting.Map, CentreSetting.Player), CamState(cam) + " pan=" + cam.CranePan.ToString("F2") + " centre-to-building-focus=" + buildOff.ToString("0.00"));
		// X in build mode does nothing: no toggle, no toast, no setting changed, still building-centred.
		int x0 = cam.XToggles;
		Vector3 focusX = cam.CraneFocus;
		yield return Keys(0f, Key.X);
		yield return Wait(0.6f);
		SelfTest.Check("cam.modes.x-in-build-does-nothing", cam.XToggles == x0 && SettingsAre(CentreSetting.Player, CentreSetting.Map, CentreSetting.Player) && !cam.ActiveCentred && cam.ActiveMode == CameraMode.Build && FlatDistance(cam.CraneFocus, focusX) < 0.05f, CamState(cam) + " moved=" + FlatDistance(cam.CraneFocus, focusX).ToString("0.00"));
		// The crane / mouse at the screen edge does not scroll the map (no edge scrolling any more).
		// Zoomed in, so the lot reaches past the screen edge (after the day-end phase's days the whole lot
		// fit on a 1280x720 screen at zoom 1, where an edge band would have nothing to scroll to).
		cam.SetZoomTarget(0.5f);
		yield return Wait(1.5f);
		Camera main = Camera.main;
		Vector3 right = main != null ? main.transform.right : Vector3.right;
		right.y = 0f;
		right.Normalize();
		Vector3 focus0 = cam.CraneFocus;
		yield return MouseAt(new Vector2(Screen.width * 0.97f, Screen.height * 0.5f));
		yield return Wait(1.5f);
		SelfTest.Check("cam.modes.build-pointer-at-edge-does-not-scroll", FlatDistance(cam.CraneFocus, focus0) < 0.05f && !cam.ActiveCentred, "pointer at 97% / 50%: moved=" + FlatDistance(cam.CraneFocus, focus0).ToString("0.00"));
		yield return SelfTest.Shot("36-build-mode-building-centred");
		yield return MouseAt(new Vector2(Screen.width * 0.5f, Screen.height * 0.5f));
		yield return Wait(0.5f);
		// WASD pans the map (D = screen right), the view stays building-centred (focus = building view + pan).
		Vector3 focus1 = cam.CraneFocus;
		yield return Keys(0.5f, Key.D);
		yield return Wait(0.5f);
		float panned = Vector3.Dot(cam.CraneFocus - focus1, right);
		SelfTest.Check("cam.modes.build-wasd-pans", panned > 0.3f && cam.ActiveMode == CameraMode.Build && !cam.ActiveCentred && cam.CranePanning, "D moved right=" + panned.ToString("0.00") + " " + CamState(cam));
		yield return Keys(0.5f, Key.A);
		yield return Wait(0.3f);
		// Gamepad build mode (no WASD pan, no mouse): the right stick pans the map. Emulated: the own
		// crane counts as not mouse-driven (the gamepad / speedrun-mode path) and the stick is injected.
		CraneClient.TestNotMouse = true;
		yield return Wait(0.3f);
		bool padPath = !CraneClient.CameraPanActive && CraneClient.OwnCrane && cam.CranePanning && cam.ActiveMode == CameraMode.Build && !cam.ActiveCentred;
		Vector3 focus2 = cam.CraneFocus;
		EditInput.TestStick = new Vector2(0.1f, 0.1f);
		yield return Wait(0.4f);
		float deadMoved = FlatDistance(cam.CraneFocus, focus2);
		EditInput.TestStick = new Vector2(1f, 0f);
		yield return Wait(0.5f);
		EditInput.TestStick = null;
		yield return Wait(0.3f);
		float padPanned = Vector3.Dot(cam.CraneFocus - focus2, right);
		SelfTest.Check("cam.modes.build-gamepad-stick-pans", padPath && deadMoved < 0.02f && padPanned > 0.3f && cam.CranePanning && !cam.ActiveCentred && cam.ActiveMode == CameraMode.Build, "not-mouse path=" + padPath + " dead-zone moved=" + deadMoved.ToString("0.00") + " stick right moved=" + padPanned.ToString("0.00") + " " + CamState(cam));
		EditInput.TestStick = new Vector2(-1f, 0f);
		yield return Wait(0.5f);
		EditInput.TestStick = null;
		CraneClient.TestNotMouse = false;
		yield return Wait(0.3f);
		cam.SetZoomTarget(1f);
		yield return Wait(1.5f);
		// F8 over build mode: the editor's own setting (player): top-down view over the crane.
		EditMode.RequestEnter();
		yield return Wait(2f);
		Vector3 editFocus = cam.EditBaseFocus + cam.EditPan;
		float editOff = FlatDistance(editFocus, cam.CentreTarget);
		SelfTest.Check("cam.modes.editor-uses-editor-setting", EditMode.IsActive && cam.ActiveMode == CameraMode.Editor && cam.ActiveCentred && cam.EditFramed && editOff < 0.5f, CamState(cam) + " editor focus to player=" + editOff.ToString("0.00"));
		yield return SelfTest.Shot("37-editor-player-centred");
		// X in the editor: whole lot (no pan); the other modes keep theirs.
		yield return Keys(0f, Key.X);
		yield return Wait(1f);
		SelfTest.Check("cam.modes.x-in-editor-changes-editor-only", EditMode.IsActive && SettingsAre(CentreSetting.Player, CentreSetting.Map, CentreSetting.Map) && cam.EditPan.sqrMagnitude < 1e-4f, CamState(cam) + " pan=" + cam.EditPan);
		EditMode.Exit(null);
		yield return Wait(1.5f);
		SelfTest.Check("cam.modes.editor-exit-back-to-build-setting", !EditMode.IsActive && cam.ActiveMode == CameraMode.Build && !cam.ActiveCentred && cam.CranePanning, CamState(cam));
		// Tab back to the chef: normal play's player-centred view survives the view swap (the old reset).
		yield return Keys(0f, Key.Tab);
		yield return WaitCrane(id, crane: false, 3f);
		yield return Wait(2.5f);
		LocalPlayer(out view, out id);
		off = view != null ? ScreenCentreOffset(LocalPlayers.Position(view)) : float.PositiveInfinity;
		SelfTest.Check("cam.modes.back-to-normal-keeps-player-centred", cam.ActiveMode == CameraMode.Normal && cam.PlayerCentred && PointerOptions.GetCentre(CameraMode.Normal) == CentreSetting.Player && off < CentreTolerance, CamState(cam) + " centre-to-chef=" + off.ToString("0.00"));
		// F8 from normal play: the editor's setting is now the whole lot.
		EditMode.RequestEnter();
		yield return Wait(2f);
		SelfTest.Check("cam.modes.editor-from-normal-uses-editor-setting", EditMode.IsActive && cam.ActiveMode == CameraMode.Editor && !cam.ActiveCentred && cam.EditFramed && cam.EditPan.sqrMagnitude < 1e-4f, CamState(cam) + " pan=" + cam.EditPan);
		EditMode.Exit(null);
		yield return Wait(2f);
		SelfTest.Check("cam.modes.editor-exit-back-to-normal-setting", !EditMode.IsActive && cam.ActiveMode == CameraMode.Normal && cam.PlayerCentred && cam.EditBlend == 0f, CamState(cam));
		// Into build mode again, then K: ready in build mode, the day starts.
		yield return Keys(0f, Key.Tab);
		yield return WaitCrane(id, crane: true, 3f);
		yield return Wait(0.8f);
		SelfTest.Check("cam.modes.build-again", HostCrane(id) == true && cam.ActiveMode == CameraMode.Build, CamState(cam));
		yield return PausedBuildMode(id, cam);
		yield return DayStart(id, cam);
	}

	/// <summary>
	/// Pause request in build mode (Esc). Vanilla never pauses at night (PreventPausesAtNight adds a
	/// CGamePauseBlock), so normally nothing happens; if a pause does go through (another mod), vanilla
	/// skips the crane's UpdateMovement and the crane mark is held by the pause state instead. Either way
	/// build mode's setting and the WASD pan stay.
	/// </summary>
	private static IEnumerator PausedBuildMode(int id, PointerCamera cam)
	{
		EntityManager? em = PointerNet.GameWorld?.EntityManager;
		if (em == null)
		{
			SelfTest.Line("INFO paused build mode check skipped: no game world");
			yield break;
		}
		// A small WASD pan first, so a reset would show.
		yield return Keys(0.4f, Key.D);
		yield return Wait(0.5f);
		Vector3 pan0 = cam.CranePan;
		int holds0 = CraneClient.PauseHolds;
		Entity pause = em.Value.CreateEntity(typeof(CGamePauseRequest));
		bool paused = false;
		bool modeKept = true;
		try
		{
			float end = Time.realtimeSinceStartup + 1.5f;
			while (Time.realtimeSinceStartup < end)
			{
				paused |= Time.timeScale == 0f;
				if (cam.ActiveMode != CameraMode.Build || !cam.CranePanning || cam.ActiveCentred)
				{
					modeKept = false;
				}
				yield return null;
			}
		}
		finally
		{
			if (em.Value.Exists(pause))
			{
				em.Value.DestroyEntity(pause);
			}
		}
		SelfTest.Check("cam.modes.pause-request-keeps-build-setting", modeKept && cam.ActiveMode == CameraMode.Build && (!paused || CraneClient.PauseHolds > holds0) && FlatDistance(cam.CranePan, pan0) < 0.05f, "paused (vanilla: never at night)=" + paused + " kept=" + modeKept + " " + CamState(cam) + " holds=" + (CraneClient.PauseHolds - holds0) + " pan moved=" + FlatDistance(cam.CranePan, pan0).ToString("0.00"));
		yield return Wait(1f);
		SelfTest.Check("cam.modes.unpaused-still-build-mode", Time.timeScale > 0f && HostCrane(id) == true && cam.ActiveMode == CameraMode.Build, "timeScale=" + Time.timeScale + " " + CamState(cam));
	}

	/// <summary>K in build mode until the day starts: build mode until the last moment, then the chef with normal play's centring.</summary>
	private static IEnumerator DayStart(int id, PointerCamera cam)
	{
		string blocking = BlockingWarning();
		StartDayWarningView sv = CraneFeature.LastView;
		int passed0 = CraneFeature.DayStartsPassed;
		int left0 = CraneFeature.LeftAtDayStart;
		bool forced = false;
		if (blocking == null && sv != null)
		{
			CraneFeature.SetReady(sv, id, value: false);
			yield return Wait(0.3f);
			InputSystem.QueueStateEvent(KeyboardDevice, new KeyboardState(Key.K));
		}
		else
		{
			// A vanilla warning blocks the ready (as for the chef): start the day the way the game's
			// own "start anyway" does, through the same StartNewDay frame.
			SelfTest.Line("INFO day start forced (STriggerStartDay): " + (blocking ?? "no start-day view"));
			forced = true;
			PointerNet.GameWorld?.EntityManager.CreateEntity(typeof(StartNewDay.STriggerStartDay));
		}
		int releaseFrame = Time.frameCount + 3;
		bool craneUntilHold = true;
		int readyCraneFrames = 0;
		float progress = 0f;
		float end = Time.realtimeSinceStartup + 20f;
		while (Time.realtimeSinceStartup < end && CraneFeature.DayStartsPassed == passed0)
		{
			yield return null;
			if (Time.frameCount == releaseFrame)
			{
				InputSystem.QueueStateEvent(KeyboardDevice, new KeyboardState());
			}
			if (CraneFeature.DayStartsPassed != passed0)
			{
				break;
			}
			bool crane = HostCrane(id) == true;
			if (!crane && CraneFeature.LeftAtDayStart == left0)
			{
				// Left build mode before the day-start hook took it away.
				craneUntilHold = false;
			}
			if (crane && sv != null && CraneFeature.IsReady(sv, id))
			{
				readyCraneFrames++;
				progress = Mathf.Max(progress, CraneFeature.ReadyProgress(sv));
			}
		}
		InputSystem.QueueStateEvent(KeyboardDevice, new KeyboardState());
		bool started = CraneFeature.DayStartsPassed > passed0;
		SelfTest.Check("cam.day.started", started, "forced=" + forced + " passed=" + (CraneFeature.DayStartsPassed - passed0) + " shown=" + PrimaryWarning());
		SelfTest.Check("cam.day.k-keeps-build-mode-until-start", craneUntilHold && (forced || (readyCraneFrames > 0 && progress > 0.5f)), "build mode until the hold=" + craneUntilHold + " ready frames in build mode=" + readyCraneFrames + " bar=" + progress.ToString("0.00"));
		SelfTest.Check("cam.day.build-mode-left-right-before-start", CraneFeature.LeftAtDayStart > left0 && CraneFeature.CranesAtLastStart == 0 && CraneFeature.CraneViewsAtLastStart == 0, "left=" + (CraneFeature.LeftAtDayStart - left0) + " cranes at start=" + CraneFeature.CranesAtLastStart + " crane views at start=" + CraneFeature.CraneViewsAtLastStart + " held frames=" + CraneFeature.HeldBeforeLastStart);
		if (!started)
		{
			yield break;
		}
		float dayEnd = Time.realtimeSinceStartup + 10f;
		while (Time.realtimeSinceStartup < dayEnd && GameInfo.IsPreparationTime)
		{
			yield return null;
		}
		yield return Wait(3f);
		bool chef = LocalPlayer(out PlayerView view, out int nowId) && HostCrane(id) == false && !CraneClient.IsLocalCrane(id);
		SelfTest.Check("cam.day.chef-when-day-runs", !GameInfo.IsPreparationTime && chef, "prep=" + GameInfo.IsPreparationTime + " host crane=" + HostCrane(id) + " local crane=" + CraneClient.IsLocalCrane(id));
		float off = view != null ? ScreenCentreOffset(LocalPlayers.Position(view)) : float.PositiveInfinity;
		SelfTest.Check("cam.day.keeps-normal-centring", cam.ActiveMode == CameraMode.Normal && cam.PlayerCentred && PointerOptions.GetCentre(CameraMode.Normal) == CentreSetting.Player && off < CentreTolerance, CamState(cam) + " centre-to-chef=" + off.ToString("0.00") + " player=" + nowId);
		yield return SelfTest.Shot("38-day-started-player-centred");
	}
}
