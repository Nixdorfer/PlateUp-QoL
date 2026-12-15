using System;
using System.Collections.Generic;
using System.Reflection;
using System.Runtime.CompilerServices;
using Controllers;
using HarmonyLib;
using Kitchen;
using Kitchen.Modules;
using KitchenData;
using KitchenMods;
using PlateUpQoL.Builder.CameraControl;
using PlateUpQoL.Builder.Pointer;
using Unity.Collections;
using Unity.Entities;
using UnityEngine;

namespace PlateUpQoL.Builder.Crane;

/// <summary>
/// Build mode = the game's own "advanced build mode" (crane; vanilla PlateUp, unlocked by the HQ
/// franchise upgrade <c>CUpgradeAdvancedBuildMode</c>; players with <c>CIsCraneMode</c> get the
/// <c>PlayerCrane</c> view and move appliances with the mouse). Not provided by any mod: vanilla
/// <c>ActivateCraneModeViaPing</c> toggles it by holding the ping key (L) for 0.5 s and
/// <c>CreateCraneExplainer</c> puts the explainer appliance (the "excavator",
/// <c>AssetReference.AdvancedBuildModeIndicatorIngame</c>) next to the front door every night.
/// This feature changes it like this:
/// - every player starts each preparation phase (night in the restaurant, not practice) in build mode
///   (host, <see cref="CraneModeSystem"/>; no upgrade needed);
/// - Tab toggles character / build mode (keyboard; request on the shared channel, so clients too);
///   holding L no longer toggles for keyboard players (gamepad players keep the vanilla hold, which
///   here also enters build mode without the HQ upgrade);
/// - K (ready) in build mode readies up like the chef: the vanilla ready bar fills while the player
///   stays in build mode (taking the ready back keeps build mode too); the "players in build mode"
///   start-day warning, which cleared every ready tick, is not raised (<see cref="WarningsPostfix"/>).
///   Right before the day really starts (<see cref="DayStartPrefix"/>, host) everyone still in build
///   mode is switched to the chef, the start waits until the chef views are back, then vanilla starts
///   the day. Fallback if either patch is missing: K leaves build mode and readies (<see cref="ConsentQueue"/>);
/// - the excavator is never created and existing ones (old saves) are removed;
/// - in build mode WASD pans the camera (<see cref="PointerCamera"/>) and the crane follows the mouse;
///   other game instances ignore a keyboard crane's WASD (host push <see cref="TopicKeyboard"/>);
/// - the start-day warning "players in build mode" names Tab and the ready key.
/// Every patch is applied on its own; a missing target only disables that part.
/// </summary>
public static class CraneFeature
{
	public const string HarmonyId = "nixdorfer.plateup.qol.builder.crane";

	/// <summary>Channel op: toggle build mode of the listed player ids (request with reply).</summary>
	public const string OpToggle = "bm.toggle";

	/// <summary>Channel op: heartbeat listing the sender's keyboard + mouse player ids (notification).</summary>
	public const string OpKeyboard = "bm.kb";

	/// <summary>Host push: every keyboard + mouse player id (their WASD pans the camera, it does not move the crane).</summary>
	public const string TopicKeyboard = "bm.kbset";

	/// <summary>Number of patch targets (self-test).</summary>
	public const int PatchCount = 7;

	public const string LabelWarnings = "ManageStartDayWarnings.OnUpdate";

	public const string LabelStartDay = "StartNewDay.OnUpdate";

	/// <summary>K readies up inside build mode, build mode ends right before the day starts (both patches applied).</summary>
	public static bool ReadyInBuildMode => Patched.Contains(LabelWarnings) && Patched.Contains(LabelStartDay);

	private static bool Initialized;

	/// <summary>Labels of the patches that were applied (self-test).</summary>
	public static readonly HashSet<string> Patched = new HashSet<string>();

	public static void Initialize()
	{
		if (Initialized)
		{
			return;
		}
		Initialized = true;
		Harmony harmony = new Harmony(HarmonyId);
		Patch(harmony, "CreateCraneExplainer.OnUpdate", () => AccessTools.DeclaredMethod(typeof(CreateCraneExplainer), "OnUpdate"), prefix: Method(nameof(SkipExplainerPrefix)));
		Patch(harmony, "ActivateCraneModeViaPing.OnUpdate", () => AccessTools.DeclaredMethod(typeof(ActivateCraneModeViaPing), "OnUpdate"), prefix: Method(nameof(HoldPrefix)), postfix: Method(nameof(HoldPostfix)));
		Patch(harmony, "PlayerCraneMovementComponent.UpdateMovement", () => AccessTools.DeclaredMethod(typeof(PlayerCraneMovementComponent), nameof(PlayerCraneMovementComponent.UpdateMovement)), prefix: Method(nameof(CraneMovementPrefix)));
		Patch(harmony, "StartDayWarningView.UpdateData", () => AccessTools.DeclaredMethod(typeof(StartDayWarningView), "UpdateData", new Type[1] { typeof(StartDayWarningView.ViewData) }), prefix: Method(nameof(ReadyPrefix)), postfix: Method(nameof(ReadyPostfix)));
		Patch(harmony, "StartDayWarningView.SetNextWarning", () => AccessTools.DeclaredMethod(typeof(StartDayWarningView), "SetNextWarning"), postfix: Method(nameof(WarningTextPostfix)));
		Patch(harmony, LabelWarnings, () => AccessTools.DeclaredMethod(typeof(ManageStartDayWarnings), "OnUpdate"), postfix: Method(nameof(WarningsPostfix)));
		Patch(harmony, LabelStartDay, () => AccessTools.DeclaredMethod(typeof(StartNewDay), "OnUpdate"), prefix: Method(nameof(DayStartPrefix)));
		NetChannel.RegisterHandler(OpToggle, delegate(NetRequest request)
		{
			float now = Time.realtimeSinceStartup;
			foreach (int id in CraneMath.ParseIds(request.Payload))
			{
				CraneHost.Keyboard.Mark(id, now);
				CraneHost.RequestToggle(id);
			}
			if (!request.IsNotification)
			{
				request.Reply(ok: true);
			}
		});
		NetChannel.RegisterHandler(OpKeyboard, delegate(NetRequest request)
		{
			float now = Time.realtimeSinceStartup;
			foreach (int id in CraneMath.ParseIds(request.Payload))
			{
				CraneHost.Keyboard.Mark(id, now);
			}
		});
		NetChannel.Subscribe(TopicKeyboard, delegate(string payload)
		{
			CraneClient.RemoteKeyboard.Replace(CraneMath.ParseIds(payload), Time.realtimeSinceStartup);
		});
		Debug.Log("[FreeBuild] Build mode features loaded (" + Patched.Count + "/" + PatchCount + " patches).");
	}

