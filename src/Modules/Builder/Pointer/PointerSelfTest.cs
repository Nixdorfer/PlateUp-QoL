using System;
using System.Collections;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using Kitchen;
using Kitchen.Layouts;
using KitchenData;
using PlateUpQoL.Builder.CameraControl;
using PlateUpQoL.Builder.Options;
using Unity.Collections;
using Unity.Entities;
using UnityEngine;
using UnityEngine.EventSystems;
using UnityEngine.InputSystem;
using UnityEngine.InputSystem.LowLevel;

namespace PlateUpQoL.Builder.Pointer;

/// <summary>
/// Pointer / reach / walk-through / camera part of the FreeBuild self-test (driven by
/// <see cref="SelfTestRunner"/>; results go to <see cref="SelfTest"/>'s result.txt).
/// <c>--freebuild-selftest</c> runs it after the night phase; <c>--freebuild-pointer-selftest</c>
/// is the pointer-only sub-mode (offline checks + this phase, any time in HQ or a restaurant).
/// Needs: host or single player, in HQ or a restaurant (day or night), local chef present.
/// </summary>
public sealed class PointerSelfTest
{
	public const string Argument = "--freebuild-pointer-selftest";

	private const float WaitForGameSeconds = 1800f;

	public IEnumerator Run()
	{
		SelfTest.Line("PHASE pointer (facing, reach, walk-through, camera)");
		SelfTest.Line("INFO waiting for: host/single player, HQ or restaurant loaded, local chef present");
		float deadline = Time.realtimeSinceStartup + WaitForGameSeconds;
		while (!Ready() && Time.realtimeSinceStartup < deadline)
		{
			yield return new WaitForSecondsRealtime(1f);
		}
		if (!Ready())
		{
			Fail("pointer.game_state_ready", "timed out waiting for HQ/restaurant with a local chef on the host");
			yield break;
		}
		yield return new WaitForSecondsRealtime(3f);
		Pass("pointer.game_state_ready", "local chef + simulating world + layout");
		Check("preferencesystem_registered", PointerOptions.PreferenceSystemAvailable, "facing=" + PointerOptions.FacingPointer + " arm=" + PointerOptions.ArmLength + " obstacles=" + PointerOptions.Obstacles + " walk=" + PointerOptions.WalkThroughWalls + " centred=" + PointerOptions.CentredCameraFeature + " zoom=" + PointerOptions.CameraZoom);
		PointerOptions.TestFacing = true;
		PointerOptions.TestArm = 1;
		PointerOptions.TestObstacles = true;
		PointerOptions.TestWalkThrough = false;
		PointerOptions.TestCentred = true;
		PointerOptions.TestZoom = true;
		LocalPointer.TestForceKeyboard = true;
		IEnumerator[] steps = new IEnumerator[5]
		{
			FacingChecks(),
			ReachChecks(),
			WalkChecks(),
			CameraChecks(),
			RealInputChecks()
		};
		// A vanilla popup (e.g. the day-1 card reveal of a fresh run) captures every player's input
		// until someone presses a key; captured players correctly keep vanilla behaviour. Let input
		// pass through for the duration of the pointer checks (restored afterwards).
		List<Entity> released = ReleaseInputCaptures();
		try
		{
			foreach (IEnumerator step in steps)
			{
				yield return Guarded(step);
			}
		}
		finally
		{
			RestoreInputCaptures(released);
		}
		Restore();
	}

	internal static List<Entity> ReleaseInputCaptures()
	{
		List<Entity> released = new List<Entity>();
		World world = PointerNet.GameWorld;
		if (world == null)
		{
			return released;
		}
		EntityManager em = world.EntityManager;
		using EntityQuery q = em.CreateEntityQuery(ComponentType.ReadOnly<CCaptureInput>(), ComponentType.Exclude<CCapturePassthrough>());
		using NativeArray<Entity> all = q.ToEntityArray(Allocator.Temp);
		foreach (Entity e in all)
		{
			string types = string.Join(",", em.GetComponentTypes(e, Allocator.Temp).ToArray().Select(t => t.GetManagedType()?.Name ?? "?"));
			Write("INFO input capture held by entity " + e.Index + " [" + types + "] -> passthrough during the pointer checks");
			em.AddComponent<CCapturePassthrough>(e);
			released.Add(e);
		}
		return released;
	}

	internal static void RestoreInputCaptures(List<Entity> released)
	{
		World world = PointerNet.GameWorld;
		if (world == null)
		{
			return;
		}
		foreach (Entity e in released)
		{
			if (world.EntityManager.Exists(e))
			{
				world.EntityManager.RemoveComponent<CCapturePassthrough>(e);
			}
		}
	}

	/// <summary>
	/// Integration with the layout editor and the shared channel. Needs the restaurant at night as
	/// host / single player (edit mode must open). Leaves edit mode closed and the camera vanilla.
	/// </summary>
	public IEnumerator EditModeIntegration()
	{
		SelfTest.Line("PHASE integration (camera size, request channel, edit mode vs camera and pointer)");
		PointerCamera cam = PointerCamera.Instance;
		if (cam == null || !Ready())
		{
			Fail("integration.ready", "camera=" + (cam != null) + " ready=" + Ready());
			yield break;
		}
		// Building size comes from BuildingInfo (indoor bounding box).
		Vector2Int size = PointerCamera.BuildingSizeProvider();
		SelfTest.Check("integration.camera-size-from-buildinginfo", BuildingInfo.Valid && size == new Vector2Int(BuildingInfo.IndoorWidth, BuildingInfo.IndoorHeight), "provider=" + size + " indoor=" + BuildingInfo.IndoorWidth + "x" + BuildingInfo.IndoorHeight + " lot=" + BuildingInfo.Width + "x" + BuildingInfo.Height);
		PointerOptions.TestCentred = true;
		PointerOptions.TestZoom = true;
		// Normal play on Auto: the building size decides (earlier phases may have stored Map / Player).
		PointerOptions.SetCentre(CameraMode.Normal, CentreSetting.Auto);
		Func<Vector2Int> provider = PointerCamera.BuildingSizeProvider;
		PointerCamera.BuildingSizeProvider = () => new Vector2Int(20, 10);
		cam.ReevaluateSize();
		bool big = cam.PlayerCentred;
		PointerCamera.BuildingSizeProvider = () => new Vector2Int(12, 8);
		cam.ReevaluateSize();
		bool small = cam.PlayerCentred;
		SelfTest.Check("integration.auto-centre-follows-size", big && !small, "20x10=" + big + " 12x8=" + small);
		PointerCamera.BuildingSizeProvider = () => new Vector2Int(17, 9);
		yield return new WaitForSecondsRealtime(1.5f);
		bool polled = cam.PlayerCentred;
		PointerCamera.BuildingSizeProvider = provider;
		yield return new WaitForSecondsRealtime(1.5f);
		SelfTest.Check("integration.auto-centre-reevaluated-on-change", polled && cam.PlayerCentred == PointerMath.ShouldAutoCentre(size.x, size.y), "17x9 -> " + polled + ", back -> " + cam.PlayerCentred);
		// Pointer state over the shared request channel (host loops back through NetHost).
		const int fakeId = 987654;
		PointerState fake = new PointerState { PlayerId = fakeId, Active = true, Arm = 7, Obstacles = false, WalkThrough = false, GroundX = 1f, GroundZ = 2f, TopX = 1f, TopZ = 2f };
		bool sent = NetChannel.Notify(PointerNet.Op, PointerWire.Format(fake), "selftest");
		yield return new WaitForSecondsRealtime(0.5f);
		SelfTest.Check("integration.pointer-over-request-channel", sent && PointerRegistry.TryGetFresh(fakeId, Time.realtimeSinceStartup, out var got) && got.Arm == 7 && !got.Obstacles, "sent=" + sent + " authority=" + NetChannel.IsAuthority);
		// Edit mode: camera frames the whole lot between the editor panels, wheel/X ignored, pointer off, picking works.
		PlayerView view = LocalPlayers.Local()[0];
		int playerId = LocalPlayers.PlayerId(view);
		LocalPointer.TestForceKeyboard = true;
		PointerOptions.TestFacing = true;
		LocalPointer.TestGround = LocalPlayers.Position(view) + Vector3.right * 2f;
		LocalPointer.TestTop = LocalPointer.TestGround;
		cam.SetZoomTarget(0.5f);
		cam.PlayerCentred = true;
		yield return new WaitForSecondsRealtime(3f);
		bool liveBefore = cam.OwnCameraLive;
		bool facingBefore = LocalPointer.TryGetFacingTarget(playerId, out _);
		SelfTest.Check("integration.zoomed-centred-before-edit", liveBefore && facingBefore, "ownCamera=" + liveBefore + " facing=" + facingBefore);
		yield return Shot("integration_zoomed_before_edit");
		EditMode.RequestEnter();
		yield return new WaitForSecondsRealtime(3f);
		SelfTest.Check("integration.edit-active", EditMode.IsActive, "");
		SelfTest.Check("integration.edit-frames-building", cam.EditOverride && cam.EditFramed && Mathf.Abs(cam.LastDistance - Mathf.Clamp(cam.EditFitDistance, PointerCamera.MinDistance, PointerCamera.MaxEditDistance)) < Mathf.Max(0.5f, cam.EditFitDistance * 0.05f), "override=" + cam.EditOverride + " framed=" + cam.EditFramed + " distance=" + cam.LastDistance.ToString("0.0") + " fit=" + cam.EditFitDistance.ToString("0.0") + " zoom=" + cam.Zoom.ToString("0.00"));
		SelfTest.Check("integration.edit-lot-clear-of-panels", FramingSelfTest.CheckLive(out string frameDetail), frameDetail);
		float topDown = Vector3.Angle(UnityEngine.Camera.main.transform.forward, Vector3.down);
		SelfTest.Check("integration.edit-top-down-view", topDown < 1f && Vector3.Angle(cam.LastRotation * Vector3.forward, Vector3.down) < 1f, "main camera " + topDown.ToString("0.00") + " deg from straight down");
		SelfTest.Check("integration.edit-keeps-player-choice", Mathf.Approximately(cam.ZoomTarget, 0.5f) && cam.PlayerCentred, "zoomTarget=" + cam.ZoomTarget + " centred=" + cam.PlayerCentred);
		SelfTest.Check("integration.edit-blocks-camera-input", UiBlockers.Any(), "modalFlag=" + UiBlockers.ModalFlagSet());
		SelfTest.Check("integration.edit-facing-off", !LocalPointer.TryGetFacingTarget(playerId, out _) && LocalPointer.Suspended, "");
		SelfTest.Check("integration.edit-pointer-state-inactive", !LocalPointer.Instance.BuildState(playerId).Active, "");
		yield return new WaitForSecondsRealtime(0.5f);
		PointerInteractionSystem.Decision d = Decision(playerId);
		SelfTest.Check("integration.edit-no-pointer-targeting", !d.Overridden, Describe(d));
		LayoutView layout = LayoutViews.FindRestaurant();
		UnityEngine.Camera main = UnityEngine.Camera.main;
		if (layout != null && main != null && EditMode.Session != null)
		{
			List<LayoutPosition> tiles = EditOps.InteriorTiles(layout.Builder.Blueprint).ToList();
			LayoutPosition mid = tiles.OrderBy(t => Mathf.Abs(t.x - (float)tiles.Average(q => q.x)) + Mathf.Abs(t.y - (float)tiles.Average(q => q.y))).First();
			Vector3 sp = main.WorldToScreenPoint(layout.transform.TransformPoint(new Vector3(mid.x + 0.1f, 0f, mid.y - 0.1f)));
			bool onScreen = sp.z > 0f && sp.x >= 0f && sp.y >= 0f && sp.x <= Screen.width && sp.y <= Screen.height;
			SelfTest.Check("integration.edit-picking-after-zoom", onScreen && EditPicker.Pick(main, sp, layout, TargetKind.Tile, useColliders: false) == EditTarget.Tile(mid), "tile=" + mid.x + "," + mid.y + " screen=" + sp);
		}
		else
		{
			Fail("integration.edit-picking-after-zoom", "no restaurant view / camera / session");
		}
		yield return Shot("integration_edit_camera");
		EditMode.Exit(null);
		yield return new WaitForSecondsRealtime(3f);
		SelfTest.Check("integration.exit-restores-player-camera", !cam.EditOverride && cam.OwnCameraLive && cam.PlayerCentred, "ownCamera=" + cam.OwnCameraLive + " centred=" + cam.PlayerCentred);
		float back = Quaternion.Angle(UnityEngine.Camera.main.transform.rotation, cam.GameRotation);
		SelfTest.Check("integration.exit-gameplay-orientation-back", cam.EditBlend == 0f && back < 0.5f, "blend=" + cam.EditBlend.ToString("0.000") + " angle to game camera=" + back.ToString("0.00"));
		SelfTest.Check("integration.exit-facing-back", LocalPointer.TryGetFacingTarget(playerId, out _), "");
		cam.SetZoomTarget(1f);
		cam.PlayerCentred = false;
		Restore();
		yield return new WaitForSecondsRealtime(2f);
	}

