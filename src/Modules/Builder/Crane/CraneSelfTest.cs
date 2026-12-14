using System;
using System.Collections;
using System.Collections.Generic;
using System.Linq;
using HarmonyLib;
using Kitchen;
using RestaurantFreeBuild.CameraControl;
using RestaurantFreeBuild.Pointer;
using Unity.Collections;
using Unity.Entities;
using UnityEngine;
using UnityEngine.InputSystem;
using UnityEngine.InputSystem.LowLevel;

namespace RestaurantFreeBuild.Crane;

/// <summary>
/// Self-test of the build-mode features (part of <c>--freebuild-selftest</c>), driven through real
/// Input System events (Tab, L, K, WASD, mouse): pure checks offline; at the start of the night
/// (host / single player) automatic build mode, no excavator, Tab back to the chef (the other phases
/// need the chef); at the end Tab into build mode, hold L ignored, WASD pans the camera while the
/// crane stays on the mouse, pan clamped to the lot, wheel zoom, F8 editor next to build mode, and
/// K = ready inside build mode (taken back with a second K, so the day does not start yet). The
/// camera-mode / day-start phase is in CraneCameraSelfTest.cs.
/// </summary>
internal static partial class CraneSelfTest
{
	private static Mouse MouseDevice => Mouse.current;

	private static Keyboard KeyboardDevice => Keyboard.current;

	public static void PureChecks()
	{
		List<string> fails = CraneMath.SelfCheck();
		SelfTest.Check("offline.crane-math", fails.Count == 0, string.Join(",", fails));
		List<string> f8 = UiText.RowsContaining("F8");
		SelfTest.Check("offline.no-f8-hint-texts", f8.Count == 0, string.Join(",", f8));
		SelfTest.Check("crane.patches-applied", CraneFeature.Patched.Count == CraneFeature.PatchCount, string.Join(",", CraneFeature.Patched));
		SelfTest.Check("offline.crane-warning-text", !UiText.Get("crane.warning.desc").Contains("F8") && UiText.Get("crane.warning.desc").Contains("Tab"), UiText.Get("crane.warning.desc"));
		List<string> centre = CentreMath.SelfCheck();
		SelfTest.Check("offline.centre-math", centre.Count == 0, string.Join(",", centre));
		SelfTest.Check("crane.ready-in-build-mode-patched", CraneFeature.ReadyInBuildMode, string.Join(",", CraneFeature.Patched));
	}

	private static IEnumerator Keys(float hold, params Key[] keys)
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

	private static IEnumerator MouseAt(Vector2 position, float scroll = 0f)
	{
		InputSystem.QueueStateEvent(MouseDevice, new MouseState
		{
			position = position,
			scroll = new Vector2(0f, scroll)
		});
		yield return null;
		yield return null;
	}

	private static IEnumerator Wait(float seconds)
	{
		float end = Time.realtimeSinceStartup + seconds;
		while (Time.realtimeSinceStartup < end)
		{
			yield return null;
		}
	}

	private static bool LocalPlayer(out PlayerView view, out int id)
	{
		view = LocalPlayers.Local().OrderByDescending(v => LocalPointer.IsKeyboard(LocalPlayers.PlayerId(v))).FirstOrDefault();
		id = view != null ? LocalPlayers.PlayerId(view) : 0;
		return view != null;
	}

	private static bool? HostCrane(int id)
	{
		return CraneModeSystem.Current?.IsCrane(id);
	}

	/// <summary>Waits until the host's build-mode flag of the player equals <paramref name="crane"/>.</summary>
	private static IEnumerator WaitCrane(int id, bool crane, float seconds)
	{
		float end = Time.realtimeSinceStartup + seconds;
		while (Time.realtimeSinceStartup < end && HostCrane(id) != crane)
		{
			yield return null;
		}
		// The view switch (chef <-> crane) follows a few frames later.
		float viewEnd = Time.realtimeSinceStartup + 2f;
		while (Time.realtimeSinceStartup < viewEnd && CraneClient.IsLocalCrane(id) != crane)
		{
			yield return null;
		}
		yield return Wait(0.3f);
	}