	// ---- vanilla systems ----

	/// <summary>Counts skipped explainer updates (self-test: the excavator is never created).</summary>
	public static int ExplainerSkips;

	public static bool SkipExplainerPrefix()
	{
		if (!global::PlateUpQoL.Core.QolGate.Builder) return true;
		ExplainerSkips++;
		return false;
	}

	private static World HoldWorld;

	private static EntityQuery HoldQuery;

	private static class HoldRefs
	{
		public static readonly AccessTools.FieldRef<ActivateCraneModeViaPing, HashSet<Entity>> Toggling = AccessTools.FieldRefAccess<ActivateCraneModeViaPing, HashSet<Entity>>("TogglingCraneMode");
	}

	private static bool HoldRefsBroken;

	/// <summary>Gamepad holds that entered build mode although vanilla refused it (no HQ upgrade; self-test).</summary>
	public static int GamepadHoldEntered;

	/// <summary>Hold postfix runs (self-test).</summary>
	public static int HoldPostfixRuns;

	/// <summary>
	/// Before vanilla's hold-to-toggle runs: keyboard players' hold progress is kept "deactivated", so
	/// holding L only pings (Tab toggles instead). Gamepad players keep the vanilla hold;
	/// <paramref name="__state"/> remembers who is in build mode now (see <see cref="HoldPostfix"/>).
	/// </summary>
	public static void HoldPrefix(ComponentSystemBase __instance, out HashSet<Entity> __state)
	{
		__state = null;
		if (!global::PlateUpQoL.Core.QolGate.Builder) return;
		try
		{
			EntityManager em = __instance.EntityManager;
			if (HoldWorld != __instance.World)
			{
				HoldWorld = __instance.World;
				HoldQuery = em.CreateEntityQuery(ComponentType.ReadOnly<CPlayer>(), ComponentType.ReadWrite<CActivatingCraneMode>());
			}
			float now = Time.realtimeSinceStartup;
			using NativeArray<Entity> entities = HoldQuery.ToEntityArray(Allocator.Temp);
			__state = new HashSet<Entity>();
			foreach (Entity e in entities)
			{
				if (em.HasComponent<CIsCraneMode>(e))
				{
					__state.Add(e);
				}
				if (!CraneHost.Keyboard.IsKeyboard(em.GetComponentData<CPlayer>(e).ID, now))
				{
					continue;
				}
				CActivatingCraneMode c = em.GetComponentData<CActivatingCraneMode>(e);
				if (!c.IsDeactivated)
				{
					c.Deactivate();
					em.SetComponentData(e, c);
				}
			}
		}
		catch (Exception ex)
		{
			Debug.LogWarning("[FreeBuild] Build mode: hold-L filter failed: " + ex.Message);
		}
	}

	/// <summary>
	/// After vanilla's hold-to-toggle: a gamepad player whose hold completed but who is still not in
	/// build mode (vanilla only enters it with the HQ upgrade) enters it now, in the preparation phase,
	/// so gamepad players can always come back to build mode (they have no Tab).
	/// </summary>
	public static void HoldPostfix(ActivateCraneModeViaPing __instance, HashSet<Entity> __state)
	{
		if (!global::PlateUpQoL.Core.QolGate.Builder) return;
		if (__state == null || HoldRefsBroken)
		{
			return;
		}
		try
		{
			HoldPostfixRuns++;
			HashSet<Entity> toggled = HoldRefs.Toggling(__instance);
			if (toggled == null || toggled.Count == 0)
			{
				return;
			}
			EntityManager em = __instance.EntityManager;
			foreach (Entity e in toggled)
			{
				if (!em.Exists(e))
				{
					continue;
				}
				if (CraneMath.GamepadHoldEnters(toggled: true, __state.Contains(e), em.HasComponent<CIsCraneMode>(e), CraneHost.Preparation))
				{
					em.AddComponent<CIsCraneMode>(e);
					GamepadHoldEntered++;
				}
			}
		}
		catch (Exception ex)
		{
			HoldRefsBroken = true;
			Debug.LogWarning("[FreeBuild] Build mode: gamepad hold fix disabled: " + ex.Message);
		}
	}

	// ---- crane movement (every game instance, own players) ----

	private static class MoveRefs
	{
		public static readonly AccessTools.FieldRef<PlayerCraneMovementComponent, Vector2> RecentMouse = AccessTools.FieldRefAccess<PlayerCraneMovementComponent, Vector2>("RecentMousePosition");
	}

	private static bool MoveRefsBroken;

	/// <summary>Remote keyboard crane updates whose movement input was ignored (self-test).</summary>
	public static int RemoteMovementCleared;