	/// <summary>Clears every test override (also used by the integration phase).</summary>
	public static void Restore()
	{
		LocalPointer.TestGround = null;
		LocalPointer.TestTop = null;
		LocalPointer.TestForceKeyboard = false;
		PointerOptions.TestFacing = null;
		PointerOptions.TestArm = null;
		PointerOptions.TestObstacles = null;
		PointerOptions.TestWalkThrough = null;
		PointerOptions.TestPingAtPointer = null;
		PointerOptions.TestCentred = null;
		PointerOptions.TestZoom = null;
		LocalPointer.Instance?.MaintainWalkThrough(force: true);
	}

	private IEnumerator Guarded(IEnumerator step)
	{
		while (true)
		{
			object current;
			try
			{
				if (!step.MoveNext())
				{
					yield break;
				}
				current = step.Current;
			}
			catch (Exception ex)
			{
				Fail("exception", ex.GetType().Name + ": " + ex.Message.Replace('\n', ' '));
				Debug.LogError("[FreeBuild] Pointer self-test step failed: " + ex);
				yield break;
			}
			yield return current;
		}
	}

	public static bool Ready()
	{
		World world = PointerNet.GameWorld;
		if (!PointerNet.Simulates(world) || LocalPlayers.Local().Count == 0 || UnityEngine.Camera.main == null)
		{
			return false;
		}
		if (world.GetExistingSystem<PointerInteractionSystem>() == null || world.GetExistingSystem<TileManager>() == null)
		{
			return false;
		}
		EntityQuery layout = world.EntityManager.CreateEntityQuery(typeof(SLayout));
		bool has = !layout.IsEmptyIgnoreFilter;
		layout.Dispose();
		return has && UnityEngine.Object.FindObjectsOfType<LayoutView>().Any((LayoutView v) => v != null && v.IsInitialised && v.Builder != null);
	}

	/// <summary>Offline checks (any scene).</summary>
	public static void PureChecks()
	{
		Check("math_chebyshev_8_neighbours", PointerMath.Chebyshev(0, 0, 1, 1) == 1 && PointerMath.Chebyshev(0, 0, 2, 1) == 2, "");
		Check("math_arm_clamp", PointerMath.ClampArm(0) == 1 && PointerMath.ClampArm(11) == 10, "");
		Check("math_line_reach_wall", !PointerMath.LineReach(0, 0, 3, 0, (int ax, int ay, int bx, int by) => !(ax == 1 && bx == 2)), "a wall between x=1 and x=2 blocks the line");
		Check("math_zoom_step", Mathf.Abs(PointerMath.ZoomStep(1f, 1f) - 0.9f) < 0.001f && PointerMath.ZoomStep(1f, 100f) == PointerMath.MinZoom && PointerMath.ZoomStep(1f, -100f) == PointerMath.MaxZoom, "");
		PointerState s = new PointerState
		{
			PlayerId = 7,
			Active = true,
			Arm = 4,
			Obstacles = false,
			WalkThrough = true,
			GroundX = 1.5f,
			GroundZ = -2.25f,
			TopX = 1.25f,
			TopZ = -2f
		};
		Check("wire_roundtrip", PointerWire.TryParse(PointerWire.Format(s), out var r) && r.SameTargetAs(s) && r.Arm == 4 && r.WalkThrough && !r.Obstacles, PointerWire.Format(s));
		bool l10n = true;
		foreach (PointerL10n.Lang lang in Enum.GetValues(typeof(PointerL10n.Lang)))
		{
			foreach (string key in new string[7] { "title", "facing", "facingToast", "arm", "obstacles", "walk", "zoom" })
			{
				l10n &= !string.IsNullOrEmpty(PointerL10n.T(key, lang)) && PointerL10n.T(key, lang) != key;
			}
		}
		Check("l10n_en_zh_ru_de", l10n, "current=" + PointerL10n.Current);
		Check("facing_hotkey_gate", PointerMath.FacingHotkeyAccepted(false, false, false, false) && !PointerMath.FacingHotkeyAccepted(true, false, false, false) && !PointerMath.FacingHotkeyAccepted(false, true, false, false) && !PointerMath.FacingHotkeyAccepted(false, false, true, false) && !PointerMath.FacingHotkeyAccepted(false, false, false, true), "");
		Write("INFO game action bound to C (controls menu; the C hotkey stays off then): " + UiBlockers.GameBindsKey(FacingHotkey.KeyName));
		Check("auto_centre_threshold_16x12", !PointerMath.ShouldAutoCentre(16, 12) && PointerMath.ShouldAutoCentre(17, 12) && PointerMath.ShouldAutoCentre(16, 13), "");
		Check("fallback_choice_table", PointerMath.ChooseInteraction(true, false, false, false) == InteractionChoice.PointerTarget && PointerMath.ChooseInteraction(false, false, false, false) == InteractionChoice.Vanilla && PointerMath.ChooseInteraction(false, true, true, false) == InteractionChoice.PointerLocation && PointerMath.ChooseInteraction(false, false, true, false) == InteractionChoice.Vanilla && PointerMath.ChooseInteraction(true, true, true, true) == InteractionChoice.Vanilla, "");
		PointerFallback fb = new PointerFallback();
		fb.Wrote(1, 11L, 22L);
		fb.Observe(1, possible: false);
		bool rejected = fb.IsRejected(1, 11L);
		fb.Forget(1, 33L);
		bool forgotten = !fb.IsRejected(1, 11L);
		fb.Wrote(1, 11L, 11L);
		fb.Observe(1, possible: false);
		bool sameAsVanilla = !fb.IsRejected(1, 11L);
		fb.Wrote(1, 44L, 22L);
		fb.Observe(1, possible: true);
		bool accepted = !fb.IsRejected(1, 44L);
		fb.Wrote(1, 55L, 22L);
		fb.KeptVanilla(1);
		fb.Observe(1, possible: false);
		bool pendingCleared = !fb.IsRejected(1, 55L);
		Check("fallback_memory", rejected && forgotten && sameAsVanilla && accepted && pendingCleared, "rejected=" + rejected + " forgotten=" + forgotten + " sameAsVanilla=" + sameAsVanilla + " accepted=" + accepted + " pendingCleared=" + pendingCleared);
		Check("transport_uses_shared_channel", PointerNet.ClientTransport is ChannelPointerTransport && PointerNet.Op == "ptr.state", PointerNet.ClientTransport?.GetType().Name);
		NetBatch batch = new NetBatch();
		batch.Items.Add(new NetMessage { Kind = NetMessage.Request, Id = "", Op = PointerNet.Op, Payload = PointerWire.Format(s), Sender = "t" });
		NetBatch back = NetBatch.Parse(batch.ToJson());
		Check("wire_inside_channel_batch", back != null && back.Items.Count == 1 && back.Items[0].Op == PointerNet.Op && PointerWire.TryParse(back.Items[0].Payload, out var viaChannel) && viaChannel.SameTargetAs(s), "");
		Write("INFO X key: not bound by the vanilla keyboard map (Controllers.Maps.NewKeyboard binds P/O/K/L, WASD, arrows, space, escape, enter); user rebinding is not checked");
	}