	/// <summary>Where the mouse points on the floor (as vanilla's crane targeting computes it).</summary>
	private static bool MouseGround(out Vector3 point)
	{
		point = default(Vector3);
		Camera cam = Camera.main;
		if (cam == null)
		{
			return false;
		}
		Ray ray = cam.ScreenPointToRay(EditInput.MousePosition);
		if (!new Plane(Vector3.up, Vector3.zero).Raycast(ray, out float enter) || enter <= 0f)
		{
			return false;
		}
		point = ray.GetPoint(enter);
		if (!GameInfo.GetCurrentPlayableBounds().Contains(point))
		{
			point = GameInfo.RestrictToPlayableBounds(point);
		}
		return true;
	}

	private static Vector3 CraneTarget(PlayerView view)
	{
		PlayerMovementComponent m = LocalPlayers.Movement(view);
		return m != null ? m.GetCurrentPosition() : view.transform.position;
	}

	private static float FlatDistance(Vector3 a, Vector3 b)
	{
		a.y = 0f;
		b.y = 0f;
		return Vector3.Distance(a, b);
	}

	/// <summary>Start of the night: automatic build mode, no excavator, then Tab back to the chef for the other phases.</summary>
	public static IEnumerator NightStart()
	{
		SelfTest.Line("PHASE build mode (night start)");
		if (!NetChannel.IsAuthority)
		{
			SelfTest.Line("INFO build mode checks need the host / single player; skipped");
			yield break;
		}
		PlayerView view = null;
		int id = 0;
		float end = Time.realtimeSinceStartup + 5f;
		while (Time.realtimeSinceStartup < end && (!LocalPlayer(out view, out id) || CraneModeSystem.Current == null || HostCrane(id) != true))
		{
			yield return null;
		}
		if (view == null)
		{
			SelfTest.Check("crane.local-player", ok: false, "no local player view");
			yield break;
		}
		SelfTest.Line("INFO crane player=" + id + " keyboard=" + LocalPointer.IsKeyboard(id) + " speedrun=" + CraneClient.SpeedrunMode + " autoEntered=" + CraneHost.AutoEntered);
		SelfTest.Check("crane.auto-build-mode-at-night", HostCrane(id) == true && CraneHost.AutoEntered > 0, "host=" + HostCrane(id) + " auto=" + CraneHost.AutoEntered + " prep=" + CraneHost.Preparation);
		yield return WaitCrane(id, crane: true, 2f);
		SelfTest.Check("crane.local-view-is-crane", CraneClient.IsLocalCrane(id), LocalPlayers.Movement(view)?.GetType().Name ?? "-");
		int explainers = CraneModeSystem.Current.CountExplainers();
		SelfTest.Check("crane.no-excavator", explainers == 0, "explainers=" + explainers + " removed=" + CraneHost.ExplainersRemoved + " skips=" + CraneFeature.ExplainerSkips);
		SelfTest.Check("crane.explainer-system-skipped", CraneFeature.ExplainerSkips > 0 || !CraneFeature.Patched.Contains("CreateCraneExplainer.OnUpdate"), "skips=" + CraneFeature.ExplainerSkips);
		SelfTest.Check("crane.host-system-started", CraneHost.RunStarts > 0, "starts=" + CraneHost.RunStarts);
		// "Players in build mode" is not raised any more (it cleared every ready tick): K readies up
		// inside build mode, build mode ends right before the day starts.
		SelfTest.Line("INFO vanilla build-mode warning: " + (CraneFeature.VanillaWarningText() ?? "-"));
		float warnEnd = Time.realtimeSinceStartup + 3f;
		while (Time.realtimeSinceStartup < warnEnd && CraneFeature.WarningSuppressed == 0)
		{
			yield return null;
		}
		string level = CraneWarningLevel();
		SelfTest.Check("crane.no-build-mode-warning", CraneFeature.WarningSuppressed > 0 && level == WarningLevel.Safe.ToString() && HostCrane(id) == true, "suppressed=" + CraneFeature.WarningSuppressed + " level=" + level + " shown=" + PrimaryWarning());
		// Keyboard players are pushed to every game instance (their WASD must not push remote cranes).
		float pushEnd = Time.realtimeSinceStartup + 5f;
		while (Time.realtimeSinceStartup < pushEnd && !CraneClient.RemoteKeyboard.IsKeyboard(id, Time.realtimeSinceStartup))
		{
			yield return null;
		}
		SelfTest.Check("crane.keyboard-players-pushed", !LocalPointer.IsKeyboard(id) || CraneClient.RemoteKeyboard.IsKeyboard(id, Time.realtimeSinceStartup), string.Join(",", CraneClient.RemoteKeyboard.Active(Time.realtimeSinceStartup)));
		yield return SelfTest.Shot("30-build-mode-night-start");
		yield return Keys(0f, Key.Tab);
		yield return WaitCrane(id, crane: false, 3f);
		SelfTest.Check("crane.tab-to-character", HostCrane(id) == false && !CraneClient.IsLocalCrane(id), "host=" + HostCrane(id) + " requests=" + CraneClient.TabRequests);
		yield return SelfTest.Shot("31-tab-character");
	}