	/// <summary>
	/// Own crane: frozen while the layout editor (F8) owns the input; for keyboard + mouse players the
	/// crane always follows the mouse (vanilla only does so while the mouse moves, otherwise WASD moves
	/// it): WASD pans the camera instead, and the crane stays under the pointer while the view moves.
	/// </summary>
	public static bool CraneMovementPrefix(PlayerCraneMovementComponent __instance, bool is_my_player, int player_id, ref CInputData inputs)
	{
		if (!global::PlateUpQoL.Core.QolGate.Builder) return true;
		if (!is_my_player)
		{
			// Someone else's keyboard crane: their WASD pans their camera; vanilla would push this copy
			// of the crane with it (the owner's reported position pulls it back: jitter).
			if (CraneClient.RemoteKeyboard.IsKeyboard(player_id, Time.realtimeSinceStartup))
			{
				inputs.State.Movement = Vector2.zero;
				RemoteMovementCleared++;
			}
			return true;
		}
		CraneClient.MarkCrane(player_id, __instance);
		// The editor / channel / Tab tick normally runs from PlayerView.Update; this keeps it alive
		// even if a crane view is not a PlayerView (EditMode.Tick runs once per frame).
		EditMode.Tick();
		if (EditMode.IsActive || InputBlocker.IsBlocking)
		{
			__instance.IsMoving = false;
			return false;
		}
		if (!MoveRefsBroken && CraneClient.MouseDrives(player_id))
		{
			try
			{
				// Vanilla re-targets the mouse only after it moved a few pixels; pretend it always did.
				MoveRefs.RecentMouse(__instance) = EditInput.MousePosition + new Vector2(1000f, 1000f);
			}
			catch (Exception ex)
			{
				MoveRefsBroken = true;
				Debug.LogWarning("[FreeBuild] Build mode: crane mouse field not found: " + ex.Message);
			}
		}
		return true;
	}

	// ---- ready (K) in build mode (every game instance's copy of the start-day view) ----

	private static readonly ConditionalWeakTable<StartDayWarningView, ConsentQueue> Queues = new ConditionalWeakTable<StartDayWarningView, ConsentQueue>();

	private static class ViewRefs
	{
		public static readonly AccessTools.FieldRef<StartDayWarningView, ConsentElement> Consent = AccessTools.FieldRefAccess<StartDayWarningView, ConsentElement>("ConsentElement");
	}

	/// <summary>Players marked ready after leaving build mode with K (self-test).</summary>
	public static int ReadyApplied;

	/// <summary>Queued players left not ready by vanilla's rules (holding an appliance, captured, menu).</summary>
	public static int ReadyRefused;

	/// <summary>Last start-day view seen (self-test).</summary>
	public static StartDayWarningView LastView;

	public static void ReadyPrefix(StartDayWarningView __instance, StartDayWarningView.ViewData view_data, out List<int> __state)
	{
		__state = null;
		if (!global::PlateUpQoL.Core.QolGate.Builder) return;
		try
		{
			LastView = __instance;
			if (view_data.Paused || view_data.Inputs == null)
			{
				return;
			}
			List<int> pressed = new List<int>();
			foreach (PlayerInputData input in view_data.Inputs)
			{
				if (input.Input.State.SecondaryAction1 == ButtonState.Pressed && !input.Input.IsCaptured)
				{
					pressed.Add(input.PlayerID);
				}
			}
			bool crane = view_data.Warning == StartDayWarning.PlayersInCraneMode;
			bool ready = view_data.Warning == StartDayWarning.PlayersNotReady || view_data.Warning == StartDayWarning.Ready;
			__state = Queues.GetOrCreateValue(__instance).Step(crane, ready, pressed);
		}
		catch (Exception ex)
		{
			Debug.LogWarning("[FreeBuild] Build mode: ready queue failed: " + ex.Message);
		}
	}

	public static void ReadyPostfix(StartDayWarningView __instance, StartDayWarningView.ViewData view_data, List<int> __state)
	{
		if (!global::PlateUpQoL.Core.QolGate.Builder) return;
		if (__state == null || __state.Count == 0 || view_data.Inputs == null)
		{
			return;
		}
		try
		{
			ConsentElement consent = ViewRefs.Consent(__instance);
			// Vanilla's rules win: holding an appliance (ClearReadyState), input captured,
			// unconsenting or in a local menu = not ready (UpdateData just cleared those ticks).
			List<PlayerInputData> inputs = view_data.Inputs;
			List<int> allowed = ConsentQueue.Allowed(__state, view_data.ClearReadyState, delegate(int id)
			{
				int index = inputs.FindIndex(i => i.PlayerID == id);
				if (index < 0)
				{
					return true;
				}
				CInputData input = inputs[index].Input;
				return input.IsCaptured || input.State.IsUnconsenting || input.State.Request == GameStateRequest.InLocalMenu;
			});
			ReadyRefused += __state.Count - allowed.Count;
			foreach (int id in allowed)
			{
				consent.SetConsent(id, value: true);
				ReadyApplied++;
			}
		}
		catch (Exception ex)
		{
			Debug.LogWarning("[FreeBuild] Build mode: ready after build mode failed: " + ex.Message);
		}
	}

	private static class WarningRefs
	{
		public static readonly AccessTools.FieldRef<StartDayWarningView, StartDayWarningView.ViewData> Data = AccessTools.FieldRefAccess<StartDayWarningView, StartDayWarningView.ViewData>("Data");

		public static readonly AccessTools.FieldRef<StartDayWarningView, AutoLocal> Name = AccessTools.FieldRefAccess<StartDayWarningView, AutoLocal>("NameLocalisation");

		public static readonly AccessTools.FieldRef<StartDayWarningView, AutoLocal> Description = AccessTools.FieldRefAccess<StartDayWarningView, AutoLocal>("DescriptionLocalisation");
	}

	private static bool WarningRefsBroken;