	// ---------------- facing ----------------

	private IEnumerator FacingChecks()
	{
		PlayerView view = LocalPlayers.Local()[0];
		Transform root = FacingPatch.Root(LocalPlayers.Movement(view)) ?? view.transform;
		Vector3 p = LocalPlayers.Position(view);
		Vector3[] dirs = new Vector3[4]
		{
			Vector3.right,
			Vector3.forward,
			Vector3.left,
			Vector3.back
		};
		string[] names = new string[4] { "east", "north", "west", "south" };
		for (int i = 0; i < dirs.Length; i++)
		{
			LocalPointer.TestGround = p + dirs[i] * 3f;
			LocalPointer.TestTop = LocalPointer.TestGround;
			yield return new WaitForSecondsRealtime(0.7f);
			Vector3 f = root.forward;
			f.y = 0f;
			float angle = Vector3.Angle(f, dirs[i]);
			Check("facing_follows_pointer_" + names[i], angle < 15f, "angle=" + angle.ToString("0.0"));
			if (i == 0)
			{
				yield return Shot("facing_east.png");
			}
		}
		PointerOptions.TestFacing = false;
		LocalPointer.TestGround = p + Vector3.right * 3f;
		Quaternion before = root.rotation;
		yield return new WaitForSecondsRealtime(0.5f);
		Check("facing_off_keeps_vanilla_rotation", Quaternion.Angle(before, root.rotation) < 1f, "option off: pointer no longer rotates the idle chef");
		PointerOptions.TestFacing = true;
		Write("INFO decoupled WASD movement (strafe/backwards) needs real key input and is not simulated here");
	}

	// ---------------- reach / target selection ----------------

	private struct Scenario
	{
		public Vector2Int Player;

		public Vector2Int Target;

		public Entity Appliance;
	}

	private IEnumerator ReachChecks()
	{
		// The pointer choice alone (the game's "nothing possible here" feedback is checked in FallbackChecks).
		PointerInteractionSystem.TestNoFeedback = true;
		PointerInteractionSystem.Fallback.Clear();
		try
		{
			IEnumerator inner = ReachChecksInner();
			while (inner.MoveNext())
			{
				yield return inner.Current;
			}
		}
		finally
		{
			PointerInteractionSystem.TestNoFeedback = false;
			PointerInteractionSystem.Fallback.Clear();
		}
	}

	private IEnumerator ReachChecksInner()
	{
		World world = PointerNet.GameWorld;
		EntityManager em = world.EntityManager;
		TileManager tiles = world.GetExistingSystem<TileManager>();
		HashSet<Vector2Int> interior = InteriorTiles();
		Dictionary<Vector2Int, Entity> appliances = new Dictionary<Vector2Int, Entity>();
		HashSet<Vector2Int> busy = new HashSet<Vector2Int>();
		EntityQuery q = em.CreateEntityQuery(typeof(CIsInteractive), typeof(CPosition));
		using (NativeArray<Entity> all = q.ToEntityArray(Allocator.Temp))
		{
			foreach (Entity e in all)
			{
				Vector3 pos = em.GetComponentData<CPosition>(e).Position;
				Vector2Int t = new Vector2Int(PointerMath.RoundTile(pos.x), PointerMath.RoundTile(pos.z));
				busy.Add(t);
				if (em.HasComponent<CAppliance>(e) && !em.HasComponent<CHeldAppliance>(e) && em.GetComponentData<CAppliance>(e).Layer == OccupancyLayer.Default && !appliances.ContainsKey(t))
				{
					appliances[t] = e;
				}
			}
		}
		q.Dispose();
		List<Vector2Int> free = interior.Where((Vector2Int t) => !busy.Contains(t) && tiles.GetPrimaryOccupant(new IntVector3(t.x, 0, t.y)) == Entity.Null && tiles.IsSuitableEmptyTile(new IntVector3(t.x, 0, t.y), allow_oob: false, allow_outside: false, allow_features: true)).ToList();
		Write("INFO interior tiles=" + interior.Count + " free=" + free.Count + " table-height interactive appliances=" + appliances.Count);
		Func<int, int, int, int, bool> step = (int ax, int ay, int bx, int by) => PointerReach.VanillaCanReach(tiles, ax, ay, bx, by);
		Scenario? clear = null;
		Scenario? walled = null;
		foreach (Vector2Int p in free)
		{
			foreach (KeyValuePair<Vector2Int, Entity> a in appliances)
			{
				int d = PointerMath.Chebyshev(p.x, p.y, a.Key.x, a.Key.y);
				if (d < 2 || d > 4)
				{
					continue;
				}
				bool reach = PointerMath.LineReach(p.x, p.y, a.Key.x, a.Key.y, step);
				if (reach && !clear.HasValue && d >= 3)
				{
					clear = new Scenario
					{
						Player = p,
						Target = a.Key,
						Appliance = a.Value
					};
				}
				else if (!reach && !walled.HasValue)
				{
					walled = new Scenario
					{
						Player = p,
						Target = a.Key,
						Appliance = a.Value
					};
				}
			}
			if (clear.HasValue && walled.HasValue)
			{
				break;
			}
		}
		if (!clear.HasValue)
		{
			foreach (Vector2Int p in free)
			{
				foreach (KeyValuePair<Vector2Int, Entity> a in appliances)
				{
					int d = PointerMath.Chebyshev(p.x, p.y, a.Key.x, a.Key.y);
					if (d == 2 && PointerMath.LineReach(p.x, p.y, a.Key.x, a.Key.y, step))
					{
						clear = new Scenario
						{
							Player = p,
							Target = a.Key,
							Appliance = a.Value
						};
						break;
					}
				}
				if (clear.HasValue)
				{
					break;
				}
			}
		}
		PlayerView view = LocalPlayers.Local()[0];
		int playerId = LocalPlayers.PlayerId(view);
		if (clear.HasValue)
		{
			Scenario s = clear.Value;
			Write("INFO reach scenario: chef " + s.Player + " appliance " + s.Target);
			yield return Teleport(view, s.Player);
			Check("teleport_host_position", HostTile(em, playerId) == s.Player, "host tile=" + HostTile(em, playerId));
			PointAt(s.Target);
			PointerOptions.TestArm = 1;
			PointerOptions.TestObstacles = true;
			yield return new WaitForSecondsRealtime(0.5f);
			PointerInteractionSystem.Decision d1 = Decision(playerId);
			// Out of reach: no pointer target, the vanilla facing target stays (fallback, never "nothing").
			Check("reach1_far_object_falls_back_to_vanilla", !d1.Overridden && d1.Choice == InteractionChoice.Vanilla && d1.Picked != Entity.Null, Describe(d1));
			PointerOptions.TestArm = 5;
			yield return new WaitForSecondsRealtime(0.5f);
			PointerInteractionSystem.Decision d5 = Decision(playerId);
			Check("reach5_far_object_targeted", d5.Overridden && d5.Choice == InteractionChoice.PointerTarget && d5.Target != Entity.Null, Describe(d5));
			Entity attempt = em.HasComponent<CAttemptingInteraction>(PlayerEntity(em, playerId)) ? em.GetComponentData<CAttemptingInteraction>(PlayerEntity(em, playerId)).Target : Entity.Null;
			Check("attempting_interaction_target_written", attempt != Entity.Null && attempt == d5.Target, "CAttemptingInteraction.Target=" + attempt);
			bool highlighted = d5.Target != Entity.Null && em.Exists(d5.Target) && em.HasComponent<CBeingLookedAt>(d5.Target) && em.GetComponentData<CBeingLookedAt>(d5.Target).Interactor == PlayerEntity(em, playerId);
			Check("highlight_marker_on_target", highlighted, "CBeingLookedAt on the pointed appliance");
			yield return Shot("reach5_target.png");
			List<Vector2Int> neighbours = free.Where((Vector2Int t) => t != s.Player && PointerMath.Chebyshev(t.x, t.y, s.Player.x, s.Player.y) == 1 && step(s.Player.x, s.Player.y, t.x, t.y)).ToList();
			if (neighbours.Count > 0)
			{
				Vector2Int empty = neighbours[0];
				PointAt(empty);
				yield return new WaitForSecondsRealtime(0.5f);
				PointerInteractionSystem.Decision de = Decision(playerId);
				Entity vanillaTarget = em.HasComponent<CAttemptingInteraction>(PlayerEntity(em, playerId)) ? em.GetComponentData<CAttemptingInteraction>(PlayerEntity(em, playerId)).Target : Entity.Null;
				Check("empty_floor_keeps_vanilla_target", !de.Overridden && de.Choice == InteractionChoice.Vanilla && vanillaTarget == de.Target, Describe(de) + " attempt=" + vanillaTarget);
				yield return FallbackChecks(em, playerId, s.Target, empty);
			}
			else
			{
				Fail("empty_floor_no_target", "no free neighbour tile next to the scenario tile");
			}
		}
		else
		{
			Fail("reach_scenario_found", "no free tile 2-4 tiles from a table-height appliance with a clear line");
		}
		if (walled.HasValue)
		{
			Scenario s = walled.Value;
			Write("INFO wall scenario: chef " + s.Player + " appliance " + s.Target);
			yield return Teleport(view, s.Player);
			PointAt(s.Target);
			PointerOptions.TestArm = 5;
			PointerOptions.TestObstacles = true;
			yield return new WaitForSecondsRealtime(0.5f);
			PointerInteractionSystem.Decision dw = Decision(playerId);
			Check("wall_blocks_reach_when_obstacles_on", !dw.Overridden && dw.Choice == InteractionChoice.Vanilla && dw.Picked != Entity.Null, Describe(dw));
			PointerOptions.TestObstacles = false;
			yield return new WaitForSecondsRealtime(0.5f);
			PointerInteractionSystem.Decision dn = Decision(playerId);
			Check("wall_ignored_when_obstacles_off", dn.Target != Entity.Null, Describe(dn));
			yield return Shot("reach_through_wall.png");
			PointerOptions.TestObstacles = true;
		}
		else
		{
			Fail("wall_scenario_found", "no appliance 2-4 tiles away behind a wall from a free tile");
		}
		PointerOptions.TestArm = 1;
	}