	/// <summary>Pointer sub-mode: the pointer checks need the chef, not the crane.</summary>
	public static IEnumerator EnsureCharacter()
	{
		if (!NetChannel.IsAuthority || !LocalPlayer(out _, out int id) || HostCrane(id) != true)
		{
			yield break;
		}
		CraneHost.RequestToggle(id);
		yield return WaitCrane(id, crane: false, 3f);
		SelfTest.Line("INFO left build mode for the pointer checks: crane=" + HostCrane(id));
	}

	/// <summary>Is the local player in build mode right now (host view)?</summary>
	public static bool InBuildMode()
	{
		return NetChannel.IsAuthority && LocalPlayer(out _, out int id) && HostCrane(id) == true;
	}

	/// <summary>Undoes <see cref="EnsureCharacter"/> for a phase that found the player in build mode.</summary>
	public static IEnumerator ReturnToBuildMode()
	{
		if (!NetChannel.IsAuthority || !LocalPlayer(out _, out int id) || HostCrane(id) != false)
		{
			yield break;
		}
		CraneHost.RequestToggle(id);
		yield return WaitCrane(id, crane: true, 3f);
		SelfTest.Line("INFO back in build mode for the next phase: crane=" + HostCrane(id));
	}

	/// <summary>End of the night phases: Tab / hold L / WASD pan / mouse / F8 / K.</summary>
	public static IEnumerator Run()
	{
		SelfTest.Line("PHASE build mode (Tab, L, WASD, mouse, F8, K)");
		if (!NetChannel.IsAuthority || CraneModeSystem.Current == null || !CraneHost.Preparation)
		{
			SelfTest.Line("INFO build mode phase needs the host at night; skipped (prep=" + CraneHost.Preparation + ")");
			yield break;
		}
		if (EditMode.IsActive)
		{
			EditMode.Exit(null);
			yield return Wait(0.5f);
		}
		if (!LocalPlayer(out PlayerView view, out int id))
		{
			SelfTest.Check("crane.local-player", ok: false, "no local player view");
			yield break;
		}
		PointerCamera cam = PointerCamera.Instance;
		yield return MouseAt(new Vector2(Screen.width * 0.5f, Screen.height * 0.5f));
		// Tab: chef -> build mode.
		if (HostCrane(id) == true)
		{
			CraneHost.RequestToggle(id);
			yield return WaitCrane(id, crane: false, 3f);
		}
		// Gamepad hold (vanilla ActivateCraneModeViaPing) enters build mode even without the HQ upgrade.
		yield return GamepadHold(id);
		yield return Keys(0f, Key.Tab);
		yield return WaitCrane(id, crane: true, 3f);
		LocalPlayer(out view, out id);
		SelfTest.Check("crane.tab-to-build", HostCrane(id) == true && CraneClient.IsLocalCrane(id), "host=" + HostCrane(id) + " view=" + CraneClient.IsLocalCrane(id));
		SelfTest.Check("crane.keyboard-registered", CraneHost.Keyboard.IsKeyboard(id, Time.realtimeSinceStartup));
		// Holding L (ping) no longer toggles for keyboard players.
		yield return Keys(1.2f, Key.L);
		yield return Wait(0.5f);
		SelfTest.Check("crane.hold-l-does-not-toggle", HostCrane(id) == true, "host=" + HostCrane(id));
		if (HostCrane(id) != true)
		{
			CraneHost.RequestToggle(id);
			yield return WaitCrane(id, crane: true, 3f);
		}
		LocalPlayer(out view, out id);
		// WASD pans the camera; the crane stays under the (still) mouse.
		yield return Wait(0.5f);
		SelfTest.Check("crane.camera-pan-mode", cam != null && cam.CranePanning, "cam=" + (cam != null));
		if (cam == null)
		{
			yield break;
		}
		Vector3 right = Camera.main.transform.right;
		right.y = 0f;
		right.Normalize();
		Vector3 pan0 = cam.CranePan;
		Vector3 camPos0 = Camera.main.transform.position;
		yield return Keys(0.6f, Key.D);
		Vector3 pan1 = cam.CranePan;
		yield return Wait(1f);
		float moved = Vector3.Dot(pan1 - pan0, right);
		float camMoved = Vector3.Dot(Camera.main.transform.position - camPos0, right);
		SelfTest.Check("crane.wasd-pans-camera", moved > 1f && camMoved > 0.5f, "pan=" + moved.ToString("0.00") + " camera=" + camMoved.ToString("0.00"));
		yield return SelfTest.Shot("32-build-mode-pan");
		bool ground = MouseGround(out Vector3 point);
		Vector3 target = CraneTarget(view);
		SelfTest.Check("crane.follows-mouse-after-pan", ground && FlatDistance(target, point) < 0.75f, "target=" + target + " mouse=" + point);
		Vector3 targetBefore = CraneTarget(view);
		yield return Keys(0.5f, Key.W);
		yield return Wait(0.6f);
		ground = MouseGround(out point);
		target = CraneTarget(view);
		SelfTest.Check("crane.wasd-does-not-drive-crane", ground && FlatDistance(target, point) < 0.75f, "before=" + targetBefore + " after=" + target + " mouse=" + point);
		yield return MouseAt(new Vector2(Screen.width * 0.3f, Screen.height * 0.4f));
		yield return Wait(0.8f);
		ground = MouseGround(out point);
		target = CraneTarget(view);
		SelfTest.Check("crane.mouse-drives-crane", ground && FlatDistance(target, point) < 0.75f, "target=" + target + " mouse=" + point);
		// Pan clamped to the lot.
		yield return Keys(3f, Key.A);
		Bounds lot = BuildingInfo.Valid ? BuildingInfo.LotWorldBounds : GameInfo.GetCurrentPlayableBounds();
		Vector3 f = cam.CraneFocus;
		SelfTest.Check("crane.pan-clamped-to-lot", f.x >= lot.min.x - 0.01f && f.x <= lot.max.x + 0.01f && f.z >= lot.min.z - 0.01f && f.z <= lot.max.z + 0.01f, "focus=" + f + " lot=" + lot.min + ".." + lot.max);
		// Wheel still zooms.
		float zoom0 = cam.ZoomTarget;
		yield return MouseAt(new Vector2(Screen.width * 0.5f, Screen.height * 0.5f), 120f);
		yield return MouseAt(new Vector2(Screen.width * 0.5f, Screen.height * 0.5f));
		SelfTest.Check("crane.wheel-zooms", !Options.PointerOptions.CameraZoom || Mathf.Abs(cam.ZoomTarget - zoom0) > 0.01f, zoom0 + " -> " + cam.ZoomTarget);
		cam.SetZoomTarget(zoom0);
		yield return Wait(0.8f);
		// F8 editor next to build mode: the editor owns camera and input, the crane is frozen.
		Vector3 panBeforeEditor = cam.CranePan;
		EditMode.RequestEnter();
		yield return Wait(1.5f);
		SelfTest.Check("crane.f8-editor-opens", EditMode.IsActive && cam.EditFramed && !cam.CranePanning, "active=" + EditMode.IsActive + " framed=" + cam.EditFramed + " panning=" + cam.CranePanning);
		Vector3 frozen = CraneTarget(view);
		yield return MouseAt(new Vector2(Screen.width * 0.6f, Screen.height * 0.6f));
		yield return Keys(0f, Key.Tab);
		yield return Wait(0.6f);
		SelfTest.Check("crane.frozen-in-editor", FlatDistance(CraneTarget(view), frozen) < 0.05f, frozen + " -> " + CraneTarget(view));
		SelfTest.Check("crane.tab-ignored-in-editor", HostCrane(id) == true);
		EditMode.Exit(null);
		yield return Wait(1.5f);
		SelfTest.Check("crane.after-editor-pans-again", !EditMode.IsActive && cam.CranePanning && cam.EditBlend == 0f, "panning=" + cam.CranePanning + " blend=" + cam.EditBlend);
		SelfTest.Check("crane.pan-kept-across-editor", FlatDistance(cam.CranePan, panBeforeEditor) < 0.3f, panBeforeEditor + " -> " + cam.CranePan);
		// Vanilla's "can't be ready" rules win over K in build mode (holding an appliance, captured input).
		ReadyRules(id);
		yield return SelfTest.Shot("33-build-mode-after-editor");
		// K = ready inside build mode (the bar fills, build mode stays); K again takes it back.
		yield return ReadyAndCancel(id);
	}