	/// <summary>Times the "players in build mode" warning got this mod's text (self-test).</summary>
	public static int WarningTextApplied;

	/// <summary>
	/// The excavator (vanilla's "hold Ping" tip) is gone: the start-day warning "players in build mode"
	/// tells how to switch instead (Tab; the ready key leaves build mode and readies up).
	/// </summary>
	public static void WarningTextPostfix(StartDayWarningView __instance)
	{
		if (!global::PlateUpQoL.Core.QolGate.Builder) return;
		if (WarningRefsBroken)
		{
			return;
		}
		try
		{
			if (WarningRefs.Data(__instance).Warning != StartDayWarning.PlayersInCraneMode)
			{
				return;
			}
			GenericLocalisationStruct text = new GenericLocalisationStruct
			{
				Name = UiText.Get("crane.warning.name"),
				Description = UiText.Get("crane.warning.desc")
			};
			WarningRefs.Name(__instance)?.Set(text);
			WarningRefs.Description(__instance)?.Set(text);
			WarningTextApplied++;
		}
		catch (Exception ex)
		{
			WarningRefsBroken = true;
			Debug.LogWarning("[FreeBuild] Build mode: start-day warning text not replaced: " + ex.Message);
		}
	}

	// ---- ready in build mode, build mode ends at the day start (host) ----

	/// <summary>Times the "players in build mode" warning was taken out of the start-day warnings (self-test).</summary>
	public static int WarningSuppressed;

	private static bool WarningsBroken;

	private static World WarningsWorld;

	private static EntityQuery WarningsQuery;

	/// <summary>
	/// Host, after vanilla computed the start-day warnings: "players in build mode" is never raised.
	/// It outranks "players not ready" and vanilla's start-day view clears every ready tick while it is
	/// the shown warning, so nobody in build mode could ready up. Build mode ends right before the day
	/// starts instead (<see cref="DayStartPrefix"/>).
	/// </summary>
	public static void WarningsPostfix(ComponentSystemBase __instance)
	{
		if (!global::PlateUpQoL.Core.QolGate.Builder) return;
		if (WarningsBroken || !ReadyInBuildMode)
		{
			return;
		}
		try
		{
			EntityManager em = __instance.EntityManager;
			if (WarningsWorld != __instance.World)
			{
				WarningsWorld = __instance.World;
				WarningsQuery = em.CreateEntityQuery(ComponentType.ReadWrite<SStartDayWarnings>());
			}
			if (WarningsQuery.CalculateEntityCount() != 1)
			{
				return;
			}
			SStartDayWarnings w = WarningsQuery.GetSingleton<SStartDayWarnings>();
			if (w.PlayersInCraneMode != WarningLevel.Safe)
			{
				w.PlayersInCraneMode = WarningLevel.Safe;
				WarningsQuery.SetSingleton(w);
				WarningSuppressed++;
			}
		}
		catch (Exception ex)
		{
			WarningsBroken = true;
			Debug.LogWarning("[FreeBuild] Build mode: start-day warning filter disabled: " + ex.Message);
		}
	}

	private static bool DayStartBroken;

	private static World DayWorld;

	private static EntityQuery DayCranes;

	private static EntityQuery DayViews;

	private static EntityQuery DayHeld;

	private static EntityQuery DayPrevent;

	private static EntityQuery DayRecalc;

	private static EntityQuery DayWarnings;

	private static EntityQuery DayGameOver;

	private static EntityQuery DayTrigger;

	private static EntityQuery DayTime;

	/// <summary>Frames the current day start has been held (players leaving build mode).</summary>
	public static int DayStartHeld { get; private set; }

	/// <summary>When the current day start began holding (players taken out of build mode).</summary>
	private static float DayHoldSince;

	/// <summary>Players taken out of build mode right before a day start (self-test).</summary>
	public static int LeftAtDayStart;

	/// <summary>Day starts let through to vanilla (self-test).</summary>
	public static int DayStartsPassed;

	/// <summary>Players in build mode / crane views when the last day start was let through (self-test; -1 = none yet).</summary>
	public static int CranesAtLastStart = -1;

	public static int CraneViewsAtLastStart = -1;

	/// <summary>Frames held before the last day start (self-test).</summary>
	public static int HeldBeforeLastStart;