	/// <summary>
	/// Pointer first, vanilla fallback: a pointer choice the game finds impossible (no interaction
	/// system accepts it) falls back to the vanilla facing target until the pointer moves on, so an
	/// interaction (e.g. the HQ location map) can never become impossible in pointer mode.
	/// Arm 5 is set by the caller; the chef stands next to <paramref name="empty"/>.
	/// </summary>
	private IEnumerator FallbackChecks(EntityManager em, int playerId, Vector2Int target, Vector2Int empty)
	{
		PointAt(target);
		yield return new WaitForSecondsRealtime(0.5f);
		PointerInteractionSystem.Decision d = Decision(playerId);
		Check("fallback_pointer_target_first", d.Choice == InteractionChoice.PointerTarget && d.Key != 0L, Describe(d));
		PointerInteractionSystem.Fallback.ForceReject(playerId, d.Key, UnityEngine.Time.frameCount);
		for (int i = 0; i < 3; i++)
		{
			yield return null;
		}
		PointerInteractionSystem.Decision r = Decision(playerId);
		Entity attempt = em.HasComponent<CAttemptingInteraction>(PlayerEntity(em, playerId)) ? em.GetComponentData<CAttemptingInteraction>(PlayerEntity(em, playerId)).Target : Entity.Null;
		Check("fallback_rejected_choice_uses_vanilla", !r.Overridden && r.Choice == InteractionChoice.Vanilla && attempt == r.Target, Describe(r) + " attempt=" + attempt);
		// The pointer stays on the same target: the rejection expires and the pointer choice is retried
		// (the world may have changed - order placed, hob freed); no feedback here, so it stays.
		for (int i = 0; i < PointerFallback.RetryFrames + 5; i++)
		{
			yield return null;
		}
		PointerInteractionSystem.Decision retried = Decision(playerId);
		Check("fallback_rejection_expires_same_target", retried.Choice == InteractionChoice.PointerTarget && retried.Key == d.Key, Describe(retried));
		PointAt(empty);
		yield return new WaitForSecondsRealtime(0.3f);
		PointAt(target);
		yield return new WaitForSecondsRealtime(0.5f);
		PointerInteractionSystem.Decision again = Decision(playerId);
		Check("fallback_forgotten_when_pointer_moves", again.Choice == InteractionChoice.PointerTarget, Describe(again));
		// Real feedback path: the game's own result of the pointer attempt (look frames: Possible / None).
		// Possible -> the pointer keeps the target; None -> the next frame falls back to vanilla.
		PointerInteractionSystem.TestNoFeedback = false;
		yield return null;
		CAttemptingInteraction live = em.HasComponent<CAttemptingInteraction>(PlayerEntity(em, playerId)) ? em.GetComponentData<CAttemptingInteraction>(PlayerEntity(em, playerId)) : default(CAttemptingInteraction);
		bool possible = live.Result != InteractionResult.None;
		yield return new WaitForSecondsRealtime(0.4f);
		PointerInteractionSystem.Decision fed = Decision(playerId);
		Check("fallback_real_game_feedback", possible ? (fed.Choice == InteractionChoice.PointerTarget) : (fed.Choice == InteractionChoice.Vanilla && !fed.Overridden), "result on the pointed appliance=" + live.Result + " then " + Describe(fed));
		PointerInteractionSystem.TestNoFeedback = true;
		PointerInteractionSystem.Fallback.Clear();
	}

	// ---------------- HQ (item 8) ----------------

	/// <summary>
	/// HQ: the map pedestals (layout slots) and location choices sit on / between tiles of the HQ.
	/// With pointer facing on and the game's real feedback live, standing next to each and pointing
	/// at it must never leave the player with an interaction nothing accepts while vanilla would
	/// have had another target: either the game finds the attempt possible, or the decision is the
	/// vanilla one (fallback), or the pointer chose what vanilla chose anyway.
	/// Called in the HQ before the run starts (<c>--freebuild-start-run</c>).
	/// </summary>
	public IEnumerator HqChecks()
	{
		SelfTest.Line("PHASE pointer in HQ (map pedestals, location choices)");
		float deadline = Time.realtimeSinceStartup + 30f;
		while (!Ready() && Time.realtimeSinceStartup < deadline)
		{
			yield return new WaitForSecondsRealtime(1f);
		}
		if (!Ready())
		{
			Fail("hq.ready", "HQ with a local chef on the host not ready");
			yield break;
		}
		World world = PointerNet.GameWorld;
		EntityManager em = world.EntityManager;
		TileManager tiles = world.GetExistingSystem<TileManager>();
		PlayerView view = LocalPlayers.Local()[0];
		int playerId = LocalPlayers.PlayerId(view);
		PointerOptions.TestFacing = true;
		PointerOptions.TestArm = 1;
		PointerOptions.TestObstacles = true;
		LocalPointer.TestForceKeyboard = true;
		PointerInteractionSystem.TestNoFeedback = false;
		PointerInteractionSystem.Fallback.Clear();
		List<Entity> released = ReleaseInputCaptures();
		Vector3 home = LocalPlayers.Position(view);
		List<(string kind, Entity entity, Vector3 pos)> targets = new List<(string, Entity, Vector3)>();
		EntityQuery q = em.CreateEntityQuery(typeof(CPosition));
		using (NativeArray<Entity> all = q.ToEntityArray(Allocator.Temp))
		{
			foreach (Entity e in all)
			{
				string kind = null;
				foreach (ComponentType t in em.GetComponentTypes(e, Allocator.Temp))
				{
					string name = t.GetManagedType()?.Name;
					if (name == "CLayoutSlot" || name == "CLocationChoice")
					{
						kind = name;
					}
				}
				if (kind != null)
				{
					targets.Add((kind, e, em.GetComponentData<CPosition>(e).Position));
				}
			}
		}
		q.Dispose();
		Write("INFO HQ targets: pedestals=" + targets.Count(t => t.kind == "CLayoutSlot") + " location choices=" + targets.Count(t => t.kind == "CLocationChoice"));
		Check("hq.targets_found", targets.Count > 0, "pedestals / location choices in the HQ");
		int tested = 0;
		int pedestalsPicked = 0;
		List<string> blocked = new List<string>();
		foreach ((string kind, Entity entity, Vector3 pos) in targets.OrderBy(t => t.kind).Take(8))
		{
			Vector2Int at = Tile(pos);
			Vector2Int? stand = StandNear(tiles, at);
			if (!stand.HasValue)
			{
				Write("INFO no free tile next to " + kind + " at " + pos);
				continue;
			}
			yield return Teleport(view, stand.Value);
			PointerOptions.TestArm = Mathf.Max(1, PointerMath.Chebyshev(stand.Value.x, stand.Value.y, at.x, at.y));
			LocalPointer.TestGround = new Vector3(pos.x, 0f, pos.z);
			LocalPointer.TestTop = LocalPointer.TestGround;
			yield return new WaitForSecondsRealtime(0.8f);
			PointerInteractionSystem.Decision d = Decision(playerId);
			// One frame in RetryFrames re-judges an expired rejection (a probe, highlight stays on vanilla):
			// sample a regular frame instead.
			for (int i = 0; i < 5 && d.Probe; i++)
			{
				yield return null;
				d = Decision(playerId);
			}
			Entity player = PlayerEntity(em, playerId);
			CAttemptingInteraction attempt = em.HasComponent<CAttemptingInteraction>(player) ? em.GetComponentData<CAttemptingInteraction>(player) : default(CAttemptingInteraction);
			bool fine = attempt.Result != InteractionResult.None || !d.Overridden || d.Target == d.VanillaTarget;
			tested++;
			if (kind == "CLayoutSlot" && (d.Picked == entity || d.Target == entity || attempt.Target == entity))
			{
				pedestalsPicked++;
			}
			string line = kind + "@" + pos.x.ToString("0.0") + "," + pos.z.ToString("0.0") + " " + Describe(d) + " vanilla=" + d.VanillaTarget + " result=" + attempt.Result;
			Write("INFO hq " + line);
			if (!fine)
			{
				blocked.Add(line);
			}
			if (tested == 1)
			{
				yield return Shot("hq_pointer.png");
			}
		}
		Check("hq.pointer_never_blocks_interaction", tested > 0 && blocked.Count == 0, "tested=" + tested + " blocked: " + string.Join(" | ", blocked));
		Check("hq.pointer_reaches_map_pedestal", pedestalsPicked > 0 || targets.All(t => t.kind != "CLayoutSlot"), "pedestals picked=" + pedestalsPicked);
		yield return HqMapRoundTrip(em, tiles, view, playerId, targets);
		yield return Teleport(view, Tile(home));
		RestoreInputCaptures(released);
		PointerInteractionSystem.Fallback.Clear();
		Restore();
	}