	/// <summary>
	/// K in build mode readies up like the chef (tick + filling bar) and leaves build mode alone; a
	/// second K (vanilla's toggle) takes the ready back before the bar is full: still build mode, the
	/// bar drains, the day does not start.
	/// </summary>
	private static IEnumerator ReadyAndCancel(int id)
	{
		string blocking = BlockingWarning();
		if (blocking != null)
		{
			SelfTest.Line("INFO ready in build mode skipped: the vanilla warning " + blocking + " is shown (as for the chef)");
			yield break;
		}
		StartDayWarningView sv = CraneFeature.LastView;
		if (sv == null)
		{
			SelfTest.Check("crane.k-readies-in-build-mode", ok: false, "no start-day view");
			yield break;
		}
		CraneFeature.SetReady(sv, id, value: false);
		yield return Wait(0.5f);
		int leftBefore = CraneHost.LeftByReady;
		InputSystem.QueueStateEvent(KeyboardDevice, new KeyboardState(Key.K));
		bool readied = false;
		bool craneWhileReady = true;
		float progress = 0f;
		float end = Time.realtimeSinceStartup + 2f;
		int releaseFrame = Time.frameCount + 3;
		while (Time.realtimeSinceStartup < end)
		{
			yield return null;
			if (Time.frameCount == releaseFrame)
			{
				InputSystem.QueueStateEvent(KeyboardDevice, new KeyboardState());
			}
			if (CraneFeature.IsReady(sv, id))
			{
				readied = true;
				craneWhileReady &= HostCrane(id) == true;
				progress = Mathf.Max(progress, CraneFeature.ReadyProgress(sv));
				if (progress > 0.05f && Time.frameCount > releaseFrame)
				{
					break;
				}
			}
		}
		InputSystem.QueueStateEvent(KeyboardDevice, new KeyboardState());
		yield return null;
		yield return null;
		SelfTest.Check("crane.k-readies-in-build-mode", readied && craneWhileReady && HostCrane(id) == true && CraneHost.LeftByReady == leftBefore, "readied=" + readied + " crane=" + HostCrane(id) + " leftByReady=" + (CraneHost.LeftByReady - leftBefore) + " shown=" + PrimaryWarning());
		SelfTest.Check("crane.ready-bar-fills-in-build-mode", progress > 0.05f, "progress=" + progress.ToString("0.00") + " fillSpeed=" + CraneFeature.ReadyFillSpeed(sv).ToString("0.00"));
		yield return SelfTest.Shot("34-k-ready-in-build-mode");
		// K again before the bar is full: ready taken back, still build mode.
		yield return Keys(0f, Key.K);
		yield return Wait(1.5f);
		bool still = HostCrane(id) == true && CraneClient.IsLocalCrane(id);
		SelfTest.Check("crane.k-again-cancels-ready-keeps-build-mode", !CraneFeature.IsReady(sv, id) && still && CraneFeature.ReadyProgress(sv) < 0.01f, "ready=" + CraneFeature.IsReady(sv, id) + " crane=" + still + " progress=" + CraneFeature.ReadyProgress(sv).ToString("0.00"));
		SelfTest.Check("crane.test-did-not-start-day", CraneHost.Preparation && GameInfo.IsPreparationTime && CraneFeature.LeftAtDayStart == 0, "left at day start=" + CraneFeature.LeftAtDayStart);
		yield return SelfTest.Shot("35-k-cancelled-build-mode");
	}