	/// <summary>
	/// Host, before vanilla <c>StartNewDay</c>: the frame it would start the day (same conditions as
	/// vanilla: not paused, no game over, nothing carried, no unopened post, warnings computed, ready or
	/// forced, no blocking warning), players still in build mode become the chef first and the start
	/// waits until no crane view is left; then vanilla starts the day and saves, with everyone as the
	/// chef. Any other frame vanilla runs unchanged.
	/// </summary>
	public static bool DayStartPrefix(ComponentSystemBase __instance)
	{
		if (!global::PlateUpQoL.Core.QolGate.Builder) return true;
		if (DayStartBroken)
		{
			return true;
		}
		try
		{
			EntityManager em = __instance.EntityManager;
			if (DayWorld != __instance.World)
			{
				DayWorld = __instance.World;
				DayCranes = em.CreateEntityQuery(ComponentType.ReadOnly<CPlayer>(), ComponentType.ReadOnly<CIsCraneMode>());
				DayViews = em.CreateEntityQuery(ComponentType.ReadOnly<CPlayer>(), ComponentType.ReadOnly<CRequiresView>());
				DayHeld = em.CreateEntityQuery(ComponentType.ReadOnly<CHeldAppliance>());
				DayPrevent = em.CreateEntityQuery(ComponentType.ReadOnly<CPreventStartDayPost>());
				DayRecalc = em.CreateEntityQuery(ComponentType.ReadOnly<CRequireStartDayWarningRecalculation>());
				DayWarnings = em.CreateEntityQuery(ComponentType.ReadOnly<SStartDayWarnings>());
				DayGameOver = em.CreateEntityQuery(ComponentType.ReadOnly<SGameOver>());
				DayTrigger = em.CreateEntityQuery(ComponentType.ReadOnly<StartNewDay.STriggerStartDay>());
				DayTime = em.CreateEntityQuery(ComponentType.ReadOnly<SGameTime>());
			}
			bool would = WouldStartDay();
			int cranes = would ? DayCranes.CalculateEntityCount() : 0;
			int views = would ? CraneViews() : 0;
			bool cameraMoving = would && DayStartHeld > 0 && Time.unscaledTime - DayHoldSince < CraneMath.DayStartCameraHold && PointerCamera.SettlingFromBuildMode;
			switch (CraneMath.DayStart(would, cranes, views, DayStartHeld, cameraMoving))
			{
			case CraneMath.DayStartStep.LeaveBuildMode:
				if (DayStartHeld == 0)
				{
					DayHoldSince = Time.unscaledTime;
				}
				using (NativeArray<Entity> entities = DayCranes.ToEntityArray(Allocator.Temp))
				{
					foreach (Entity e in entities)
					{
						em.RemoveComponent<CIsCraneMode>(e);
					}
				}
				LeftAtDayStart += cranes;
				DayStartHeld++;
				return false;
			case CraneMath.DayStartStep.WaitViews:
				DayStartHeld++;
				return false;
			default:
				if (would)
				{
					DayStartsPassed++;
					CranesAtLastStart = cranes;
					CraneViewsAtLastStart = views;
					HeldBeforeLastStart = DayStartHeld;
					if (DayStartHeld > 0)
					{
						Debug.Log("[FreeBuild] Build mode: players left build mode right before the day start (held " + DayStartHeld + " frames, " + LeftAtDayStart + " so far).");
					}
				}
				DayStartHeld = 0;
				return true;
			}
		}
		catch (Exception ex)
		{
			DayStartBroken = true;
			Debug.LogWarning("[FreeBuild] Build mode: day-start hook disabled (vanilla drops build mode after the start): " + ex.Message);
			return true;
		}
	}

	/// <summary>Vanilla <c>StartNewDay.OnUpdate</c>'s start condition.</summary>
	private static bool WouldStartDay()
	{
		if (!DayGameOver.IsEmptyIgnoreFilter || !DayRecalc.IsEmptyIgnoreFilter || !DayHeld.IsEmptyIgnoreFilter || !DayPrevent.IsEmptyIgnoreFilter || DayWarnings.CalculateEntityCount() != 1)
		{
			return false;
		}
		if (DayTime.CalculateEntityCount() == 1 && DayTime.GetSingleton<SGameTime>().IsPaused)
		{
			return false;
		}
		SStartDayWarnings w = DayWarnings.GetSingleton<SStartDayWarnings>();
		bool forced = !DayTrigger.IsEmptyIgnoreFilter;
		return (forced || (!w.TableSize.IsBlocking() && !w.PlayersNotReady.IsBlocking() && !w.MoreThanOneTable.IsBlocking())) && !w.PostUnopened.IsBlocking();
	}

	/// <summary>Players whose view is still the crane.</summary>
	private static int CraneViews()
	{
		int n = 0;
		using NativeArray<CRequiresView> views = DayViews.ToComponentDataArray<CRequiresView>(Allocator.Temp);
		foreach (CRequiresView v in views)
		{
			if (v.Type == ViewType.PlayerCrane)
			{
				n++;
			}
		}
		return n;
	}

	/// <summary>Vanilla text of the "players in build mode" warning (self-test log), or null.</summary>
	public static string VanillaWarningText()
	{
		try
		{
			if (GameData.Main.GlobalLocalisation.StartDayWarningLocalisation.Text.TryGetValue(StartDayWarning.PlayersInCraneMode, out GenericLocalisationStruct t))
			{
				return t.Name + " / " + t.Description;
			}
		}
		catch
		{
		}
		return null;
	}

	/// <summary>Ready tick of a player on a start-day view (self-test).</summary>
	public static bool IsReady(StartDayWarningView view, int playerId)
	{
		return view != null && ViewRefs.Consent(view).GetConsent(playerId);
	}

	/// <summary>Fill of the start-day ready bar, 0..1+ (self-test).</summary>
	public static float ReadyProgress(StartDayWarningView view)
	{
		try
		{
			return view != null ? Traverse.Create(ViewRefs.Consent(view)).Field("Progress").GetValue<float>() : 0f;
		}
		catch
		{
			return -1f;
		}
	}

	/// <summary>Fill speed of the ready bar when everyone is ready (self-test log).</summary>
	public static float ReadyFillSpeed(StartDayWarningView view)
	{
		return view != null ? ViewRefs.Consent(view).FillSpeed : 0f;
	}

	public static void SetReady(StartDayWarningView view, int playerId, bool value)
	{
		if (view != null)
		{
			ViewRefs.Consent(view).SetConsent(playerId, value);
		}
	}

	private static HarmonyMethod Method(string name)
	{
		return new HarmonyMethod(AccessTools.Method(typeof(CraneFeature), name));
	}

	private static void Patch(Harmony harmony, string label, Func<MethodBase> target, HarmonyMethod prefix = null, HarmonyMethod postfix = null)
	{
		MethodBase original;
		try
		{
			original = target();
		}
		catch (Exception ex)
		{
			Debug.LogError("[FreeBuild] Build mode: could not resolve " + label + ": " + ex.Message);
			return;
		}
		if (original == null)
		{
			Debug.LogWarning("[FreeBuild] Build mode: patch target not found: " + label);
			return;
		}
		try
		{
			harmony.Patch(original, prefix: prefix, postfix: postfix);
			Patched.Add(label);
		}
		catch (Exception ex)
		{
			Debug.LogError("[FreeBuild] Build mode: could not patch " + label + ": " + ex.Message);
		}
	}
}