	/// <summary>
	/// Item 8 with real input: pointer facing on, the real P key (Interact1 = pick up / put down) takes a
	/// restaurant map from its pedestal and puts it back down again. While the map is carried, pointing at
	/// every pedestal and location choice must never leave an interaction nothing accepts.
	/// </summary>
	private IEnumerator HqMapRoundTrip(EntityManager em, TileManager tiles, PlayerView view, int playerId, List<(string kind, Entity entity, Vector3 pos)> targets)
	{
		Entity slot = Entity.Null;
		Entity map = Entity.Null;
		Vector3 slotPos = Vector3.zero;
		float deadline = Time.realtimeSinceStartup + 20f;
		while (map == Entity.Null && Time.realtimeSinceStartup < deadline)
		{
			foreach ((string kind, Entity entity, Vector3 pos) in targets)
			{
				if (kind == "CLayoutSlot" && em.Exists(entity) && em.HasComponent<CItemHolder>(entity))
				{
					Entity held = em.GetComponentData<CItemHolder>(entity).HeldItem;
					if (held != Entity.Null && em.Exists(held) && em.HasComponent<CItemLayoutMap>(held))
					{
						slot = entity;
						map = held;
						slotPos = pos;
						break;
					}
				}
			}
			if (map == Entity.Null)
			{
				yield return new WaitForSecondsRealtime(1f);
			}
		}
		if (map == Entity.Null)
		{
			Fail("hq.real_map_available", "no restaurant map on any pedestal within 20 s");
			yield break;
		}
		Vector2Int at = Tile(slotPos);
		Vector2Int? stand = StandNear(tiles, at);
		if (!stand.HasValue)
		{
			Fail("hq.real_map_available", "no free tile next to the map pedestal at " + slotPos);
			yield break;
		}
		Entity player = PlayerEntity(em, playerId);
		yield return Teleport(view, stand.Value);
		PointerOptions.TestArm = Mathf.Max(1, PointerMath.Chebyshev(stand.Value.x, stand.Value.y, at.x, at.y));
		LocalPointer.TestGround = new Vector3(slotPos.x, 0f, slotPos.z);
		LocalPointer.TestTop = LocalPointer.TestGround;
		yield return new WaitForSecondsRealtime(0.8f);
		PointerInteractionSystem.Decision d = Decision(playerId);
		yield return PressKey(Key.P);
		Entity carried = Held(em, player);
		Check("hq.real_pick_up_map", carried == map, Describe(d) + " carried=" + carried + " map=" + map + " pedestal now holds " + Held(em, slot));
		if (carried != map)
		{
			yield break;
		}
		// Carrying the map: no pedestal / location choice under the pointer may block the interaction.
		List<string> blocked = new List<string>();
		int looked = 0;
		foreach ((string kind, Entity entity, Vector3 pos) in targets.Take(9))
		{
			Vector2Int t = Tile(pos);
			Vector2Int? near = StandNear(tiles, t);
			if (!near.HasValue)
			{
				continue;
			}
			yield return Teleport(view, near.Value);
			PointerOptions.TestArm = Mathf.Max(1, PointerMath.Chebyshev(near.Value.x, near.Value.y, t.x, t.y));
			LocalPointer.TestGround = new Vector3(pos.x, 0f, pos.z);
			LocalPointer.TestTop = LocalPointer.TestGround;
			yield return new WaitForSecondsRealtime(0.8f);
			PointerInteractionSystem.Decision c = Decision(playerId);
			// One frame in RetryFrames re-judges an expired rejection (a probe, highlight stays on vanilla):
			// sample a regular frame instead.
			for (int i = 0; i < 5 && c.Probe; i++)
			{
				yield return null;
				c = Decision(playerId);
			}
			CAttemptingInteraction attempt = em.HasComponent<CAttemptingInteraction>(player) ? em.GetComponentData<CAttemptingInteraction>(player) : default(CAttemptingInteraction);
			bool fine = attempt.Result != InteractionResult.None || !c.Overridden || c.Target == c.VanillaTarget;
			looked++;
			string line = kind + "@" + pos.x.ToString("0.0") + "," + pos.z.ToString("0.0") + " " + Describe(c) + " vanilla=" + c.VanillaTarget + " result=" + attempt.Result;
			Write("INFO hq carrying map: " + line);
			if (!fine)
			{
				blocked.Add(line);
			}
		}
		Check("hq.carrying_map_pointer_never_blocks", looked > 0 && blocked.Count == 0, "looked=" + looked + " blocked: " + string.Join(" | ", blocked));
		// Put it down again on its pedestal with the real key.
		yield return Teleport(view, stand.Value);
		PointerOptions.TestArm = Mathf.Max(1, PointerMath.Chebyshev(stand.Value.x, stand.Value.y, at.x, at.y));
		LocalPointer.TestGround = new Vector3(slotPos.x, 0f, slotPos.z);
		LocalPointer.TestTop = LocalPointer.TestGround;
		yield return new WaitForSecondsRealtime(0.8f);
		PointerInteractionSystem.Decision down = Decision(playerId);
		CAttemptingInteraction look = em.HasComponent<CAttemptingInteraction>(player) ? em.GetComponentData<CAttemptingInteraction>(player) : default(CAttemptingInteraction);
		yield return PressKey(Key.P);
		Check("hq.real_put_down_map", Held(em, slot) == map && Held(em, player) == Entity.Null, Describe(down) + " look result=" + look.Result + " pedestal holds " + Held(em, slot) + " chef holds " + Held(em, player));
		yield return Shot("hq_map_put_down.png");
		if (Held(em, player) == map)
		{
			// Leave the HQ as it was for the run start: vanilla facing target, plain key press.
			LocalPointer.TestGround = null;
			LocalPointer.TestTop = null;
			yield return PressKey(Key.P);
		}
	}

	private static Entity Held(EntityManager em, Entity holder)
	{
		return (holder != Entity.Null && em.Exists(holder) && em.HasComponent<CItemHolder>(holder)) ? em.GetComponentData<CItemHolder>(holder).HeldItem : Entity.Null;
	}

	/// <summary>
	/// A free floor tile next to <paramref name="at"/>: first one the chef can reach it from without a
	/// wall in between (HQ pedestals stand at the front wall; the tile outside the wall is no use), then
	/// any free tile in ring 1, then ring 2.
	/// </summary>
	private static Vector2Int? StandNear(TileManager tiles, Vector2Int at)
	{
		for (int dx = -1; dx <= 1; dx++)
		{
			for (int dz = -1; dz <= 1; dz++)
			{
				Vector2Int c = new Vector2Int(at.x + dx, at.y + dz);
				if ((dx != 0 || dz != 0) && Free(tiles, c) && tiles.IsSuitableEmptyTile(new IntVector3(c.x, 0, c.y), allow_oob: false, allow_outside: true, allow_features: true) && PointerReach.VanillaCanReach(tiles, c.x, c.y, at.x, at.y))
				{
					return c;
				}
			}
		}
		for (int r = 1; r <= 2; r++)
		{
			for (int dx = -r; dx <= r; dx++)
			{
				for (int dz = -r; dz <= r; dz++)
				{
					Vector2Int c = new Vector2Int(at.x + dx, at.y + dz);
					if (Mathf.Max(Mathf.Abs(dx), Mathf.Abs(dz)) == r && Free(tiles, c) && tiles.IsSuitableEmptyTile(new IntVector3(c.x, 0, c.y), allow_oob: false, allow_outside: true, allow_features: true))
					{
						return c;
					}
				}
			}
		}
		return null;
	}

	/// <summary>Real Input System key press on the paired keyboard (down for a few frames, then up).</summary>
	private static IEnumerator PressKey(Key key)
	{
		Keyboard keyboard = Keyboard.current;
		if (keyboard == null)
		{
			yield break;
		}
		UnityEngine.InputSystem.InputSystem.QueueStateEvent(keyboard, new KeyboardState(key));
		for (int i = 0; i < 4; i++)
		{
			yield return null;
		}
		UnityEngine.InputSystem.InputSystem.QueueStateEvent(keyboard, new KeyboardState());
		yield return new WaitForSecondsRealtime(0.8f);
	}