	/// <summary>Level of the "players in build mode" start-day warning now (host).</summary>
	private static string CraneWarningLevel()
	{
		SStartDayWarnings? w = Warnings();
		return w.HasValue ? w.Value.PlayersInCraneMode.ToString() : "none";
	}

	/// <summary>The start-day warning the panel shows now (host).</summary>
	private static string PrimaryWarning()
	{
		SStartDayWarnings? w = Warnings();
		return w.HasValue ? w.Value.Primary.Type.ToString() : "none";
	}

	private static SStartDayWarnings? Warnings()
	{
		try
		{
			World world = PointerNet.GameWorld;
			if (world == null)
			{
				return null;
			}
			using EntityQuery q = world.EntityManager.CreateEntityQuery(ComponentType.ReadOnly<SStartDayWarnings>());
			if (q.CalculateEntityCount() != 1)
			{
				return null;
			}
			return q.GetSingleton<SStartDayWarnings>();
		}
		catch
		{
			return null;
		}
	}

	private static IEnumerator GamepadHold(int id)
	{
		World world = PointerNet.GameWorld;
		ActivateCraneModeViaPing sys = world?.GetExistingSystem<ActivateCraneModeViaPing>();
		SelfTest.Check("crane.hold-postfix-runs", CraneFeature.HoldPostfixRuns > 0, "runs=" + CraneFeature.HoldPostfixRuns);
		if (sys == null || HostCrane(id) != false)
		{
			SelfTest.Line("INFO gamepad hold check skipped (system=" + (sys != null) + " crane=" + HostCrane(id) + ")");
			yield break;
		}
		bool upgrade = false;
		Entity player = Entity.Null;
		try
		{
			EntityManager em = world.EntityManager;
			using (EntityQuery uq = em.CreateEntityQuery(ComponentType.ReadOnly<CUpgradeAdvancedBuildMode>()))
			{
				upgrade = uq.CalculateEntityCount() > 0;
			}
			using EntityQuery pq = em.CreateEntityQuery(ComponentType.ReadOnly<CPlayer>());
			using NativeArray<Entity> es = pq.ToEntityArray(Allocator.Temp);
			foreach (Entity e in es)
			{
				if (em.GetComponentData<CPlayer>(e).ID == id)
				{
					player = e;
				}
			}
			if (player != Entity.Null)
			{
				// Same state as right after vanilla's job saw a completed hold of a player not in build mode.
				HashSet<Entity> toggling = Traverse.Create(sys).Field("TogglingCraneMode").GetValue<HashSet<Entity>>();
				toggling.Add(player);
				int before = CraneFeature.GamepadHoldEntered;
				CraneFeature.HoldPostfix(sys, new HashSet<Entity>());
				toggling.Remove(player);
				SelfTest.Line("INFO gamepad hold: upgrade=" + upgrade + " entered=" + (CraneFeature.GamepadHoldEntered - before));
			}
		}
		catch (Exception ex)
		{
			SelfTest.Check("crane.gamepad-hold-enters", ok: false, ex.Message);
			yield break;
		}
		yield return WaitCrane(id, crane: true, 2f);
		SelfTest.Check("crane.gamepad-hold-enters", player != Entity.Null && HostCrane(id) == true, "host=" + HostCrane(id) + " upgrade=" + upgrade);
		if (HostCrane(id) == true)
		{
			CraneHost.RequestToggle(id);
			yield return WaitCrane(id, crane: false, 3f);
		}
	}