/// <summary>Host-side state shared by the channel handlers and <see cref="CraneModeSystem"/>.</summary>
public static class CraneHost
{
	public static readonly KeyboardRegistry Keyboard = new KeyboardRegistry();

	/// <summary>
	/// Ping route (<see cref="global::PlateUpQoL.Core.Interact.QolPingRouter.RemoteUsesGamepad"/>): a remote player without a recent
	/// keyboard heartbeat (<see cref="CraneFeature.OpKeyboard"/>, every <see cref="CraneMath.KeyboardHeartbeat"/> s) plays with a gamepad.
	/// Unknown while the Builder module is off (no heartbeat is handled then).
	/// </summary>
	public static bool? RemoteUsesGamepad(int playerId)
	{
		if (!global::PlateUpQoL.Core.QolGate.Builder)
		{
			return null;
		}
		return !Keyboard.IsKeyboard(playerId, UnityEngine.Time.realtimeSinceStartup);
	}

	public static readonly AutoEntry Auto = new AutoEntry();

	private static readonly List<int> Toggles = new List<int>();

	/// <summary>True while the host is in a preparation phase (self-test / diagnostics).</summary>
	public static bool Preparation;

	public static int AutoEntered;

	/// <summary>Preparation phases a player started as the chef because its own setting is off (self-test).</summary>
	public static int AutoSkipped;

	public static int ToggledByRequest;

	public static int LeftByReady;

	public static int ExplainersRemoved;

	/// <summary>Times the host system started running (restaurant entered; self-test).</summary>
	public static int RunStarts;

	public static void RequestToggle(int playerId)
	{
		if (Toggles.Count < 64)
		{
			Toggles.Add(playerId);
		}
	}

	internal static List<int> TakeToggles()
	{
		List<int> list = new List<int>(Toggles);
		Toggles.Clear();
		return list;
	}
}

/// <summary>
/// Host: automatic build mode at the start of each preparation phase, Tab requests, removes the
/// explainer appliance ("excavator") at the door (K leaves build mode only in the fallback, see
/// <see cref="CraneFeature.ReadyInBuildMode"/>). Preparation phase = restaurant,
/// night (<c>SIsNightTime</c>, not <c>SIsDayTime</c>), not practice mode: the same window in which
/// vanilla <c>SetCraneStatus</c> keeps build mode alive.
/// </summary>
public class CraneModeSystem : RestaurantSystem, IModSystem
{
	public static CraneModeSystem Current;

	private EntityQuery Players;

	private EntityQuery Appliances;

	private readonly Dictionary<Entity, bool> KeyDown = new Dictionary<Entity, bool>();

	private int Frames;

	private float NextPush;

	private string LastPush;

	protected override void Initialise()
	{
		base.Initialise();
		Players = GetEntityQuery(typeof(CPlayer), typeof(CInputData));
		Appliances = GetEntityQuery(typeof(CAppliance));
	}

	/// <summary>
	/// The system runs only in the restaurant (<c>SKitchenMarker</c>): entering it again (e.g. a save
	/// reloaded at night via HQ) starts a new automatic entry.
	/// </summary>
	protected override void OnStartRunning()
	{
		base.OnStartRunning();
		CraneHost.Auto.Reset();
		CraneHost.RunStarts++;
	}

	protected override void OnStopRunning()
	{
		CraneHost.Auto.Reset();
		base.OnStopRunning();
	}

	/// <summary>Host: tells every game instance which players are keyboard + mouse (every 2 s or on change).</summary>
	private void PushKeyboardPlayers()
	{
		float now = UnityEngine.Time.realtimeSinceStartup;
		string payload = CraneMath.FormatIds(CraneHost.Keyboard.Active(now));
		if (payload == LastPush && now < NextPush)
		{
			return;
		}
		LastPush = payload;
		NextPush = now + CraneMath.KeyboardHeartbeat;
		try
		{
			NetChannel.Push(CraneFeature.TopicKeyboard, payload);
		}
		catch (Exception ex)
		{
			Debug.LogWarning("[FreeBuild] Build mode: keyboard push failed: " + ex.Message);
		}
	}

	protected override void OnUpdate()
	{
		if (!global::PlateUpQoL.Core.QolGate.Builder) return;
		Current = this;
		if (Frames++ % 15 == 0)
		{
			RemoveExplainers();
		}
		PushKeyboardPlayers();
		bool practice = Has<SPracticeMode>();
		bool prep = Has<SIsNightTime>() && !Has<SIsDayTime>() && !practice;
		CraneHost.Preparation = prep;
		int day = Require(out SDay sday) ? sday.Day : 0;
		List<int> toggles = CraneHost.TakeToggles();
		if (!prep)
		{
			// Practice mode is part of the same night: nobody is put back into build mode after it.
			if (!practice)
			{
				CraneHost.Auto.Reset();
			}
			KeyDown.Clear();
			return;
		}
		using NativeArray<Entity> entities = Players.ToEntityArray(Allocator.Temp);
		using NativeArray<CPlayer> players = Players.ToComponentDataArray<CPlayer>(Allocator.Temp);
		using NativeArray<CInputData> inputs = Players.ToComponentDataArray<CInputData>(Allocator.Temp);
		for (int i = 0; i < entities.Length; i++)
		{
			Entity e = entities[i];
			int id = players[i].ID;
			bool crane = Has<CIsCraneMode>(e);
			// Per player (user 2026-12-14): the player's own "start preparation in build mode", reported by its game
			// instance (CraneAutoPref); decided once per phase, after its value arrived (or a short grace: default on).
			if (CraneHost.Auto.Pending(id, prep, day) && CraneAutoPref.Decide(id) is bool wants && CraneHost.Auto.ShouldEnter(id, prep, day))
			{
				if (wants && !crane)
				{
					Set<CIsCraneMode>(e);
					crane = true;
					CraneHost.AutoEntered++;
				}
				else if (!wants)
				{
					CraneHost.AutoSkipped++;
				}
			}
			foreach (int t in toggles)
			{
				if (t != id)
				{
					continue;
				}
				if (crane)
				{
					Unset<CIsCraneMode>(e);
				}
				else
				{
					Set<CIsCraneMode>(e);
				}
				crane = !crane;
				CraneHost.ToggledByRequest++;
			}
			ButtonState k = inputs[i].State.SecondaryAction1;
			bool down = k == ButtonState.Pressed || k == ButtonState.Held;
			bool was = KeyDown.TryGetValue(e, out bool w) && w;
			KeyDown[e] = down;
			if (crane && !CraneFeature.ReadyInBuildMode && !inputs[i].IsCaptured && (k == ButtonState.Pressed || CraneMath.PressEdge(was, down)))
			{
				// Fallback (day-start hook missing): ready key in build mode = back to the chef; the
				// start-day view readies the player (CraneFeature.ReadyPrefix/Postfix).
				Unset<CIsCraneMode>(e);
				CraneHost.LeftByReady++;
			}
		}
	}