	// ---------------- walk through walls ----------------

	private IEnumerator WalkChecks()
	{
		World world = PointerNet.GameWorld;
		TileManager tiles = world.GetExistingSystem<TileManager>();
		LayoutView layout = UnityEngine.Object.FindObjectsOfType<LayoutView>().First((LayoutView v) => v != null && v.IsInitialised && v.Builder != null);
		HashSet<Vector2Int> interior = InteriorTiles();
		Vector2Int from = default(Vector2Int);
		Vector2Int to = default(Vector2Int);
		bool found = false;
		foreach (Wall wall in layout.Builder.Walls)
		{
			if (wall.IsExternal || wall.Collider == null || !wall.Collider.enabled)
			{
				continue;
			}
			Vector2Int a = new Vector2Int(Mathf.RoundToInt(wall.Tile1.x), Mathf.RoundToInt(wall.Tile1.y));
			Vector2Int b = new Vector2Int(Mathf.RoundToInt(wall.Tile2.x), Mathf.RoundToInt(wall.Tile2.y));
			// Not across a door / opening: the game itself lets the chef pass there (random layouts put doors in interior walls).
			if (interior.Contains(a) && interior.Contains(b) && Free(tiles, a) && Free(tiles, b) && PointerMath.Chebyshev(a.x, a.y, b.x, b.y) == 1 && !PointerReach.VanillaCanReach(tiles, a.x, a.y, b.x, b.y))
			{
				from = a;
				to = b;
				found = true;
				break;
			}
		}
		if (!found)
		{
			Fail("walk_scenario_found", "no interior wall with free tiles on both sides");
			yield break;
		}
		Write("INFO wall scenario: " + from + " -> " + to);
		PlayerView view = LocalPlayers.Local()[0];
		Rigidbody body = FacingPatch.Body(LocalPlayers.Movement(view));
		if (body == null)
		{
			Fail("walk_rigidbody", "no rigidbody on the local chef");
			yield break;
		}
		Vector3 dir = new Vector3(to.x - from.x, 0f, to.y - from.y).normalized;
		PointerOptions.TestWalkThrough = false;
		LocalPointer.Instance.MaintainWalkThrough(force: true);
		yield return Teleport(view, from);
		yield return Push(body, dir, 1.2f);
		Vector2Int afterBlocked = Tile(LocalPlayers.Position(view));
		Check("wall_blocks_when_walkthrough_off", afterBlocked == from, "ended on " + afterBlocked);
		PointerOptions.TestWalkThrough = true;
		LocalPointer.Instance.MaintainWalkThrough(force: true);
		Check("walkthrough_ignores_wall_colliders", LocalPointer.Instance.WallPairsIgnored > 0, "ignored pairs=" + LocalPointer.Instance.WallPairsIgnored);
		yield return Teleport(view, from);
		yield return Push(body, dir, 1.2f);
		Vector2Int afterWalk = Tile(LocalPlayers.Position(view));
		Check("walkthrough_crosses_wall", (afterWalk - from).x * (to - from).x + (afterWalk - from).y * (to - from).y >= 1, "ended on " + afterWalk);
		yield return Shot("walkthrough.png");
		Bounds bounds = GameInfo.GetCurrentPlayableBounds(expand_slightly: false, contract_slightly: true);
		body.position = new Vector3(bounds.max.x + 25f, 0f, bounds.max.z + 25f);
		yield return new WaitForFixedUpdate();
		yield return new WaitForFixedUpdate();
		yield return new WaitForFixedUpdate();
		Vector3 clamped = body.position;
		Check("walkthrough_kept_in_playable_bounds", bounds.Contains(new Vector3(clamped.x, bounds.center.y, clamped.z)), "position=" + clamped + " bounds=" + bounds);
		PointerOptions.TestWalkThrough = false;
		LocalPointer.Instance.MaintainWalkThrough(force: true);
		Check("walkthrough_off_restores_collisions", LocalPointer.Instance.WallPairsIgnored == 0, "");
		yield return Teleport(view, from);
	}

	internal static IEnumerator Push(Rigidbody body, Vector3 dir, float seconds)
	{
		float end = Time.realtimeSinceStartup + seconds;
		while (Time.realtimeSinceStartup < end)
		{
			body.velocity = dir * 3f;
			yield return new WaitForFixedUpdate();
		}
		body.velocity = Vector3.zero;
		yield return new WaitForSecondsRealtime(0.3f);
	}

	// ---------------- camera ----------------

	private IEnumerator CameraChecks()
	{
		PointerCamera cam = PointerCamera.Instance;
		if (cam == null)
		{
			Fail("camera_component", "PointerCamera missing");
			yield break;
		}
		Vector2Int size = PointerCamera.BuildingSizeProvider();
		Write("INFO building size=" + size.x + "x" + size.y + " auto player-centred expected=" + PointerMath.ShouldAutoCentre(size.x, size.y) + " current=" + cam.PlayerCentred);
		cam.PlayerCentred = false;
		cam.SetZoomTarget(1f);
		yield return new WaitForSecondsRealtime(3f);
		yield return Shot("camera_vanilla.png");
		Check("camera_vanilla_when_idle", !cam.OwnCameraLive, "zoom 1 + building-centred uses the game camera");
		cam.SetZoomTarget(0.5f);
		yield return new WaitForSecondsRealtime(3f);
		float baseDistance = cam.LastBaseDistance;
		Check("zoom_in_changes_distance", cam.OwnCameraLive && Mathf.Abs(cam.LastDistance - baseDistance * 0.5f) < baseDistance * 0.08f, "base=" + baseDistance.ToString("0.0") + " distance=" + cam.LastDistance.ToString("0.0"));
		UnityEngine.Camera main = UnityEngine.Camera.main;
		float actual = (main.transform.position - cam.LastFocus).magnitude;
		Check("zoom_applied_to_main_camera", Mathf.Abs(actual - cam.LastDistance) < Mathf.Max(1f, cam.LastDistance * 0.15f), "main camera distance=" + actual.ToString("0.0"));
		yield return Shot("zoom_in.png");
		cam.SetZoomTarget(100f);
		Check("zoom_clamped_max", Mathf.Approximately(cam.ZoomTarget, PointerMath.MaxZoom), "target=" + cam.ZoomTarget);
		yield return new WaitForSecondsRealtime(3f);
		Check("zoom_out_within_limits", cam.LastDistance <= PointerCamera.MaxDistance + 0.01f && cam.LastDistance > baseDistance, "distance=" + cam.LastDistance.ToString("0.0"));
		yield return Shot("zoom_out.png");
		cam.SetZoomTarget(0.001f);
		Check("zoom_clamped_min", Mathf.Approximately(cam.ZoomTarget, PointerMath.MinZoom), "target=" + cam.ZoomTarget);
		yield return new WaitForSecondsRealtime(2f);
		Check("zoom_in_within_limits", cam.LastDistance >= PointerCamera.MinDistance - 0.01f, "distance=" + cam.LastDistance.ToString("0.0"));
		cam.SetZoomTarget(1f);
		yield return new WaitForSecondsRealtime(2f);
		PlayerView view = LocalPlayers.Local()[0];
		bool before = cam.PlayerCentred;
		cam.ToggleCentred();
		Check("x_toggle_switches_mode", cam.PlayerCentred != before, "player-centred=" + cam.PlayerCentred);
		yield return new WaitForSecondsRealtime(3.5f);
		Vector3 player = LocalPlayers.Position(view);
		float off = ScreenCentreOffset(player);
		Check("player_centred_keeps_chef_centred", cam.PlayerCentred && off < 0.75f, "screen-centre ground point to chef=" + off.ToString("0.00"));
		yield return Shot("player_centred.png");
		cam.ToggleCentred();
		Check("x_toggle_back_to_building", cam.PlayerCentred == before, "player-centred=" + cam.PlayerCentred);
		PointerOptions.TestCentred = false;
		yield return null;
		yield return null;
		bool wasCentred = cam.PlayerCentred;
		cam.ToggleCentred();
		Check("x_does_nothing_when_feature_off", !cam.PlayerCentred && !wasCentred, "");
		PointerOptions.TestCentred = true;
		bool any = UiBlockers.Any();
		Write("INFO ui blockers now=" + any + " pointerOverUi=" + UiBlockers.PointerOverUi() + " modalFlag=" + UiBlockers.ModalFlagSet() + " localInputBlocked=" + UiBlockers.LocalInputBlocked());
		yield return new WaitForSecondsRealtime(2f);
	}

	private static float ScreenCentreOffset(Vector3 player)
	{
		UnityEngine.Camera main = UnityEngine.Camera.main;
		Ray ray = main.ViewportPointToRay(new Vector3(0.5f, 0.5f, 0f));
		if (!PointerMath.RayPlaneY(ray.origin.x, ray.origin.y, ray.origin.z, ray.direction.x, ray.direction.y, ray.direction.z, 0f, out var x, out var z))
		{
			return float.MaxValue;
		}
		return new Vector2(x - player.x, z - player.z).magnitude;
	}

	// ---------------- real input path (mouse position, wheel, X key) ----------------