	private static void ReadyRules(int id)
	{
		StartDayWarningView sv = CraneFeature.LastView;
		if (sv == null)
		{
			SelfTest.Line("INFO ready rules check skipped: no start-day view");
			return;
		}
		List<int> queued = new List<int> { id };
		List<PlayerInputData> inputs = new List<PlayerInputData>
		{
			new PlayerInputData { PlayerID = id, Input = default(CInputData) }
		};
		CraneFeature.SetReady(sv, id, value: false);
		CraneFeature.ReadyPostfix(sv, new StartDayWarningView.ViewData { Inputs = inputs, ClearReadyState = new HashSet<int> { id }, IsNight = true }, queued);
		bool holding = CraneFeature.IsReady(sv, id);
		CraneFeature.SetReady(sv, id, value: false);
		List<PlayerInputData> captured = new List<PlayerInputData>
		{
			new PlayerInputData { PlayerID = id, Input = new CInputData { IsCaptured = true } }
		};
		CraneFeature.ReadyPostfix(sv, new StartDayWarningView.ViewData { Inputs = captured, ClearReadyState = new HashSet<int>(), IsNight = true }, queued);
		bool capturedReady = CraneFeature.IsReady(sv, id);
		CraneFeature.SetReady(sv, id, value: false);
		CraneFeature.ReadyPostfix(sv, new StartDayWarningView.ViewData { Inputs = inputs, ClearReadyState = new HashSet<int>(), IsNight = true }, queued);
		bool freeReady = CraneFeature.IsReady(sv, id);
		CraneFeature.SetReady(sv, id, value: false);
		SelfTest.Check("crane.k-ready-respects-holding", !holding && !capturedReady && freeReady, "holding=" + holding + " captured=" + capturedReady + " free=" + freeReady);
	}

	/// <summary>A vanilla start-day warning above "players in build mode" / "not ready" (popup, post, table size, …), or null.</summary>
	private static string BlockingWarning()
	{
		try
		{
			World world = PointerNet.GameWorld;
			if (world == null)
			{
				return null;
			}
			using EntityQuery q = world.EntityManager.CreateEntityQuery(ComponentType.ReadOnly<SStartDayWarnings>());
			if (q.CalculateEntityCount() == 0)
			{
				return null;
			}
			using NativeArray<SStartDayWarnings> all = q.ToComponentDataArray<SStartDayWarnings>(Allocator.Temp);
			SStartDayWarnings w = all[0];
			foreach (StartDayWarning type in SStartDayWarnings.Priority)
			{
				if (type == StartDayWarning.PlayersInCraneMode || type == StartDayWarning.PlayersNotReady)
				{
					continue;
				}
				if (w.GetLevel(type).IsBlocking())
				{
					return type.ToString();
				}
			}
			return null;
		}
		catch (Exception ex)
		{
			return "unknown (" + ex.Message + ")";
		}
	}
}