	/// <summary>The explainer next to the front door (also from saves made before this version).</summary>
	private void RemoveExplainers()
	{
		int id = AssetReference.AdvancedBuildModeIndicatorIngame;
		using NativeArray<Entity> entities = Appliances.ToEntityArray(Allocator.Temp);
		using NativeArray<CAppliance> appliances = Appliances.ToComponentDataArray<CAppliance>(Allocator.Temp);
		for (int i = 0; i < entities.Length; i++)
		{
			if (appliances[i].ID == id)
			{
				base.EntityManager.DestroyEntity(entities[i]);
				CraneHost.ExplainersRemoved++;
			}
		}
	}

	/// <summary>Explainer appliances currently in the world (self-test).</summary>
	public int CountExplainers()
	{
		int id = AssetReference.AdvancedBuildModeIndicatorIngame;
		int n = 0;
		using NativeArray<CAppliance> appliances = Appliances.ToComponentDataArray<CAppliance>(Allocator.Temp);
		foreach (CAppliance a in appliances)
		{
			if (a.ID == id)
			{
				n++;
			}
		}
		return n;
	}

	/// <summary>Build mode of a player entity by player id (self-test); null when the player is unknown.</summary>
	public bool? IsCrane(int playerId)
	{
		using NativeArray<Entity> entities = Players.ToEntityArray(Allocator.Temp);
		using NativeArray<CPlayer> players = Players.ToComponentDataArray<CPlayer>(Allocator.Temp);
		for (int i = 0; i < entities.Length; i++)
		{
			if (players[i].ID == playerId)
			{
				return Has<CIsCraneMode>(entities[i]);
			}
		}
		return null;
	}

	protected override void OnDestroy()
	{
		if (Current == this)
		{
			Current = null;
		}
		base.OnDestroy();
	}
}

/// <summary>
/// Every game instance: Tab requests, keyboard heartbeats, and which own players are cranes right now
/// (from the crane movement updates; used by the camera and to switch the pointer features off).
/// </summary>
public static class CraneClient
{
	private static readonly Dictionary<int, int> CraneFrames = new Dictionary<int, int>();

	private static float NextBeat;

	/// <summary>Tab presses sent to the host (self-test).</summary>
	public static int TabRequests;

	/// <summary>Keyboard + mouse player ids of every game instance (host push <see cref="CraneFeature.TopicKeyboard"/>).</summary>
	public static readonly KeyboardRegistry RemoteKeyboard = new KeyboardRegistry();

	/// <summary>The own crane component of each marked player (to tell "paused" from "no longer a crane").</summary>
	private static readonly Dictionary<int, PlayerCraneMovementComponent> CraneComps = new Dictionary<int, PlayerCraneMovementComponent>();

	private static AccessTools.FieldRef<PlayerCraneMovementComponent, bool> PausedRef;

	private static bool PausedRefTried;

	/// <summary>Crane marks kept alive by a paused game (self-test).</summary>
	public static int PauseHolds;

	public static void MarkCrane(int playerId, PlayerCraneMovementComponent comp = null)
	{
		CraneFrames[playerId] = Time.frameCount;
		if (comp != null)
		{
			CraneComps[playerId] = comp;
		}
	}

	/// <summary>
	/// Marked in the last few frames, or still the same crane view while the game is paused: vanilla
	/// PlayerView.Update skips UpdateMovement (the only place cranes are marked) while paused, so
	/// without this build mode would look like normal play behind the pause menu (camera centring of
	/// the wrong mode, WASD pan reset). A crane view that is already gone (vanilla swapped it for the
	/// chef view) ends it at once (<see cref="CraneMath.CraneAlive"/>): leaving build mode used to wait
	/// out the grace frames, ~40 ms of the 100 ms camera change.
	/// </summary>
	private static bool Alive(int playerId, int frame)
	{
		bool hasView = CraneComps.TryGetValue(playerId, out PlayerCraneMovementComponent comp);
		bool live = hasView && comp != null && comp.isActiveAndEnabled;
		int since = Time.frameCount - frame;
		bool paused = false;
		if (live && since > CraneMath.CraneGraceFrames)
		{
			if (!PausedRefTried)
			{
				PausedRefTried = true;
				try
				{
					PausedRef = AccessTools.FieldRefAccess<PlayerCraneMovementComponent, bool>("IsPaused");
				}
				catch (Exception ex)
				{
					Debug.LogWarning("[FreeBuild] Crane pause state unavailable: " + ex.Message);
				}
			}
			try
			{
				paused = PausedRef != null && PausedRef(comp);
			}
			catch
			{
			}
			if (paused)
			{
				PauseHolds++;
			}
		}
		return CraneMath.CraneAlive(since, hasView, live, paused);
	}