	/// <summary>
	/// The other checks drive the pointer and camera through test hooks (TestGround, SetZoomTarget,
	/// ToggleCentred). This step feeds real Input System events instead, so the code that reads the
	/// mouse, the wheel and the X key (and the UI-blocker gate in front of them) is exercised too.
	/// </summary>
	private IEnumerator RealInputChecks()
	{
		PointerCamera cam = PointerCamera.Instance;
		Mouse mouse = Mouse.current;
		Keyboard keyboard = Keyboard.current;
		if (cam == null || mouse == null || keyboard == null || LocalPointer.Instance == null)
		{
			Fail("real_input_devices", "camera=" + (cam != null) + " mouse=" + (mouse != null) + " keyboard=" + (keyboard != null));
			yield break;
		}
		PlayerView view = LocalPlayers.Local()[0];
		Transform root = FacingPatch.Root(LocalPlayers.Movement(view)) ?? view.transform;
		cam.PlayerCentred = false;
		cam.SetZoomTarget(1f);
		yield return new WaitForSecondsRealtime(2f);
		LocalPointer.TestGround = null;
		LocalPointer.TestTop = null;
		Vector3 p = LocalPlayers.Position(view);
		Vector3 target = p + Vector3.left * 3f;
		Vector3 sp = UnityEngine.Camera.main.WorldToScreenPoint(target);
		Vector2 screen = new Vector2(sp.x, sp.y);
		QueueMouse(mouse, screen, 0f);
		yield return new WaitForSecondsRealtime(0.8f);
		Write("INFO real mouse at " + screen + ": " + DescribeUiUnder(screen));
		float miss = new Vector2(LocalPointer.Instance.Ground.x - target.x, LocalPointer.Instance.Ground.z - target.z).magnitude;
		Check("real_mouse_moves_pointer", LocalPointer.Instance.HasPointer && miss < 0.5f, "ground=" + LocalPointer.Instance.Ground + " expected=" + target + " overUi=" + UiBlockers.PointerOverUi());
		Vector3 f = root.forward;
		f.y = 0f;
		float angle = Vector3.Angle(f, Vector3.left);
		Check("real_mouse_facing", angle < 15f, "angle=" + angle.ToString("0.0"));
		// Wheel: one notch changes the zoom target; with the option off it does nothing.
		float before = cam.ZoomTarget;
		QueueMouse(mouse, screen, 120f);
		yield return null;
		yield return null;
		QueueMouse(mouse, screen, 0f);
		yield return new WaitForSecondsRealtime(0.3f);
		Check("real_wheel_zooms", Mathf.Abs(cam.ZoomTarget - before) > 0.01f, "zoom target " + before.ToString("0.00") + " -> " + cam.ZoomTarget.ToString("0.00") + " uiBlockers=" + UiBlockers.Any());
		PointerOptions.TestZoom = false;
		yield return null;
		QueueMouse(mouse, screen, 120f);
		yield return null;
		yield return null;
		QueueMouse(mouse, screen, 0f);
		yield return new WaitForSecondsRealtime(0.3f);
		Check("real_wheel_ignored_when_option_off", Mathf.Approximately(cam.ZoomTarget, 1f), "zoom target=" + cam.ZoomTarget.ToString("0.00"));
		PointerOptions.TestZoom = true;
		cam.SetZoomTarget(1f);
		// X key toggles building-centred / player-centred.
		bool centred = cam.PlayerCentred;
		yield return PressX(keyboard);
		Check("real_x_key_toggles_centring", cam.PlayerCentred != centred, "player-centred " + centred + " -> " + cam.PlayerCentred);
		yield return PressX(keyboard);
		Check("real_x_key_toggles_back", cam.PlayerCentred == centred, "player-centred=" + cam.PlayerCentred);
		yield return FacingHotkeyChecks(cam, keyboard, view);
		cam.PlayerCentred = false;
		yield return new WaitForSecondsRealtime(1f);
	}

	/// <summary>
	/// C key (real Input System presses): pointer facing on / off through the stored option the menu
	/// shows, with a toast; X still toggles the centred camera on its own; C is ignored while a text
	/// field has focus and while the Cards Manager (F7) window is open (skipped when not installed).
	/// The stored option is put back afterwards.
	/// </summary>
	private IEnumerator FacingHotkeyChecks(PointerCamera cam, Keyboard keyboard, PlayerView view)
	{
		bool stored = PointerOptions.GetOption(PointerOptions.KeyFacing, PointerOptions.DefaultFacing);
		bool? test = PointerOptions.TestFacing;
		PointerOptions.TestFacing = null;
		int playerId = LocalPlayers.PlayerId(view);
		try
		{
			cam.PlayerCentred = false;
			yield return new WaitForSecondsRealtime(0.3f);
			// 1. C flips the option; the stored (menu) value and the chef's facing follow; a toast says so.
			//    Pointer left of the chef, C, then pointer right of the chef: with facing on the chef turns
			//    right, with facing off it keeps looking left. Shots before / after (toast visible).
			Transform root = FacingPatch.Root(LocalPlayers.Movement(view)) ?? view.transform;
			Mouse mouse = Mouse.current;
			Vector3 p = LocalPlayers.Position(view);
			Vector3 sl = UnityEngine.Camera.main.WorldToScreenPoint(p + Vector3.left * 3f);
			Vector3 sr = UnityEngine.Camera.main.WorldToScreenPoint(p + Vector3.right * 3f);
			QueueMouse(mouse, new Vector2(sl.x, sl.y), 0f);
			yield return new WaitForSecondsRealtime(0.8f);
			bool before = PointerOptions.FacingPointer;
			yield return Shot("c_key_before_" + (before ? "on" : "off") + ".png");
			int toggles = FacingHotkey.Toggles;
			UnityEngine.InputSystem.InputSystem.QueueStateEvent(keyboard, new KeyboardState(Key.C));
			for (int i = 0; i < 4; i++)
			{
				yield return null;
			}
			UnityEngine.InputSystem.InputSystem.QueueStateEvent(keyboard, new KeyboardState());
			QueueMouse(mouse, new Vector2(sr.x, sr.y), 0f);
			yield return new WaitForSecondsRealtime(0.6f);
			bool after = PointerOptions.FacingPointer;
			bool menu = PointerOptions.GetOption(PointerOptions.KeyFacing, !after);
			Vector3 fwd = root.forward;
			fwd.y = 0f;
			float toRight = Vector3.Angle(fwd, Vector3.right);
			bool toastShown = EditHud.LastToast == FacingHotkey.ToastText(after);
			yield return Shot("c_key_after_" + (after ? "on" : "off") + ".png");
			Check("real_c_key_toggles_facing", after != before && FacingHotkey.Toggles == toggles + 1 && (!PointerOptions.PreferenceSystemAvailable || menu == after), "facing " + before + " -> " + after + " stored=" + menu + " toggles=" + (FacingHotkey.Toggles - toggles) + " ignored=" + FacingHotkey.LastIgnored + " uiBlockers=" + UiBlockers.Any());
			Check("real_c_key_toast", toastShown, "toast=" + EditHud.LastToast);
			Check("real_c_key_chef_follows_new_state", after ? toRight < 15f : toRight > 45f, "facing=" + after + " angle to pointer=" + toRight.ToString("0.0"));
			Check("real_c_key_pointer_state_follows", LocalPointer.Instance.BuildState(playerId).Active == (after && LocalPointer.Instance.HasPointer), "active=" + LocalPointer.Instance.BuildState(playerId).Active + " facing=" + after + " hasPointer=" + LocalPointer.Instance.HasPointer);
			yield return PressKey(Key.C);
			Check("real_c_key_toggles_back", PointerOptions.FacingPointer == before && (!PointerOptions.PreferenceSystemAvailable || PointerOptions.GetOption(PointerOptions.KeyFacing, !before) == before) && EditHud.LastToast == FacingHotkey.ToastText(before), "facing=" + PointerOptions.FacingPointer + " toast=" + EditHud.LastToast);
			// 2. X and C are independent.
			bool centred = cam.PlayerCentred;
			bool facing = PointerOptions.FacingPointer;
			yield return PressX(keyboard);
			bool xOk = cam.PlayerCentred != centred && PointerOptions.FacingPointer == facing;
			yield return PressKey(Key.C);
			bool cOk = PointerOptions.FacingPointer != facing && cam.PlayerCentred != centred;
			Check("real_x_and_c_independent", xOk && cOk, "after X: centred " + centred + " -> " + cam.PlayerCentred + ", facing=" + facing + "; after C: facing=" + PointerOptions.FacingPointer);
			yield return PressX(keyboard);
			yield return PressKey(Key.C);
			Check("real_x_and_c_back", cam.PlayerCentred == centred && PointerOptions.FacingPointer == facing, "centred=" + cam.PlayerCentred + " facing=" + PointerOptions.FacingPointer);
			// 3. A focused text field owns the keyboard: C types, it does not toggle.
			GameObject field = MakeTestInputField();
			EventSystem.current?.SetSelectedGameObject(field);
			yield return null;
			bool typing = UiBlockers.TextInputFocused();
			toggles = FacingHotkey.Toggles;
			facing = PointerOptions.FacingPointer;
			yield return PressKey(Key.C);
			Check("real_c_key_ignored_while_typing", typing && FacingHotkey.Toggles == toggles && PointerOptions.FacingPointer == facing, "textFocused=" + typing + " toggles=" + (FacingHotkey.Toggles - toggles) + " ignored=" + FacingHotkey.LastIgnored);
			if (EventSystem.current != null && EventSystem.current.currentSelectedGameObject == field)
			{
				EventSystem.current.SetSelectedGameObject(null);
			}
			UnityEngine.Object.Destroy(field);
			yield return new WaitForSecondsRealtime(0.3f);
			// 4. Cards Manager (F7) window open: C belongs to that window.
			yield return CardsWindowC();
		}
		finally
		{
			if (PointerOptions.GetOption(PointerOptions.KeyFacing, stored) != stored)
			{
				PointerOptions.SetOption(PointerOptions.KeyFacing, stored);
			}
			PointerOptions.TestFacing = test;
		}
	}

	private static GameObject MakeTestInputField()
	{
		EditHud.Ensure();
		GameObject go = new GameObject("FreeBuild selftest input", typeof(RectTransform), typeof(UnityEngine.UI.Image), typeof(UnityEngine.UI.InputField));
		go.transform.SetParent(EditHud.Canvas.transform, worldPositionStays: false);
		RectTransform rt = go.GetComponent<RectTransform>();
		rt.anchorMin = rt.anchorMax = rt.pivot = new Vector2(0f, 1f);
		rt.anchoredPosition = new Vector2(8f, -8f);
		rt.sizeDelta = new Vector2(160f, 24f);
		UnityEngine.UI.Image bg = go.GetComponent<UnityEngine.UI.Image>();
		bg.raycastTarget = false;
		UnityEngine.UI.InputField input = go.GetComponent<UnityEngine.UI.InputField>();
		input.textComponent = UiKit.Label(go.transform, "", 14);
		input.targetGraphic = bg;
		return go;
	}

	private IEnumerator CardsWindowC()
	{
		const System.Reflection.BindingFlags flags = System.Reflection.BindingFlags.Static | System.Reflection.BindingFlags.Public | System.Reflection.BindingFlags.NonPublic;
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
		System.Reflection.MethodInfo open = modal?.GetMethod("Open", flags, null, new Type[1] { typeof(string) }, null);
		System.Reflection.MethodInfo close = modal?.GetMethod("Close", flags, null, Type.EmptyTypes, null);
		System.Reflection.PropertyInfo isOpen = modal?.GetProperty("IsOpen", flags);
		if (open == null || close == null || isOpen == null)
		{
			Write("SKIP pointer.real_c_key_ignored_while_cards_window_open — Cards Manager not installed (modal=" + (modal != null) + ")");
			yield break;
		}
		bool opened = false;
		try
		{
			open.Invoke(null, new object[1]);
			opened = true;
		}
		catch (Exception ex)
		{
			Write("INFO opening the cards window failed: " + (ex.InnerException ?? ex).Message);
		}
		yield return new WaitForSecondsRealtime(0.5f);
		bool windowOpen = opened && (bool)isOpen.GetValue(null, null);
		int toggles = FacingHotkey.Toggles;
		bool facing = PointerOptions.FacingPointer;
		yield return PressKey(Key.C);
		Check("real_c_key_ignored_while_cards_window_open", windowOpen && FacingHotkey.Toggles == toggles && PointerOptions.FacingPointer == facing, "open=" + windowOpen + " foreignUi=" + UiBlockers.ForeignUiOpen() + " toggles=" + (FacingHotkey.Toggles - toggles) + " ignored=" + FacingHotkey.LastIgnored);
		try
		{
			close.Invoke(null, null);
		}
		catch (Exception ex)
		{
			Write("INFO closing the cards window failed: " + (ex.InnerException ?? ex).Message);
		}
		yield return new WaitForSecondsRealtime(0.5f);
		yield return PressKey(Key.C);
		bool works = PointerOptions.FacingPointer != facing;
		Check("real_c_key_works_after_cards_window_closed", !(bool)isOpen.GetValue(null, null) && works, "open=" + isOpen.GetValue(null, null) + " facing " + facing + " -> " + PointerOptions.FacingPointer + " ignored=" + FacingHotkey.LastIgnored);
		if (works)
		{
			yield return PressKey(Key.C);
		}
	}

	private static void QueueMouse(Mouse mouse, Vector2 position, float scroll)
	{
		UnityEngine.InputSystem.InputSystem.QueueStateEvent(mouse, new MouseState
		{
			position = position,
			scroll = new Vector2(0f, scroll)
		});
	}

	private static IEnumerator PressX(Keyboard keyboard)
	{
		UnityEngine.InputSystem.InputSystem.QueueStateEvent(keyboard, new KeyboardState(UnityEngine.InputSystem.Key.X));
		yield return null;
		yield return null;
		UnityEngine.InputSystem.InputSystem.QueueStateEvent(keyboard, new KeyboardState());
		yield return new WaitForSecondsRealtime(0.3f);
	}

	/// <summary>Diagnostics: what the EventSystem raycasts at a screen point (why the pointer counts as "over UI").</summary>
	private static string DescribeUiUnder(Vector2 screen)
	{
		EventSystem es = EventSystem.current;
		if (es == null)
		{
			return "no EventSystem";
		}
		List<RaycastResult> hits = new List<RaycastResult>();
		es.RaycastAll(new PointerEventData(es) { position = screen }, hits);
		return "eventSystemOverUi=" + es.IsPointerOverGameObject() + " freeBuildOverUi=" + UiBlockers.PointerOverUi() + " hits=" + hits.Count + (hits.Count == 0 ? "" : " [" + string.Join("; ", hits.Take(5).Select(h => PathOf(h.gameObject.transform) + " blocks=" + UiBlockers.Blocks(h))) + "]");
	}

	private static string PathOf(Transform t)
	{
		string s = t.name;
		for (int i = 0; i < 3 && t.parent != null; i++)
		{
			t = t.parent;
			s = t.name + "/" + s;
		}
		return s;
	}

	// ---------------- helpers ----------------

	internal static HashSet<Vector2Int> InteriorTiles()
	{
		HashSet<Vector2Int> set = new HashSet<Vector2Int>();
		foreach (LayoutView view in UnityEngine.Object.FindObjectsOfType<LayoutView>())
		{
			if (view == null || !view.IsInitialised || view.Builder?.Blueprint?.Tiles == null)
			{
				continue;
			}
			foreach (KeyValuePair<LayoutPosition, Room> tile in view.Builder.Blueprint.Tiles)
			{
				if (LayoutHelpers.IsInside(tile.Value))
				{
					set.Add(new Vector2Int(tile.Key.x, tile.Key.y));
				}
			}
		}
		return set;
	}

	internal static bool Free(TileManager tiles, Vector2Int t)
	{
		return tiles.GetPrimaryOccupant(new IntVector3(t.x, 0, t.y)) == Entity.Null;
	}

	internal static Vector2Int Tile(Vector3 p)
	{
		return new Vector2Int(PointerMath.RoundTile(p.x), PointerMath.RoundTile(p.z));
	}

	private static void PointAt(Vector2Int t)
	{
		LocalPointer.TestGround = new Vector3(t.x, 0f, t.y);
		LocalPointer.TestTop = LocalPointer.TestGround;
	}

	internal static IEnumerator Teleport(PlayerView view, Vector2Int t)
	{
		return Teleport(view, new Vector3(t.x, 0f, t.y));
	}

	internal static IEnumerator Teleport(PlayerView view, Vector3 p)
	{
		PlayerMovementComponent movement = LocalPlayers.Movement(view);
		Rigidbody body = FacingPatch.Body(movement);
		Transform root = FacingPatch.Root(movement);
		if (body != null)
		{
			body.velocity = Vector3.zero;
			body.position = p;
		}
		if (root != null)
		{
			root.position = p;
		}
		yield return new WaitForSecondsRealtime(0.6f);
	}

	private static Entity PlayerEntity(EntityManager em, int playerId)
	{
		EntityQuery q = em.CreateEntityQuery(typeof(CPlayer));
		try
		{
			using NativeArray<Entity> all = q.ToEntityArray(Allocator.Temp);
			foreach (Entity e in all)
			{
				if (em.GetComponentData<CPlayer>(e).ID == playerId)
				{
					return e;
				}
			}
		}
		finally
		{
			q.Dispose();
		}
		return Entity.Null;
	}

	private static Vector2Int HostTile(EntityManager em, int playerId)
	{
		Entity e = PlayerEntity(em, playerId);
		return e == Entity.Null ? new Vector2Int(int.MinValue, int.MinValue) : Tile(em.GetComponentData<CPosition>(e).Position);
	}

	private static PointerInteractionSystem.Decision Decision(int playerId)
	{
		PointerInteractionSystem.LastDecisions.TryGetValue(playerId, out var d);
		if (Time.frameCount - d.Frame > 30)
		{
			d.Overridden = false;
		}
		return d;
	}

	private static string Describe(PointerInteractionSystem.Decision d)
	{
		return "overridden=" + d.Overridden + (d.Probe ? " probe" : "") + " choice=" + d.Choice + " picked=" + d.Picked + " target=" + d.Target + " location=" + d.Location;
	}

	private static IEnumerator Shot(string name)
	{
		return SelfTest.Shot("ptr-" + Path.GetFileNameWithoutExtension(name).Replace('_', '-'));
	}

	private static void Check(string name, bool ok, string detail)
	{
		SelfTest.Check("pointer." + name, ok, detail);
	}

	private static void Pass(string name, string detail)
	{
		SelfTest.Check(name.StartsWith("pointer.") ? name : "pointer." + name, ok: true, detail);
	}

	private static void Fail(string name, string detail)
	{
		SelfTest.Check(name.StartsWith("pointer.") ? name : "pointer." + name, ok: false, detail);
	}

	private static void Write(string line)
	{
		SelfTest.Line(line);
	}
}