	/// <summary>The own player was updated as a crane in the last few frames (or is a crane in a paused game).</summary>
	public static bool IsLocalCrane(int playerId)
	{
		return CraneFrames.TryGetValue(playerId, out int f) && Alive(playerId, f);
	}

	public static bool SpeedrunMode
	{
		get
		{
			try
			{
				Preferences.TryGet<bool>(Pref.SpeedrunMode, out bool value);
				return value;
			}
			catch
			{
				return false;
			}
		}
	}

	/// <summary>Keyboard + mouse crane: the mouse drives it and WASD pans the camera (vanilla mouse targeting is off in speedrun mode).</summary>
	public static bool MouseDrives(int playerId)
	{
		return LocalPointer.IsKeyboard(playerId) && !SpeedrunMode && !TestNotMouse;
	}

	/// <summary>Self-test: own keyboard cranes count as not mouse-driven (the gamepad / speedrun-mode path).</summary>
	public static bool TestNotMouse;

	/// <summary>The camera pans with WASD: an own keyboard player is a crane and the layout editor is closed.</summary>
	public static bool CameraPanActive => !EditMode.IsActive && OwnMouseCrane;

	/// <summary>Any own player is a crane (keyboard or gamepad; also while the layout editor is open).</summary>
	public static bool OwnCrane
	{
		get
		{
			foreach (KeyValuePair<int, int> kv in CraneFrames)
			{
				if (Alive(kv.Key, kv.Value))
				{
					return true;
				}
			}
			return false;
		}
	}

	/// <summary>An own keyboard + mouse player is a crane (also while the layout editor is open).</summary>
	public static bool OwnMouseCrane
	{
		get
		{
			foreach (KeyValuePair<int, int> kv in CraneFrames)
			{
				if (Alive(kv.Key, kv.Value) && MouseDrives(kv.Key))
				{
					return true;
				}
			}
			return false;
		}
	}

	public static List<int> LocalKeyboardPlayers()
	{
		List<int> ids = new List<int>();
		foreach (PlayerView view in LocalPlayers.Local())
		{
			int id = LocalPlayers.PlayerId(view);
			if (LocalPointer.IsKeyboard(id) && !ids.Contains(id))
			{
				ids.Add(id);
			}
		}
		foreach (KeyValuePair<int, int> kv in CraneFrames)
		{
			if (Alive(kv.Key, kv.Value) && LocalPointer.IsKeyboard(kv.Key) && !ids.Contains(kv.Key))
			{
				ids.Add(kv.Key);
			}
		}
		return ids;
	}

	/// <summary>Tab works in the restaurant during the preparation phase, not while the editor or another UI owns the keyboard.</summary>
	public static bool CanToggle()
	{
		return !EditMode.IsActive && GameInfo.CurrentScene == SceneType.Kitchen && GameInfo.IsPreparationTime && !UiBlockers.OtherUiOpen();
	}

	/// <summary>Called every frame from <see cref="EditMode.Tick"/>.</summary>
	public static void Tick()
	{
		if (!NetChannel.Connected)
		{
			return;
		}
		bool tab = (global::PlateUpQoL.Core.Settings.Registry.BuilderSettings.BuildModeTab?.On ?? true) && global::PlateUpQoL.Core.Input.QolKeys.KeyDown(global::PlateUpQoL.Core.Input.QolKeys.CodeOf(global::PlateUpQoL.Core.Input.QolAction.BuildMode)) && !EditInput.Ctrl && !EditInput.KeyHeld(KeyCode.LeftShift) && !EditInput.KeyHeld(KeyCode.RightShift) && !EditInput.KeyHeld(KeyCode.LeftAlt) && !EditInput.KeyHeld(KeyCode.RightAlt);
		float now = Time.realtimeSinceStartup;
		if (!tab && now < NextBeat)
		{
			return;
		}
		List<int> ids = LocalKeyboardPlayers();
		if (ids.Count == 0)
		{
			return;
		}
		if (now >= NextBeat)
		{
			NextBeat = now + CraneMath.KeyboardHeartbeat;
			NetChannel.Notify(CraneFeature.OpKeyboard, CraneMath.FormatIds(ids), "kb");
		}
		if (tab && CanToggle())
		{
			LeavePressAt = Time.unscaledTime;
			LeaveAllCranes = true;
			foreach (KeyValuePair<int, int> kv in CraneFrames)
			{
				if (Alive(kv.Key, kv.Value) && !ids.Contains(kv.Key))
				{
					LeaveAllCranes = false;
				}
			}
			RequestToggle(ids);
		}
	}

	private static float LeavePressAt = -100f;

	private static bool LeaveAllCranes;

	/// <summary>
	/// A local Tab out of build mode is on its way to the host (<see cref="CraneMath.LeavePredicted"/>):
	/// the camera already goes to the chef. Ends as soon as no own crane is left (or after the window).
	/// </summary>
	public static bool LeavingPredicted
	{
		get
		{
			bool own = OwnCrane;
			if (!own)
			{
				LeavePressAt = -100f;
			}
			return CraneMath.LeavePredicted(own, LeaveAllCranes, Time.unscaledTime - LeavePressAt);
		}
	}

	public static void RequestToggle(List<int> ids)
	{
		if (ids.Count > 0 && NetChannel.Send(CraneFeature.OpToggle, CraneMath.FormatIds(ids)) != null)
		{
			TabRequests++;
		}
	}
}
